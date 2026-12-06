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

/// <summary>
/// 基于 TCP 的 Mqtt 客户端。
/// </summary>
public class MqttTcpClient : TcpClientBase, IMqttTcpClient
{
    private readonly MqttClientActor m_mqttActor;
    private readonly SemaphoreSlim m_semaphoreSlimConnect = new SemaphoreSlim(1, 1);

    private MqttAdapter m_mqttAdapter;

    /// <summary>
    /// 初始化 <see cref="MqttTcpClient"/> 类的新实例。
    /// </summary>
    public MqttTcpClient()
    {
        var actor = new MqttClientActor
        {
            OutputSendAsync = this.PrivateMqttOnSend,
            OutputSendValueTaskAsync = this.PrivateMqttOnSendValueAsync,
            Connecting = this.PrivateMqttOnConnecting,
            Connected = this.PrivateMqttOnConnected,
            Closing = this.PrivateMqttOnClosing,
            MessageArrived = this.PrivateMqttOnMessageArrived
        };
        this.m_mqttActor = actor;
    }

    #region MqttActor

    private async Task PrivateMqttOnClosing(MqttActor actor, MqttClosingEventArgs e)
    {
        await this.PluginManager.RaiseIMqttClosingPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    private async Task PrivateMqttOnConnected(MqttActor mqttActor, MqttConnectedEventArgs e)
    {
        await this.PluginManager.RaiseIMqttConnectedPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    private async Task PrivateMqttOnConnecting(MqttActor mqttActor, MqttConnectingEventArgs e)
    {
        await this.PluginManager.RaiseIMqttConnectingPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    private async Task PrivateMqttOnMessageArrived(MqttActor actor, MqttReceivedEventArgs e)
    {
        await this.PluginManager.RaiseIMqttReceivedPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    private ValueTask PrivateMqttOnSend(MqttActor mqttActor, MqttMessage message, CancellationToken cancellationToken)
    {
        if (message.MessageType == MqttMessageType.Connect)
        {
            this.m_mqttAdapter.Version = message.Version;
        }
        return this.PrivateMqttOnSendValueAsync(message, cancellationToken);
    }

#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    private async ValueTask PrivateMqttOnSendValueAsync(MqttMessage message, CancellationToken cancellationToken)
    {
        var locker = base.Transport.WriteLocker;
        await locker.WaitAsync(cancellationToken).ConfigureDefaultAwait();
        try
        {
            var writer = new PipeBytesWriter(base.Transport.Writer);
            message.Build(ref writer);
            await writer.FlushAsync(cancellationToken).ConfigureDefaultAwait();
        }
        finally
        {
            locker.Release();
        }
    }

    #endregion MqttActor

    /// <inheritdoc/>
    public override bool Online => base.Online && this.m_mqttActor.Online;

    /// <inheritdoc/>
    public override async Task<Result> CloseAsync(string msg, CancellationToken cancellationToken = default)
    {
        try
        {
            if (this.Online)
            {
                await this.m_mqttActor.DisconnectAsync(cancellationToken).ConfigureDefaultAwait();
            }
            await base.CloseAsync(msg, cancellationToken).ConfigureDefaultAwait();

            return Result.Success;
        }
        catch (System.Exception ex)
        {
            return Result.FromException(ex);
        }
    }

    /// <inheritdoc/>
    public async Task ConnectAsync(CancellationToken cancellationToken)
    {
        await this.m_semaphoreSlimConnect.WaitAsync(cancellationToken).ConfigureDefaultAwait();
        try
        {
            if (this.Online)
            {
                return;
            }

            var mqttConnectOptions = this.Config.GetValue(MqttConfigExtension.MqttConnectOptionsProperty);
            ThrowHelper.ThrowIfNull(mqttConnectOptions, nameof(mqttConnectOptions));

            var connectMessage = new MqttConnectMessage(mqttConnectOptions);

            await this.PluginManager.RaiseIMqttConnectingPluginAsync(this.ServiceProvider, this, new MqttConnectingEventArgs(connectMessage, default));

            await base.TcpConnectAsync(cancellationToken).ConfigureDefaultAwait();

            var connAckMessage = await this.m_mqttActor.ConnectAsync(connectMessage, cancellationToken).ConfigureDefaultAwait();
            if (connAckMessage.ReturnCode != MqttReasonCode.ConnectionAccepted)
            {
                _ = Task.Run(async () =>
                {
                    await Task.Yield();
                    await this.CloseAsync(string.Format(TouchSocket.Core.Strings.MqttConnectionFailedWithReason, connAckMessage.ReturnCode, connAckMessage.ReasonString)).ConfigureDefaultAwait();
                });
                ThrowHelper.ThrowException(string.Format(TouchSocket.Core.Strings.MqttConnectionFailedWithReason, connAckMessage.ReturnCode, connAckMessage.ReasonString));
            }
            await this.PluginManager.RaiseIMqttConnectedPluginAsync(this.ServiceProvider, this, new MqttConnectedEventArgs(connectMessage, connAckMessage)).ConfigureDefaultAwait();
        }
        finally
        {
            this.m_semaphoreSlimConnect.Release();
        }
    }

    /// <inheritdoc/>
    public ValueTask<Result> PingAsync(CancellationToken cancellationToken = default)
    {
        return this.m_mqttActor.PingAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public ValueTask PublishAsync(MqttPublishMessage mqttMessage, CancellationToken cancellationToken = default)
    {
        return this.m_mqttActor.PublishAsync(mqttMessage, cancellationToken);
    }

    /// <inheritdoc/>
    public ValueTask<MqttSubAckMessage> SubscribeAsync(MqttSubscribeMessage message, CancellationToken cancellationToken = default)
    {
        //订阅
        return this.m_mqttActor.SubscribeAsync(message, cancellationToken);
    }

    /// <inheritdoc/>
    public ValueTask<MqttUnsubAckMessage> UnsubscribeAsync(MqttUnsubscribeMessage message, CancellationToken cancellationToken = default)
    {
        return this.m_mqttActor.UnsubscribeAsync(message, cancellationToken);
    }

    /// <inheritdoc/>
    protected override async Task OnTcpClosed(ClosedEventArgs e)
    {
        this.m_mqttActor.CancelPendingOperations();

        await this.PluginManager.RaiseIMqttClosedPluginAsync(this.ServiceProvider, this, new MqttClosedEventArgs(e.Message)).ConfigureDefaultAwait();
        await base.OnTcpClosed(e).ConfigureDefaultAwait();
    }

    /// <inheritdoc/>
    protected override async Task OnTcpConnecting(ConnectingEventArgs e)
    {
        await base.OnTcpConnecting(e).ConfigureDefaultAwait();
        this.m_mqttAdapter = new MqttAdapter();
        this.SetAdapter(this.m_mqttAdapter);
    }

    /// <inheritdoc/>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    protected override async ValueTask OnTcpReceived(ReceivedDataEventArgs e)
    {
        if (e.RequestInfo is MqttMessage mqttMessage)
        {
            await this.PluginManager.RaiseIMqttReceivingPluginAsync(this.ServiceProvider, this, new MqttReceivingEventArgs(mqttMessage)).ConfigureDefaultAwait();

            await this.m_mqttActor.InputMqttMessageAsync(mqttMessage, CancellationToken.None).ConfigureDefaultAwait();
        }
        await base.OnTcpReceived(e).ConfigureDefaultAwait();
    }
}
