// 手册摘录自 SimpleTest/Plc/PlcModbusTransportTester.cs（菜单 17.3，.NET 10）。
using TouchSocket.Modbus;
using TouchSocket.Plc;
using TouchSocket.Sockets;

namespace SimpleTest;

internal static class PlcModbusTransportTester
{
    public static async Task RunAsync()
    {
        // 在进程内建立主从站，使用 Modbus TCP 报文。
        using var listener = new MemoryTransportListener();
        await listener.StartAsync();

        var connector = listener.CreateConnector();
        var connection = await connector.ConnectAsync();
        await using var master = new ModbusTransportMaster(connection);

        var incoming = await listener.AcceptAsync();
        await using var slave = new ModbusTransportSlave(incoming);
        var point = new ModbusSlavePoint();
        point.SlaveId = 1;
        point.DataLocater = new ModbusDataLocater(16, 16, 16, 16);
        slave.AddSlavePoint(point);
        await slave.StartAsync();
        await master.StartAsync();

        // 两个相邻寄存器合并写入，位点与第一个寄存器共用读响应。
        var driver = new ModbusPlcDriver(master);
        await using (var device = new PlcDevice(driver))
        {
            #region PLC定义两个保持寄存器
            var status = new PlcTagDefinition
            {
                Id = "状态字", Address = "HR:0",
                RawType = PlcDataType.UInt16, Access = PlcTagAccess.ReadWrite
            };
            var speed = new PlcTagDefinition
            {
                Id = "转速", Address = "HR:1",
                RawType = PlcDataType.UInt16, Access = PlcTagAccess.ReadWrite
            };
            #endregion

            #region PLC提取状态字中的运行位
            var running = new PlcTagDefinition
            {
                Id = "运行",
                Address = "HR:0.3",
                RawType = PlcDataType.Boolean
            };
            #endregion

            // 先向模拟从站写入状态字和转速。
            #region PLC向模拟从站写入两个寄存器
            var writeTags = new[] { status, speed };
            var values = new PlcTagValue[] { (ushort)8, (ushort)1200 };
            var write = await device.WriteAsync(writeTags, values);
            foreach (var item in write.Items)
            {
                if (!item.IsGood) {
                    throw new InvalidOperationException(
                        $"{item.TagId} 写入结果为 {item.Outcome}，{item.Message}");
                }
            }
            #endregion

            // 按界面显示顺序读回三个点。
            #region PLC按界面顺序批量读取
            var readTags = new[] { running, speed, status };
            var plan = device.CompileReadPlan(readTags);
            if (!plan.IsSuccess)
            {
                throw new InvalidOperationException(plan.Message);
            }

            var read = await device.ReadAsync(plan.Value);
            #endregion

            // 逐点检查质量，只有成功的点才能按声明类型取值。
            foreach (var item in read.Items)
            {
                if (!item.IsGood)
                {
                    Console.WriteLine($"{item.TagId} 读取失败，{item.Quality}，{item.Message}");
                    continue;
                }

                if (item.Value.TryGet<bool>(out var bit))
                {
                    Console.WriteLine($"{item.TagId} = {bit}");
                }
                else if (item.Value.TryGet<ushort>(out var word))
                {
                    Console.WriteLine($"{item.TagId} = {word}");
                }
            }

            if (!read.AllSucceeded || read.WireOperations != 1 || !read[0].Value.Get<bool>())
            {
                throw new InvalidOperationException("批读结果错误。");
            }

            Console.WriteLine($"转速 {read[1].Value.Get<ushort>()}，3 个点共读取 {read.WireOperations} 次");
        }

        // 主站由外部创建，释放设备后仍由调用方关闭。
        await master.CloseAsync();
        await slave.Completion;
        await listener.StopAsync();
    }
}
