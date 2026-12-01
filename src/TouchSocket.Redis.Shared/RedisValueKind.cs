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

namespace TouchSocket.Redis;

/// <summary>
/// RESP 值类型。
/// </summary>
public enum RedisValueKind
{
    /// <summary>
    /// 空批量字符串或空数组。
    /// </summary>
    Null,

    /// <summary>
    /// 简单字符串，例如：+OK。
    /// </summary>
    SimpleString,

    /// <summary>
    /// 错误，例如：-ERR。
    /// </summary>
    Error,

    /// <summary>
    /// 整数，例如：:1。
    /// </summary>
    Integer,

    /// <summary>
    /// 批量字符串，例如：$3\r\nGET。
    /// </summary>
    BulkString,

    /// <summary>
    /// 数组，例如：*2。
    /// </summary>
    Array
}
