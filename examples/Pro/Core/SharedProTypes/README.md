# Pro 多项目共享类型

Host → Business → Communication。三个项目均加入 `examples/Examples-All.slnx`。

- Communication 是公共通信类型的唯一生成归属，启用 DMTP 与 WebAPI。
- Business 用 TSP_DISABLED 关闭重复通信实现，继续生成自己的 DocumentMultiply RPC 代理。
- Host 通过传递项目引用使用同一个 TcpClient。入口程序集名固定为 SharedProTypesHost。

当前 `.310` 的代理模板还引用 WebAPI 命名空间，因此本例显式启用 TSP_WEBAPI；该依赖通过编译诊断核对。

执行 `dotnet build examples/Examples-All.slnx -c Debug`。Business 能编译通过，即说明 `DocumentMultiplyAsync` 代理由 Business 自己生成（Communication 只生成通信实现，该方法由 `[GeneratorRpcProxy]` 产出，缺失就会编译失败）；Host 的 `BusinessClient.CreateClient()` 能赋给 `TcpClient`，说明通信类型来自 Communication。配置有效授权后可运行 Host，它会打印 `TcpClient` 所属程序集与 `SHARED_TYPES_PASS`；未配置授权时编译期许可证检查会终止进程，以编译结果为准。生成源码不落盘，也不开启 `EmitCompilerGeneratedFiles`。

许可证故意留空，按自己的授权填写两个直接 Pro 消费项目的 TouchSocketPro.props，应用名保持一致。Debug 构建可能提示 TSP0009；没有有效授权时，不将终端运行、Release 发布和 Pro RPC 互通标为通过。入口只检查类型归属，CallAsync 提供下游代理编译检查，不代表已远程执行。
