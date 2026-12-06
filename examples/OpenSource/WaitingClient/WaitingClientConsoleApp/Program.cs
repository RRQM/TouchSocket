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

using System.Text;
using System.Threading.Channels;
using TouchSocket.Core;
using TouchSocket.Sockets;

namespace WaitingClientConsoleApp;

internal class Program
{
    private static void Main(string[] args)
    {
        Console.WriteLine("Hello, World!");
    }



    private static async Task TcpService_WaitingClient()
    {
        #region Tcp服务器WaitingClient示例
        var service = new WaitingTcpService();
        await service.StartAsync(7789);//启动服务器

        //在服务器中，找到指定Id的会话客户端
        if (service.TryGetClient("targetId", out var tcpSessionClient))
        {
            if (tcpSessionClient is not WaitingTcpSessionClient waitingClient)
            {
                return;
            }

            var waitingOptions = new WaitingOptions()
            {
                FilterFunc = response => true
            };

            //发送数据，并等待响应
            using (var responsedData = await waitingClient.SendThenResponseAsync(Encoding.UTF8.GetBytes("RRQM"), waitingOptions))
            {
                var memory = responsedData.Memory;
                Console.WriteLine(memory.Span.ToString(Encoding.UTF8));

                var requestInfo = responsedData.RequestInfo;//如果适配器收到数据后，返回的并不是字节，而是IRequestInfo对象时
            }
        }
        #endregion
    }
    private static async Task TcpClient_WaitingClient()
    {
        #region Tcp客户端WaitingClient示例
        var client = new WaitingTcpClient();
        await client.ConnectAsync("tcp://127.0.0.1:7789");

        #region WaitingClient设置筛选函数
        var waitingOptions = new WaitingOptions()
        {
            FilterFunc = response => //设置用于筛选的fun委托，当返回为true时，才会响应返回
            {
                var requestInfo = response.RequestInfo;
                var memory = response.Memory;

                //这里可以根据服务端返回的信息，判断是否响应
                return true;
            }
        };
        #endregion



        //发送数据，并等待响应
        using (var responsedData = await client.SendThenResponseAsync(Encoding.UTF8.GetBytes("RRQM"), waitingOptions))
        {
            var memory = responsedData.Memory;
            Console.WriteLine(memory.Span.ToString(Encoding.UTF8));

            var requestInfo = responsedData.RequestInfo;//如果适配器收到数据后，返回的并不是字节，而是IRequestInfo对象时
        }
        #endregion

        #region WaitingClient默认超时示例
        using var responsed = await client.SendThenResponseAsync("hello");//默认5秒超时
        #endregion

        #region WaitingClient指定超时取消示例
        var cts = new CancellationTokenSource();

        _ = Task.Run(async () =>
        {
            await Task.Delay(5000);
            cts.Cancel();//5秒后取消等待，不再等待服务端的消息。这里模拟的是客户端主动取消等待
        });
        using var responsed2 = await client.SendThenResponseAsync(Encoding.UTF8.GetBytes("hello"), cancellationToken: cts.Token);
        #endregion

    }

    private static async Task WaitingClient_FilterFuncRetrigger()
    {
        var m_tcpClient = new WaitingTcpClient();
        await m_tcpClient.ConnectAsync("tcp://127.0.0.1:7789");

        #region WaitingClient筛选函数重新触发插件
        var waitingOptions = new WaitingOptions()
        {
            FilterFuncAsync = async (response) =>
            {
                var byteBlock = response.Memory;
                var requestInfo = response.RequestInfo;

                if (true)//如果满足某个条件，则响应WaitingClient
                {
                    return true;
                }
                else
                {
                    //否则
                    //数据不符合要求，waitingClient继续等待
                    //如果需要在插件中继续处理，在此处触发插件

                    await m_tcpClient.PluginManager.RaiseAsync(typeof(ITcpReceivedPlugin), m_tcpClient, new ReceivedDataEventArgs(byteBlock, requestInfo));

                    return false;
                }
            }
        };
        #endregion

        using var response = await m_tcpClient.SendThenResponseAsync(Encoding.UTF8.GetBytes("RRQM"), waitingOptions);
    }

    private static void WaitingClient_WrongUsageInReceived()
    {
        #region WaitingClient错误使用时机示例
        var tcpClient = new WaitingTcpClient();

        tcpClient.Received = async (client, e) =>
        {
            var waitingClient = (WaitingTcpClient)client;

            //这里将导致死锁
            await waitingClient.SendThenResponseAsync("hello");
        };
        #endregion
    }

    private static async Task WaitingClient_CorrectUsageInReceived(TouchSocketConfig config, CancellationToken cancellationToken)
    {
        #region WaitingClient正确使用时机示例
        using var m_tcpClient = new WaitingTcpClient();
        var requests = Channel.CreateBounded<string>(32);
        m_tcpClient.Received = (client, e) =>
        {
            // 仅排队业务触发；不保存借用内存，也不在接收链等待响应。
            if (!requests.Writer.TryWrite("hello")) Console.WriteLine("业务队列已满，拒绝本次触发");
            return Task.CompletedTask;
        };
        await m_tcpClient.SetupAsync(config);
        await m_tcpClient.ConnectAsync(cancellationToken);
        try
        {
            // 由调用方 await 此循环；应用停止时取消并观察结束。
            await foreach (var request in requests.Reader.ReadAllAsync(cancellationToken))
            {
                using var response = await m_tcpClient.SendThenResponseAsync(Encoding.UTF8.GetBytes(request), cancellationToken: cancellationToken);
                Console.WriteLine(Encoding.UTF8.GetString(response.Memory.Span));
            }
        }
        finally
        {
            requests.Writer.TryComplete();
            await m_tcpClient.CloseAsync("业务循环结束");
        }
        #endregion
    }
}
