#region 入门创建完整TCP回显客户端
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
            const string message = "你好，TouchSocket";
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            using var client = new TcpClient();
            var received = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            client.Received = (_, e) =>
            {
                received.TrySetResult(Encoding.UTF8.GetString(e.Memory.Span));
                return Task.CompletedTask;
            };
            await client.SetupAsync(new TouchSocketConfig()
                .SetRemoteIPHost($"tcp://127.0.0.1:{port}")
                .SetSingleStreamDataHandlingAdapter(() => new TerminatorPackageAdapter("\n")));
            await client.ConnectAsync(timeout.Token);
            await client.SendAsync(Encoding.UTF8.GetBytes(message), timeout.Token);
            var reply = await received.Task.WaitAsync(timeout.Token);
            if (reply != message) throw new InvalidDataException($"回显不一致：{reply}");
            Console.WriteLine($"收到回显：{reply}");
            await client.CloseAsync("示例完成");
            Console.WriteLine("TCP_PASS");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"TCP_CLIENT_ERROR {ex.Message}");
            return 1;
        }
    }
}
#endregion
