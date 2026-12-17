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

namespace TouchSocket.Sockets;

/// <summary>创建双向连接。连接交给调用方管理，连接器可以重复使用。</summary>
public interface ITransportConnector
{
    /// <summary>根据连接器自身的配置创建新连接。失败或取消时释放尚未交付的资源。</summary>
    Task<TransportConnection> ConnectAsync(CancellationToken cancellationToken = default);
}
