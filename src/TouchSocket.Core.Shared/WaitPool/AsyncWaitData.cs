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

using System.Threading.Tasks.Sources;

namespace TouchSocket.Core;

/// <summary>可复用的单消费者异步等待；支持池化请求与无签名的独立信号。</summary>
/// <typeparam name="T">请求和完成数据类型。</typeparam>
/// <remarks>每阶段 ValueTask 只消费一次；归还后不得继续访问旧引用。</remarks>
public sealed class AsyncWaitData<T> : IValueTaskSource<WaitDataStatus>, IDisposable
{
    private readonly object m_sync;
    private readonly Action<AsyncWaitData<T>> m_remove;
    private readonly Action m_cancel;
    private ManualResetValueTaskSourceCore<WaitDataStatus> m_core;
    private CancellationTokenRegistration m_registration;
    private CancellationToken m_cancellationToken;
    private bool m_registered;
    private bool m_completed;
    private bool m_waitIssued;
    private bool m_disposed;
    private bool m_consumed;
    private int m_lease;
    private int m_sign;
    private T m_pendingData;
    private T m_completedData;
    private volatile WaitDataStatus m_status;

    /// <summary>创建独立等待信号，完成且消费后可调用 Reset 重用。</summary>
    public AsyncWaitData() : this(new object(), null) { }

    internal AsyncWaitData(object sync, Action<AsyncWaitData<T>> remove)
    {
        this.m_sync = sync;
        this.m_remove = remove;
        this.m_cancel = this.Cancel;
        this.m_core.RunContinuationsAsynchronously = true;
    }

    /// <summary>完成数据。</summary>
    public T CompletedData => this.m_completedData;
    /// <summary>当前阶段请求数据。</summary>
    public T PendingData => this.m_pendingData;
    /// <summary>此租用保留的签名；独立信号为零。</summary>
    public int Sign => this.m_sign;
    /// <summary>当前阶段状态。</summary>
    public WaitDataStatus Status => this.m_status;
    internal bool Consumed => Volatile.Read(ref this.m_consumed);

    /// <summary>取消当前阶段。</summary>
    public void Cancel() => this.Set(WaitDataStatus.Canceled, default);
    /// <summary>成功完成并携带结果，忽略重复完成。</summary>
    public void Set(T result) => this.Set(WaitDataStatus.Success, result);
    /// <summary>设置状态及完成数据，忽略重复完成或已归还项。</summary>
    public void Set(WaitDataStatus status, T result)
    {
        lock (this.m_sync)
        {
            this.SetCore(status, result);
        }
    }

    internal bool SetCore(WaitDataStatus status, T result)
    {
        if (this.m_disposed || this.m_completed)
        {
            return false;
        }

        this.m_completed = true;
        this.m_status = status;
        this.m_completedData = result;
        this.m_core.SetResult(status);
        return true;
    }

    /// <summary>等待本阶段结果；同一个阶段只允许一个消费者。</summary>
    /// <remarks>阶段重置沿用当前取消注册；更换令牌时会先排空旧回调。</remarks>
    public ValueTask<WaitDataStatus> WaitAsync(CancellationToken cancellationToken = default)
    {
        CancellationTokenRegistration previous = default;
        int lease;
        lock (this.m_sync)
        {
            this.CheckWait();
            lease = this.m_lease;
            if (!cancellationToken.CanBeCanceled || !this.m_registered || cancellationToken == this.m_cancellationToken || this.m_completed)
            {
                return this.IssueWait(cancellationToken);
            }

            previous = this.m_registration;
            this.m_registration = default;
            this.m_registered = false;
        }
        // 取消回调也需要 m_sync，不能持锁等待其退出。
        previous.Dispose();
        lock (this.m_sync)
        {
            if (this.m_lease != lease)
            {
                throw new ObjectDisposedException(nameof(AsyncWaitData<T>));
            }

            this.CheckWait();
            return this.IssueWait(cancellationToken);
        }
    }

    private void CheckWait()
    {
        if (this.m_disposed)
        {
            throw new ObjectDisposedException(nameof(AsyncWaitData<T>));
        }

        if (this.m_waitIssued)
        {
            throw new InvalidOperationException(Strings.OnlyOneConsumerMayAwaitEachWaitStage);
        }
    }

    private ValueTask<WaitDataStatus> IssueWait(CancellationToken token)
    {
        if (token.CanBeCanceled && !this.m_registered && !this.m_completed)
        {
            this.m_cancellationToken = token;
            this.m_registered = true;
            this.m_registration = token.Register(this.m_cancel);
        }
        this.m_waitIssued = true;
        return new ValueTask<WaitDataStatus>(this, this.m_core.Version);
    }

    /// <summary>独立等待消费完成后重置；池化项应使用 WaitHandlePool.Rearm。</summary>
    public void Reset(T pendingData = default)
    {
        CancellationTokenRegistration previous;
        int lease;
        lock (this.m_sync)
        {
            if (this.m_remove != null)
            {
                throw new InvalidOperationException(Strings.UseTheOwningPoolToRearmThisWait);
            }

            if (this.m_disposed)
            {
                throw new ObjectDisposedException(nameof(AsyncWaitData<T>));
            }

            if (this.m_waitIssued && !this.Consumed)
            {
                throw new InvalidOperationException(Strings.ConsumeThePreviousWaitBeforeResettingIt);
            }

            if (!this.m_registered)
            {
                this.m_lease++;
                this.RearmCore(pendingData);
                return;
            }
            previous = this.m_registration;
            this.m_registration = default;
            this.m_registered = false;
            lease = this.m_lease;
        }
        previous.Dispose();
        lock (this.m_sync)
        {
            if (this.m_lease != lease)
            {
                throw new InvalidOperationException(Strings.TheSignalWasResetConcurrently);
            }

            this.m_lease++;
            this.m_cancellationToken = default;
            this.RearmCore(pendingData);
        }
    }

    internal void RearmCore(T pendingData)
    {
        if (this.m_disposed)
        {
            throw new ObjectDisposedException(nameof(AsyncWaitData<T>));
        }

        if (this.m_waitIssued && !this.Consumed)
        {
            throw new InvalidOperationException(Strings.ConsumeThePreviousWaitBeforeResettingIt);
        }

        this.m_core.Reset();
        this.m_completed = false;
        this.m_waitIssued = false;
        this.m_consumed = false;
        this.m_status = WaitDataStatus.Default;
        this.m_completedData = default;
        this.m_pendingData = pendingData;
        if (this.m_registered && this.m_cancellationToken.IsCancellationRequested)
        {
            this.SetCore(WaitDataStatus.Canceled, default);
        }
    }

    internal void Initialize(int sign, T pending)
    {
        this.m_lease++;
        this.m_disposed = false;
        this.m_sign = sign;
        this.m_core.Reset();
        this.m_completed = false;
        this.m_waitIssued = false;
        this.m_consumed = false;
        this.m_status = WaitDataStatus.Default;
        this.m_pendingData = pending;
        this.m_completedData = default;
        this.m_cancellationToken = default;
    }

    /// <summary>结束所有权；排空取消回调后清除数据并归还等待池。</summary>
    public void Dispose()
    {
        CancellationTokenRegistration registration;
        lock (this.m_sync)
        {
            if (this.m_disposed)
            {
                return;
            }

            this.SetCore(WaitDataStatus.Disposed, default);
            this.m_disposed = true;
            if (!this.m_registered)
            {
                this.ReturnCore();
                return;
            }
            registration = this.m_registration;
            this.m_registration = default;
            this.m_registered = false;
        }
        registration.Dispose();
        lock (this.m_sync)
        {
            this.ReturnCore();
        }
    }

    private void ReturnCore()
    {
        this.m_pendingData = default;
        this.m_completedData = default;
        this.m_cancellationToken = default;
        this.m_remove?.Invoke(this);
    }

    WaitDataStatus IValueTaskSource<WaitDataStatus>.GetResult(short token)
    {
        var status = this.m_core.GetResult(token);
        Volatile.Write(ref this.m_consumed, true);
        return status;
    }
    ValueTaskSourceStatus IValueTaskSource<WaitDataStatus>.GetStatus(short token) => this.m_core.GetStatus(token);
    void IValueTaskSource<WaitDataStatus>.OnCompleted(Action<object> continuation, object state, short token, ValueTaskSourceOnCompletedFlags flags)
        => this.m_core.OnCompleted(continuation, state, token, flags);
}
