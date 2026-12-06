# Hosting 示例：HostingConsoleApp

这是 Hosting 分类下的开源示例，引用 `TouchSocket.Hosting`，演示泛型主机生命周期与服务注册，版本见 `examples/Directory.Packages.props`，不需要许可证。每个命令对应完整具名示例，展示服务端、客户端、公开配置、业务调用及清理。

在文档仓库根目录执行：

```powershell
dotnet build examples/Examples-All.slnx -c Debug
dotnet run --project examples/OpenSource/Hosting/HostingConsoleApp -c Debug --no-build -- hosting
```

| 命令 | 场景方法 | 代码 |
| --- | --- | --- |
| `hosting` | RunHostingAsync | [AdditionalExamples.cs](AdditionalExamples.cs) |

本机回环示例不代表真实部署环境。服务端命令等待按键时，另开终端启动对应客户端。
