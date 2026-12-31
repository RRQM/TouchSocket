// 手册摘录自 SimpleTest/Plc/PlcMemoryTester.cs（菜单 17.2，.NET 10）。
using TouchSocket.Plc;

namespace SimpleTest;

internal static class PlcMemoryTester
{
    public static async Task RunAsync()
    {
        // 内存驱动无需启动监听。模拟温度传感器，原始值 235 表示 23.5 度。
        #region PLC模拟温度设备
        var driver = new MemoryPlcDriver();
        driver.SetValue("Temperature", (short)235);
        await using var device = new PlcDevice(driver);
        #endregion

        #region PLC定义温度点位
        var temperature = new PlcTagDefinition
        {
            Id = "温度",
            Address = "Temperature",
            RawType = PlcDataType.Int16,
            Scale = 0.1,
            Access = PlcTagAccess.ReadWrite
        };
        #endregion

        // 同一份点表只编译一次。
        #region PLC编译读取计划
        var tags = new[] { temperature };
        var plan = device.CompileReadPlan(tags);
        if (!plan.IsSuccess)
        {
            throw new InvalidOperationException(plan.Message);
        }
        #endregion

        // 复用同一计划，读回写入前后的工程量。
        #region PLC写入并读回设定温度
        var first = await device.ReadAsync(plan.Value);
        var write = await device.WriteAsync(tags, new PlcTagValue[] { 24.5 });
        var second = await device.ReadAsync(plan.Value);
        #endregion

        #region PLC核对原始值和工程量
        if (!first.AllSucceeded || !write.AllSucceeded || !second.AllSucceeded ||
            second[0].RawValue.Get<short>() != 245)
        {
            throw new InvalidOperationException("温度读写失败。");
        }

        Console.WriteLine($"温度 {first[0].Value.Get<double>()} → {second[0].Value.Get<double>()} ℃");
        #endregion

        // 离开作用域时设备与驱动一同释放。
    }
}
