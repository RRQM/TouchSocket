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
/// Engine.IO 数据包类型。
/// </summary>
public enum EngineIoMessageType
{
    /// <summary>
    /// 握手及会话参数。
    /// </summary>
    Open = 0,
    /// <summary>
    /// 关闭连接。
    /// </summary>
    Close = 1,
    /// <summary>
    /// 心跳请求。
    /// </summary>
    Ping = 2,
    /// <summary>
    /// 心跳响应。
    /// </summary>
    Pong = 3,
    /// <summary>
    /// 应用消息。
    /// </summary>
    Message = 4,
    /// <summary>
    /// 传输升级完成。
    /// </summary>
    Upgrade = 5,
    /// <summary>
    /// 空操作，用于结束待处理轮询。
    /// </summary>
    Noop = 6
}