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

using TouchSocket.Sockets;

namespace TouchSocket.Mqtt;

/// <summary>MQTT 客户端和会话共享的协议、确认等待和消息所有权。</summary>
public abstract partial class MqttActor : DisposableObject, IOnlineClient
{
    private readonly object m_protocolSync = new();
    private readonly CancellationTokenSource m_tokenSource = new();
    private readonly IncomingMessages m_incoming = new();
    private WaitHandlePool<MqttIdentifierMessage> m_waitHandlePool;
    private ProtocolState m_protocol;
    private Func<MqttActor, MqttMessage, CancellationToken, ValueTask> m_outputSend;
    private Func<MqttMessage, CancellationToken, ValueTask> m_outputSendValue;

    /// <inheritdoc/>
    public string Id { get; protected set; }
    /// <inheritdoc/>
    public bool Online { get; protected set; }
    /// <summary>Actor 生命周期取消源。</summary>
    public CancellationTokenSource TokenSource => this.m_tokenSource;
    /// <summary>当前 Actor 的统一请求与协议确认等待池。</summary>
    public WaitHandlePool<MqttIdentifierMessage> WaitHandlePool
    {
        get
        {
            lock (this.m_protocolSync)
            {
                return this.m_waitHandlePool ??= new(1, ushort.MaxValue);
            }
        }
    }
    internal Func<MqttMessage, CancellationToken, ValueTask> OutputSendValueTaskAsync
    {
        get
        {
            lock (this.m_protocolSync)
            {
                return this.m_outputSendValue;
            }
        }
        set
        {
            lock (this.m_protocolSync)
            {
                this.m_outputSendValue = value;
            }
        }
    }
    internal CancellationToken ConnectionClosedToken { get; set; }
    internal ProtocolState CurrentProtocol
    {
        get
        {
            var protocol = Volatile.Read(ref this.m_protocol);
            if (protocol != null)
            {
                return protocol;
            }

            lock (this.m_protocolSync)
            {
                this.ThrowIfDisposed();
                return this.m_protocol ??= new ProtocolState(this);
            }
        }
    }
    /// <inheritdoc/>
    protected virtual bool ShouldDeliverMessages => this.MessageArrived != null;
    private ValueTask DeliverAsync(MqttArrivedMessage message) => this.PublishMessageArrivedAsync(message);
    /// <summary>交付业务消息。</summary>
    /// <inheritdoc/>
    protected virtual ValueTask PublishMessageArrivedAsync(MqttArrivedMessage message)
        => new(this.MessageArrived?.Invoke(this, new MqttReceivedEventArgs(message)) ?? Task.CompletedTask);
    /// <summary>开始一次连接，取消上一次连接的等待并保留持久会话消息。</summary>
    protected void BeginConnection(MqttProtocolVersion version)
    {
        this.ReleaseConnection();
        this.Version = version;
    }
    internal void ReleaseConnection()
    {
        lock (this.m_protocolSync)
        {
            if (this.m_protocol != null)
            {
                this.m_protocol.Dispose();
                this.m_protocol = null;
            }
            this.Online = false;
        }
    }
    /// <summary>取消当前连接的全部挂起操作，不销毁持久会话消息。</summary>
    public virtual void CancelPendingOperations()
    {
        Volatile.Read(ref this.m_protocol)?.CancelPendingOperations();
        this.m_waitHandlePool?.CancelAll();
        this.Online = false;
    }
    /// <summary>发送 PING 并等待响应。</summary>
    public ValueTask<Result> PingAsync(CancellationToken cancellationToken) => this.CurrentProtocol.PingAsync(cancellationToken);
    /// <summary>发布消息，等待 QoS 所需的完整确认阶段。</summary>
    public ValueTask PublishAsync(MqttPublishMessage message, CancellationToken cancellationToken) => this.CurrentProtocol.PublishAsync(message, cancellationToken);
    internal bool TryHandleAcknowledgement(MqttMessageType type, ushort id) => this.CurrentProtocol.TryAcknowledge(type, id);
    internal bool TryHandleAcknowledgement(MqttMessage message)
    {
        if (message.MessageType is not (MqttMessageType.PubAck or MqttMessageType.PubRec or MqttMessageType.PubComp or MqttMessageType.SubAck or MqttMessageType.UnsubAck))
        {
            return false;
        }

        if (!this.CurrentProtocol.TryAcknowledge(message))
        {
            return false;
        }

        return true;
    }
    /// <summary>处理一条完整的 MQTT 消息。</summary>
    public ValueTask InputMqttMessageAsync(MqttMessage message, CancellationToken cancellationToken)
    {
        if (this.TryHandleAcknowledgement(message))
        {
            return default;
        }

        switch (message)
        {
            case MqttConnectMessage connect:
                this.BeginConnection(connect.Version);
                return new ValueTask(this.InputMqttConnectMessageAsync(connect, cancellationToken));
            case MqttConnAckMessage ack: return new ValueTask(this.InputMqttConnAckMessageAsync(ack, cancellationToken));
            case MqttSubscribeMessage subscribe: return this.InputMqttSubscribeMessageAsync(subscribe, cancellationToken);
            case MqttUnsubscribeMessage unsubscribe: return this.InputMqttUnsubscribeMessageAsync(unsubscribe, cancellationToken);
            case MqttDisconnectMessage disconnect:
                if (this is MqttSessionActor session && disconnect.ReasonCode != MqttReasonCode.DisconnectWithWillMessage)
                {
                    session.ClearWillMessage();
                }
                return new ValueTask(this.ProtectedMqttOnClosing(disconnect));
            case MqttPingRespMessage ping: return this.InputMqttPingRespMessageAsync(ping, cancellationToken);
            default: return this.CurrentProtocol.InputAsync(message);
        }
    }
    /// <inheritdoc/>
    protected abstract Task InputMqttConnAckMessageAsync(MqttConnAckMessage message, CancellationToken cancellationToken);
    /// <inheritdoc/>
    protected abstract Task InputMqttConnectMessageAsync(MqttConnectMessage message, CancellationToken cancellationToken);
    /// <inheritdoc/>
    protected abstract ValueTask InputMqttSubscribeMessageAsync(MqttSubscribeMessage message, CancellationToken cancellationToken);
    /// <inheritdoc/>
    protected abstract ValueTask InputMqttUnsubscribeMessageAsync(MqttUnsubscribeMessage message, CancellationToken cancellationToken);
    /// <inheritdoc/>
    protected virtual ValueTask InputMqttPingRespMessageAsync(MqttPingRespMessage message, CancellationToken cancellationToken)
        => this.CurrentProtocol.InputAsync(message);
    internal ValueTask SendMessageAsync(MqttMessage message, CancellationToken token) => this.ProtectedOutputSendAsync(message, token);
    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (this.DisposedValue)
        {
            return;
        }

        base.Dispose(disposing);
        if (!disposing)
        {
            return;
        }

        this.m_tokenSource.SafeCancel();
        this.CancelPendingOperations();
        this.m_incoming.Dispose();
        this.m_tokenSource.SafeDispose();
    }
    #region 委托

    /// <inheritdoc/>
    public Func<MqttActor, MqttClosingEventArgs, Task> Closing { get; set; }
    /// <inheritdoc/>
    public Func<MqttActor, MqttConnectedEventArgs, Task> Connected { get; set; }
    /// <inheritdoc/>
    public Func<MqttActor, MqttConnectingEventArgs, Task> Connecting { get; set; }
    /// <inheritdoc/>
    public Func<MqttActor, MqttReceivedEventArgs, Task> MessageArrived { get; set; }
    /// <inheritdoc/>
    public Func<MqttActor, MqttMessage, CancellationToken, ValueTask> OutputSendAsync
    {
        get => Volatile.Read(ref this.m_outputSend);
        set
        {
            lock (this.m_protocolSync)
            {
                this.m_outputSend = value;
                this.m_outputSendValue = null; // 公开替换优先，不能继续绕过到旧快速发送器。
            }
        }
    }
    /// <inheritdoc/>
    public MqttProtocolVersion Version { get; protected set; }

    #endregion 委托

    #region 委托方法

    /// <inheritdoc/>
    protected async Task ProtectedMqttOnClosing(MqttDisconnectMessage message)
    {
        if (this.Closing != null)
        {
            await this.Closing.Invoke(this, new MqttClosingEventArgs(message)).ConfigureDefaultAwait();
        }
    }

    /// <inheritdoc/>
    protected async Task ProtectedMqttOnConnected(MqttConnectedEventArgs e)
    {
        if (this.Connected != null)
        {
            await this.Connected.Invoke(this, e).ConfigureDefaultAwait();
        }
    }

    /// <inheritdoc/>
    protected async Task ProtectedMqttOnConnecting(MqttConnectingEventArgs e)
    {
        if (this.Connecting != null)
        {
            await this.Connecting.Invoke(this, e).ConfigureDefaultAwait();
        }
    }

    /// <inheritdoc/>
    protected ValueTask ProtectedOutputSendAsync(MqttMessage message, CancellationToken cancellationToken)
    {
        if (message.MessageType == MqttMessageType.Connect)
        {
            this.Version = message.Version;
        }
        else
        {
            message.InternalSetVersion(this.Version);
        }
        return this.OutputSendAsync(this, message, cancellationToken);
    }

    #endregion 委托方法


    private sealed class IncomingMessages : IDisposable
    {
        private readonly object m_sync = new();
        private readonly Dictionary<ushort, DistributeMessage> m_messages = new();
        private bool m_disposed;
        internal void Store(MqttPublishMessage message)
        {
            lock (this.m_sync)
            {
                if (this.m_disposed)
                {
                    throw new ObjectDisposedException(nameof(MqttActor));
                }

                if (!this.m_messages.ContainsKey(message.MessageId))
                {
                    this.m_messages.Add(message.MessageId, DistributeMessage.CopyFrom(message.TopicName, message.QosLevel, message.Retain, message.Payload));
                }
            }
        }
        internal bool TryRestore(ushort id, DistributeMessage message)
        {
            lock (this.m_sync)
            {
                if (this.m_disposed || this.m_messages.ContainsKey(id))
                {
                    return false;
                }
                this.m_messages.Add(id, message);
                return true;
            }
        }

        internal bool Take(ushort id, out DistributeMessage message)
        {
            lock (this.m_sync)
            {
                if (!this.m_messages.TryGetValue(id, out message))
                {
                    return false;
                }

                this.m_messages.Remove(id);
                return true;
            }
        }

        /// <summary>存储失败时将 QoS 2 正文还给仍存活的会话，以供重发 PUBREL 时处理。</summary>
        internal bool TryRestore(ushort id, DistributeMessage message)
        {
            lock (this.m_sync)
            {
                if (this.m_disposed || this.m_messages.ContainsKey(id))
                {
                    return false;
                }

                this.m_messages.Add(id, message);
                return true;
            }
        }

        public void Dispose()
        {
            lock (this.m_sync)
            {
                this.m_disposed = true;
                foreach (var message in this.m_messages.Values)
                {
                    message.Dispose();
                }

                this.m_messages.Clear();
            }
        }
    }
}
