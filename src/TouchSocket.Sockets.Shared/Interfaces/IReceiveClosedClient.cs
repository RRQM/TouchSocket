// ------------------------------------------------------------------------------
// 此代码版权（除特别声明或在XREF结尾的命名空间的代码）归作者本人若汝棋茗所有
// 源代码使用协议遵循本仓库的开源协议及附加协议，若本仓库没有设置，则按MIT开源协议授权
// ------------------------------------------------------------------------------

namespace TouchSocket.Sockets;

/// <summary>提供当前连接的底层接收结束令牌。</summary>
public interface IReceiveClosedClient : IClosableClient
{
    /// <summary>获取底层接收循环退出时取消的令牌。尚未连接或传输未提供通知时返回 <see cref="CancellationToken.None"/>。</summary>
    /// <remarks>
    /// TCP 收到 FIN 后仍可发送，已读入的缓冲数据也可能还未交付。接收管道存在背压时，继续消费数据才能让底层读到 FIN。
    /// 连接关闭后仍可使用已取得的令牌。重连后重新获取令牌可观察新的连接。
    /// 等待整个连接关闭时使用 <see cref="IClosableClient.ClosedToken"/>。
    /// </remarks>
    CancellationToken ReceiveClosedToken { get; }
}
