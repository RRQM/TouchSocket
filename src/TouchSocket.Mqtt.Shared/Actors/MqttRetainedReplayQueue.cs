using System.Buffers;

namespace TouchSocket.Mqtt;

/// <summary>按物理连接顺序发送保留订阅批次，发送和 QoS 确认在接收循环之外完成。</summary>
internal sealed class MqttRetainedReplayQueue(MqttActor.ProtocolState protocol, MqttSessionActor session) : IDisposable
{
    /// <summary>接收循环入队，独立发送循环取出，关闭时一次摘除待处理批次。</summary>
    private readonly object m_sync = new();
    /// <summary>队列只包含尚未开始发送的批次。空引用表示连接已经关闭。</summary>
    private Queue<List<DistributeMessage>> m_pending = new();
    /// <summary>当前重放任务，队列清空后允许新的批次启动下一轮。</summary>
    private Task m_drain;
    /// <summary>随物理连接关闭或当前协议状态释放而取消重放。</summary>
    private readonly CancellationTokenSource m_lifetime = CancellationTokenSource.CreateLinkedTokenSource(protocol.ClosedToken);
    /// <summary>固定发送失败所归属的连接。</summary>
    private readonly object m_owner = session.CallbackOwner;

    /// <summary>订阅接收循环在登记订阅前检查待重放批次上限。</summary>
    internal bool IsFull(int capacity)
    {
        lock (this.m_sync)
        {
            return this.m_pending?.Count >= capacity;
        }
    }

    /// <summary>确认包发出后接管批次和正文引用，关闭的连接拒绝接管。</summary>
    internal bool TryEnqueue(List<DistributeMessage> batch)
    {
        lock (this.m_sync)
        {
            if (this.m_pending == null)
            {
                return false;
            }
            if (this.m_drain == null)
            {
                this.m_drain = Task.Run(() => this.SendBatchesAsync(batch));
            }
            else
            {
                this.m_pending.Enqueue(batch);
            }
        }
        return true;
    }

    /// <summary>关闭队列并在连接锁外取消存储读取及发送，归还正文引用。</summary>
    public void Dispose()
    {
        Queue<List<DistributeMessage>> pending;
        Task drain;
        lock (this.m_sync)
        {
            pending = this.m_pending;
            if (pending == null)
            {
                return;
            }
            this.m_pending = null;
            drain = this.m_drain;
        }
        _ = Task.Run(() => this.CancelAndReleaseAsync(pending, drain));
    }

    /// <summary>取消当前任务，立即归还待发送正文，并等任务退出后释放令牌源。</summary>
    private async Task CancelAndReleaseAsync(Queue<List<DistributeMessage>> pending, Task drain)
    {
        using var lifetime = this.m_lifetime;
        lifetime.SafeCancel();
        foreach (var batch in pending)
        {
            foreach (var message in batch)
            {
                message.SafeDispose();
            }
        }
        if (drain != null)
        {
            await drain.ConfigureDefaultAwait();
        }
    }

    /// <summary>一个批次落入发送循环后释放待处理槽位，每条消息完成自身 QoS 后再处理下一条。</summary>
    private async Task SendBatchesAsync(List<DistributeMessage> batch)
    {
        var token = this.m_lifetime.Token;
        var publish = new MqttPublishMessage();
        while (true)
        {
            foreach (var message in batch)
            {
                var payload = message.Payload;
                IMemoryOwner<byte> lease = null;
                try
                {
                    if (token.IsCancellationRequested)
                    {
                        continue;
                    }
                    if (message.SharedPayload is StoredRetainedPayload stored)
                    {
                        lease = await stored.Storage.ReadAsync(token).ConfigureDefaultAwait();
                        payload = new ReadOnlySequence<byte>(lease.Memory.Slice(0, stored.Length));
                    }
                    publish.SetPublishData(message.TopicName, true, message.QosLevel, payload);
                    await protocol.PublishAsync(publish, token).ConfigureDefaultAwait();
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                }
                catch (Exception)
                {
                    try
                    {
                        await session.ReportRetainedReplayFailureAsync(message, this.m_owner, payload).ConfigureDefaultAwait();
                    }
                    catch
                    {
                        // 丢弃通知失败时继续处理后续重放消息。
                    }
                }
                finally
                {
                    publish.SetPublishData(null, false, QosLevel.AtMostOnce, ReadOnlySequence<byte>.Empty);
                    lease.SafeDispose();
                    message.SafeDispose();
                }
            }

            lock (this.m_sync)
            {
                if (this.m_pending == null || this.m_pending.Count == 0)
                {
                    this.m_drain = null;
                    return;
                }
                batch = this.m_pending.Dequeue();
            }
        }
    }
}
