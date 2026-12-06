# MqttRpc 示例：MqttRpcDispatchProxyConsoleApp

这是 MqttRpc 分类下的开源示例，引用 `TouchSocket.Mqtt.Rpc`，演示服务端注册、DispatchProxy 代理与 RPC 调用，版本见 `examples/Directory.Packages.props`，不需要许可证。每个命令对应完整具名示例，展示服务端、客户端、公开配置、业务调用及清理。

在文档仓库根目录执行：

```powershell
dotnet build examples/Examples-All.slnx -c Debug
dotnet run --project examples/OpenSource/MqttRpc/MqttRpcDispatchProxyConsoleApp -c Debug --no-build -- mqttrpc-1
```

| 命令 | 场景方法 | 代码 |
| --- | --- | --- |
| `mqttrpc-1` | StartMqttRpcServerAsync | [MqttRpcExamples.cs](MqttRpcExamples.cs) |
| `mqttrpc-2` | StartMqttRpcClientAsync | [MqttRpcExamples.cs](MqttRpcExamples.cs) |
| `mqttrpc-3` | RunMqttRpcDemoAsync | [MqttRpcExamples.cs](MqttRpcExamples.cs) |
| `mqtt-rpc` | RunMqttRpcProxyDemoAsync | [MqttRpcExamples.cs](MqttRpcExamples.cs) |

本机回环示例不代表真实 MQTT Broker 或第三方互通。服务端命令等待按键时，另开终端启动对应客户端。
