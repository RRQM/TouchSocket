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
/// Socket.IO 数据包类型。
/// </summary>
public enum SocketIoMessageType
{
    /// <summary>
    /// 连接命名空间。
    /// </summary>
    Connected = 0,
    /// <summary>
    /// 断开命名空间。
    /// </summary>
    Disconnected,
    /// <summary>
    /// 普通事件。
    /// </summary>
    Event,
    /// <summary>
    /// 普通确认响应。
    /// </summary>
    Ack,
    /// <summary>
    /// 连接错误。
    /// </summary>
    Error,
    /// <summary>
    /// 包含二进制附件的事件。
    /// </summary>
    Binary,
    /// <summary>
    /// 包含二进制附件的确认响应。
    /// </summary>
    BinaryAck,
}