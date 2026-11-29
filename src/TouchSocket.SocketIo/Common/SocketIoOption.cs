//------------------------------------------------------------------------------
//  此代码版权（除特别声明或在XREF结尾的命名空间的代码）归作者本人若汝棋茗所有
//  源代码使用协议遵循本仓库的开源协议及附加协议，若本仓库没有设置，则按MIT开源协议授权
//  CSDN博客：https://blog.csdn.net/qq_40374647
//  哔哩哔哩视频：https://space.bilibili.com/94253567
//  Gitee源代码仓库：https://gitee.com/RRQM_Home
//  Github源代码仓库：https://github.com/RRQM
//  API首页：https://touchsocket.net/
//  交流QQ群：234762506
//  感谢您的下载和使用
//------------------------------------------------------------------------------

namespace TouchSocket.SocketIo;

/// <summary>
/// Socket.IO 客户端连接选项。
/// </summary>
public class SocketIoOption
{
    /// <summary>
    /// 消息序列化器。自定义 DTO 可通过 <see cref="SystemTextJsonSerializer"/> 注册源生成元数据。
    /// </summary>
    public ISocketIoSerializer Serializer { get; set; } = new SystemTextJsonSerializer();

    /// <summary>
    /// 是否自动从轮询升级至 WebSocket，默认为 true。
    /// </summary>
    public bool AutoUpgrade { get; set; } = true;
    /// <summary>
    /// Engine.IO 协议版本，默认为 V4。
    /// </summary>
    public EngineIoVersion EIO { get; set; } = EngineIoVersion.V4;
    /// <summary>
    /// 连接的 Socket.IO 命名空间；空值表示默认命名空间。
    /// </summary>
    public string Namespace { get; set; }
    /// <summary>
    /// 握手请求携带的查询参数。
    /// </summary>
    public IEnumerable<KeyValuePair<string, string>> Query { get; set; }
    /// <summary>
    /// 初始传输方式，默认为 HTTP 轮询。
    /// </summary>
    public EngineIoTransportType Transport { get; set; } = EngineIoTransportType.Polling;
}
