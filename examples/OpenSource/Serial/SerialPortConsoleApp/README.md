# Serial 示例：SerialPortConsoleApp

这是 Serial 分类下的开源示例，引用 `TouchSocket.SerialPorts`，演示串口客户端的配置、连接与发送，版本见 `examples/Directory.Packages.props`，不需要许可证。每个命令对应完整具名示例，展示服务端、客户端、公开配置、业务调用及清理。

在文档仓库根目录执行：

```powershell
dotnet build examples/Examples-All.slnx -c Debug
dotnet run --project examples/OpenSource/Serial/SerialPortConsoleApp -c Debug --no-build -- serial
```

| 命令 | 场景方法 | 代码 |
| --- | --- | --- |
| `serial` | RunSerialAsync | [AdditionalExamples.cs](AdditionalExamples.cs) |

串口示例需用环境变量 `EXAMPLE_SERIAL_PORT` 指定真实设备端口，发送完成不代表设备已响应。
