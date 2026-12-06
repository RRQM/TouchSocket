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

namespace TouchSocket.Sockets;

/// <summary>
/// 检查清理连接插件。服务器与客户端均适用。
/// </summary>
[PluginOption(Singleton = true)]
public sealed class CheckClearPlugin<TClient> : PluginBase, ILoadedConfigPlugin
    where TClient : class, IDependencyClient, IClosableClient
{
    private static readonly DependencyProperty<bool> s_isClosingProperty = new("IsCheckClearClosing", false);

    private readonly ILogger m_logger;
    private readonly CheckClearType m_checkClearType;
    private readonly TimeSpan m_tick;
    private readonly Func<TClient, CheckClearType, Task> m_onClose;

    /// <summary>
    /// 检查清理连接插件。服务器与客户端均适用。
    /// </summary>
    /// <param name="logger">日志记录器</param>
    /// <param name="options">配置选项</param>
    public CheckClearPlugin(ILogger logger, CheckClearOption<TClient> options)
    {
        ThrowHelper.ThrowIfNull(logger, nameof(logger));
        ThrowHelper.ThrowIfNull(options, nameof(options));

        this.m_logger = logger;
        this.m_checkClearType = options.CheckClearType;
        this.m_tick = options.Tick;

        if (options.OnClose != null)
        {
            this.m_onClose = options.OnClose;
        }
        else
        {
            this.m_onClose = this.DefaultOnClose;
        }
    }

    private async Task DefaultOnClose(TClient client, CheckClearType type)
    {
        switch (type)
        {
            case CheckClearType.OnlyReceive:
                await client.CloseAsync(TouchSocket.Core.Strings.TimeoutWithoutReceiving).ConfigureDefaultAwait();
                break;
            case CheckClearType.OnlySend:
                await client.CloseAsync(TouchSocket.Core.Strings.TimeoutWithoutSending).ConfigureDefaultAwait();
                break;
            case CheckClearType.All:
            default:
                await client.CloseAsync(TouchSocket.Core.Strings.TimeoutWithoutTraffic).ConfigureDefaultAwait();
                break;
        }
    }

    /// <summary>
    /// 清理统计类型。
    /// </summary>
    public CheckClearType CheckClearType => this.m_checkClearType;

    /// <summary>
    /// 清理无数据交互的Client。
    /// </summary>
    public TimeSpan Tick => this.m_tick;

    /// <inheritdoc/>
    public async Task OnLoadedConfig(IConfigObject sender, ConfigEventArgs e)
    {
        _ = EasyTask.SafeRun(this.Polling, sender);
        await e.InvokeNext().ConfigureDefaultAwait();
    }

    private void CheckWithClient(TClient client)
    {
        if (client is IOnlineClient onlineClient && !onlineClient.Online)
        {
            return;
        }

        if (this.m_checkClearType == CheckClearType.OnlyReceive)
        {
            if (DateTimeOffset.UtcNow - client.LastReceivedTime > this.m_tick)
            {
                this.m_logger.LogDebug(TouchSocket.Core.Strings.ClientReceiveTimedOutClosing(client));
                this.CloseClient(client, this.m_checkClearType);
            }
        }
        else if (this.m_checkClearType == CheckClearType.OnlySend)
        {
            if (DateTimeOffset.UtcNow - client.LastSentTime > this.m_tick)
            {
                this.m_logger.LogDebug(TouchSocket.Core.Strings.ClientSendTimedOutClosing(client));
                this.CloseClient(client, this.m_checkClearType);
            }
        }
        else
        {
            if (DateTimeOffset.UtcNow - client.GetLastActiveTime() > this.m_tick)
            {
                this.m_logger.LogDebug(TouchSocket.Core.Strings.ClientIdleTimedOutClosing(client));
                this.CloseClient(client, this.m_checkClearType);
            }
        }
    }

    private void CloseClient(TClient client, CheckClearType checkClearType)
    {
        if (client.GetValue(s_isClosingProperty))
        {
            return;
        }
        client.SetValue(s_isClosingProperty, true);

        _ = EasyTask.SafeRun(async () =>
        {
            try
            {
                await this.m_onClose.Invoke(client, checkClearType).ConfigureDefaultAwait();
            }
            catch (Exception ex)
            {
                this.m_logger.LogDebug(ex.Message);
            }
        });
    }

    private async Task Polling(IConfigObject sender)
    {
        try
        {
            this.m_logger.LogDebug(string.Format(TouchSocket.Core.Strings.BeginPolling, this.GetType()));
            while (true)
            {
                if (this.DisposedValue)
                {
                    return;
                }
                try
                {
                    if (sender is IConnectableService connectableService)
                    {
                        await Task.Delay(TimeSpan.FromMilliseconds(this.m_tick.TotalMilliseconds / 10.0)).ConfigureDefaultAwait();
                        foreach (var client in connectableService.GetClients())
                        {
                            if (client is TClient typedClient)
                            {
                                this.CheckWithClient(typedClient);
                            }
                        }
                    }
                    else
                    {
                        this.m_logger.LogWarning(TouchSocket.Core.Strings.CheckClearSenderTypeNotSupported(typeof(TClient).Name, sender?.GetType().Name ?? TouchSocket.Core.Strings.Null));
                        return;
                    }
                }
                catch (Exception ex)
                {
                    this.m_logger.LogDebug(ex.Message);
                }
            }
        }
        catch (Exception ex)
        {
            this.m_logger.LogDebug(ex.Message);
        }
        finally
        {
            this.m_logger.LogDebug(string.Format(TouchSocket.Core.Strings.EndPolling, this.GetType()));
        }
    }
}