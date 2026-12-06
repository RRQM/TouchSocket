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

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;
using TouchSocket.Core;
using TouchSocket.Sockets;
using System.Text;

namespace TcpServiceReadAsyncConsoleApp;

internal class Program
{
    private static async Task Main(string[] args)
    {
        var service = new TcpService();
        await service.SetupAsync(new TouchSocketConfig()//载入配置
             .SetListenIPHosts("tcp://127.0.0.1:7789", 7790)//同时监听两个地址
             .ConfigureContainer(a =>//容器的配置顺序应该在最前面
             {
                 a.AddConsoleLogger();//添加一个控制台日志注入（注意：在maui中控制台日志不可用）
             })
             .ConfigurePlugins(a =>
             {
                 a.UseTcpSessionCheckClear(options =>
                 {
                     options.CheckClearType = CheckClearType.All;
                     options.Tick = TimeSpan.FromSeconds(60);
                     options.OnClose = async (client, e) =>
                     {
                         await client.CloseAsync("超时无数据");
                     };
                 });

                 a.Add<TcpServiceReceiveAsyncPlugin>();
             }));
        await service.StartAsync();//启动

        Console.ReadKey();
    }
}

#region Tcp服务端通过Received插件接收
internal class TcpServiceReceiveAsyncPlugin : PluginBase, ITcpReceivedPlugin
{
    public async Task OnTcpReceived(ITcpSession client, ReceivedDataEventArgs e)
    {
        var message = e.Memory.Span.ToString(Encoding.UTF8);
        client.Logger.LogInformation($"收到数据：{message}");
        await e.InvokeNext();
    }
}
#endregion
