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
using TouchSocket.Sockets;

namespace TouchSocket.Mqtt;

/// <summary>共享的 MQTT 持久会话、发送队列与发布 Worker。</summary>
public class MqttSessionActor : MqttActor
{
    private static readonly AsyncLocal<Worker> s_currentWorker = new();
    private static readonly AsyncLocal<DiscardCallback> s_discardCallback = new();
    internal static object CurrentOwner => s_discardCallback.Value?.Owner ?? s_currentWorker.Value?.CurrentClient;
    internal static MqttBroker CurrentBroker => s_discardCallback.Value?.Actor.MqttBroker ?? s_currentWorker.Value?.Options;
    private readonly object m_sync = new();
    private Queue<DistributeMessage> m_queue = new();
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
    internal object CallbackOwner { get; set; }

    /// <summary>当前发布连接，用于外部保留写入按需观察接收结束。</summary>
    internal IClosableClient PublisherConnection { get; set; }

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
    public async Task Deactivate()
    {
        using var will = this.DetachConnection();
        if (will != null)
        {
            await this.m_mqttBroker.ForwardMessageAsync(will).ConfigureDefaultAwait();
        }
    }

    /// <summary>解除传输回调并清理临时会话，然后尝试发布遗嘱。</summary>
    internal async Task CloseConnectionAsync(bool cleanSession, ILogger logger)
    {
        this.CancelPendingOperations();
        this.OutputSendAsync = null;
        this.OutputSendValueTaskAsync = null;
        this.Connecting = null;
        this.Connected = null;
        this.MessageArrived = null;
        this.MessageDiscarded = null;
        this.Closing = null;

        using var will = this.DetachConnection();
        if (cleanSession)
        {
            this.m_mqttBroker.RemoveMqttSessionActor(this);
        }

        if (will == null)
        {
            return;
        }

        try
        {
            await this.m_mqttBroker.ForwardMessageAsync(will).ConfigureDefaultAwait();
        }
        catch (OperationCanceledException ex) when (ex.CancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            logger?.LogError(ex, "Failed to publish the MQTT will message for client {ClientId}.", this.Id);
        }
    }

    /// <summary>标记会话离线并移交遗嘱，由断开方完成发布和释放。</summary>
    private DistributeMessage DetachConnection()
    {
        DistributeMessage will;
        lock (this.m_sync)
        {
            this.m_active = false;
            this.Online = false;
            this.PublisherConnection = null;
            this.m_offlineSince = DateTimeOffset.UtcNow;
            will = this.m_will;
            this.m_will = null;
        }
        this.ReleaseConnection();
        return will;
    }
    internal ValueTask PostDistributeMessageAsync(DistributeMessage message) => this.PostAsync(message);

    /// <summary>仅在重放所属连接仍有效时，用会话的现有丢弃通知返回发送失败。</summary>
    internal ValueTask ReportRetainedReplayFailureAsync(DistributeMessage message, object owner, ReadOnlySequence<byte> payload)
        => ReferenceEquals(this.CallbackOwner, owner)
            ? this.NotifyDiscardedAsync(this.MessageDiscarded, message, DiscardReason.PublishFailed, owner, payload)
            : default;
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    internal async ValueTask PostAsync(DistributeMessage message)
    {
        DistributeMessage discard = null;
        object owner = null;
        Action endPublish = null;
        Func<MqttSessionActor, MqttMessageDiscardedEventArgs, Task> callback = null;
        lock (this.m_sync)
        {
            if (this.m_disposed)
            {
                discard = message;
            }
            else
            {
                callback = this.MessageDiscarded;
                if (this.m_queue.Count >= Math.Max(1, this.MessageCapacity))
                {
                    discard = this.QueueOverflowPolicy == QueueOverflowPolicy.DropNewest ? message : this.m_queue.Dequeue();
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
        }
        if (discard != null)
        {
            try { await this.NotifyDiscardedAsync(callback, discard, DiscardReason.QueueFull, owner).ConfigureDefaultAwait(); }
            finally { discard.Dispose(); endPublish?.Invoke(); }
        }
    }
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    private async ValueTask NotifyDiscardedAsync(Func<MqttSessionActor, MqttMessageDiscardedEventArgs, Task> callback,
        DistributeMessage message, DiscardReason reason, object owner, ReadOnlySequence<byte> storedPayload = default)
    {
        if (callback is null)
        {
            return;
        }

        var discarded = storedPayload.IsEmpty ? message :
            new MqttArrivedMessage(message.TopicName, message.QosLevel, message.Retain, storedPayload);
        var previous = s_discardCallback.Value;
        s_discardCallback.Value = new DiscardCallback(this, owner);
        try { await callback(this, new MqttMessageDiscardedEventArgs(this.Id, discarded, reason)).ConfigureDefaultAwait(); }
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
            Queue<DistributeMessage> queued;
            lock (this.m_sync)
            {
                this.m_disposed = true;
                queued = this.m_queue;
                this.m_queue = null;
                this.WakeAll();
            }

            if (queued != null)
            {
                while (queued.Count != 0)
                {
                    queued.Dequeue().Dispose();
                }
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
        await this.m_mqttBroker.ForwardMessageAsync(message, this.PublisherConnection,
            retryOnStorageFailure: message.QosLevel == QosLevel.ExactlyOnce).ConfigureDefaultAwait();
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
                    if (protocol != null && this.m_state.m_queue.Count != 0)
                    {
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
                if (message is null) { await wait.ConfigureDefaultAwait(); continue; }
                this.CurrentClient = client;
                IMemoryOwner<byte> storedBuffer = null;
                try
                {
                    if (this.m_state.MessageExpiry > TimeSpan.Zero && DateTimeOffset.UtcNow - message.ReceivedTime > this.m_state.MessageExpiry)
                    {
                        await this.m_state.NotifyDiscardedAsync(discarded, message, DiscardReason.Expired, client).ConfigureDefaultAwait();
                    }
                    else
                    {
                        AsyncWaitData<MqttIdentifierMessage> pending = null;
                        ReadOnlySequence<byte> storedPayload = default;
                        try
                        {
                            if (message.SharedPayload is StoredRetainedPayload stored)
                            {
                                var sessionToken = this.m_state.TokenSource.Token;
                                using var closed = protocol.ClosedToken == sessionToken
                                    ? null
                                    : CancellationTokenSource.CreateLinkedTokenSource(protocol.ClosedToken, sessionToken);
                                var readToken = closed?.Token ?? sessionToken;
                                readToken.ThrowIfCancellationRequested();
                                storedBuffer = await stored.Storage.ReadAsync(readToken).ConfigureDefaultAwait();
                                storedPayload = new ReadOnlySequence<byte>(storedBuffer.Memory.Slice(0, stored.Length));
                            }

                            var qos = message.QosLevel;
                            this.m_publish.SetPublishData(message.TopicName, message.Retain, qos,
                                storedBuffer != null ? storedPayload : message.Payload);
                            if (qos != QosLevel.AtMostOnce)
                            {
                                pending = protocol.Rent(this.m_publish, protocol.ClosedToken);
                            }

                            await protocol.SendMessageAsync(this.m_publish, protocol.ClosedToken).ConfigureDefaultAwait();
                            if (pending != null)
                            {
                                (await pending.WaitAsync().ConfigureDefaultAwait()).ThrowIfNotRunning();
                                ProtocolState.ThrowIfRejected(pending.CompletedData);
                                if (qos == QosLevel.ExactlyOnce)
                                {
                                    var release = this.m_publish.GetReleaseMessage();
                                    protocol.Rearm(pending, release, protocol.ClosedToken);
                                    await protocol.SendMessageAsync(release, protocol.ClosedToken).ConfigureDefaultAwait();
                                    (await pending.WaitAsync().ConfigureDefaultAwait()).ThrowIfNotRunning();
                                    ProtocolState.ThrowIfRejected(pending.CompletedData);
                                }
                            }
                        }
                        catch (Exception)
                        {
                            await this.m_state.NotifyDiscardedAsync(discarded, message, DiscardReason.PublishFailed,
                                client, storedPayload).ConfigureDefaultAwait();
                        }
                        finally { pending?.Dispose(); }
                    }
                }
                catch { /* 回调异常不应终止其余队列消息。 */ }
                finally
                {
                    this.m_publish.SetPublishData(null, false, QosLevel.AtMostOnce, ReadOnlySequence<byte>.Empty);
                    storedBuffer?.Dispose();
                    message.Dispose();
                    endPublish?.Invoke();
                    this.CurrentClient = null;
                }
            }
        }

    }
}
