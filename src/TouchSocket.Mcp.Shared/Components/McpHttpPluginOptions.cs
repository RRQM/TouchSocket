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
