// ------------------------------------------------------------------------------
// 此代码版权（除特别声明或在XREF结尾的命名空间的代码）归作者本人若汝棋茗所有
// 源代码使用协议遵循本仓库的开源协议及附加协议，若本仓库没有设置，则按MIT开源协议授权
// CSDN博客：https://blog.csdn.net/qq_40374647
// 哔哩哔哩视频：https://space.bilibili.com/94253567
// Gitee源代码仓库：https://gitee.com/RRQM_Home
// Github源代码仓库：https://github.com/RRQM
// API首页：https://touchsocket.net/
// 交流QQ群：234762506
// 感谢您的下载和使用
// ------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace TouchSocket.Sockets;

/// <summary>通过属性配置的通用传输服务端，提供生命周期、依赖和连接管理能力。</summary>
public interface ITransportServer : IServiceBase, IServiceProviderObject, ILoggerObject, IDisposableObject, IAsyncDisposable
{
    /// <summary>服务端使用的应用协议。</summary>
    Protocol Protocol { get; }
    /// <summary>本地依赖注册；可在构造时指定集合，初始化后只读。与外部服务提供器互斥。</summary>
    IServiceCollection Services { get; init; }
    /// <summary>启动时使用的监听器；停止并完成清理后可替换。已启动的监听器由服务端释放。</summary>
    ITransportListener TransportListener { get; set; }
    /// <summary>当前接受的连接数，包含正在握手或关闭的连接。</summary>
    int Count { get; }
    /// <summary>获取已登记的连接 ID；快照在开始枚举时取得。</summary>
    IEnumerable<string> GetIds();
    /// <summary>判断指定 ID 是否已登记；空 ID 返回 false，不等同于连接在线。</summary>
    bool ClientExists(string id);
    /// <summary>委托协议会话修改连接 ID；源和目标相同时直接完成。</summary>
    /// <exception cref="ClientNotFindException">源 ID 对应的会话不存在。</exception>
    Task ResetIdAsync(string sourceId, string targetId, CancellationToken cancellationToken = default);
    /// <summary>关闭指定连接并保留监听；连接不存在时返回失败结果。</summary>
    Task<Result> CloseClientAsync(string id, string message, CancellationToken cancellationToken = default);
}

/// <summary>具有特定协议会话类型的通用传输服务端。</summary>
/// <typeparam name="TSession">协议会话类型。</typeparam>
public interface ITransportServer<TSession> : ITransportServer where TSession : class, IClosableClient, IIdClient
{
    /// <summary>连接的只读实时视图；每次枚举读取当前连接快照。</summary>
    IClientCollection<TSession> Clients { get; }
    /// <summary>按当前 ID 查找协议会话。</summary>
    /// <exception cref="ArgumentNullException">ID 为 null。</exception>
    bool TryGetClient(string id, out TSession client);
}
