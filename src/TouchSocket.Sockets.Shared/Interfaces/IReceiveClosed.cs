namespace TouchSocket.Sockets;

/// <summary>提供当前连接接收方向的结束通知。</summary>
/// <remarks>接收循环退出时取消。远端半关闭后仍可发送，缓冲区可能还有未交付的数据。
/// 背压可能延迟 EOF 检测。重连时需重新获取令牌，未连接时返回空令牌。</remarks>
public interface IReceiveClosed
{
    /// <summary>底层接收结束令牌，不能用于判断剩余数据是否已处理完毕。</summary>
    CancellationToken ReceiveClosedToken { get; }
}
