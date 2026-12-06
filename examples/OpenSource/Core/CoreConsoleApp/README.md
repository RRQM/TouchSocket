# Core 示例：CoreConsoleApp

这是 Core 分类下的开源示例，使用 Core 与 Sockets 基础模块，版本见 `examples/Directory.Packages.props`，不需要许可证。每个命令对应完整具名示例，展示服务端、客户端、公开配置、业务调用及清理。

在文档仓库根目录执行：

```powershell
dotnet build examples/Examples-All.slnx -c Debug
dotnet run --project examples/OpenSource/Core/CoreConsoleApp -c Debug --no-build -- core
```

| 命令 | 场景方法 | 代码 |
| --- | --- | --- |
| `core` | RunCoreAsync | [AdditionalExamples.cs](AdditionalExamples.cs) |

本机内存/回环示例不代表真实设备或第三方互通。服务端命令等待按键时，另开终端启动对应客户端；临时文件只清理本次创建的内容。
