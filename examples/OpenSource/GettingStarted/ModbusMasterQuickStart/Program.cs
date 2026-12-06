#region Modbus快速开始开源主站读写
using TouchSocket.Core;
using TouchSocket.Modbus;
using TouchSocket.Sockets;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        try
        {
            var port = args.Length > 0 ? int.Parse(args[0]) : 15020;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var master = new ModbusTcpMaster();
            await master.SetupAsync(new TouchSocketConfig().SetRemoteIPHost($"127.0.0.1:{port}"));
            await master.ConnectAsync(timeout.Token);
            await master.WriteSingleRegisterAsync(1, 0, (short)1234, 5000, timeout.Token);
            var response = await master.ReadHoldingRegistersAsync(1, 0, 1, 5000, timeout.Token);
            var value = TouchSocketBitConverter.BigEndian.To<short>(response.Data.Span);
            if (value != 1234) throw new InvalidDataException($"寄存器值错误：{value}");
            Console.WriteLine($"MODBUS_MASTER_PASS slave=1 address=0 value={value}");
            await master.CloseAsync("示例完成");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"MODBUS_MASTER_ERROR {ex.Message}");
            return 1;
        }
    }
}
#endregion
