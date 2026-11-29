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
/// Socket.IO 会话，提供事件发送和确认响应能力。
/// </summary>
public interface ISocketIoSession : IClient, IOnlineClient, IClosableClient, IIdClient
{
    /// <summary>
    /// 发送指定数据包的 Ack 确认响应。
    /// </summary>
    Task AckAsync(int packetId, object[] data, CancellationToken cancellationToken = default);
    /// <summary>
    /// 发送 Socket.IO 事件。
    /// </summary>
    Task EmitAsync(string eventName, object[] data, CancellationToken cancellationToken = default);
    /// <summary>
    /// 发送 Socket.IO 事件并等待对端 Ack 响应。
    /// </summary>
    Task<ISocketIoResponse> EmitWithAckAsync(string eventName, object[] data, CancellationToken token);
}