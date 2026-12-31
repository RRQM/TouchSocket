// ------------------------------------------------------------------------------
// 此代码版权（除特别声明或在XREF结尾的命名空间的代码）归作者本人若汝棋茗所有
// 源代码使用协议遵循本仓库的开源协议及附加协议，若本仓库没有设置，则按MIT开源协议授权
// CSDN博客：https://blog.csdn.net/qq_40374647
// 哔哩哔哩视频：https://space.bilibili.com/94253567
// Gitee源代码仓库：https://gitee.com/RRQM_Home
// Github源代码仓库：https://github.com/RRQM
// API首页：https://touchsocket.net/
// 交流QQ群：234762506
// 感谢您的下载和使用
// ------------------------------------------------------------------------------

namespace TouchSocket.Sockets;

/// <summary>
/// 重连插件
/// </summary>
/// <typeparam name="TClient">客户端类型</typeparam>
public class ReconnectionPlugin<TClient> : PluginBase, ILoadedConfigPlugin
    where TClient : IConnectableClient, IOnlineClient, IDependencyClient, IClosableClient
{
    private readonly CancellationTokenSource m_cts = new CancellationTokenSource();
    private readonly ReconnectionOption<TClient> m_options;
    private bool m_hasGivenUp;

    /// <summary>
    /// 重连插件
    /// </summary>
    /// <param name="options">重连配置选项</param>
    public ReconnectionPlugin(ReconnectionOption<TClient> options)
    {
        ThrowHelper.ThrowIfNull(options, nameof(options));
        this.m_options = options;
    }

    /// <summary>
    /// 获取用于取消操作的 <see cref="CancellationToken"/>
    /// </summary>
    public CancellationToken CancellationToken => this.m_cts.Token;

    /// <summary>
    /// 重连选项
    /// </summary>
    public ReconnectionOption<TClient> Options => this.m_options;

    /// <summary>
    /// 轮询时间间隔
    /// </summary>
    public TimeSpan PollingInterval => this.m_options.PollingInterval;

    /// <inheritdoc/>
    public async Task OnLoadedConfig(IConfigObject sender, ConfigEventArgs e)
    {
        if (sender is TClient client)
        {
            _ = EasyTask.SafeNewRun(this.StartReconnectionLoop, client);
        }

        await e.InvokeNext().ConfigureDefaultAwait();
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            this.m_cts.SafeCancel();
            this.m_cts.SafeDispose();
        }
        base.Dispose(disposing);
    }

    private async Task StartReconnectionLoop(TClient client)
    {
        // 初始延时，避免过快重连
        await Task.Delay(1000, CancellationToken.None);

        if (this.m_options.LogReconnection)
        {
            client.Logger?.LogDebug(TouchSocket.Core.Strings.FormatPollingReconnectionStarted(this.PollingInterval));
        }

        try
        {
            while (!this.DisposedValue && !this.m_cts.Token.IsCancellationRequested)
            {
                await Task.Delay(this.PollingInterval, CancellationToken.None).ConfigureDefaultAwait();

                if (client.PauseReconnection)
                {
                    if (this.m_options.LogReconnection)
                    {
                        client.Logger?.LogDebug(TouchSocket.Core.Strings.ReconnectionPaused);
                    }
                    continue;
                }

                try
                {
                    var checkResult = await this.m_options.CheckAction.Invoke(client).ConfigureDefaultAwait();

                    switch (checkResult)
                    {
                        case ConnectionCheckResult.Skip:
                            continue;
                        case ConnectionCheckResult.Dead:
                            {
                                if (!this.m_hasGivenUp)
                                {
                                    await this.TryReconnectWithRetry(client).ConfigureDefaultAwait();
                                }
                                break;
                            }
                        case ConnectionCheckResult.Alive:
                            this.m_hasGivenUp = false;
                            break;
                    }
                }
                catch (Exception ex)
                {
                    if (this.m_options.LogReconnection)
                    {
                        client.Logger?.LogError(ex, ex.Message);
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // 正常取消，不记录错误
        }
        catch (Exception ex)
        {
            if (this.m_options.LogReconnection)
            {
                client.Logger?.LogError(ex, ex.Message);
            }
        }
        finally
        {
            if (this.m_options.LogReconnection)
            {
                client.Logger?.LogDebug(TouchSocket.Core.Strings.PollingReconnectionEnded);
            }
        }
    }

    private async Task TryReconnectWithRetry(TClient client)
    {
        var attempts = 0;

        while (this.m_options.MaxRetryCount < 0 || attempts < this.m_options.MaxRetryCount)
        {
            if (client.DisposedValue)
            {
                return;
            }

            if (client.PauseReconnection)
            {
                if (this.m_options.LogReconnection)
                {
                    client.Logger?.LogDebug(TouchSocket.Core.Strings.ReconnectionPaused);
                }
                await Task.Delay(this.m_options.BaseInterval, CancellationToken.None).ConfigureDefaultAwait();
                continue;
            }

            attempts++;

            try
            {
                using (var cts = CancellationTokenSource.CreateLinkedTokenSource(this.m_cts.Token))
                {
                    cts.CancelAfter(this.m_options.ConnectTimeout);
                    await this.m_options.ConnectAction.Invoke(client, cts.Token).ConfigureDefaultAwait();
                }

                this.m_hasGivenUp = false;
                SocketsTelemetry.Default.RecordReconnect(TouchSocketDiagnostics.Transports.Tcp, true);
                await this.InvokeReconnectionLogAsync(
                    client,
                    ReconnectionLogType.Success,
                    attempts,
                    this.m_options.MaxRetryCount,
                    TouchSocket.Core.Strings.ReconnectSucceeded(attempts)).ConfigureDefaultAwait();

                if (this.m_options.LogReconnection)
                {
                    client.Logger?.LogInformation(TouchSocket.Core.Strings.ReconnectSucceeded(attempts));
                }
                return;
            }
            catch (Exception ex)
            {
                SocketsTelemetry.Default.RecordReconnect(TouchSocketDiagnostics.Transports.Tcp, false, ex);
                await this.InvokeReconnectionLogAsync(
                    client,
                    ReconnectionLogType.Failed,
                    attempts,
                    this.m_options.MaxRetryCount,
                    TouchSocket.Core.Strings.ReconnectFailed(attempts, ex.Message),
                    ex).ConfigureDefaultAwait();

                if (this.m_options.LogReconnection)
                {
                    client.Logger?.LogWarning(TouchSocket.Core.Strings.ReconnectFailed(attempts, ex.Message));
                }

                if (this.m_options.MaxRetryCount > 0 && attempts >= this.m_options.MaxRetryCount)
                {
                    this.m_hasGivenUp = true;
                    await this.InvokeReconnectionLogAsync(
                        client,
                        ReconnectionLogType.GiveUp,
                        attempts,
                        this.m_options.MaxRetryCount,
                        TouchSocket.Core.Strings.ReconnectLimitReached(this.m_options.MaxRetryCount)).ConfigureDefaultAwait();
                    if (this.m_options.LogReconnection)
                    {
                        client.Logger?.LogError(TouchSocket.Core.Strings.ReconnectLimitReached(this.m_options.MaxRetryCount));
                    }
                    return;
                }

                var nextInterval = this.CalculateNextInterval(attempts);
                await Task.Delay(nextInterval, CancellationToken.None).ConfigureDefaultAwait();
            }
        }
    }

    private Task InvokeReconnectionLogAsync(
        TClient client,
        ReconnectionLogType type,
        int attempts,
        int maxRetryCount,
        string message,
        Exception exception = null)
    {
        var onLog = this.m_options.OnLog;
        if (onLog is null)
        {
            return Task.CompletedTask;
        }

        return onLog(client, new ReconnectionLogEventArgs(type, attempts, maxRetryCount, message, exception));
    }

    private TimeSpan CalculateNextInterval(int attemptCount)
    {
        return this.m_options.Strategy switch
        {
            ReconnectionStrategy.Simple => this.m_options.BaseInterval,
            ReconnectionStrategy.ExponentialBackoff => TimeSpan.FromMilliseconds(Math.Min(
                this.m_options.BaseInterval.TotalMilliseconds * Math.Pow(this.m_options.BackoffMultiplier, attemptCount - 1),
                this.m_options.MaxInterval.TotalMilliseconds)),
            ReconnectionStrategy.LinearBackoff => TimeSpan.FromMilliseconds(Math.Min(
                this.m_options.BaseInterval.TotalMilliseconds + ((attemptCount - 1) * this.m_options.BackoffMultiplier),
                this.m_options.MaxInterval.TotalMilliseconds)),
            _ => this.m_options.BaseInterval
        };
    }
}
