// 手册摘录自 SimpleTest/Plc/PlcModelTester.cs（菜单 17.4，.NET 10）。
using TouchSocket.Plc;

namespace SimpleTest;

#region PLC将点位映射到属性
[PlcModel]
internal partial class PlcLine
{
    [PlcTag("oven", RawType = PlcDataType.Int16, Scale = 0.1,
        Group = "fast", Access = PlcTagAccess.ReadWrite)]
    public double Temperature { get; private set; }

    [PlcTag("ready", Group = "slow")]
    public bool Ready { get; private set; }
}
#endregion

internal static class PlcModelTester
{
    public static async Task RunAsync()
    {
        // 用内存设备模拟带符号的原始温度和就绪信号。
        var driver = new MemoryPlcDriver();
        driver.SetValue("oven", (short)-120);
        driver.SetValue("ready", true);
        await using var device = new PlcDevice(driver);

        #region PLC按组刷新模型
        var model = new PlcLine();
        await model.ReadGroupAsync(device, "fast");
        await model.ReadGroupAsync(device, "slow");
        #endregion

        if (model.Temperature != -12 || !model.Ready)
        {
            throw new InvalidOperationException("分组读取失败");
        }

        // 显式标记本次需要写入的属性。
        #region PLC只写入已修改的温度
        model.SetTemperature(18.5);
        var write = await model.WriteDirtyAsync(device);
        if (!write.AllSucceeded)
        {
            throw new InvalidOperationException("温度写入失败");
        }
        #endregion

        #region PLC注册采集组并启动采集
        await using var hub = new PlcHub();
        var group = new PlcPollingGroup(PlcLine.TagDefinitions, TimeSpan.FromMilliseconds(100));
        hub.AddDevice("line1", device, new[] { group });

        // 在启动采集前开始等待，避免错过第一批变化。
        var changes = hub.WatchChangesAsync("line1");
        await using var reader = changes.GetAsyncEnumerator();
        var next = reader.MoveNextAsync();
        await hub.StartAsync();
        #endregion

        // 整组提交后用同一版本的快照更新模型。
        #region PLC用首批快照刷新界面
        var pending = next.AsTask();
        await pending.WaitAsync(TimeSpan.FromSeconds(5));

        var snapshot = hub.Snapshot.Capture("line1");
        model.ApplySnapshot(snapshot);
        #endregion

        if (model.Temperature != 18.5)
        {
            throw new InvalidOperationException("温度不匹配");
        }
        Console.WriteLine($"快照版本 {snapshot.Version}，温度 {model.Temperature} ℃");

        await hub.StopAsync();
    }
}
