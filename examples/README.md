# 示例目录

先选择分发方式，再进入对应协议分类：

```text
examples/
├─ OpenSource/
│  ├─ Tcp/TcpConsoleApp/
│  ├─ Dmtp/DmtpRpcClientConsoleApp/
│  └─ Mcp/McpServerConsoleApp/
├─ Pro/
│  ├─ Tcp/TcpTransportConsoleApp/
│  ├─ Dmtp/DmtpTransportConsoleApp/
│  └─ Mcp/McpTransportConsoleApp/
├─ Examples-All.slnx
├─ Directory.Build.props
└─ Directory.Packages.props
```

- [OpenSource](./OpenSource)：引用 `TouchSocket.*` 开源组件 DLL，不需要许可证。
- [Pro](./Pro)：引用 `TouchSocketPro` 源码包，或通过公共通信项目共享 Pro 类型。
- [Pro 通用传输与协议示例目录](./README.Pro.md)：按协议列出独立项目、服务器和客户端命令。

归类只看示例是否真正用到 Pro 专属能力，而不是文件夹历史或项目名。Pro 专属能力包括通用传输（`TransportServerBase`、`*TransportConnector`、`*TransportServer`、`*TransportClient`）、DMTP 中继/远程访问/远程流/路由包/像素流/事件总线/消息队列/多线程文件传输/客户端工厂与命名管道 DMTP、Modbus 从站与对象、PLC Bridge、S7、SMB、SSH、SocketIO 服务端、Core EE 授权，以及多项目共享通信类型（Pro 以源码生成到消费程序集，类型归属只在 Pro 存在）。

只用到开源 API 的示例一律放在 `examples/OpenSource`：例如 TCP/UDP/命名管道基础通信、DMTP 基础通信与反向 RPC、RpcStream、序列化选择器、WebApi、MqttRpc、Semi、串口、Hosting、NatService、Unity3d、Consul 集群和博客示例。开源示例不需要许可证，也不需要 `TouchSocketPro.props`。

从文档仓库根目录构建当前有效的全部示例：

```powershell
dotnet build examples/Examples-All.slnx -c Debug
node examples/OpenSource/GettingStarted/verify.cjs
dotnet run --project examples/OpenSource/Mcp/McpServerConsoleApp -c Debug --no-build -- self-test
```

Pro TCP 和 DMTP 的独立角色（分别开终端，先运行服务器）：

```powershell
dotnet run --project examples/Pro/Tcp/TcpTransportConsoleApp -c Debug --no-build -- server
dotnet run --project examples/Pro/Tcp/TcpTransportConsoleApp -c Debug --no-build -- client
dotnet run --project examples/Pro/Dmtp/DmtpTransportConsoleApp -c Debug --no-build -- server
dotnet run --project examples/Pro/Dmtp/DmtpTransportConsoleApp -c Debug --no-build -- client
```

Pro 的 Release 编译及未附加调试器的运行需要有效许可证，按各项目 README 在本机配置。`Examples-All.slnx` 覆盖 `OpenSource` 与 `Pro` 下的全部示例工程，统一使用 `Directory.Packages.props` 中的同一 TouchSocket 版本；未纳入解决方案的历史工程已删除。
