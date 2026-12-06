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
using System.Text;
using TouchSocket.Core;
using TouchSocket.Sockets;

namespace TcpWaitingClientWinFormsApp;

public partial class Form1 : Form
{
    private CancellationTokenSource cts;

    private WaitingTcpClient m_tcpClient;

    private TcpService m_tcpService;

    public Form1()
    {
        this.InitializeComponent();
        this.Load += this.Form1_Load;
    }

    private static async Task<TcpService> CreateService()
    {
        var service = new TcpService();

        await service.SetupAsync(new TouchSocketConfig()
             .SetListenIPHosts(7789)
             .ConfigureContainer(a =>
             {
                 a.AddConsoleLogger();
             })
             .ConfigurePlugins(a =>
             {
                 a.Add<MyPlugin1>();
             }));
        await service.StartAsync();

        service.Logger.LogInformation("Server started");

        return service;
    }

    private async void button1_Click(object sender, EventArgs e)
    {
        await this.m_tcpClient?.CloseAsync();
    }

    private async void button2_Click(object sender, EventArgs e)
    {
        try
        {
            await this.IsConnected();
            this.cts = new CancellationTokenSource(5000);
            using var responsedData = await this.m_tcpClient.SendThenResponseAsync(this.textBox2.Text.ToUtf8Bytes(), cancellationToken: this.cts.Token);
            MessageBox.Show($"message:{Encoding.UTF8.GetString(responsedData.Memory.Span)}");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message);
        }
    }

    private async void button3_Click(object sender, EventArgs e)
    {
        try
        {
            await this.IsConnected();
            var waitingOptions = new WaitingOptions()
            {
                FilterFuncAsync = async (response) =>
                {
                    var memory = response.Memory;
                    var requestInfo = response.RequestInfo;

                    if (!memory.IsEmpty)
                    {
                        var str = memory.Span.ToString(Encoding.UTF8);
                        if (str.Contains(this.textBox4.Text))
                        {
                            return true;
                        }
                        else
                        {
                            //数据不符合要求，waitingClient继续等待

                            //如果需要在插件中继续处理，在此处触发插件

                            await this.m_tcpClient.PluginManager.RaiseAsync(typeof(ITcpReceivedPlugin), this.m_tcpClient, new ReceivedDataEventArgs(memory, requestInfo)).ConfigureAwait(false);
                        }
                    }
                    return false;
                }
            };

            this.cts = new CancellationTokenSource(500000);
            using var responsedData = await this.m_tcpClient.SendThenResponseAsync(this.textBox3.Text.ToUtf8Bytes(), waitingOptions, this.cts.Token);

            MessageBox.Show($"message:{Encoding.UTF8.GetString(responsedData.Memory.Span)}");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message);
        }
    }

    private void button4_Click(object sender, EventArgs e)
    {
        this.m_tcpService?.Dispose();
        this.m_tcpService = default;
        this.UpdateServiceButtonUI();
    }

    private void button5_Click(object sender, EventArgs e)
    {
        this.cts?.Cancel();
    }

    private async void Form1_Load(object? sender, EventArgs e)
    {
        this.m_tcpService = await CreateService();

        this.UpdateServiceButtonUI();
    }

    private async Task IsConnected()
    {
        try
        {
            if (this.m_tcpClient?.Online == true)
            {
                return;
            }
            await this.m_tcpClient.CloseAsync();
            this.m_tcpClient = new WaitingTcpClient();

            this.m_tcpClient.Received = async (client, e) =>
            {
                //此处不能await，否则也会导致死锁
                _ = Task.Run(async () =>
                {
                    var waitingClient = (WaitingTcpClient)client;
                    using var bytes = await waitingClient.SendThenResponseAsync("hello");
                });

                await Task.CompletedTask;
            };

            await this.m_tcpClient.SetupAsync(new TouchSocketConfig()
                .ConfigurePlugins(a =>
                {
                    a.Add(typeof(ITcpReceivedPlugin), (ReceivedDataEventArgs e) =>
                    {
                        Console.WriteLine($"PluginReceivedData:{e.Memory.Span.ToString(Encoding.UTF8)}");
                    });
                })
                 .SetRemoteIPHost(this.textBox1.Text));

            await this.m_tcpClient.ConnectAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message);
        }
    }

    private void UpdateServiceButtonUI()
    {
        if (this.m_tcpService == null)
        {
            this.button4.Text = "启动服务";
        }
        else
        {
            this.button4.Text = "停止服务";
        }
    }
}

internal class MyPlugin1 : PluginBase, ITcpReceivedPlugin
{
    private readonly ILogger m_logger;

    public MyPlugin1(ILogger logger)
    {
        this.m_logger = logger;
    }

    public async Task OnTcpReceived(ITcpSession client, ReceivedDataEventArgs e)
    {
        this.m_logger.LogInformation($"Plugin:{e.Memory.Span.ToUtf8String()}");

        if (client is ITcpSessionClient sessionClient)
        {
            await sessionClient.SendAsync(e.Memory);
        }
    }
}
