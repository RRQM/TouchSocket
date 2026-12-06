# Pro 下按协议分类的示例

25 个独立项目留在 Pro 分类中，并加入 Examples-All.slnx。保留条件是确实使用 Pro 专属能力（通用传输、DMTP 中继/远程访问/远程流/路由包/像素流/事件总线、Modbus 从站、PLC Bridge、S7、SMB、SSH、SocketIO 服务端与 Core EE）；只用到开源 API 的示例已迁到 `examples/OpenSource`。Pro 工程单独引用 TouchSocketPro 5.0.0-beta.423，按需启用 TSP_* 并补充依赖，不使用跨协议总控工程。

## 构建

```powershell
dotnet build examples/Examples-All.slnx -c Debug
```

## TCP 和 DMTP 的双进程入口

分别开两个终端先运行 server 再运行 client；server 按 Enter 停止。

```powershell
dotnet run --project examples/Pro/Tcp/TcpTransportConsoleApp -c Debug --no-build -- server
dotnet run --project examples/Pro/Tcp/TcpTransportConsoleApp -c Debug --no-build -- client
dotnet run --project examples/Pro/Dmtp/DmtpTransportConsoleApp -c Debug --no-build -- server
dotnet run --project examples/Pro/Dmtp/DmtpTransportConsoleApp -c Debug --no-build -- client
```

## 工程与命令目录（77 个场景）

| 所属目录/工程 | 命令 | 方法和代码 |
| --- | --- | --- |
| [Tcp/TcpTransportConsoleApp](Pro/Tcp/TcpTransportConsoleApp) | `tcp` | [RunTcpAsync](Pro/Tcp/TcpTransportConsoleApp/PipelineTransportExamples.cs) |
| [Tcp/TcpTransportConsoleApp](Pro/Tcp/TcpTransportConsoleApp) | `tls` | [RunSslAsync](Pro/Tcp/TcpTransportConsoleApp/PipelineTransportExamples.cs) |
| [Tcp/TcpTransportConsoleApp](Pro/Tcp/TcpTransportConsoleApp) | `pipelinetransport-9` | [RunEventTcpAsync](Pro/Tcp/TcpTransportConsoleApp/PipelineTransportExamples.cs) |
| [Tcp/TcpTransportConsoleApp](Pro/Tcp/TcpTransportConsoleApp) | `pipelinetransport-10` | [RunEventSslAsync](Pro/Tcp/TcpTransportConsoleApp/PipelineTransportExamples.cs) |
| [Udp/UdpTransportConsoleApp](Pro/Udp/UdpTransportConsoleApp) | `udp` | [RunUdpAsync](Pro/Udp/UdpTransportConsoleApp/PipelineTransportExamples.cs) |
| [Udp/UdpTransportConsoleApp](Pro/Udp/UdpTransportConsoleApp) | `pipelinetransport-3` | [RunEventUdpAsync](Pro/Udp/UdpTransportConsoleApp/PipelineTransportExamples.cs) |
| [NamedPipe/NamedPipeTransportConsoleApp](Pro/NamedPipe/NamedPipeTransportConsoleApp) | `named-pipe` | [RunNamedPipeAsync](Pro/NamedPipe/NamedPipeTransportConsoleApp/PipelineTransportExamples.cs) |
| [NamedPipe/NamedPipeTransportConsoleApp](Pro/NamedPipe/NamedPipeTransportConsoleApp) | `pipelinetransport-11` | [RunEventNamedPipeAsync](Pro/NamedPipe/NamedPipeTransportConsoleApp/PipelineTransportExamples.cs) |
| [Core/LocalTransportConsoleApp](Pro/Core/LocalTransportConsoleApp) | `unix-socket` | [RunUnixSocketAsync](Pro/Core/LocalTransportConsoleApp/PipelineTransportExamples.cs) |
| [Core/LocalTransportConsoleApp](Pro/Core/LocalTransportConsoleApp) | `memory` | [RunMemoryAsync](Pro/Core/LocalTransportConsoleApp/PipelineTransportExamples.cs) |
| [Core/LocalTransportConsoleApp](Pro/Core/LocalTransportConsoleApp) | `shared-memory` | [RunSharedMemoryAsync](Pro/Core/LocalTransportConsoleApp/PipelineTransportExamples.cs) |
| [Core/LocalTransportConsoleApp](Pro/Core/LocalTransportConsoleApp) | `pipelinetransport-12` | [RunEventMemoryAsync](Pro/Core/LocalTransportConsoleApp/PipelineTransportExamples.cs) |
| [Core/LocalTransportConsoleApp](Pro/Core/LocalTransportConsoleApp) | `pipelinetransport-13` | [RunEventSharedMemoryAsync](Pro/Core/LocalTransportConsoleApp/PipelineTransportExamples.cs) |
| [Http/HttpTransportConsoleApp](Pro/Http/HttpTransportConsoleApp) | `httptransport-1` | [RunServerManagementAsync](Pro/Http/HttpTransportConsoleApp/HttpTransportExamples.cs) |
| [Http/HttpTransportConsoleApp](Pro/Http/HttpTransportConsoleApp) | `httptransport-2` | [RunMemoryAsync](Pro/Http/HttpTransportConsoleApp/HttpTransportExamples.cs) |
| [Http/HttpTransportConsoleApp](Pro/Http/HttpTransportConsoleApp) | `http` | [RunTcpAsync](Pro/Http/HttpTransportConsoleApp/HttpTransportExamples.cs) |
| [Http/HttpTransportConsoleApp](Pro/Http/HttpTransportConsoleApp) | `httptransport-4` | [RunNamedPipeAsync](Pro/Http/HttpTransportConsoleApp/HttpTransportExamples.cs) |
| [Http/HttpTransportConsoleApp](Pro/Http/HttpTransportConsoleApp) | `httptransportfeatures-1` | [RunHttp2Async](Pro/Http/HttpTransportConsoleApp/HttpTransportFeaturesExamples.cs) |
| [Http/HttpTransportConsoleApp](Pro/Http/HttpTransportConsoleApp) | `httptransportfeatures-2` | [RunRedirectAsync](Pro/Http/HttpTransportConsoleApp/HttpTransportFeaturesExamples.cs) |
| [Http/HttpTransportConsoleApp](Pro/Http/HttpTransportConsoleApp) | `httptransportfeatures-3` | [RunWebSocketUpgradeAsync](Pro/Http/HttpTransportConsoleApp/HttpTransportFeaturesExamples.cs) |
| [Http/HttpTransportConsoleApp](Pro/Http/HttpTransportConsoleApp) | `http-1` | [CreateHttpTransportServerAsync](Pro/Http/HttpTransportConsoleApp/HttpExamples.cs) |
| [Http/HttpTransportConsoleApp](Pro/Http/HttpTransportConsoleApp) | `http-2` | [CreateHttpServiceAsync](Pro/Http/HttpTransportConsoleApp/HttpExamples.cs) |
| [Http/HttpTransportConsoleApp](Pro/Http/HttpTransportConsoleApp) | `http-3` | [CreateWebSocketServiceAsync](Pro/Http/HttpTransportConsoleApp/HttpExamples.cs) |
| [Http/HttpTransportConsoleApp](Pro/Http/HttpTransportConsoleApp) | `http-4` | [CreateWebSocketReadServiceAsync](Pro/Http/HttpTransportConsoleApp/HttpExamples.cs) |
| [Http/HttpTransportConsoleApp](Pro/Http/HttpTransportConsoleApp) | `http-5` | [HttpChunkedUploadAsync](Pro/Http/HttpTransportConsoleApp/HttpExamples.cs) |
| [WebSocket/WebSocketTransportConsoleApp](Pro/WebSocket/WebSocketTransportConsoleApp) | `websocket` | [RunAutomaticReceiveAsync](Pro/WebSocket/WebSocketTransportConsoleApp/WebSocketTransportExamples.cs) |
| [WebSocket/WebSocketTransportConsoleApp](Pro/WebSocket/WebSocketTransportConsoleApp) | `websockettransport-2` | [RunManualReceiveAsync](Pro/WebSocket/WebSocketTransportConsoleApp/WebSocketTransportExamples.cs) |
| [Dmtp/DmtpTransportConsoleApp](Pro/Dmtp/DmtpTransportConsoleApp) | `dmtp` | [RunMemoryAsync](Pro/Dmtp/DmtpTransportConsoleApp/DmtpTransportExamples.cs) |
| [Dmtp/DmtpTransportConsoleApp](Pro/Dmtp/DmtpTransportConsoleApp) | `dmtptransport-2` | [RunNamedPipeAsync](Pro/Dmtp/DmtpTransportConsoleApp/DmtpTransportExamples.cs) |
| [Dmtp/DmtpTransportConsoleApp](Pro/Dmtp/DmtpTransportConsoleApp) | `dmtptransport-3` | [RunUdpAsync](Pro/Dmtp/DmtpTransportConsoleApp/DmtpTransportExamples.cs) |
| [Dmtp/DmtpTransportConsoleApp](Pro/Dmtp/DmtpTransportConsoleApp) | `dmtptransport-4` | [RunServerManagementAsync](Pro/Dmtp/DmtpTransportConsoleApp/DmtpTransportExamples.cs) |
| [Dmtp/DmtpTransportConsoleApp](Pro/Dmtp/DmtpTransportConsoleApp) | `dmtp-stream` | [RunRemoteStreamAsync](Pro/Dmtp/DmtpTransportConsoleApp/DmtpFeatureExamples.cs) |
| [Dmtp/DmtpTransportConsoleApp](Pro/Dmtp/DmtpTransportConsoleApp) | `dmtp-access` | [RunRemoteAccessAsync](Pro/Dmtp/DmtpTransportConsoleApp/DmtpFeatureExamples.cs) |
| [Dmtp/DmtpTransportConsoleApp](Pro/Dmtp/DmtpTransportConsoleApp) | `dmtp-file` | [RunMultithreadFileAsync](Pro/Dmtp/DmtpTransportConsoleApp/DmtpFeatureExamples.cs) |
| [Dmtp/DmtpTransportConsoleApp](Pro/Dmtp/DmtpTransportConsoleApp) | `dmtp-channel` | [RunChannelAsync](Pro/Dmtp/DmtpTransportConsoleApp/DmtpFeatureExamples.cs) |
| [Dmtp/DmtpTransportConsoleApp](Pro/Dmtp/DmtpTransportConsoleApp) | `dmtp-router` | [RunRouterPackageAsync](Pro/Dmtp/DmtpTransportConsoleApp/DmtpFeatureExamples.cs) |
| [Dmtp/DmtpTransportConsoleApp](Pro/Dmtp/DmtpTransportConsoleApp) | `dmtp-cache` | [RunCacheAsync](Pro/Dmtp/DmtpTransportConsoleApp/DmtpFeatureExamples.cs) |
| [Dmtp/DmtpTransportConsoleApp](Pro/Dmtp/DmtpTransportConsoleApp) | `dmtp-relay` | [RunRelayAsync](Pro/Dmtp/DmtpTransportConsoleApp/DmtpFeatureExamples.cs) |
| [Dmtp/DmtpAspNetCoreTransportConsoleApp](Pro/Dmtp/DmtpAspNetCoreTransportConsoleApp) | `dmtpaspnetcore-1` | [RunServerAsync](Pro/Dmtp/DmtpAspNetCoreTransportConsoleApp/DmtpAspNetCoreExamples.cs) |
| [Dmtp/DmtpAspNetCoreTransportConsoleApp](Pro/Dmtp/DmtpAspNetCoreTransportConsoleApp) | `dmtp-host` | [RunWebSocketRpcAsync](Pro/Dmtp/DmtpAspNetCoreTransportConsoleApp/DmtpAspNetCoreExamples.cs) |
| [Dmtp/DmtpAspNetCoreTransportConsoleApp](Pro/Dmtp/DmtpAspNetCoreTransportConsoleApp) | `dmtpaspnetcore-3` | [RunHttpUpgradeRpcAsync](Pro/Dmtp/DmtpAspNetCoreTransportConsoleApp/DmtpAspNetCoreExamples.cs) |
| [Mqtt/MqttTransportConsoleApp](Pro/Mqtt/MqttTransportConsoleApp) | `mqtt` | [TestMqttTransportAsync](Pro/Mqtt/MqttTransportConsoleApp/MqttExamples.cs) |
| [Mqtt/MqttTransportConsoleApp](Pro/Mqtt/MqttTransportConsoleApp) | `mqtt-2` | [RunServerManagementAsync](Pro/Mqtt/MqttTransportConsoleApp/MqttExamples.cs) |
| [Mqtt/MqttTransportConsoleApp](Pro/Mqtt/MqttTransportConsoleApp) | `mqtt-3` | [CreateMqttTcpServiceAsync](Pro/Mqtt/MqttTransportConsoleApp/MqttExamples.cs) |
| [Mqtt/MqttTransportConsoleApp](Pro/Mqtt/MqttTransportConsoleApp) | `mqtt-4` | [CreateMqttTcpClientAsync](Pro/Mqtt/MqttTransportConsoleApp/MqttExamples.cs) |
| [Mqtt/MqttTransportConsoleApp](Pro/Mqtt/MqttTransportConsoleApp) | `mqtt-5` | [CreateMqttWebSocketServiceAsync](Pro/Mqtt/MqttTransportConsoleApp/MqttExamples.cs) |
| [Mqtt/MqttTransportConsoleApp](Pro/Mqtt/MqttTransportConsoleApp) | `mqtt-6` | [CreateMqttWebSocketClientAsync](Pro/Mqtt/MqttTransportConsoleApp/MqttExamples.cs) |
| [Mqtt/MqttAspNetCoreTransportConsoleApp](Pro/Mqtt/MqttAspNetCoreTransportConsoleApp) | `mqttaspnetcore-1` | [RunServerAsync](Pro/Mqtt/MqttAspNetCoreTransportConsoleApp/MqttAspNetCoreExamples.cs) |
| [Mqtt/MqttAspNetCoreTransportConsoleApp](Pro/Mqtt/MqttAspNetCoreTransportConsoleApp) | `mqtt-host` | [RunSmokeTestAsync](Pro/Mqtt/MqttAspNetCoreTransportConsoleApp/MqttAspNetCoreExamples.cs) |
| [Modbus/ModbusTransportConsoleApp](Pro/Modbus/ModbusTransportConsoleApp) | `modbustransport-1` | [RunReverseTcpAsync](Pro/Modbus/ModbusTransportConsoleApp/ModbusTransportExamples.cs) |
| [Modbus/ModbusTransportConsoleApp](Pro/Modbus/ModbusTransportConsoleApp) | `modbus` | [RunMemoryTcpAsync](Pro/Modbus/ModbusTransportConsoleApp/ModbusTransportExamples.cs) |
| [Modbus/ModbusTransportConsoleApp](Pro/Modbus/ModbusTransportConsoleApp) | `modbustransport-3` | [RunMemoryRtuAsync](Pro/Modbus/ModbusTransportConsoleApp/ModbusTransportExamples.cs) |
| [Redis/RedisTransportConsoleApp](Pro/Redis/RedisTransportConsoleApp) | `redis` | [RunRedisAsync](Pro/Redis/RedisTransportConsoleApp/ProtocolTransportExamples.cs) |
| [Coap/CoapTransportConsoleApp](Pro/Coap/CoapTransportConsoleApp) | `coap` | [RunCoAPAsync](Pro/Coap/CoapTransportConsoleApp/ProtocolTransportExamples.cs) |
| [JsonRpc/JsonRpcTransportConsoleApp](Pro/JsonRpc/JsonRpcTransportConsoleApp) | `json-rpc` | [RunJsonRpcAsync](Pro/JsonRpc/JsonRpcTransportConsoleApp/ProtocolTransportExamples.cs) |
| [XmlRpc/XmlRpcTransportConsoleApp](Pro/XmlRpc/XmlRpcTransportConsoleApp) | `xml-rpc` | [RunXmlRpcAsync](Pro/XmlRpc/XmlRpcTransportConsoleApp/ProtocolTransportExamples.cs) |
| [Mcp/McpTransportConsoleApp](Pro/Mcp/McpTransportConsoleApp) | `mcp` | [RunMemoryClientAsync](Pro/Mcp/McpTransportConsoleApp/McpClientExamples.cs) |
| [Mcp/McpTransportConsoleApp](Pro/Mcp/McpTransportConsoleApp) | `mcp-http` | [RunTransportServerAsync](Pro/Mcp/McpTransportConsoleApp/McpServerExamples.cs) |
| [Mcp/McpTransportConsoleApp](Pro/Mcp/McpTransportConsoleApp) | `mcp-pipe` | [RunAsync](Pro/Mcp/McpTransportConsoleApp/McpNamedPipeExamples.cs) |
| [Mcp/McpAspNetCoreTransportConsoleApp](Pro/Mcp/McpAspNetCoreTransportConsoleApp) | `mcp-host` | [RunAspNetCoreClientAsync](Pro/Mcp/McpAspNetCoreTransportConsoleApp/McpClientExamples.cs) |
| [Mcp/McpAspNetCoreTransportConsoleApp](Pro/Mcp/McpAspNetCoreTransportConsoleApp) | `mcpserver-2` | [RunAspNetCoreServerAsync](Pro/Mcp/McpAspNetCoreTransportConsoleApp/McpServerExamples.cs) |
| [S7/S7ConsoleApp](Pro/S7/S7ConsoleApp) | `s7-1` | [RunS7ClientAsync](Pro/S7/S7ConsoleApp/S7Examples.cs) |
| [S7/S7ConsoleApp](Pro/S7/S7ConsoleApp) | `s7` | [RunS7LoopbackAsync](Pro/S7/S7ConsoleApp/S7Examples.cs) |
| [SocketIo/SocketIoProConsoleApp](Pro/SocketIo/SocketIoProConsoleApp) | `socketio-1` | [StartSocketIoServerAsync](Pro/SocketIo/SocketIoProConsoleApp/SocketIoExamples.cs) |
| [SocketIo/SocketIoProConsoleApp](Pro/SocketIo/SocketIoProConsoleApp) | `socketio-2` | [StartSocketIoClientAsync](Pro/SocketIo/SocketIoProConsoleApp/SocketIoExamples.cs) |
| [SocketIo/SocketIoProConsoleApp](Pro/SocketIo/SocketIoProConsoleApp) | `socketio` | [RunSocketIoDemoAsync](Pro/SocketIo/SocketIoProConsoleApp/SocketIoExamples.cs) |
| [Kcp/KcpTransportConsoleApp](Pro/Kcp/KcpTransportConsoleApp) | `kcp` | [RunTransportAsync](Pro/Kcp/KcpTransportConsoleApp/KcpExamples.cs) |
| [Kcp/KcpTransportConsoleApp](Pro/Kcp/KcpTransportConsoleApp) | `kcp-2` | [RunKcpAsync](Pro/Kcp/KcpTransportConsoleApp/KcpExamples.cs) |
| [Rpc/RpcRateLimitingProConsoleApp](Pro/Rpc/RpcRateLimitingProConsoleApp) | `rpc-limit` | [RunRateLimitingAsync](Pro/Rpc/RpcRateLimitingProConsoleApp/AdditionalExamples.cs) |
| [PlcBridges/PlcBridgesProConsoleApp](Pro/PlcBridges/PlcBridgesProConsoleApp) | `plc-bridge` | [RunPlcBridgeAsync](Pro/PlcBridges/PlcBridgesProConsoleApp/AdditionalExamples.cs) |
| [Ssh/SshProConsoleApp](Pro/Ssh/SshProConsoleApp) | `ssh` | [RunSshAsync](Pro/Ssh/SshProConsoleApp/AdditionalExamples.cs) |
| [Smb/SmbConsoleApp](Pro/Smb/SmbConsoleApp) | `smb` | [RunSmbAsync](Pro/Smb/SmbConsoleApp/AdditionalExamples.cs) |
| [Dmtp/DmtpPixStreamConsoleApp](Pro/Dmtp/DmtpPixStreamConsoleApp) | `pix-stream` | [RunPixStreamAsync](Pro/Dmtp/DmtpPixStreamConsoleApp/AdditionalExamples.cs) |
| [Tcp/TcpTransportConsoleApp](Pro/Tcp/TcpTransportConsoleApp) | `server` | [RunServerAsync](Pro/Tcp/TcpTransportConsoleApp/TcpRoles.cs) |
| [Tcp/TcpTransportConsoleApp](Pro/Tcp/TcpTransportConsoleApp) | `client` | [RunClientAsync](Pro/Tcp/TcpTransportConsoleApp/TcpRoles.cs) |
| [Dmtp/DmtpTransportConsoleApp](Pro/Dmtp/DmtpTransportConsoleApp) | `server` | [RunServerAsync](Pro/Dmtp/DmtpTransportConsoleApp/DmtpRoles.cs) |
| [Dmtp/DmtpTransportConsoleApp](Pro/Dmtp/DmtpTransportConsoleApp) | `client` | [RunClientAsync](Pro/Dmtp/DmtpTransportConsoleApp/DmtpRoles.cs) |

## 运行条件

项目 README 说明各模块及命令。首次构建生成项目自己的 TouchSocketPro.props；Release 编译和未附加调试器的运行需要有效许可证。个人授权应用名为对应项目名称，真实密钥仅在本机填写。已验证编译，当前本机独立 Pro 运行因缺少许可证被拒绝。

设备协议的内存/回环样例不证明实际硬件互通。串口需设置 PRO_EXAMPLE_SERIAL_PORT；S7 的真实设备命令需填写已授权设备地址；TLS 现场生成短期证书并固定校验。临时文件仅清理本次创建的内容。