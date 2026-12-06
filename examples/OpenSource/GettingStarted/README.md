# 5.0 入门与样板示例

从仓库根目录执行，目标框架为 .NET 10；版本统一来自 `examples/Directory.Packages.props`。

```powershell
dotnet build examples/Examples-All.slnx -c Debug
node examples/OpenSource/GettingStarted/verify.cjs
```

自动验证覆盖：TCP UTF-8 回显、端口冲突、连接拒绝、关闭后端口释放、HTTP 200 正文与默认 404、开源 Modbus 主站 FC6 写入与 FC3 读取。

| 工程 | 分发方式 | 运行 |
| --- | --- | --- |
| FirstMessageServer | 开源 TouchSocket | 参数为端口，默认 7789；按 Enter 停止，5 分钟超时 |
| FirstMessageClient | 开源 TouchSocket | 参数为端口，收到正确回显后自动退出，10 秒超时 |
| HttpQuickStart | 开源 TouchSocket.Http | 参数为端口；`--verify` 自动检查 200/404 并结束 |
| ModbusMasterQuickStart | 开源 TouchSocket.Modbus | 连接指定端口，默认 15020；校验寄存器后退出 |
| ModbusQuickStart | Pro，TSP_MODBUS | 在 C# 内启动框架主从站，15 秒超时；本机填写自己的许可证 |

`modbus-fixture.cjs` 是本机回环用的最小模拟器，只实现站号 1、保持寄存器地址 0 的 FC6/FC3。它用于独立验证主站的 TCP 报文和数值，不是完整 Modbus 从站或真实设备互通证明。

```powershell
node examples/OpenSource/GettingStarted/modbus-fixture.cjs 15020
# 在另一个终端：
dotnet run --project examples/OpenSource/GettingStarted/ModbusMasterQuickStart -c Debug -- 15020
```

Pro 示例按 Debug 编译。当前包仅在 DEBUG 且实际附加调试器时提供运行豁免；普通终端及 Release 发布需要有效授权。示例中不提供真实许可证，不使用旧运行时试用 API。自动脚本不把授权失败当作 Pro 主从站通信通过。

详细操作见 handbook 的第一次通信、TCP/HTTP/Modbus 快速开始与 Pro 安装页面。
