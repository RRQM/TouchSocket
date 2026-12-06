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

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;
using System.Text;
using TouchSocket.Core;
using TouchSocket.Sockets;

namespace JsonPackageAdapterConsoleApp;

internal class Program
{
    private static readonly EasyLoggerProvider s_consoleProvider = new(entry => Console.WriteLine(entry.ToString()));
    internal static readonly ILogger ConsoleLog = s_consoleProvider.CreateLogger(nameof(Program));

    private static async Task Main(string[] args)
    {
        var service = await CreateService();
        var client = await CreateClient();

        Program.ConsoleLog.LogInformation("输入任意符合Json格式的内容，回车发送（将会循环发送10次）");
        while (true)
        {
            var str = Console.ReadLine();
            for (var i = 0; i < 10; i++)
            {
                await client.SendAsync(str);
            }
        }
    }

    private static async Task<TcpClient> CreateClient()
    {
        var client = new TcpClient();
        //载入配置
        await client.SetupAsync(new TouchSocketConfig()
             .SetRemoteIPHost("127.0.0.1:7789")
             .SetSingleStreamDataHandlingAdapter(() => new JsonPackageAdapter(Encoding.UTF8))//赋值适配，必须使用委托，且返回的适配，必须new。不能返回一个单例
             .ConfigureContainer(a =>
             {
                 a.AddConsoleLogger();//添加一个日志注入
             }));

        await client.ConnectAsync();//调用连接，当连接不成功时，会抛出异常。
        client.Logger.LogInformation("客户端成功连接");
        return client;
    }

    private static async Task<TcpService> CreateService()
    {
        var service = new TcpService();

        #region 内置包Json适配器按JsonPackage解析 {3-11}
        service.Received = async (client, e) =>
        {
            if (e.RequestInfo is JsonPackage jsonPackage)
            {
                var sb = new StringBuilder();
                sb.Append($"已从{client.Id}接收到数据。");
                sb.Append($"数据类型：{jsonPackage.Kind},");
                sb.Append($"数据：{jsonPackage.DataString},");
                sb.Append($"杂质数据：{jsonPackage.ImpurityData.Span.ToString(Encoding.UTF8)}");
                client.Logger.LogInformation(sb.ToString());
            }
            await e.InvokeNext();
        };
        #endregion
        await service.SetupAsync(new TouchSocketConfig()//载入配置
             .SetListenIPHosts("tcp://127.0.0.1:7789", 7790)//同时监听两个地址
             .SetSingleStreamDataHandlingAdapter(() => new JsonPackageAdapter(Encoding.UTF8))
             .ConfigureContainer(a =>
             {
                 a.AddConsoleLogger();//添加一个控制台日志注入（注意：在maui中控制台日志不可用）
             })
             .ConfigurePlugins(a =>
             {
                 //a.Add();//此处可以添加插件
             }));
        await service.StartAsync();//启动
        service.Logger.LogInformation("服务器已启动");
        return service;
    }
}
