# Pro 下按协议分类的示例

58 个独立项目留在 Pro 分类中，并加入 Examples-All.slnx。保留条件是确实使用 Pro 专属能力（通用传输、DMTP 中继/远程访问/远程流/路由包/像素流/事件总线、Modbus 从站、PLC Bridge、S7、SMB、SSH、SocketIO 服务端与 Core EE）；只用到开源 API 的示例已迁到 `examples/OpenSource`。同一工程内也一样：命令与场景方法若只演示开源组件（如 `MqttTcpService`、`HttpService`、`KcpService`、`SocketIoClient`、`McpNamedPipeService`、`TcpDmtpService`），一概删除或迁出，Pro 工程只演示 Pro 专属入口。Pro 工程单独引用 TouchSocketPro 5.0.0-beta.423，按需启用 TSP_* 并补充依赖，不使用跨协议总控工程。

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

## 场景实战：单进程菜单

场景工程位于 `examples/Pro/Scenarios`，一个进程内同时托管服务端和多个客户端，用 `ConsoleAction` 数字菜单操作，不需要另开终端。

```powershell
dotnet run --project examples/Pro/Scenarios/ChatRoomConsoleApp -c Debug --no-build
```

聊天室场景先执行 `1` 启动服务器，再重复 `2` 连接客户端，`3` 发消息。设计与协议见 [场景实战：聊天室](../handbook/docs/scenario-chatroom.mdx)。

目前共 9 个场景（聊天室、进程间 MQTT、工作进程池、文件同步、远程运维、中继互连、电力监控、工业网关、事件总线），统一约定与完整清单见 [场景实战：从 0 到 1](../handbook/docs/scenario-overview.mdx)。

## 工程与命令目录（157 个命令）

| 所属目录/工程 | 命令 | 方法和代码 |
| --- | --- | --- |
| [Pro/Coap/CoapTransportConsoleApp](Pro/Coap/CoapTransportConsoleApp) | `coap` | [RunCoAPAsync](Pro/Coap/CoapTransportConsoleApp/ProtocolTransportExamples.cs) |
| [Pro/Core/LocalTransportConsoleApp](Pro/Core/LocalTransportConsoleApp) | `unix-socket` | [RunUnixSocketAsync](Pro/Core/LocalTransportConsoleApp/PipelineTransportExamples.cs) |
| [Pro/Core/LocalTransportConsoleApp](Pro/Core/LocalTransportConsoleApp) | `memory` | [RunMemoryAsync](Pro/Core/LocalTransportConsoleApp/PipelineTransportExamples.cs) |
| [Pro/Core/LocalTransportConsoleApp](Pro/Core/LocalTransportConsoleApp) | `shared-memory` | [RunSharedMemoryAsync](Pro/Core/LocalTransportConsoleApp/PipelineTransportExamples.cs) |
| [Pro/Core/LocalTransportConsoleApp](Pro/Core/LocalTransportConsoleApp) | `pipelinetransport-12` | [RunEventMemoryAsync](Pro/Core/LocalTransportConsoleApp/PipelineTransportExamples.cs) |
| [Pro/Core/LocalTransportConsoleApp](Pro/Core/LocalTransportConsoleApp) | `pipelinetransport-13` | [RunEventSharedMemoryAsync](Pro/Core/LocalTransportConsoleApp/PipelineTransportExamples.cs) |
| [Pro/Dmtp/DmtpAspNetCoreTransportConsoleApp](Pro/Dmtp/DmtpAspNetCoreTransportConsoleApp) | `dmtpaspnetcore-1` | [RunServerAsync](Pro/Dmtp/DmtpAspNetCoreTransportConsoleApp/DmtpAspNetCoreExamples.cs) |
| [Pro/Dmtp/DmtpAspNetCoreTransportConsoleApp](Pro/Dmtp/DmtpAspNetCoreTransportConsoleApp) | `dmtp-host` | [RunWebSocketRpcAsync](Pro/Dmtp/DmtpAspNetCoreTransportConsoleApp/DmtpAspNetCoreExamples.cs) |
| [Pro/Dmtp/DmtpAspNetCoreTransportConsoleApp](Pro/Dmtp/DmtpAspNetCoreTransportConsoleApp) | `dmtpaspnetcore-3` | [RunHttpUpgradeRpcAsync](Pro/Dmtp/DmtpAspNetCoreTransportConsoleApp/DmtpAspNetCoreExamples.cs) |
| [Pro/Dmtp/DmtpPeerChannelConsoleApp](Pro/Dmtp/DmtpPeerChannelConsoleApp) | `1` / `2` / `3` / `4` | [Program](Pro/Dmtp/DmtpPeerChannelConsoleApp/Program.cs) |
| [Pro/Dmtp/DmtpPixStreamConsoleApp](Pro/Dmtp/DmtpPixStreamConsoleApp) | `pix-stream` | [RunPixStreamAsync](Pro/Dmtp/DmtpPixStreamConsoleApp/AdditionalExamples.cs) |
| [Pro/Dmtp/DmtpTransportConsoleApp](Pro/Dmtp/DmtpTransportConsoleApp) | `dmtp` | [RunMemoryAsync](Pro/Dmtp/DmtpTransportConsoleApp/DmtpTransportExamples.cs) |
| [Pro/Dmtp/DmtpTransportConsoleApp](Pro/Dmtp/DmtpTransportConsoleApp) | `dmtptransport-2` | [RunNamedPipeAsync](Pro/Dmtp/DmtpTransportConsoleApp/DmtpTransportExamples.cs) |
| [Pro/Dmtp/DmtpTransportConsoleApp](Pro/Dmtp/DmtpTransportConsoleApp) | `dmtptransport-3` | [RunUdpAsync](Pro/Dmtp/DmtpTransportConsoleApp/DmtpTransportExamples.cs) |
| [Pro/Dmtp/DmtpTransportConsoleApp](Pro/Dmtp/DmtpTransportConsoleApp) | `dmtptransport-4` | [RunServerManagementAsync](Pro/Dmtp/DmtpTransportConsoleApp/DmtpTransportExamples.cs) |
| [Pro/Dmtp/DmtpTransportConsoleApp](Pro/Dmtp/DmtpTransportConsoleApp) | `dmtp-stream` | [RunRemoteStreamAsync](Pro/Dmtp/DmtpTransportConsoleApp/DmtpFeatureExamples.cs) |
| [Pro/Dmtp/DmtpTransportConsoleApp](Pro/Dmtp/DmtpTransportConsoleApp) | `dmtp-access` | [RunRemoteAccessAsync](Pro/Dmtp/DmtpTransportConsoleApp/DmtpFeatureExamples.cs) |
| [Pro/Dmtp/DmtpTransportConsoleApp](Pro/Dmtp/DmtpTransportConsoleApp) | `dmtp-file` | [RunMultithreadFileAsync](Pro/Dmtp/DmtpTransportConsoleApp/DmtpFeatureExamples.cs) |
| [Pro/Dmtp/DmtpTransportConsoleApp](Pro/Dmtp/DmtpTransportConsoleApp) | `dmtp-channel` | [RunChannelAsync](Pro/Dmtp/DmtpTransportConsoleApp/DmtpFeatureExamples.cs) |
| [Pro/Dmtp/DmtpTransportConsoleApp](Pro/Dmtp/DmtpTransportConsoleApp) | `dmtp-router` | [RunRouterPackageAsync](Pro/Dmtp/DmtpTransportConsoleApp/DmtpFeatureExamples.cs) |
| [Pro/Dmtp/DmtpTransportConsoleApp](Pro/Dmtp/DmtpTransportConsoleApp) | `dmtp-cache` | [RunCacheAsync](Pro/Dmtp/DmtpTransportConsoleApp/DmtpFeatureExamples.cs) |
| [Pro/Dmtp/DmtpTransportConsoleApp](Pro/Dmtp/DmtpTransportConsoleApp) | `dmtp-relay` | [RunRelayAsync](Pro/Dmtp/DmtpTransportConsoleApp/DmtpFeatureExamples.cs) |
| [Pro/Http/HttpTransportConsoleApp](Pro/Http/HttpTransportConsoleApp) | `httptransport-1` | [RunServerManagementAsync](Pro/Http/HttpTransportConsoleApp/HttpTransportExamples.cs) |
| [Pro/Http/HttpTransportConsoleApp](Pro/Http/HttpTransportConsoleApp) | `httptransport-2` | [RunMemoryAsync](Pro/Http/HttpTransportConsoleApp/HttpTransportExamples.cs) |
| [Pro/Http/HttpTransportConsoleApp](Pro/Http/HttpTransportConsoleApp) | `http` | [RunTcpAsync](Pro/Http/HttpTransportConsoleApp/HttpTransportExamples.cs) |
| [Pro/Http/HttpTransportConsoleApp](Pro/Http/HttpTransportConsoleApp) | `httptransport-4` | [RunNamedPipeAsync](Pro/Http/HttpTransportConsoleApp/HttpTransportExamples.cs) |
| [Pro/Http/HttpTransportConsoleApp](Pro/Http/HttpTransportConsoleApp) | `httptransportfeatures-1` | [RunHttp2Async](Pro/Http/HttpTransportConsoleApp/HttpTransportFeaturesExamples.cs) |
| [Pro/Http/HttpTransportConsoleApp](Pro/Http/HttpTransportConsoleApp) | `httptransportfeatures-2` | [RunRedirectAsync](Pro/Http/HttpTransportConsoleApp/HttpTransportFeaturesExamples.cs) |
| [Pro/Http/HttpTransportConsoleApp](Pro/Http/HttpTransportConsoleApp) | `httptransportfeatures-3` | [RunWebSocketUpgradeAsync](Pro/Http/HttpTransportConsoleApp/HttpTransportFeaturesExamples.cs) |
| [Pro/Http/HttpTransportConsoleApp](Pro/Http/HttpTransportConsoleApp) | `http-1` | [CreateHttpTransportServerAsync](Pro/Http/HttpTransportConsoleApp/HttpExamples.cs) |
| [Pro/JsonRpc/JsonRpcTransportConsoleApp](Pro/JsonRpc/JsonRpcTransportConsoleApp) | `json-rpc` | [RunJsonRpcAsync](Pro/JsonRpc/JsonRpcTransportConsoleApp/ProtocolTransportExamples.cs) |
| [Pro/Kcp/KcpTransportConsoleApp](Pro/Kcp/KcpTransportConsoleApp) | `kcp` | [RunTransportAsync](Pro/Kcp/KcpTransportConsoleApp/KcpExamples.cs) |
| [Pro/Mcp/McpAspNetCoreTransportConsoleApp](Pro/Mcp/McpAspNetCoreTransportConsoleApp) | `mcp-host` | [RunAspNetCoreClientAsync](Pro/Mcp/McpAspNetCoreTransportConsoleApp/McpClientExamples.cs) |
| [Pro/Mcp/McpAspNetCoreTransportConsoleApp](Pro/Mcp/McpAspNetCoreTransportConsoleApp) | `mcpserver-2` | [RunAspNetCoreServerAsync](Pro/Mcp/McpAspNetCoreTransportConsoleApp/McpServerExamples.cs) |
| [Pro/Mcp/McpTransportConsoleApp](Pro/Mcp/McpTransportConsoleApp) | `mcp` | [RunMemoryClientAsync](Pro/Mcp/McpTransportConsoleApp/McpClientExamples.cs) |
| [Pro/Mcp/McpTransportConsoleApp](Pro/Mcp/McpTransportConsoleApp) | `mcp-http` | [RunTransportServerAsync](Pro/Mcp/McpTransportConsoleApp/McpServerExamples.cs) |
| [Pro/Modbus/ModbusTransportConsoleApp](Pro/Modbus/ModbusTransportConsoleApp) | `modbustransport-1` | [RunReverseTcpAsync](Pro/Modbus/ModbusTransportConsoleApp/ModbusTransportExamples.cs) |
| [Pro/Modbus/ModbusTransportConsoleApp](Pro/Modbus/ModbusTransportConsoleApp) | `modbus` | [RunMemoryTcpAsync](Pro/Modbus/ModbusTransportConsoleApp/ModbusTransportExamples.cs) |
| [Pro/Modbus/ModbusTransportConsoleApp](Pro/Modbus/ModbusTransportConsoleApp) | `modbustransport-3` | [RunMemoryRtuAsync](Pro/Modbus/ModbusTransportConsoleApp/ModbusTransportExamples.cs) |
| [Pro/Mqtt/MqttAspNetCoreTransportConsoleApp](Pro/Mqtt/MqttAspNetCoreTransportConsoleApp) | `mqttaspnetcore-1` | [RunServerAsync](Pro/Mqtt/MqttAspNetCoreTransportConsoleApp/MqttAspNetCoreExamples.cs) |
| [Pro/Mqtt/MqttAspNetCoreTransportConsoleApp](Pro/Mqtt/MqttAspNetCoreTransportConsoleApp) | `mqtt-host` | [RunSmokeTestAsync](Pro/Mqtt/MqttAspNetCoreTransportConsoleApp/MqttAspNetCoreExamples.cs) |
| [Pro/Mqtt/MqttTransportConsoleApp](Pro/Mqtt/MqttTransportConsoleApp) | `mqtt` | [TestMqttTransportAsync](Pro/Mqtt/MqttTransportConsoleApp/MqttExamples.cs) |
| [Pro/Mqtt/MqttTransportConsoleApp](Pro/Mqtt/MqttTransportConsoleApp) | `mqtt-2` | [RunServerManagementAsync](Pro/Mqtt/MqttTransportConsoleApp/MqttExamples.cs) |
| [Pro/NamedPipe/NamedPipeTransportConsoleApp](Pro/NamedPipe/NamedPipeTransportConsoleApp) | `named-pipe` | [RunNamedPipeAsync](Pro/NamedPipe/NamedPipeTransportConsoleApp/PipelineTransportExamples.cs) |
| [Pro/NamedPipe/NamedPipeTransportConsoleApp](Pro/NamedPipe/NamedPipeTransportConsoleApp) | `pipelinetransport-11` | [RunEventNamedPipeAsync](Pro/NamedPipe/NamedPipeTransportConsoleApp/PipelineTransportExamples.cs) |
| [Pro/OpcUa/OpcUaConsoleApp](Pro/OpcUa/OpcUaConsoleApp) | `opcua` | [RunQuickStartAsync](Pro/OpcUa/OpcUaConsoleApp/OpcUaExamples.cs) |
| [Pro/OpcUa/OpcUaConsoleApp](Pro/OpcUa/OpcUaConsoleApp) | `opcua-readwrite` | [RunClientDiscoveryAndReadWriteAsync](Pro/OpcUa/OpcUaConsoleApp/OpcUaExamples.cs) |
| [Pro/OpcUa/OpcUaConsoleApp](Pro/OpcUa/OpcUaConsoleApp) | `opcua-browse` | [RunClientBrowseAndCallAsync](Pro/OpcUa/OpcUaConsoleApp/OpcUaExamples.cs) |
| [Pro/OpcUa/OpcUaConsoleApp](Pro/OpcUa/OpcUaConsoleApp) | `opcua-sub` | [RunSubscriptionCallbackAsync](Pro/OpcUa/OpcUaConsoleApp/OpcUaExamples.cs) |
| [Pro/OpcUa/OpcUaConsoleApp](Pro/OpcUa/OpcUaConsoleApp) | `opcua-stream` | [RunSubscriptionStreamAsync](Pro/OpcUa/OpcUaConsoleApp/OpcUaExamples.cs) |
| [Pro/OpcUa/OpcUaConsoleApp](Pro/OpcUa/OpcUaConsoleApp) | `opcua-reconnect` | [RunSubscriptionReconnectAsync](Pro/OpcUa/OpcUaConsoleApp/OpcUaExamples.cs) |
| [Pro/OpcUa/OpcUaConsoleApp](Pro/OpcUa/OpcUaConsoleApp) | `opcua-server` | [RunServerAddressSpaceAsync](Pro/OpcUa/OpcUaConsoleApp/OpcUaExamples.cs) |
| [Pro/OpcUa/OpcUaConsoleApp](Pro/OpcUa/OpcUaConsoleApp) | `opcua-memory` | [RunMemoryTransportAsync](Pro/OpcUa/OpcUaConsoleApp/OpcUaExamples.cs) |
| [Pro/OpcUa/OpcUaConsoleApp](Pro/OpcUa/OpcUaConsoleApp) | `opcua-secure` | [RunSecureUserNameAsync](Pro/OpcUa/OpcUaConsoleApp/OpcUaExamples.cs) |
| [Pro/OpcUa/OpcUaConsoleApp](Pro/OpcUa/OpcUaConsoleApp) | `opcua-cert-auth` | [RunSecureCertificateAsync](Pro/OpcUa/OpcUaConsoleApp/OpcUaExamples.cs) |
| [Pro/PlcBridges/PlcBridgesProConsoleApp](Pro/PlcBridges/PlcBridgesProConsoleApp) | `plc-bridge` | [RunPlcBridgeAsync](Pro/PlcBridges/PlcBridgesProConsoleApp/AdditionalExamples.cs) |
| [Pro/Quic/QuicTransportConsoleApp](Pro/Quic/QuicTransportConsoleApp) | `quic` | [RunTransportAsync](Pro/Quic/QuicTransportConsoleApp/QuicExamples.cs) |
| [Pro/Quic/QuicTransportConsoleApp](Pro/Quic/QuicTransportConsoleApp) | `quic-connection` | [RunManualConnectionAsync](Pro/Quic/QuicTransportConsoleApp/QuicExamples.cs) |
| [Pro/Quic/QuicTransportConsoleApp](Pro/Quic/QuicTransportConsoleApp) | `quic-native-streams` | [RunNativeMultiStreamAsync](Pro/Quic/QuicTransportConsoleApp/QuicExamples.cs) |
| [Pro/Quic/QuicTransportConsoleApp](Pro/Quic/QuicTransportConsoleApp) | `quic-stream-abort` | [RunNativeStreamAbortAsync](Pro/Quic/QuicTransportConsoleApp/QuicExamples.cs) |
| [Pro/Quic/QuicTransportConsoleApp](Pro/Quic/QuicTransportConsoleApp) | `quic-datagram` | [RunNativeDatagramAsync](Pro/Quic/QuicTransportConsoleApp/QuicExamples.cs) |
| [Pro/Quic/QuicTransportConsoleApp](Pro/Quic/QuicTransportConsoleApp) | `msquic` | [RunMsQuicTransportAsync](Pro/Quic/QuicTransportConsoleApp/QuicExamples.cs) |
| [Pro/Redis/RedisTransportConsoleApp](Pro/Redis/RedisTransportConsoleApp) | `redis` | [RunRedisAsync](Pro/Redis/RedisTransportConsoleApp/ProtocolTransportExamples.cs) |
| [Pro/Rpc/RpcRateLimitingProConsoleApp](Pro/Rpc/RpcRateLimitingProConsoleApp) | `rpc-limit` | [RunRateLimitingAsync](Pro/Rpc/RpcRateLimitingProConsoleApp/AdditionalExamples.cs) |
| [Pro/S7/S7ConsoleApp](Pro/S7/S7ConsoleApp) | `s7-1` | [RunS7ClientAsync](Pro/S7/S7ConsoleApp/S7Examples.cs) |
| [Pro/S7/S7ConsoleApp](Pro/S7/S7ConsoleApp) | `s7` | [RunS7LoopbackAsync](Pro/S7/S7ConsoleApp/S7Examples.cs) |
| [Pro/Scenarios/ChatRoomConsoleApp](Pro/Scenarios/ChatRoomConsoleApp) | `1`（`server`） | [StartServerAsync](Pro/Scenarios/ChatRoomConsoleApp/ChatScenarioRuntime.cs) |
| [Pro/Scenarios/ChatRoomConsoleApp](Pro/Scenarios/ChatRoomConsoleApp) | `2`（`connect`） | [ConnectClientAsync](Pro/Scenarios/ChatRoomConsoleApp/ChatScenarioRuntime.cs) |
| [Pro/Scenarios/ChatRoomConsoleApp](Pro/Scenarios/ChatRoomConsoleApp) | `3`（`send`） | [SendMessageAsync](Pro/Scenarios/ChatRoomConsoleApp/ChatScenarioRuntime.cs) |
| [Pro/Scenarios/ChatRoomConsoleApp](Pro/Scenarios/ChatRoomConsoleApp) | `4`（`members`） | [QueryMembersAsync](Pro/Scenarios/ChatRoomConsoleApp/ChatScenarioRuntime.cs) |
| [Pro/Scenarios/ChatRoomConsoleApp](Pro/Scenarios/ChatRoomConsoleApp) | `5`（`disconnect`） | [DisconnectClientAsync](Pro/Scenarios/ChatRoomConsoleApp/ChatScenarioRuntime.cs) |
| [Pro/Scenarios/ChatRoomConsoleApp](Pro/Scenarios/ChatRoomConsoleApp) | `6`（`stop`） | [StopServerAsync](Pro/Scenarios/ChatRoomConsoleApp/ChatScenarioRuntime.cs) |
| [Pro/Scenarios/ChatRoomConsoleApp](Pro/Scenarios/ChatRoomConsoleApp) | `0`（`exit`） | [Main](Pro/Scenarios/ChatRoomConsoleApp/Program.cs) |
| [Pro/Scenarios/SharedMemoryMqttBusConsoleApp](Pro/Scenarios/SharedMemoryMqttBusConsoleApp) | `1`（`broker`） | [StartBrokerAsync](Pro/Scenarios/SharedMemoryMqttBusConsoleApp/MqttBusRuntime.cs) |
| [Pro/Scenarios/SharedMemoryMqttBusConsoleApp](Pro/Scenarios/SharedMemoryMqttBusConsoleApp) | `2`（`device`） | [StartDeviceAsync](Pro/Scenarios/SharedMemoryMqttBusConsoleApp/MqttBusRuntime.cs) |
| [Pro/Scenarios/SharedMemoryMqttBusConsoleApp](Pro/Scenarios/SharedMemoryMqttBusConsoleApp) | `3`（`monitor`） | [StartMonitorAsync](Pro/Scenarios/SharedMemoryMqttBusConsoleApp/MqttBusRuntime.cs) |
| [Pro/Scenarios/SharedMemoryMqttBusConsoleApp](Pro/Scenarios/SharedMemoryMqttBusConsoleApp) | `4`（`publish`） | [PublishCommandAsync](Pro/Scenarios/SharedMemoryMqttBusConsoleApp/MqttBusRuntime.cs) |
| [Pro/Scenarios/SharedMemoryMqttBusConsoleApp](Pro/Scenarios/SharedMemoryMqttBusConsoleApp) | `5`（`status`） | [ShowStatusAsync](Pro/Scenarios/SharedMemoryMqttBusConsoleApp/MqttBusRuntime.cs) |
| [Pro/Scenarios/SharedMemoryMqttBusConsoleApp](Pro/Scenarios/SharedMemoryMqttBusConsoleApp) | `6`（`stop`） | [StopAllAsync](Pro/Scenarios/SharedMemoryMqttBusConsoleApp/MqttBusRuntime.cs) |
| [Pro/Scenarios/SharedMemoryMqttBusConsoleApp](Pro/Scenarios/SharedMemoryMqttBusConsoleApp) | `0`（`exit`） | [Main](Pro/Scenarios/SharedMemoryMqttBusConsoleApp/Program.cs) |
| [Pro/Scenarios/WorkerPoolConsoleApp](Pro/Scenarios/WorkerPoolConsoleApp) | `1`（`listen`） | [StartServerAsync](Pro/Scenarios/WorkerPoolConsoleApp/WorkerPoolRuntime.cs) |
| [Pro/Scenarios/WorkerPoolConsoleApp](Pro/Scenarios/WorkerPoolConsoleApp) | `2`（`spawn`） | [SpawnWorkersAsync](Pro/Scenarios/WorkerPoolConsoleApp/WorkerPoolRuntime.cs) |
| [Pro/Scenarios/WorkerPoolConsoleApp](Pro/Scenarios/WorkerPoolConsoleApp) | `3`（`submit`） | [SubmitTaskAsync](Pro/Scenarios/WorkerPoolConsoleApp/WorkerPoolRuntime.cs) |
| [Pro/Scenarios/WorkerPoolConsoleApp](Pro/Scenarios/WorkerPoolConsoleApp) | `4`（`status`） | [ShowStatusAsync](Pro/Scenarios/WorkerPoolConsoleApp/WorkerPoolRuntime.cs) |
| [Pro/Scenarios/WorkerPoolConsoleApp](Pro/Scenarios/WorkerPoolConsoleApp) | `5`（`kill`） | [KillWorkerAsync](Pro/Scenarios/WorkerPoolConsoleApp/WorkerPoolRuntime.cs) |
| [Pro/Scenarios/WorkerPoolConsoleApp](Pro/Scenarios/WorkerPoolConsoleApp) | `6`（`stop`） | [StopAllAsync](Pro/Scenarios/WorkerPoolConsoleApp/WorkerPoolRuntime.cs) |
| [Pro/Scenarios/WorkerPoolConsoleApp](Pro/Scenarios/WorkerPoolConsoleApp) | `0`（`exit`） | [Main](Pro/Scenarios/WorkerPoolConsoleApp/Program.cs) |
| [Pro/Scenarios/DmtpFileSyncConsoleApp](Pro/Scenarios/DmtpFileSyncConsoleApp) | `1`（`server`） | [StartServerAsync](Pro/Scenarios/DmtpFileSyncConsoleApp/FileSyncRuntime.cs) |
| [Pro/Scenarios/DmtpFileSyncConsoleApp](Pro/Scenarios/DmtpFileSyncConsoleApp) | `2`（`connect`） | [ConnectClientAsync](Pro/Scenarios/DmtpFileSyncConsoleApp/FileSyncRuntime.cs) |
| [Pro/Scenarios/DmtpFileSyncConsoleApp](Pro/Scenarios/DmtpFileSyncConsoleApp) | `3`（`upload`） | [UploadAsync](Pro/Scenarios/DmtpFileSyncConsoleApp/FileSyncRuntime.cs) |
| [Pro/Scenarios/DmtpFileSyncConsoleApp](Pro/Scenarios/DmtpFileSyncConsoleApp) | `4`（`download`） | [DownloadAsync](Pro/Scenarios/DmtpFileSyncConsoleApp/FileSyncRuntime.cs) |
| [Pro/Scenarios/DmtpFileSyncConsoleApp](Pro/Scenarios/DmtpFileSyncConsoleApp) | `5`（`resume`） | [ResumeAsync](Pro/Scenarios/DmtpFileSyncConsoleApp/FileSyncRuntime.cs) |
| [Pro/Scenarios/DmtpFileSyncConsoleApp](Pro/Scenarios/DmtpFileSyncConsoleApp) | `6`（`status`） | [ShowStatusAsync](Pro/Scenarios/DmtpFileSyncConsoleApp/FileSyncRuntime.cs) |
| [Pro/Scenarios/DmtpFileSyncConsoleApp](Pro/Scenarios/DmtpFileSyncConsoleApp) | `7`（`stop`） | [StopAsync](Pro/Scenarios/DmtpFileSyncConsoleApp/FileSyncRuntime.cs) |
| [Pro/Scenarios/DmtpFileSyncConsoleApp](Pro/Scenarios/DmtpFileSyncConsoleApp) | `0`（`exit`） | [Main](Pro/Scenarios/DmtpFileSyncConsoleApp/Program.cs) |
| [Pro/Scenarios/DmtpRemoteOpsConsoleApp](Pro/Scenarios/DmtpRemoteOpsConsoleApp) | `1`（`server`） | [StartServerAsync](Pro/Scenarios/DmtpRemoteOpsConsoleApp/RemoteOpsRuntime.cs) |
| [Pro/Scenarios/DmtpRemoteOpsConsoleApp](Pro/Scenarios/DmtpRemoteOpsConsoleApp) | `2`（`connect`） | [ConnectAsync](Pro/Scenarios/DmtpRemoteOpsConsoleApp/RemoteOpsRuntime.cs) |
| [Pro/Scenarios/DmtpRemoteOpsConsoleApp](Pro/Scenarios/DmtpRemoteOpsConsoleApp) | `3`（`browse`） | [BrowseAsync](Pro/Scenarios/DmtpRemoteOpsConsoleApp/RemoteOpsRuntime.cs) |
| [Pro/Scenarios/DmtpRemoteOpsConsoleApp](Pro/Scenarios/DmtpRemoteOpsConsoleApp) | `4`（`info`） | [ShowFileInfoAsync](Pro/Scenarios/DmtpRemoteOpsConsoleApp/RemoteOpsRuntime.cs) |
| [Pro/Scenarios/DmtpRemoteOpsConsoleApp](Pro/Scenarios/DmtpRemoteOpsConsoleApp) | `5`（`mkdir`） | [CreateDirectoryAsync](Pro/Scenarios/DmtpRemoteOpsConsoleApp/RemoteOpsRuntime.cs) |
| [Pro/Scenarios/DmtpRemoteOpsConsoleApp](Pro/Scenarios/DmtpRemoteOpsConsoleApp) | `6`（`copy`） | [CopyFileAsync](Pro/Scenarios/DmtpRemoteOpsConsoleApp/RemoteOpsRuntime.cs) |
| [Pro/Scenarios/DmtpRemoteOpsConsoleApp](Pro/Scenarios/DmtpRemoteOpsConsoleApp) | `7`（`delete`） | [DeleteAsync](Pro/Scenarios/DmtpRemoteOpsConsoleApp/RemoteOpsRuntime.cs) |
| [Pro/Scenarios/DmtpRemoteOpsConsoleApp](Pro/Scenarios/DmtpRemoteOpsConsoleApp) | `8`（`audit`） | [ShowAuditAsync](Pro/Scenarios/DmtpRemoteOpsConsoleApp/RemoteOpsRuntime.cs) |
| [Pro/Scenarios/DmtpRemoteOpsConsoleApp](Pro/Scenarios/DmtpRemoteOpsConsoleApp) | `9`（`status`） | [ShowStatusAsync](Pro/Scenarios/DmtpRemoteOpsConsoleApp/RemoteOpsRuntime.cs) |
| [Pro/Scenarios/DmtpRemoteOpsConsoleApp](Pro/Scenarios/DmtpRemoteOpsConsoleApp) | `10`（`stop`） | [StopAsync](Pro/Scenarios/DmtpRemoteOpsConsoleApp/RemoteOpsRuntime.cs) |
| [Pro/Scenarios/DmtpRemoteOpsConsoleApp](Pro/Scenarios/DmtpRemoteOpsConsoleApp) | `0`（`exit`） | [Main](Pro/Scenarios/DmtpRemoteOpsConsoleApp/Program.cs) |
| [Pro/Scenarios/DmtpRelayConsoleApp](Pro/Scenarios/DmtpRelayConsoleApp) | `1`（`target`） | [StartTargetAsync](Pro/Scenarios/DmtpRelayConsoleApp/RelayRuntime.cs) |
| [Pro/Scenarios/DmtpRelayConsoleApp](Pro/Scenarios/DmtpRelayConsoleApp) | `2`（`relay`） | [StartRelayAsync](Pro/Scenarios/DmtpRelayConsoleApp/RelayRuntime.cs) |
| [Pro/Scenarios/DmtpRelayConsoleApp](Pro/Scenarios/DmtpRelayConsoleApp) | `3`（`register`） | [RegisterAsync](Pro/Scenarios/DmtpRelayConsoleApp/RelayRuntime.cs) |
| [Pro/Scenarios/DmtpRelayConsoleApp](Pro/Scenarios/DmtpRelayConsoleApp) | `4`（`probe`） | [ProbeAsync](Pro/Scenarios/DmtpRelayConsoleApp/RelayRuntime.cs) |
| [Pro/Scenarios/DmtpRelayConsoleApp](Pro/Scenarios/DmtpRelayConsoleApp) | `5`（`status`） | [ShowStatusAsync](Pro/Scenarios/DmtpRelayConsoleApp/RelayRuntime.cs) |
| [Pro/Scenarios/DmtpRelayConsoleApp](Pro/Scenarios/DmtpRelayConsoleApp) | `6`（`unregister`） | [UnregisterAsync](Pro/Scenarios/DmtpRelayConsoleApp/RelayRuntime.cs) |
| [Pro/Scenarios/DmtpRelayConsoleApp](Pro/Scenarios/DmtpRelayConsoleApp) | `7`（`stop`） | [StopAsync](Pro/Scenarios/DmtpRelayConsoleApp/RelayRuntime.cs) |
| [Pro/Scenarios/DmtpRelayConsoleApp](Pro/Scenarios/DmtpRelayConsoleApp) | `0`（`exit`） | [Main](Pro/Scenarios/DmtpRelayConsoleApp/Program.cs) |
| [Pro/Scenarios/ModbusScadaConsoleApp](Pro/Scenarios/ModbusScadaConsoleApp) | `1`（`slave`） | [StartSlaveAsync](Pro/Scenarios/ModbusScadaConsoleApp/ScadaRuntime.cs) |
| [Pro/Scenarios/ModbusScadaConsoleApp](Pro/Scenarios/ModbusScadaConsoleApp) | `2`（`collect`） | [StartCollectAsync](Pro/Scenarios/ModbusScadaConsoleApp/ScadaRuntime.cs) |
| [Pro/Scenarios/ModbusScadaConsoleApp](Pro/Scenarios/ModbusScadaConsoleApp) | `3`（`stop-collect`） | [StopCollectAsync](Pro/Scenarios/ModbusScadaConsoleApp/ScadaRuntime.cs) |
| [Pro/Scenarios/ModbusScadaConsoleApp](Pro/Scenarios/ModbusScadaConsoleApp) | `4`（`report`） | [ShowReportAsync](Pro/Scenarios/ModbusScadaConsoleApp/ScadaRuntime.cs) |
| [Pro/Scenarios/ModbusScadaConsoleApp](Pro/Scenarios/ModbusScadaConsoleApp) | `5`（`alarms`） | [ShowAlarmsAsync](Pro/Scenarios/ModbusScadaConsoleApp/ScadaRuntime.cs) |
| [Pro/Scenarios/ModbusScadaConsoleApp](Pro/Scenarios/ModbusScadaConsoleApp) | `6`（`stop`） | [StopAsync](Pro/Scenarios/ModbusScadaConsoleApp/ScadaRuntime.cs) |
| [Pro/Scenarios/ModbusScadaConsoleApp](Pro/Scenarios/ModbusScadaConsoleApp) | `0`（`exit`） | [Main](Pro/Scenarios/ModbusScadaConsoleApp/Program.cs) |
| [Pro/Scenarios/PlcGatewayConsoleApp](Pro/Scenarios/PlcGatewayConsoleApp) | `1`（`plc`） | [StartPlcAsync](Pro/Scenarios/PlcGatewayConsoleApp/PlcGatewayRuntime.cs) |
| [Pro/Scenarios/PlcGatewayConsoleApp](Pro/Scenarios/PlcGatewayConsoleApp) | `2`（`broker`） | [StartBrokerAsync](Pro/Scenarios/PlcGatewayConsoleApp/PlcGatewayRuntime.cs) |
| [Pro/Scenarios/PlcGatewayConsoleApp](Pro/Scenarios/PlcGatewayConsoleApp) | `3`（`gateway`） | [StartGatewayAsync](Pro/Scenarios/PlcGatewayConsoleApp/PlcGatewayRuntime.cs) |
| [Pro/Scenarios/PlcGatewayConsoleApp](Pro/Scenarios/PlcGatewayConsoleApp) | `4`（`subscribe`） | [StartSubscriberAsync](Pro/Scenarios/PlcGatewayConsoleApp/PlcGatewayRuntime.cs) |
| [Pro/Scenarios/PlcGatewayConsoleApp](Pro/Scenarios/PlcGatewayConsoleApp) | `5`（`status`） | [ShowStatusAsync](Pro/Scenarios/PlcGatewayConsoleApp/PlcGatewayRuntime.cs) |
| [Pro/Scenarios/PlcGatewayConsoleApp](Pro/Scenarios/PlcGatewayConsoleApp) | `6`（`stop`） | [StopAsync](Pro/Scenarios/PlcGatewayConsoleApp/PlcGatewayRuntime.cs) |
| [Pro/Scenarios/PlcGatewayConsoleApp](Pro/Scenarios/PlcGatewayConsoleApp) | `0`（`exit`） | [Main](Pro/Scenarios/PlcGatewayConsoleApp/Program.cs) |
| [Pro/Scenarios/EventBusConsoleApp](Pro/Scenarios/EventBusConsoleApp) | `1`（`server`） | [StartServerAsync](Pro/Scenarios/EventBusConsoleApp/EventBusRuntime.cs) |
| [Pro/Scenarios/EventBusConsoleApp](Pro/Scenarios/EventBusConsoleApp) | `2`（`connect`） | [ConnectAsync](Pro/Scenarios/EventBusConsoleApp/EventBusRuntime.cs) |
| [Pro/Scenarios/EventBusConsoleApp](Pro/Scenarios/EventBusConsoleApp) | `3`（`subscribe`） | [SubscribeAsync](Pro/Scenarios/EventBusConsoleApp/EventBusRuntime.cs) |
| [Pro/Scenarios/EventBusConsoleApp](Pro/Scenarios/EventBusConsoleApp) | `4`（`unsubscribe`） | [UnsubscribeAsync](Pro/Scenarios/EventBusConsoleApp/EventBusRuntime.cs) |
| [Pro/Scenarios/EventBusConsoleApp](Pro/Scenarios/EventBusConsoleApp) | `5`（`publish`） | [PublishEventAsync](Pro/Scenarios/EventBusConsoleApp/EventBusRuntime.cs) |
| [Pro/Scenarios/EventBusConsoleApp](Pro/Scenarios/EventBusConsoleApp) | `6`（`raise`） | [RaiseFromClientAsync](Pro/Scenarios/EventBusConsoleApp/EventBusRuntime.cs) |
| [Pro/Scenarios/EventBusConsoleApp](Pro/Scenarios/EventBusConsoleApp) | `7`（`server-raise`） | [RaiseFromServerAsync](Pro/Scenarios/EventBusConsoleApp/EventBusRuntime.cs) |
| [Pro/Scenarios/EventBusConsoleApp](Pro/Scenarios/EventBusConsoleApp) | `8`（`status`） | [ShowStatusAsync](Pro/Scenarios/EventBusConsoleApp/EventBusRuntime.cs) |
| [Pro/Scenarios/EventBusConsoleApp](Pro/Scenarios/EventBusConsoleApp) | `9`（`stop`） | [StopAsync](Pro/Scenarios/EventBusConsoleApp/EventBusRuntime.cs) |
| [Pro/Scenarios/EventBusConsoleApp](Pro/Scenarios/EventBusConsoleApp) | `0`（`exit`） | [Main](Pro/Scenarios/EventBusConsoleApp/Program.cs) |
| [Pro/Smb/SmbConsoleApp](Pro/Smb/SmbConsoleApp) | `smb` | [RunSmbAsync](Pro/Smb/SmbConsoleApp/AdditionalExamples.cs) |
| [Pro/SocketIo/SocketIoProConsoleApp](Pro/SocketIo/SocketIoProConsoleApp) | `socketio-1` | [StartSocketIoServerAsync](Pro/SocketIo/SocketIoProConsoleApp/SocketIoExamples.cs) |
| [Pro/SocketIo/SocketIoProConsoleApp](Pro/SocketIo/SocketIoProConsoleApp) | `socketio` | [RunSocketIoDemoAsync](Pro/SocketIo/SocketIoProConsoleApp/SocketIoExamples.cs) |
| [Pro/Ssh/SshProConsoleApp](Pro/Ssh/SshProConsoleApp) | `ssh` | [RunSshAsync](Pro/Ssh/SshProConsoleApp/AdditionalExamples.cs) |
| [Pro/Tcp/TcpTransportConsoleApp](Pro/Tcp/TcpTransportConsoleApp) | `tcp` | [RunTcpAsync](Pro/Tcp/TcpTransportConsoleApp/PipelineTransportExamples.cs) |
| [Pro/Tcp/TcpTransportConsoleApp](Pro/Tcp/TcpTransportConsoleApp) | `tls` | [RunSslAsync](Pro/Tcp/TcpTransportConsoleApp/PipelineTransportExamples.cs) |
| [Pro/Tcp/TcpTransportConsoleApp](Pro/Tcp/TcpTransportConsoleApp) | `pipelinetransport-9` | [RunEventTcpAsync](Pro/Tcp/TcpTransportConsoleApp/PipelineTransportExamples.cs) |
| [Pro/Tcp/TcpTransportConsoleApp](Pro/Tcp/TcpTransportConsoleApp) | `pipelinetransport-10` | [RunEventSslAsync](Pro/Tcp/TcpTransportConsoleApp/PipelineTransportExamples.cs) |
| [Pro/Transport/AspNetCoreTransportConsoleApp](Pro/Transport/AspNetCoreTransportConsoleApp) | `websocket` | [RunWebSocketDmtpAsync](Pro/Transport/AspNetCoreTransportConsoleApp/Program.cs) |
| [Pro/Transport/AspNetCoreTransportConsoleApp](Pro/Transport/AspNetCoreTransportConsoleApp) | `http-upgrade` | [RunHttpUpgradeDmtpAsync](Pro/Transport/AspNetCoreTransportConsoleApp/Program.cs) |
| [Pro/Transport/AspNetCoreTransportConsoleApp](Pro/Transport/AspNetCoreTransportConsoleApp) | `ws-http` | [RunHttpOverWebSocketAsync](Pro/Transport/AspNetCoreTransportConsoleApp/Program.cs) |
| [Pro/Transport/AspNetCoreTransportConsoleApp](Pro/Transport/AspNetCoreTransportConsoleApp) | `host` | [RunHostedEndpointsAsync](Pro/Transport/AspNetCoreTransportConsoleApp/Program.cs) |
| [Pro/Transport/PipelineTransportConsoleApp](Pro/Transport/PipelineTransportConsoleApp) | `tcp` | [RunTcpAsync](Pro/Transport/PipelineTransportConsoleApp/Program.cs) |
| [Pro/Transport/PipelineTransportConsoleApp](Pro/Transport/PipelineTransportConsoleApp) | `udp` | [RunUdpAsync](Pro/Transport/PipelineTransportConsoleApp/Program.cs) |
| [Pro/Transport/PipelineTransportConsoleApp](Pro/Transport/PipelineTransportConsoleApp) | `kcp` | [RunEchoAsync](Pro/Transport/PipelineTransportConsoleApp/KcpTransportExamples.cs) |
| [Pro/Transport/PipelineTransportConsoleApp](Pro/Transport/PipelineTransportConsoleApp) | `kcp-drain` | [RunDrainAsync](Pro/Transport/PipelineTransportConsoleApp/KcpTransportExamples.cs) |
| [Pro/Transport/PipelineTransportConsoleApp](Pro/Transport/PipelineTransportConsoleApp) | `dmtp` | [RunDmtpAsync](Pro/Transport/PipelineTransportConsoleApp/Program.cs) |
| [Pro/Transport/PipelineTransportConsoleApp](Pro/Transport/PipelineTransportConsoleApp) | `http` | [RunHttpAsync](Pro/Transport/PipelineTransportConsoleApp/Program.cs) |
| [Pro/Transport/PipelineTransportConsoleApp](Pro/Transport/PipelineTransportConsoleApp) | `mqtt` | [RunMqttAsync](Pro/Transport/PipelineTransportConsoleApp/Program.cs) |
| [Pro/Transport/PipelineTransportConsoleApp](Pro/Transport/PipelineTransportConsoleApp) | `modbus` | [RunModbusMbapAsync](Pro/Transport/PipelineTransportConsoleApp/Program.cs) |
| [Pro/Transport/PipelineTransportConsoleApp](Pro/Transport/PipelineTransportConsoleApp) | `rtu` | [RunModbusRtuAsync](Pro/Transport/PipelineTransportConsoleApp/Program.cs) |
| [Pro/Transport/PipelineTransportConsoleApp](Pro/Transport/PipelineTransportConsoleApp) | `http-server` | [RunHttpServerAsync](Pro/Transport/PipelineTransportConsoleApp/NewTypeExamples.cs) |
| [Pro/Transport/PipelineTransportConsoleApp](Pro/Transport/PipelineTransportConsoleApp) | `http-tcp` | [RunHttpTcpAsync](Pro/Transport/PipelineTransportConsoleApp/NewTypeExamples.cs) |
| [Pro/Transport/PipelineTransportConsoleApp](Pro/Transport/PipelineTransportConsoleApp) | `dmtp-rpc` | [RunDmtpRpcAsync](Pro/Transport/PipelineTransportConsoleApp/NewTypeExamples.cs) |
| [Pro/Transport/PipelineTransportConsoleApp](Pro/Transport/PipelineTransportConsoleApp) | `pipeline-session` | [RunPipelineEventAsync](Pro/Transport/PipelineTransportConsoleApp/NewTypeExamples.cs) |
| [Pro/Transport/PipelineTransportConsoleApp](Pro/Transport/PipelineTransportConsoleApp) | `connection` | [RunConnectionAsync](Pro/Transport/PipelineTransportConsoleApp/NewTypeExamples.cs) |
| [Pro/Transport/PipelineTransportConsoleApp](Pro/Transport/PipelineTransportConsoleApp) | `tls` | [RunTlsAsync](Pro/Transport/PipelineTransportConsoleApp/TransportCarrierExamples.cs) |
| [Pro/Transport/PipelineTransportConsoleApp](Pro/Transport/PipelineTransportConsoleApp) | `named-pipe` | [RunNamedPipeAsync](Pro/Transport/PipelineTransportConsoleApp/TransportCarrierExamples.cs) |
| [Pro/Transport/PipelineTransportConsoleApp](Pro/Transport/PipelineTransportConsoleApp) | `shared-memory` | [RunSharedMemoryAsync](Pro/Transport/PipelineTransportConsoleApp/TransportCarrierExamples.cs) |
| [Pro/Transport/PipelineTransportConsoleApp](Pro/Transport/PipelineTransportConsoleApp) | `serial-client` | [RunClientAsync](Pro/Transport/PipelineTransportConsoleApp/SerialTransportExamples.cs) |
| [Pro/Transport/PipelineTransportConsoleApp](Pro/Transport/PipelineTransportConsoleApp) | `serial-listener` | [RunListenerAsync](Pro/Transport/PipelineTransportConsoleApp/SerialTransportExamples.cs) |
| [Pro/Udp/UdpTransportConsoleApp](Pro/Udp/UdpTransportConsoleApp) | `udp` | [RunUdpAsync](Pro/Udp/UdpTransportConsoleApp/PipelineTransportExamples.cs) |
| [Pro/Udp/UdpTransportConsoleApp](Pro/Udp/UdpTransportConsoleApp) | `pipelinetransport-3` | [RunEventUdpAsync](Pro/Udp/UdpTransportConsoleApp/PipelineTransportExamples.cs) |
| [Pro/WebSocket/WebSocketTransportConsoleApp](Pro/WebSocket/WebSocketTransportConsoleApp) | `websocket` | [RunAutomaticReceiveAsync](Pro/WebSocket/WebSocketTransportConsoleApp/WebSocketTransportExamples.cs) |
| [Pro/WebSocket/WebSocketTransportConsoleApp](Pro/WebSocket/WebSocketTransportConsoleApp) | `websockettransport-2` | [RunManualReceiveAsync](Pro/WebSocket/WebSocketTransportConsoleApp/WebSocketTransportExamples.cs) |
| [Pro/XmlRpc/XmlRpcTransportConsoleApp](Pro/XmlRpc/XmlRpcTransportConsoleApp) | `xml-rpc` | [RunXmlRpcAsync](Pro/XmlRpc/XmlRpcTransportConsoleApp/ProtocolTransportExamples.cs) |

## 运行条件

项目 README 说明各模块及命令。首次构建生成项目自己的 TouchSocketPro.props；Release 编译和未附加调试器的运行需要有效许可证。个人授权应用名为对应项目名称，真实密钥仅在本机填写。已验证编译，当前本机独立 Pro 运行因缺少许可证被拒绝。

设备协议的内存/回环样例不证明实际硬件互通。串口需设置 PRO_EXAMPLE_SERIAL_PORT；S7 的真实设备命令需填写已授权设备地址；TLS 现场生成短期证书并固定校验。临时文件仅清理本次创建的内容。