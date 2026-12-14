namespace TouchSocket.Sockets;

/// <summary>提供当前连接接收方向的结束通知。</summary>
/// <remarks>接收循环退出时取消。远端半关闭后仍可发送，缓冲区可能还有未交付的数据。
/// 背压可能延迟 EOF 检测。重连时需重新获取令牌，未连接时返回空令牌。</remarks>
public interface IReceiveClosed
{
    /// <summary>底层接收结束令牌，不能用于判断剩余数据是否已处理完毕。</summary>
    CancellationToken ReceiveClosedToken { get; }
}

/// <summary>只为观察接收结束的连接分配取消源。取消回调不占用收发循环。</summary>
internal struct ReceiveClosedSignal
{
    private static readonly CancellationTokenSource s_completed = CreateCompleted();
    private CancellationTokenSource m_source;

    internal CancellationToken Token
    {
        get
        {
            var source = Volatile.Read(ref this.m_source);
            if (source == null)
            {
                var created = new CancellationTokenSource();
                source = Interlocked.CompareExchange(ref this.m_source, created, null);
                if (source == null)
                {
                    return created.Token;
                }
                created.Dispose();
            }
            return source.Token;
        }
    }

    internal void Complete()
    {
        var source = Interlocked.Exchange(ref this.m_source, s_completed);
        if (source != null && source != s_completed)
        {
            ThreadPool.QueueUserWorkItem(static state => ((CancellationTokenSource)state).SafeCancel(), source);
        }
    }

    private static CancellationTokenSource CreateCompleted()
    {
        var source = new CancellationTokenSource();
        source.Cancel();
        return source;
    }
}
