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

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TouchSocket.Core;
using TouchSocket.Mcp;
using TouchSocket.NamedPipe;
using TouchSocket.Rpc;

namespace McpServerConsoleApp;

internal static class McpNamedPipeExamples
{
    #region Mcp命名管道工具调用
    public static async Task RunAsync()
    {
        var pipeName = $"touchsocket-mcp-demo-{Guid.NewGuid():N}";
        using var service = new McpNamedPipeService();
        await service.SetupAsync(new TouchSocketConfig()
            .SetPipeName(pipeName)
            .SetMcpServerOptions(options => options.ServerInfo.Name = "NamedPipeDemo")
            .ConfigureContainer(container => container.AddRpcStore(store => store.RegisterServer<DemoTools>())));
        await service.StartAsync();

        using var client = new McpNamedPipeClient();
        await client.SetupAsync(new TouchSocketConfig().SetPipeName(pipeName));
        await client.ConnectAsync(CancellationToken.None);
        var initialize = await client.InitializeAsync();
        Console.WriteLine($"MCP server: {initialize.ServerInfo.Name}");
        var tools = await client.ListAllToolsAsync();
        foreach (var tool in tools.Tools)
        {
            Console.WriteLine($"Tool: {tool.Name}");
        }
        var result = await client.CallToolAsync("Echo", new Dictionary<string, object> { ["text"] = "Hello 命名管道 MCP" });
        if (result.StructuredContent.HasValue)
        {
            Console.WriteLine(result.StructuredContent.Value.GetRawText());
        }
        foreach (var content in result.Content)
        {
            if (content is McpTextContent text)
            {
                Console.WriteLine(text.Text);
            }
        }
        await client.CloseAsync("示例结束", CancellationToken.None);
        await service.StopAsync();
    }
    #endregion

    public sealed class DemoTools : SingletonRpcServer
    {
        [McpTool]
        public string Echo(string text) => text;
    }
}
