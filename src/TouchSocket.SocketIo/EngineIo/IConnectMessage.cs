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
/// Engine.IO 握手响应参数。
/// </summary>
public interface IConnectMessage
{
    /// <summary>
    /// 服务端分配的会话标识。
    /// </summary>
    string Sid { get; set; }
    /// <summary>
    /// 服务端支持的传输升级方式。
    /// </summary>
    IEnumerable<string> Upgrades { get; set; }
    /// <summary>
    /// 心跳发送间隔，单位为毫秒。
    /// </summary>
    long PingInterval { get; set; }
    /// <summary>
    /// 心跳响应超时时间，单位为毫秒。
    /// </summary>
    long PingTimeout { get; set; }
    /// <summary>
    /// 轮询单次负载的最大字节数。
    /// </summary>
    int MaxPayload { get; set; }
}