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
        if (disposing) this.m_handler.Dispose();
        base.Dispose(disposing);
    }
}
