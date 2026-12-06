#region 入门创建完整TCP回显服务端
using System.Net;
using System.Text;
using TouchSocket.Core;
using TouchSocket.Sockets;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        try
        {
            var port = args.Length > 0 ? int.Parse(args[0]) : 7789;
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            using var service = new TcpService();
            service.Received = async (session, e) =>
            {
                Console.WriteLine($"收到：{Encoding.UTF8.GetString(e.Memory.Span)}");
                await session.SendAsync(e.Memory, timeout.Token);
            };
            await service.SetupAsync(new TouchSocketConfig()
                .SetListenIPHosts($"127.0.0.1:{port}")
                .SetSingleStreamDataHandlingAdapter(() => new TerminatorPackageAdapter("\n")));
            await service.StartAsync(timeout.Token);
            var actualPort = ((IPEndPoint)service.Monitors.Single().Socket.LocalEndPoint!).Port;
            Console.WriteLine($"TCP_READY {actualPort}");
            Console.WriteLine("按 Enter 停止服务；5 分钟后自动结束。");
            try
            {
                await Console.In.ReadLineAsync(timeout.Token);
            }
            finally
            {
                await service.StopAsync();
                Console.WriteLine("TCP_STOPPED");
            }
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"TCP_SERVER_ERROR {ex.Message}");
            return 1;
        }
    }
}
#endregion
