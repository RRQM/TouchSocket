namespace TouchSocket.Sockets;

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
