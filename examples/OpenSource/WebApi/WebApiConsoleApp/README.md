# WebApi 示例：WebApiConsoleApp

这是 WebApi 分类下的开源示例，引用 `TouchSocket.WebApi` 与 `TouchSocket.WebApi.Swagger`，演示服务端、客户端与接口调用，版本见 `examples/Directory.Packages.props`，不需要许可证。每个命令对应完整具名示例，展示服务端、客户端、公开配置、业务调用及清理。

在文档仓库根目录执行：

```powershell
dotnet build examples/Examples-All.slnx -c Debug
dotnet run --project examples/OpenSource/WebApi/WebApiConsoleApp -c Debug --no-build -- webapi
```

| 命令 | 场景方法 | 代码 |
| --- | --- | --- |
| `webapi` | RunWebApiAsync | [AdditionalExamples.cs](AdditionalExamples.cs) |

本机回环示例不代表真实部署或第三方互通。服务端命令等待按键时，另开终端启动对应客户端。
