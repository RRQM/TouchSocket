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

using TouchSocket.Http;
using TouchSocket.Rpc;

namespace TouchSocket.Mcp;

/// <summary>将开源 HTTP 服务接入 MCP，复用协议处理与会话管理。</summary>
[PluginOption(Singleton = true)]
public sealed class McpHttpPlugin : PluginBase, IHttpPlugin
{
    private readonly string m_path;
    private readonly McpHttpRequestHandler m_handler;

    /// <summary>创建 HTTP MCP 插件。</summary>
    public McpHttpPlugin(IRpcServerProvider rpcServerProvider, McpHttpPluginOptions options)
    {
        options ??= new McpHttpPluginOptions();
        this.m_path = options.Path;
        this.m_handler = new McpHttpRequestHandler(rpcServerProvider, new McpHttpOptions
        {
            Path = options.Path,
            ServerOptions = options.ServerOptions,
            AllowedOrigins = options.AllowedOrigins,
            AuthorizeRequest = options.AuthorizeRequest,
            MaximumSessions = options.MaximumSessions,
            SessionIdleTimeout = options.SessionIdleTimeout,
            MaximumRequestBytes = options.MaximumRequestBytes
        });
    }

    /// <inheritdoc/>
    public async Task OnHttpRequest(IHttpSessionClient client, HttpContextEventArgs e)
    {
        if (!e.Context.Request.RelativeURL.Equals(this.m_path, StringComparison.OrdinalIgnoreCase))
        {
            await e.InvokeNext().ConfigureDefaultAwait();
            return;
        }
        e.Handled = true;
        await this.m_handler.HandleAsync(client, e.Context).ConfigureDefaultAwait();
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            this.m_handler.Dispose();
        }

        base.Dispose(disposing);
    }
}
