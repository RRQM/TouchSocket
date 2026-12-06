# 公共基础自动验证

版本来自 `examples/Directory.Packages.props`，目标 net10.0。使用开源二进制包，不需要许可证或外部设备；网络场景只监听本机随机端口。

从仓库根目录执行：

```powershell
dotnet build examples/Examples-All.slnx -c Debug
node examples/OpenSource/Core/FoundationsConsoleApp/verify.cjs
```

也可直接 `dotnet run --project examples/OpenSource/Core/FoundationsConsoleApp -c Debug`。成功输出 11 组 PASS 和 B2_ALL_PASS，失败返回非零；Node 入口再检查全部标志、进程退出和 45 秒总预算。每个网络场景使用取消预算，finally 停止服务，using 释放客户端与内存，文件场景删除临时文件。

| 场景 | 断言 |
| --- | --- |
| 内存 | Big 端序、扩容、Hold 开关、复制后独立、固定 writer 越界 |
| 序列化 | FastBinary null/大文本、生成包和显式字段手动包往返 |
| DI/日志 | scope 复用/隔离/释放、根 scope 验证、外部 provider 归属、级别和字段 |
| 插件 | 顺序、中断、移除、异常、管理器 scope 释放 |
| 适配器 | 工具分段、每个切点、连续两包、独立解析剩余字节、大小限制、唯一拥有者 |
| 缓存恢复 | 超时后旧半包丢弃，下一条消息可解析 |
| 请求匹配 | 筛选回应、未匹配上报、筛选异常 |
| 请求结束 | 超时、主动取消、并发请求串行结果、对端断线 |
| RPC | 服务注册、显式调用键、原始调用与生成代理均返回 30 |
| 文件 | 独立流位置、最后释放后独占打开 |
| 工具 | 消息注销、依赖属性默认/赋值、动态方法、控制台命令 |

文档按中文 region 引用真实代码；每个方法可通过 Main 完整初始化并结束。这里验证普通 .NET 执行，不覆盖 NativeAOT、Unity、性能、全部自定义格式、PLC/串口设备或第三方协议互通。Pro 多项目编译样例在相邻 `SharedProTypes` 目录，授权边界单独记录。
