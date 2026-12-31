// 手册摘录自 SimpleTest/Plc/PlcOpcUaTester.cs（菜单 17.6，.NET 10）。
using TouchSocket.OpcUa;
using TouchSocket.Plc;
using TouchSocket.Sockets;

namespace SimpleTest;

internal static class PlcOpcUaTester
{
    public static async Task RunAsync()
    {
        // 在进程内建立真实 OPC UA 会话。
        using var listener = new MemoryTransportListener();
        await using var server = new OpcUaServer(listener);
        server.EndpointUrl = "opc.tcp://localhost:4840/plc";
        var manager = new MemoryOpcUaNodeManager("urn:demo:plc");
        var speed = manager.AddVariable("Speed", Variant.From(100), true);
        server.AddressSpace.Register(manager);
        await server.StartAsync();

        var connector = listener.CreateConnector();
        await using var client = new OpcUaClient(connector);
        client.EndpointUrl = server.EndpointUrl;
        await client.ConnectAsync();

        #region PLC绑定转速节点
        var driver = new OpcUaPlcDriver(client);
        await using var device = new PlcDevice(driver);
        var tag = new PlcTagDefinition
        {
            Id = "speed",
            Address = "ns=2;s=Speed",
            RawType = PlcDataType.Int32
        };
        var received = new TaskCompletionSource<int>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        #endregion

        // 只等待本次修改产生的通知，忽略初始值。
        #region PLC订阅转速变化
        await using var subscription = await device.SubscribeAsync(
            new[] { tag }, TimeSpan.FromMilliseconds(100), results => {
                foreach (var item in results)
                {
                    if (item.IsGood && item.Value.Get<int>() == 300)
                    {
                        received.TrySetResult(300);
                    }
                }
            });
        #endregion

        #region PLC验证模拟节点的通知
        if (!subscription.Items[0].IsGood)
        {
            throw new InvalidOperationException("监视项创建失败");
        }

        // 在模拟服务端更新节点，等待客户端收到变化。
        speed.SetValue(Variant.From(300));

        var value = await received.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Console.WriteLine($"收到转速 {value}");
        #endregion

        // 离开作用域时依次注销订阅、释放设备、客户端和服务端。
    }
}
