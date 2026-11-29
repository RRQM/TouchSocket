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

namespace TouchSocket.Mqtt;

/// <summary>
/// Mqtt 客户端 Actor，用于处理 Mqtt 客户端的连接、订阅、发布等操作。
/// </summary>
public sealed class MqttClientActor : MqttActor
{
    private TaskCompletionSource<MqttConnAckMessage> m_waitForConnect;

    /// <summary>
    /// 异步断开连接。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>任务。</returns>
    public async Task DisconnectAsync(CancellationToken cancellationToken)
    {
        if (!this.Online)
        {
            return;
        }
        try
        {
            await this.ProtectedOutputSendAsync(new MqttDisconnectMessage(), cancellationToken).ConfigureDefaultAwait();
        }
        catch
        {
        }
        finally
        {
            this.Online = false;
        }
    }

    /// <inheritdoc/>
    public override void CancelPendingOperations()
    {
        base.CancelPendingOperations();
        this.m_waitForConnect?.TrySetCanceled();
    }

    /// <summary>
    /// 异步连接。
    /// </summary>
    /// <param name="message">连接消息。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>连接确认消息。</returns>
    public async Task<MqttConnAckMessage> ConnectAsync(MqttConnectMessage message, CancellationToken cancellationToken)
    {
        this.Online = false;
        this.m_waitForConnect = new TaskCompletionSource<MqttConnAckMessage>(TaskCreationOptions.RunContinuationsAsynchronously);

        await this.ProtectedOutputSendAsync(message, cancellationToken).ConfigureDefaultAwait();
        var connAckMessage = await this.m_waitForConnect.Task.WithCancellation(cancellationToken);
        if (connAckMessage.ReturnCode == MqttReasonCode.ConnectionAccepted)
        {
            this.Online = true;
        }
        return connAckMessage;
    }

    #region 重写

    /// <inheritdoc/>
    protected override Task InputMqttConnAckMessageAsync(MqttConnAckMessage message, CancellationToken cancellationToken)
    {
        this.m_waitForConnect?.SetResult(message);
        return EasyTask.CompletedTask;
    }

    /// <inheritdoc/>
    protected override Task InputMqttConnectMessageAsync(MqttConnectMessage message, CancellationToken cancellationToken)
    {
                throw ThrowHelper.CreateNotSupportedException(TouchSocket.Core.Strings.UnsupportedPacketDataMessage(message));
    }

    /// <inheritdoc/>
    protected override Task InputMqttSubscribeMessageAsync(MqttSubscribeMessage message, CancellationToken cancellationToken)
    {
                throw ThrowHelper.CreateNotSupportedException(TouchSocket.Core.Strings.UnsupportedPacketDataMessage(message));
    }

    /// <inheritdoc/>
    protected override Task InputMqttUnsubscribeMessageAsync(MqttUnsubscribeMessage message, CancellationToken cancellationToken)
    {
                throw ThrowHelper.CreateNotSupportedException(TouchSocket.Core.Strings.UnsupportedPacketDataMessage(message));
    }

    #endregion 重写

    /// <summary>
    /// 异步订阅。
    /// </summary>
    /// <param name="message">订阅消息。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>订阅确认消息。</returns>
    public async Task<MqttSubAckMessage> SubscribeAsync(MqttSubscribeMessage message, CancellationToken cancellationToken = default)
    {
        using (var waitDataAsync = this.WaitHandlePool.GetWaitDataAsync(message))
        {
            await this.ProtectedOutputSendAsync(message, cancellationToken).ConfigureDefaultAwait();

            var waitDataStatus = await waitDataAsync.WaitAsync(cancellationToken).ConfigureDefaultAwait();
            waitDataStatus.ThrowIfNotRunning();
            var subAckMessage = (MqttSubAckMessage)waitDataAsync.CompletedData;
            return subAckMessage;
        }
    }

    /// <summary>
    /// 异步取消订阅。
    /// </summary>
    /// <param name="message">取消订阅消息。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>取消订阅确认消息。</returns>
    public async Task<MqttUnsubAckMessage> UnsubscribeAsync(MqttUnsubscribeMessage message, CancellationToken cancellationToken = default)
    {
        using (var waitDataAsync = this.WaitHandlePool.GetWaitDataAsync(message))
        {
            await this.ProtectedOutputSendAsync(message, cancellationToken).ConfigureDefaultAwait();

            var waitDataStatus = await waitDataAsync.WaitAsync(cancellationToken).ConfigureDefaultAwait();
            waitDataStatus.ThrowIfNotRunning();
            var subAckMessage = (MqttUnsubAckMessage)waitDataAsync.CompletedData;
            return subAckMessage;
        }
    }
}
