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

using TouchSocket.Sockets;

namespace TouchSocket.Redis;

/// <summary>
/// Redis 服务端 TCP 会话。
/// </summary>
public class RedisSessionClient : TcpSessionClientBase, IRedisServerSession
{
    private static long s_nextClientId;
    private readonly RedisDatabase m_database;
    private readonly RedisCommandProcessor m_commandProcessor;

    /// <summary>
    /// 初始化 <see cref="RedisSessionClient"/> 类的新实例。
    /// </summary>
    public RedisSessionClient(RedisDatabase database, RedisCommandProcessor commandProcessor)
    {
        this.m_database = database;
        this.m_commandProcessor = commandProcessor;
        this.ClientId = Interlocked.Increment(ref s_nextClientId);
    }

    /// <summary>
    /// 发送 Redis 值。
    /// </summary>
    public ValueTask SendRedisValueAsync(RedisValue value, CancellationToken cancellationToken = default)
    {
        return this.ProtectedSendAsync<RedisValue>(value, cancellationToken);
    }

    /// <summary>
    /// 获取或设置当前会话是否已经通过 AUTH 认证。
    /// </summary>
    public bool IsAuthenticated { get; set; }

    /// <inheritdoc/>
    public int DatabaseIndex { get; set; }

    /// <inheritdoc/>
    public long ClientId { get; }

    /// <inheritdoc/>
    public string ClientName { get; set; }

    /// <inheritdoc/>
    public string ClientLibName { get; set; }

    /// <inheritdoc/>
    public string ClientLibVersion { get; set; }

    /// <inheritdoc/>
    protected override async Task OnTcpConnecting(ConnectingEventArgs e)
    {
        await base.OnTcpConnecting(e).ConfigureDefaultAwait();
        this.SetAdapter(new RedisAdapter());
    }

    /// <inheritdoc/>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    protected override async ValueTask OnTcpReceived(ReceivedDataEventArgs e)
    {
        if (e.RequestInfo is RedisValue request)
        {
            using var scope = RedisTelemetry.Default.StartCommand(request, TouchSocketDiagnostics.Roles.Server);
            try
            {
                await this.OnRedisReceived(new RedisReceivedEventArgs(request)).ConfigureDefaultAwait();
                var option = this.Config?.GetValue(RedisConfigExtension.RedisServerOptionProperty);
                var response = this.m_commandProcessor.Process(this, this.m_database, request, option);
                await this.SendRedisValueAsync(response).ConfigureDefaultAwait();
                scope.Complete(response.IsError);
                if (request.ArgumentEquals(0, "QUIT"))
                {
                    await this.CloseAsync(TouchSocket.Core.Strings.RedisQuit).ConfigureDefaultAwait();
                }
            }
            catch (Exception ex)
            {
                scope.Fail(ex);
                throw;
            }
        }

        await base.OnTcpReceived(e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 触发 Redis 接收插件。
    /// </summary>
    protected virtual async Task OnRedisReceived(RedisReceivedEventArgs e)
    {
        await this.PluginManager.RaiseIRedisReceivedPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }
}
