using TouchSocket.Http;

namespace TouchSocket.Mcp;

/// <summary>开源 HTTP MCP 插件的配置。</summary>
public sealed class McpHttpPluginOptions
{
    /// <summary>MCP 请求路径。</summary>
    public string Path { get; set; } = "/mcp";
    /// <summary>MCP 协议选项。</summary>
    public McpServerOptions ServerOptions { get; set; } = new();
    /// <summary>允许的浏览器来源。</summary>
    public ISet<string> AllowedOrigins { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    /// <summary>请求授权检查。</summary>
    public Func<HttpRequest, bool> AuthorizeRequest { get; set; }
    /// <summary>最大协议会话数。</summary>
    public int MaximumSessions { get; set; } = 1024;
    /// <summary>空闲会话超时。</summary>
    public TimeSpan SessionIdleTimeout { get; set; } = TimeSpan.FromMinutes(30);
    /// <summary>最大请求体字节数。</summary>
    public int MaximumRequestBytes { get; set; } = 4 * 1024 * 1024;
}
