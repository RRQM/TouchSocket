# Pro 示例

在本目录下按 TCP、DMTP、MCP、MQTT 等分类选择工程。项目引用统一 `TouchSocketPro` 源码包，或通过公共通信项目共享 Pro 类型；模块、外部依赖和授权按对应工程 README 配置。

这里只保留真正使用 Pro 专属能力的示例：通用传输、DMTP 中继/远程访问/远程流/路由包/像素流/事件总线、Modbus 从站与对象、PLC Bridge、S7、SMB、SSH、SocketIO 服务端，以及多项目共享通信类型。只用开源 API 的示例已归入 [开源示例](../OpenSource)。

TCP 与 DMTP 分别提供独立的服务器、客户端入口；先在一个终端运行 `server`，再在另一个终端运行 `client`：

```powershell
dotnet build examples/Examples-All.slnx -c Debug
dotnet run --project examples/Pro/Tcp/TcpTransportConsoleApp -c Debug --no-build -- server
dotnet run --project examples/Pro/Tcp/TcpTransportConsoleApp -c Debug --no-build -- client
dotnet run --project examples/Pro/Dmtp/DmtpTransportConsoleApp -c Debug --no-build -- server
dotnet run --project examples/Pro/Dmtp/DmtpTransportConsoleApp -c Debug --no-build -- client
```

[通用传输与协议示例索引](../README.Pro.md) 列出各分类独立项目和命令；[开源示例](../OpenSource) 使用另一套分发引用。Release 编译及未附加调试器的 Pro 运行需要有效许可证，不能将 Debug 编译通过视为已完成授权通信验证。
