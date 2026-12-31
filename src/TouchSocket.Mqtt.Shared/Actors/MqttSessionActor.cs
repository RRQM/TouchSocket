//------------------------------------------------------------------------------
//  此代码版权（除特别声明或在XREF结尾的命名空间的代码）归作者本人若汝棋茗所有
//  源代码使用协议遵循本仓库的开源协议及附加协议，若本仓库没有设置，则按MIT开源协议授权
//  CSDN博客：https://blog.csdn.net/qq_40374647
//  哔哩哔哩视频：https://space.bilibili.com/94253567
//  Gitee源代码仓库：https://gitee.com/RRQM_Home
//  Github源代码仓库：https://github.com/RRQM
//  API首页：https://touchsocket.net/
//  交流QQ群：234762506
//  感谢您的下载和使用
//------------------------------------------------------------------------------

using System.Buffers;

namespace TouchSocket.Mqtt;

/// <summary>共享的 MQTT 持久会话、发送队列与发布 Worker。</summary>
public class MqttSessionActor : MqttActor
{
    private static readonly AsyncLocal<Worker> s_currentWorker = new();
    private static readonly AsyncLocal<DiscardCallback> s_discardCallback = new();
    internal static object CurrentOwner => s_discardCallback.Value?.Owner ?? s_currentWorker.Value?.CurrentClient;
    internal static MqttBroker CurrentBroker => s_discardCallback.Value?.Actor.MqttBroker ?? s_currentWorker.Value?.Options;
    private readonly object m_sync = new();
    private readonly Queue<DistributeMessage> m_queue = new();
    private readonly Queue<MqttBroker.Replay> m_replays = new();
    private bool m_preferLive;
    private readonly Queue<Worker> m_waiters = new();
    private readonly MqttBroker m_mqttBroker;
    private int m_messageCapacity = 1000;
    private bool m_disposed;
    private bool m_active;
    private bool m_sessionPresent;
    private DateTimeOffset? m_offlineSince = DateTimeOffset.UtcNow;
    private DistributeMessage m_will;

    /// <summary>创建会话并配置发布并发。</summary>
    public MqttSessionActor(MqttBroker broker, int concurrency)
    {
        this.m_mqttBroker = broker ?? throw new ArgumentNullException(nameof(broker));
        var workers = new Task[Math.Max(1, concurrency)];
        for (var i = 0; i < workers.Length; i++)
        {
            var worker = new Worker(this);
            workers[i] = Task.Run(worker.RunAsync);
        }
        this.Completion = workers.Length == 1 ? workers[0] : Task.WhenAll(workers);
    }
    /// <summary>待发送消息容量。</summary>
    public int MessageCapacity { get => this.m_messageCapacity; set => this.m_messageCapacity = value > 0 ? value : 1000; }
    /// <summary>队列满时的丢弃策略。</summary>
    public QueueOverflowPolicy QueueOverflowPolicy { get; set; } = QueueOverflowPolicy.DropNewest;
    /// <summary>待发送消息过期时间，零为不过期。</summary>
    public TimeSpan MessageExpiry { get; set; }
    /// <summary>消息丢弃通知。</summary>
    public Func<MqttSessionActor, MqttMessageDiscardedEventArgs, Task> MessageDiscarded { get; set; }
    /// <summary>会话所属消息代理。</summary>
    public MqttBroker MqttBroker => this.m_mqttBroker;
    /// <summary>离线时间。</summary>
    public DateTimeOffset? OfflineSince { get { lock (this.m_sync) { return this.m_offlineSince; } } }
    /// <summary>是否恢复已有会话。</summary>
    public bool SessionPresent => this.m_sessionPresent;
    internal Task Completion { get; }

    // 每条连接串行处理 SUBSCRIBE，只有投递工作线程消费游标。
    internal bool HasReplayCapacity
    {
        get { lock (this.m_sync) { return this.m_replays.Count < this.MessageCapacity; } }
    }

    internal void EnqueueReplay(MqttBroker.Replay replay)
    {
        lock (this.m_sync)
        {
            if (!this.m_disposed && this.Online && ReferenceEquals(replay.Protocol, this.CurrentProtocol))
            {
                this.m_replays.Enqueue(replay);
                this.WakeAll();
            }
        }
    }

    private void ReleaseReplay(MqttBroker.Replay replay, bool finished)
    {
        lock (this.m_sync)
        {
            replay.Busy = false;
            if (finished && this.m_replays.Count > 0 && this.m_replays.Peek() == replay)
            {
                this.m_replays.Dequeue();
            }
        }
    }
    internal object CallbackOwner { get; set; }
    internal Action BeginPublish { get; set; }
    internal Action EndPublish { get; set; }
    internal void ClearConnectionCallbacks(object owner)
    {
        lock (this.m_sync)
        {
            if (!ReferenceEquals(this.CallbackOwner, owner))
            {
                return;
            }

            this.CallbackOwner = null;
            this.BeginPublish = null;
            this.EndPublish = null;
            this.OutputSendAsync = null;
            this.OutputSendValueTaskAsync = null;
            this.Connecting = null;
            this.Connected = null;
            this.MessageArrived = null;
            this.MessageDiscarded = null;
            this.Closing = null;
        }
    }
    private int m_sessionTelemetryTracked;

    internal void MarkSessionOpened()
    {
        if (Interlocked.Exchange(ref this.m_sessionTelemetryTracked, 1) == 0)
        {
            if (MqttTelemetry.Default.RecordSessionOpened() == 0)
            {
                Volatile.Write(ref this.m_sessionTelemetryTracked, 0);
            }
        }
    }

    internal void Reserve(string id) { lock (this.m_sync) { this.Id = id; this.m_offlineSince = null; } }
    /// <summary>标记已有持久会话。</summary>
    public void MakeSessionPresent() => this.m_sessionPresent = true;
    /// <inheritdoc/>
    protected override bool ShouldDeliverMessages => true;

    /// <summary>激活连接并独立拥有遗嘱负载。</summary>
    public void Activate(MqttConnectMessage connect)
    {
        DistributeMessage old;
        lock (this.m_sync)
        {
            if (this.m_disposed)
            {
                throw new ObjectDisposedException(nameof(MqttSessionActor));
            }

            this.Id = connect.ClientId;
            old = this.m_will;
            this.m_will = connect.WillFlag ? DistributeMessage.CopyFrom(connect.WillTopic, connect.WillQos, connect.WillRetain, new ReadOnlySequence<byte>(connect.WillPayload)) : null;
            this.m_active = true;
            this.m_offlineSince = null;
            this.WakeAll();
        }
        old?.Dispose();
    }
    internal void ClearWillMessage()
    {
        DistributeMessage will;
        lock (this.m_sync) { will = this.m_will; this.m_will = null; }
        will?.Dispose();
    }
    /// <summary>断开当前连接，保留订阅和入站 QoS 2 状态。</summary>
    public Task Deactivate() => this.DetachAsync(false, default);

    internal async Task CloseConnectionAsync(object owner, bool cleanSession, ILogger logger, CancellationToken stopping = default)
    {
        if (!ReferenceEquals(this.CallbackOwner, owner))
        {
            return;
        }
        this.CancelPendingOperations();
        this.ClearConnectionCallbacks(owner);
        try
        {
            await this.DetachAsync(cleanSession, stopping).ConfigureDefaultAwait();
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            logger?.LogError(ex, "Failed to publish the MQTT will for {ClientId}.", this.Id);
        }
    }

    private async Task DetachAsync(bool cleanSession, CancellationToken stopping)
    {
        DistributeMessage will;
        lock (this.m_sync)
        {
            this.m_active = false;
            this.m_replays.Clear();
            this.Online = false;
            this.m_offlineSince = DateTimeOffset.UtcNow;
            will = this.m_will;
            this.m_will = null;
        }
        this.ReleaseConnection();
        using (will)
        {
            if (cleanSession)
            {
                this.m_mqttBroker.Remove(this.Id, this);
            }
            if (will != null)
            {
                await this.m_mqttBroker.ForwardAsync(will, this.Id, stopping).ConfigureDefaultAwait();
            }
        }
    }
    internal ValueTask PostDistributeMessageAsync(DistributeMessage message) => this.PostAsync(message);
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    internal async ValueTask PostAsync(DistributeMessage message)
    {
        DistributeMessage discard = null;
        object owner = null;
        Action endPublish = null;
        Func<MqttSessionActor, MqttMessageDiscardedEventArgs, Task> callback;
        lock (this.m_sync)
        {
            if (this.m_disposed) { message.Dispose(); return; }
            callback = this.MessageDiscarded;
            if (this.m_queue.Count >= Math.Max(1, this.MessageCapacity))
            {
                if (this.QueueOverflowPolicy == QueueOverflowPolicy.DropNewest)
                {
                    discard = message;
                }
                else
                {
                    discard = this.m_queue.Dequeue();
                }
            }
            if (!ReferenceEquals(discard, message))
            {
                this.m_queue.Enqueue(message);
                if (this.Online && this.m_active && this.m_waiters.Count != 0)
                {
                    this.m_waiters.Dequeue().Signal.Set(true);
                }
            }
            if (discard != null && callback != null)
            {
                owner = this.CallbackOwner;
                this.BeginPublish?.Invoke();
                endPublish = this.EndPublish;
            }
        }
        if (discard != null)
        {
            MqttTelemetry.Default.RecordMessageDropped(DiscardReason.QueueFull);
            try { await this.NotifyDiscardedAsync(callback, discard, DiscardReason.QueueFull, owner).ConfigureDefaultAwait(); }
            finally { discard.Dispose(); endPublish?.Invoke(); }
        }
    }
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    private async ValueTask NotifyDiscardedAsync(Func<MqttSessionActor, MqttMessageDiscardedEventArgs, Task> callback, MqttArrivedMessage message, DiscardReason reason, object owner)
    {
        if (callback is null)
        {
            return;
        }

        var previous = s_discardCallback.Value;
        s_discardCallback.Value = new DiscardCallback(this, owner);
        try { await callback(this, new MqttMessageDiscardedEventArgs(this.Id, message, reason)).ConfigureDefaultAwait(); }
        finally { s_discardCallback.Value = previous; }
    }
    private sealed class DiscardCallback
    {
        internal DiscardCallback(MqttSessionActor actor, object owner) { this.Actor = actor; this.Owner = owner; }
        internal MqttSessionActor Actor { get; }
        internal object Owner { get; }
    }
    private void WakeAll()
    {
        while (this.m_waiters.Count != 0)
        {
            this.m_waiters.Dequeue().Signal.Set(true);
        }
    }
    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            lock (this.m_sync)
            {
                this.m_disposed = true;
                this.m_replays.Clear();
                while (this.m_queue.Count != 0)
                {
                    this.m_queue.Dequeue().Dispose();
                }

                this.WakeAll();
            }
            if (Interlocked.Exchange(ref this.m_sessionTelemetryTracked, 0) == 1)
            {
                MqttTelemetry.Default.RecordSessionClosed();
            }
            this.ClearWillMessage();
        }
        base.Dispose(disposing);
    }
    /// <inheritdoc/>
    protected override Task InputMqttConnAckMessageAsync(MqttConnAckMessage message, CancellationToken cancellationToken)
    {
        throw new NotImplementedException();
    }

    /// <inheritdoc/>
    protected override async Task InputMqttConnectMessageAsync(MqttConnectMessage message, CancellationToken cancellationToken)
    {
        var mqttConnAckMessage = new MqttConnAckMessage(this.m_sessionPresent)
        {
            ReturnCode = MqttReasonCode.ConnectionAccepted,
            AssignedClientIdentifier = message.ClientId,
            AuthenticationData = message.AuthenticationData,
            AuthenticationMethod = message.AuthenticationMethod,
            MaximumPacketSize = message.MaximumPacketSize,
            ReceiveMaximum = message.ReceiveMaximum,
            SessionExpiryInterval = message.SessionExpiryInterval,
            ReasonCode = MqttReasonCode.Success,
            RetainAvailable = true,
            ReasonString = "Success",
            ResponseInformation = "Success"
        };

        var e = new MqttConnectingEventArgs(message, mqttConnAckMessage);
        await this.ProtectedMqttOnConnecting(e).ConfigureDefaultAwait();

        if (mqttConnAckMessage.ReturnCode != MqttReasonCode.ConnectionAccepted)
        {
            this.Online = false;
            await this.ProtectedOutputSendAsync(mqttConnAckMessage, cancellationToken).ConfigureDefaultAwait();
            return;
        }

        this.Id = message.ClientId;

        await this.ProtectedOutputSendAsync(mqttConnAckMessage, cancellationToken).ConfigureDefaultAwait();

        this.Online = true;

        if (this.Connected != null)
        {
            _ = EasyTask.SafeRun(this.ProtectedMqttOnConnected, new MqttConnectedEventArgs(message, mqttConnAckMessage));
        }

        lock (this.m_sync)
        {
            this.WakeAll();
        }
    }


    /// <inheritdoc/>
    protected override ValueTask InputMqttSubscribeMessageAsync(MqttSubscribeMessage message, CancellationToken token)
        => this.m_mqttBroker.SubscribeAsync(this, message, token);
    /// <inheritdoc/>
    protected override ValueTask InputMqttUnsubscribeMessageAsync(MqttUnsubscribeMessage message, CancellationToken token)
        => this.m_mqttBroker.UnsubscribeAsync(this, message, token);
    /// <inheritdoc/>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    protected override async ValueTask PublishMessageArrivedAsync(MqttArrivedMessage message)
    {
        await this.m_mqttBroker.ForwardAsync(message, this.Id, this.ConnectionClosedToken).ConfigureDefaultAwait();
        await base.PublishMessageArrivedAsync(message).ConfigureDefaultAwait();
    }
    private sealed class Worker
    {
        internal readonly AsyncWaitData<bool> Signal = new();
        private readonly MqttSessionActor m_state;
        private readonly MqttPublishMessage m_publish = new();
        internal object CurrentClient { get; private set; }
        internal MqttBroker Options => this.m_state.m_mqttBroker;
        internal Worker(MqttSessionActor state) { this.m_state = state; }

        internal async Task RunAsync()
        {
            s_currentWorker.Value = this;
            while (true)
            {
                DistributeMessage message = null;
                MqttBroker.Replay replay = null;
                var replayFinished = false;
                ProtocolState protocol;
                object client;
                Action endPublish;
                Func<MqttSessionActor, MqttMessageDiscardedEventArgs, Task> discarded;
                ValueTask<WaitDataStatus> wait = default;
                lock (this.m_state.m_sync)
                {
                    if (this.m_state.m_disposed)
                    {
                        return;
                    }

                    protocol = this.m_state.Online && this.m_state.m_active ? this.m_state.CurrentProtocol : null;
                    client = this.m_state.CallbackOwner;
                    endPublish = this.m_state.EndPublish;
                    discarded = this.m_state.MessageDiscarded;
                    if (protocol != null && this.m_state.m_replays.Count > 0 &&
                        !this.m_state.m_replays.Peek().Busy && (!this.m_state.m_preferLive || this.m_state.m_queue.Count == 0))
                    {
                        replay = this.m_state.m_replays.Peek();
                        replay.Busy = true;
                        this.m_state.m_preferLive = true;
                        this.m_state.BeginPublish?.Invoke();
                    }
                    else if (protocol != null && this.m_state.m_queue.Count != 0)
                    {
                        this.m_state.m_preferLive = false;
                        message = this.m_state.m_queue.Dequeue();
                        this.m_state.BeginPublish?.Invoke();
                    }
                    else
                    {
                        this.Signal.Reset();
                        wait = this.Signal.WaitAsync();
                        this.m_state.m_waiters.Enqueue(this);
                    }
                }
                if (message is null && replay is null) { await wait.ConfigureDefaultAwait(); continue; }
                this.CurrentClient = client;
                try
                {
                    if (replay != null)
                    {
                        replayFinished = true;
                        if (replay.Protocol != protocol)
                        {
                            continue;
                        }
                        replay.Reading = default;
                        try
                        {
                            message = await this.Options.NextReplayAsync(replay, this.m_state.Id).ConfigureDefaultAwait();
                        }
                        catch (OperationCanceledException) when (protocol.ClosedToken.IsCancellationRequested)
                        {
                            continue;
                        }
                        catch (Exception) when (replay.Reading.Topic != null)
                        {
                            // 当前主题无法读取时报告元数据，不能让整批剩余主题静默丢失。
                            replayFinished = replay.Position >= replay.Last;
                            var failed = new MqttArrivedMessage(replay.Reading.Topic, replay.Reading.QosLevel, true, ReadOnlyMemory<byte>.Empty);
                            await this.m_state.NotifyDiscardedAsync(discarded, failed, DiscardReason.RetainedReadFailed, client).ConfigureDefaultAwait();
                            continue;
                        }
                        if (message == null)
                        {
                            continue;
                        }
                        replayFinished = replay.Position >= replay.Last;
                    }
                    if (this.m_state.MessageExpiry > TimeSpan.Zero && DateTimeOffset.UtcNow - message.ReceivedTime > this.m_state.MessageExpiry)
                    {
                        await this.m_state.NotifyDiscardedAsync(discarded, message, DiscardReason.Expired, client).ConfigureDefaultAwait();
                    }
                    else
                    {
                        try
                        {
                            this.m_publish.SetPublishData(message.TopicName, message.Retain, message.QosLevel, message.Payload);
                            await protocol.PublishAsync(this.m_publish, protocol.ClosedToken).ConfigureDefaultAwait();
                        }
                        catch (Exception)
                        {
                            await this.m_state.NotifyDiscardedAsync(discarded, message, DiscardReason.PublishFailed, client).ConfigureDefaultAwait();
                        }
                    }
                }
                catch { /* 回调异常不应终止其余队列消息。 */ }
                finally
                {
                    this.m_publish.SetPublishData(null, false, QosLevel.AtMostOnce, ReadOnlySequence<byte>.Empty);
                    if (replay != null)
                    {
                        this.m_state.ReleaseReplay(replay, replayFinished);
                    }
                    message?.Dispose();
                    endPublish?.Invoke();
                    this.CurrentClient = null;
                }
            }
        }

    }
}
