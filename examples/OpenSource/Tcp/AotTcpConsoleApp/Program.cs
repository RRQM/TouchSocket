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

namespace TcpConsoleApp
{
    internal class Program
    {
        private static readonly EasyLoggerProvider s_consoleProvider = new(entry => Console.WriteLine(entry.ToString()));
        internal static readonly ILogger ConsoleLog = s_consoleProvider.CreateLogger(nameof(Program));

        private static async Task Main(string[] args)
        {
            var service = await CreateService();
            var client = await CreateClient();
            Console.WriteLine("输入任意内容，回车发送");
            while (true)
            {
                await client.SendAsync(Console.ReadLine());
            }
        }

        private static async Task<TcpService> CreateService()
        {
            var service = new TcpService();
            await service.SetupAsync(new TouchSocketConfig()//载入配置
                  .SetListenIPHosts("tcp://127.0.0.1:7789", 7790)//同时监听两个地址
                  .ConfigureContainer(a =>//容器的配置顺序应该在最前面
                  {
                      a.AddConsoleLogger();//添加一个控制台日志注入（注意：在maui中控制台日志不可用）
                      a.AddSingleton(service);//将服务器以单例注入。便于插件或其他地方获取。
                  })
                  .ConfigurePlugins(a =>
                  {
                      a.Add<ClosePlugin>();
                      a.Add<TcpServiceReceivedPlugin>();
                      a.Add<MyServicePluginClass>();
                      //a.Add();//此处可以添加插件
                  }));
            await service.StartAsync();//启动
            return service;
        }

        private static async Task<TcpClient> CreateClient()
        {
            var tcpClient = new TcpClient();
            tcpClient.Received = (client, e) =>
            {
                //从服务器收到信息
                var mes = e.Memory.Span.ToString(Encoding.UTF8);

                tcpClient.Logger.LogInformation($"客户端接收到信息：{mes}");
                return EasyTask.CompletedTask;
            };

            //载入配置
            await tcpClient.SetupAsync(new TouchSocketConfig()
                  .SetRemoteIPHost(new IPHost("127.0.0.1:7789"))
                  .ConfigurePlugins(a =>
                  {
                      a.UseReconnection<TcpClient>(options =>
                      {
                          options.PollingInterval = TimeSpan.FromSeconds(1);
                      });
                  })
                  .ConfigureContainer(a =>
                  {
                      a.AddConsoleLogger();//添加一个日志注入
                  }));
            await tcpClient.ConnectAsync();
            tcpClient.Logger.LogInformation("客户端成功连接");
            return tcpClient;
        }
    }

    internal partial class MyServicePluginClass : PluginBase, IServerStartedPlugin, IServerStoppedPlugin
    {
        public Task OnServerStarted(IServiceBase sender, ServiceStateEventArgs e)
        {
            if (sender is ITcpService service)
            {
                foreach (var item in service.Monitors)
                {
                    Program.ConsoleLog.LogInformation($"iphost={item.Option.IpHost}");
                }
            }
            if (e.ServerState == ServerState.Running)
            {
                Program.ConsoleLog.LogInformation($"服务器成功启动");
            }
            else
            {
                Program.ConsoleLog.LogInformation($"服务器启动失败，状态：{e.ServerState}，异常：{e.Exception}");
            }
            return e.InvokeNext();
        }

        public Task OnServerStopped(IServiceBase sender, ServiceStateEventArgs e)
        {
            Console.WriteLine("服务已停止");
            return e.InvokeNext();
        }
    }

    internal partial class TcpServiceReceivedPlugin : PluginBase, ITcpReceivedPlugin
    {
        public async Task OnTcpReceived(ITcpSession client, ReceivedDataEventArgs e)
        {
            //从客户端收到信息
            var mes = e.Memory.Span.ToString(Encoding.UTF8);
            if (mes == "close")
            {
                throw new CloseException(mes);
            }
            client.Logger.LogInformation($"已从{client.GetIPPort()}接收到信息：{mes}");

            if (client is not ITcpSessionClient sessionClient)
            {
                return;
            }

            await sessionClient.SendAsync(mes);//将收到的信息直接返回给发送方

            //await sessionClient.SendAsync("id", mes);//将收到的信息返回给特定ID的客户端

            //注意，此处是使用的当前客户端的接收线程做发送，实际使用中不可以这样做。不然一个客户端阻塞，将导致本客户端无法接收数据。
            var ids = sessionClient.Service.GetIds();
            foreach (var clientId in ids)//将收到的信息返回给在线的所有客户端。
            {
                if (clientId != sessionClient.Id)//不给自己发
                {
                    await sessionClient.SendAsync(clientId, mes);
                }
            }

            //await Task.Delay(1000);
        }
    }

    /// <summary>
    /// 应一个网友要求，该插件主要实现，在接收数据时如果触发<see cref="CloseException"/>异常，则断开连接。
    /// </summary>
    internal partial class ClosePlugin : PluginBase, ITcpReceivedPlugin
    {
        private readonly ILogger m_logger;

        public ClosePlugin(ILogger logger)
        {
            this.m_logger = logger;
        }

        public async Task OnTcpReceived(ITcpSession client, ReceivedDataEventArgs e)
        {
            try
            {
                await e.InvokeNext();
            }
            catch (CloseException ex)
            {
                this.m_logger.LogInformation("拦截到CloseException");
                await client.CloseAsync(ex.Message);
            }
            catch (Exception)
            {

            }
            finally
            {

            }
        }
    }

    internal class CloseException : Exception
    {
        public CloseException(string msg) : base(msg) { }
    }
}