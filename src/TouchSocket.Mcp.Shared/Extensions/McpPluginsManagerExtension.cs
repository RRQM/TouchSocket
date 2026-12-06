using Microsoft.Extensions.DependencyInjection;
using TouchSocket.Mcp;
using TouchSocket.Rpc;

namespace TouchSocket.Core;

/// <summary>开源 HTTP MCP 插件注册入口。</summary>
public static class McpPluginsManagerExtension
{
    /// <summary>添加 HTTP MCP 插件。</summary>
    public static McpHttpPlugin UseMcpHttpPlugin(this IPluginManager pluginManager, Action<McpHttpPluginOptions> configure)
    {
        var options = new McpHttpPluginOptions();
        configure?.Invoke(options);
        var plugin = new McpHttpPlugin(pluginManager.ServiceProvider.GetService<IRpcServerProvider>(), options);
        pluginManager.Add(plugin);
        return plugin;
    }
}
