// 手册摘录自 SimpleTest/Plc/PlcS7Tester.cs（菜单 17.5，.NET 10）。
using System.Linq;
using TouchSocket.Core;
using TouchSocket.Plc;
using TouchSocket.S7;
using TouchSocket.Sockets;

namespace SimpleTest;

internal static class PlcS7Tester
{
    public static async Task RunAsync()
    {
        // 创建两个独立数据块，监听本机随机端口。
        using var server = new S7Server();
        server.AddDataBlock(1, 32);
        server.AddDataBlock(2, 32);
        var config = new TouchSocketConfig();
        config.SetListenIPHosts("127.0.0.1:0");
        await server.SetupAsync(config);
        await server.StartAsync();

        var monitor = server.Monitors.First();
        var port = monitor.Socket.LocalEndPoint.GetPort();
        var clientConfig = new TouchSocketConfig();
        clientConfig.SetRemoteIPHost($"127.0.0.1:{port}");
        using var client = new S7Client();
        await client.SetupAsync(clientConfig);
        await client.ConnectAsync();

        // 驱动按协商的 PDU 大小将两个块放入同一请求。
        #region PLC绑定已连接的S7客户端
        var driver = new S7PlcDriver(client);
        await using var device = new PlcDevice(driver);
        #endregion

        #region PLC定义跨数据块点表
        var tags = new[] {
            new PlcTagDefinition {
                Id = "speed", Address = "DB1.DBD0",
                RawType = PlcDataType.Int32, Access = PlcTagAccess.ReadWrite
            },
            new PlcTagDefinition {
                Id = "run", Address = "DB2.DBX0.1",
                RawType = PlcDataType.Boolean, Access = PlcTagAccess.ReadWrite
            }
        };
        #endregion

        #region PLC跨数据块写入并读回
        var write = await device.WriteAsync(tags, new PlcTagValue[] { 1200, true });
        var read = await device.ReadAsync(tags);

        if (!write.AllSucceeded || !read.AllSucceeded ||
            read[0].Value.Get<int>() != 1200 || !read[1].Value.Get<bool>())
        {
            throw new InvalidOperationException("跨 DB 读写失败");
        }
        #endregion

        Console.WriteLine($"跨 DB 读取 {read.SuccessCount} 点，请求 {read.WireOperations} 次");

        await device.StopAsync();
        await client.CloseAsync();
        await server.StopAsync();
    }
}
