# 开源版示例

在本目录下按 TCP、UDP、DMTP、MCP、MQTT 等分类选择工程；这些项目引用 `TouchSocket.*` 开源组件 DLL，不需要许可证，也不生成 `TouchSocketPro.props`。

从仓库根目录构建或运行：

```powershell
dotnet build examples/Examples-All.slnx -c Debug
node examples/OpenSource/GettingStarted/verify.cjs
dotnet run --project examples/OpenSource/Mcp/McpServerConsoleApp -c Debug --no-build -- self-test
```

[Pro 示例](../Pro) 只保留真正使用 Pro 专属能力的工程：通用传输、DMTP 中继/远程访问/远程流/路由包/像素流/事件总线、Modbus 从站、PLC Bridge、S7、SMB、SSH、SocketIO 服务端与多项目共享类型。其余示例都在本目录。[目录说明](../README.md) 介绍两者的归类标准。未纳入 `Examples-All.slnx` 的历史项目仍保持原验证范围。
