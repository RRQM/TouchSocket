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
using TouchSocket.Dmtp;
using TouchSocket.Sockets;

namespace DmtpChannelConsoleApp;

internal class Program
{
    private static readonly EasyLoggerProvider s_consoleProvider = new(entry => Console.WriteLine(entry.ToString()));
    internal static readonly ILogger ConsoleLog = s_consoleProvider.CreateLogger(nameof(Program));

    private static async Task Main(string[] args)
    {
        using var service = await GetTcpDmtpService();
        using var client = await GetTcpDmtpClient();

        if (args.Contains("--verify"))
        {
            await RunComplete(client);
            var completed = await MyPlugin.Receipt.Task.WaitAsync(TimeSpan.FromSeconds(15));
            if (completed.Bytes != 1024 * 1000 || completed.Status != ChannelStatus.Completed)
                throw new InvalidOperationException("完成通道的接收结果不正确。");

            MyPlugin.Receipt = new(TaskCreationOptions.RunContinuationsAsynchronously);
            await RunStagedTransfer(client);
            var staged = await MyPlugin.Receipt.Task.WaitAsync(TimeSpan.FromSeconds(15));
            if (staged.Bytes != 5 * 10 * 100 || staged.Stages != 5 || staged.Status != ChannelStatus.Completed)
                throw new InvalidOperationException("分阶段传输的接收结果不正确。");
            Console.WriteLine("Channel verification passed: complete=1024000 bytes; staged=5000 bytes/5 stages.");
            return;
        }

        var consoleAction = new ConsoleAction();

        consoleAction.Add("1", "测试完成写入", async () => { await RunComplete(client); });
        consoleAction.Add("2", "测试应用层分阶段传输", async () => { await RunStagedTransfer(client); });

        consoleAction.ShowAll();

        await consoleAction.RunCommandLineAsync();
    }

    private static async Task RunStagedTransfer(IDmtpActorObject client)
    {
        // Channel 不再提供 HoldOn。阶段边界由应用消息表达，不结束通道。
        // 此示例每次 WriteAsync 写一条消息：首字节 0 表示数据，1 表示阶段结束。
        var metadata = new Metadata { ["mode"] = "staged" };

        //1.创建通道，同时支持通道路由和元数据传递
        using (var channel = await client.CreateChannelAsync(metadata))
        {
            Program.ConsoleLog.LogInformation($"通道创建成功，即将写入");
            var bytes = new byte[101];

            for (var i = 0; i < 5; i++)
            {
                for (var j = 0; j < 10; j++)
                {
                    //2.持续写入数据
                    await channel.WriteAsync(bytes);
                }
                // 阶段控制属于应用协议；下一阶段仍使用同一通道。
                await channel.WriteAsync(new byte[] { 1 });
            }
            // 完成或取消才是终止操作。
            await channel.CompleteAsync("我完成了");

            Program.ConsoleLog.LogInformation("通道写入结束");
        }
    }

    private static async Task RunComplete(IDmtpActorObject client)
    {
        #region TcpDmtpClient创建Channel
        var count = 1024;

        //1.创建通道，同时支持通道路由和元数据传递

        using var cts = new CancellationTokenSource(1000 * 10);
        var metadata = new Metadata();

        using (var channel = await client.CreateChannelAsync(metadata, cts.Token))
        {
            Program.ConsoleLog.LogInformation($"通道创建成功");
            var bytes = new byte[1000];
            for (var i = 0; i < count; i++)
            {
                if (!channel.CanWrite)
                {
                    //通道不可写，即客户端可能已经断开连接
                    break;
                }
                using var writeCts = new CancellationTokenSource(1000 * 5);
                //2.持续写入数据
                await channel.WriteAsync(bytes, writeCts.Token);
            }

            //3.全部写入完成后发送完成通知；取消传输使用 CancelAsync。
            await channel.CompleteAsync("我完成了");
            Program.ConsoleLog.LogInformation("通道写入结束");
        }
        #endregion

    }

    private static async Task<TcpDmtpClient> GetTcpDmtpClient()
    {
        var client = await new TouchSocketConfig()
               .SetRemoteIPHost("127.0.0.1:7789")
               .SetDmtpOption(options =>
               {
                   options.VerifyToken = "Channel";
               })
               .ConfigureContainer(a =>
               {
                   a.AddConsoleLogger();
               })
        #region Dmtp心跳重连插件
                .ConfigurePlugins(a =>
                {
                    a.Add<MyPlugin>();

                    //使用重连
                    a.UseReconnection<TcpDmtpClient>(options =>
                    {
                        //重连间隔3秒
                        options.PollingInterval = TimeSpan.FromSeconds(3);

                        //使用Dmtp状态、心跳等联合检测作为连接状态检查依据。
                        options.UseDmtpCheckAction();
                    });
                })
        #endregion

               .BuildClientAsync<TcpDmtpClient>();

        client.Logger.LogInformation("连接成功");
        return client;
    }

    private static async Task<TcpDmtpService> GetTcpDmtpService()
    {
        var service = new TcpDmtpService();

        var config = new TouchSocketConfig()//配置
               .SetListenIPHosts(7789)
               .ConfigureContainer(a =>
               {
                   a.AddConsoleLogger();
               })
               .ConfigurePlugins(a =>
               {
                   a.Add<MyPlugin>();
               })
               .SetDmtpOption(options =>
               {
                   options.VerifyToken = "Channel";//连接验证口令。
               });

        await service.SetupAsync(config);
        await service.StartAsync();
        service.Logger.LogInformation("服务器成功启动");
        return service;
    }
}

#region TcpDmtpService使用插件订阅Channel
internal class MyPlugin : PluginBase, IDmtpCreatedChannelPlugin
{
    internal static TaskCompletionSource<(long Bytes, int Stages, ChannelStatus Status)> Receipt = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ILogger m_logger;

    public MyPlugin(ILogger logger)
    {
        this.m_logger = logger;
    }

    public async Task OnDmtpCreatedChannel(IDmtpActorObject client, CreateChannelEventArgs e)
    {
        //1.订阅通道
        if (client.TrySubscribeChannel(e.ChannelId, out var channel))
        {
            //2.准备处理通道数据
            using (channel)
            {
                this.m_logger.LogInformation("通道开始接收");

                long count = 0;
                var stages = 0;
                var staged = channel.Metadata != null && channel.Metadata.TryGetValue("mode", out var mode) && mode == "staged";

                //3.持续读取数据
                while (channel.CanRead)
                {
                    //4.设置读取超时
                    using var cts = new CancellationTokenSource(10 * 1000);

                    //5.读取到的数据
                    var memory = await channel.ReadAsync(cts.Token);

                    // 终止通知返回空内存，以 Status 判断；不要把空数据误当成阶段通知。
                    if (channel.Status != ChannelStatus.Default)
                    {
                        break;
                    }

                    if (staged)
                    {
                        if (memory.Length == 1 && memory.Span[0] == 1)
                        {
                            stages++;
                            this.m_logger.LogInformation("阶段 {Stage} 已完成，累计 {Bytes} 字节", stages, count);
                        }
                        else if (!memory.IsEmpty && memory.Span[0] == 0)
                        {
                            count += memory.Length - 1;
                        }
                        else throw new InvalidOperationException("未知的阶段消息。");
                    }
                    else count += memory.Length;
                }

                this.m_logger.LogInformation($"通道接收结束，状态={channel.Status}，短语={channel.LastOperationMes}，共接收{count / (1048576.0):0.00}Mb字节");
                Receipt.TrySetResult((count, stages, channel.Status));
            }
        }

        await e.InvokeNext();
    }
}
#endregion
