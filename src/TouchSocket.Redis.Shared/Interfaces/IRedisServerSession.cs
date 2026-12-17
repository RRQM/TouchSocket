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

namespace TouchSocket.Redis;
/// <summary>Redis 命令处理器使用的会话状态。</summary>
public interface IRedisServerSession : IRedisSession
{
    /// <summary>是否已通过 AUTH 认证。</summary>
    bool IsAuthenticated { get; set; }

    /// <summary>当前会话选择的逻辑数据库索引。</summary>
    int DatabaseIndex { get; set; }

    /// <summary>当前会话的唯一客户端编号。</summary>
    long ClientId { get; }

    /// <summary>当前会话通过 CLIENT SETNAME 设置的名称。</summary>
    string ClientName { get; set; }

    /// <summary>当前会话通过 CLIENT SETINFO 设置的客户端库名称。</summary>
    string ClientLibName { get; set; }

    /// <summary>当前会话通过 CLIENT SETINFO 设置的客户端库版本。</summary>
    string ClientLibVersion { get; set; }
}
