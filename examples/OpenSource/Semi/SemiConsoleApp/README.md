# Semi 示例：SemiConsoleApp

这是 Semi 分类下的开源示例，引用 `TouchSocket.Semi`，演示 HSMS 被动端、主动端与 SECS-II 编解码，版本见 `examples/Directory.Packages.props`，不需要许可证。每个命令对应完整具名示例，展示服务端、客户端、公开配置、业务调用及清理。

在文档仓库根目录执行：

```powershell
dotnet build examples/Examples-All.slnx -c Debug
dotnet run --project examples/OpenSource/Semi/SemiConsoleApp -c Debug --no-build -- semi-server
```

| 命令 | 场景方法 | 代码 |
| --- | --- | --- |
| `semi-server` | StartHsmsPassiveServiceAsync | [SemiExamples.cs](SemiExamples.cs) |
| `semi-client` | StartHsmsActiveClientAsync | [SemiExamples.cs](SemiExamples.cs) |
| `semi-codec` | SECS-II 数据项编解码 | [SemiExamples.cs](SemiExamples.cs) |

本机回环示例不等于真实设备或产线互通。被动端命令等待按键时，另开终端启动主动端。
