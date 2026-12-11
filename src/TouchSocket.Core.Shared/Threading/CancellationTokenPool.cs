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

namespace TouchSocket.Core;

/// <summary>组合两个取消令牌与可选超时，复用操作期间独占的取消源。</summary>
/// <remarks>
/// 所有使用令牌的操作结束后才能归还租约，归还后不得继续使用令牌。
/// 释放池只释放空闲项；活动租约仍由其所有者归还，不会被隐式取消。
/// </remarks>
public sealed class CancellationTokenPool : IDisposable
{
    private readonly Stack<Entry> m_available = new();
    private readonly int m_capacity;
    private bool m_disposed;

    /// <summary>创建取消池，指定最多保留的空闲取消源数量。</summary>
    public CancellationTokenPool(int capacity = 32)
    {
        if (capacity < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity));
        }

        this.m_capacity = capacity;
    }

    /// <summary>租用组合令牌；无超时且无需组合时直接返回原始令牌。</summary>
    /// <param name="first">第一个取消令牌。</param>
    /// <param name="second">第二个取消令牌。</param>
    /// <param name="millisecondsTimeout">超时毫秒数，-1 表示无限等待。</param>
    /// <returns>操作完成后必须释放的租约。</returns>
    public Lease Rent(CancellationToken first = default, CancellationToken second = default, int millisecondsTimeout = Timeout.Infinite)
    {
        if (millisecondsTimeout < Timeout.Infinite)
        {
            throw new ArgumentOutOfRangeException(nameof(millisecondsTimeout));
        }

        Entry entry;
        lock (this.m_available)
        {
            if (this.m_disposed)
            {
                throw new ObjectDisposedException(nameof(CancellationTokenPool));
            }

            if (millisecondsTimeout == Timeout.Infinite && (!first.CanBeCanceled || !second.CanBeCanceled || first == second))
            {
                return new Lease(null, 0, first.CanBeCanceled ? first : second);
            }

            entry = this.m_available.Count == 0 ? new Entry(this) : this.m_available.Pop();
            entry.Generation++;
            entry.Active = true;
        }
        try
        {
            entry.Start(first, second, millisecondsTimeout);
            return new Lease(entry, entry.Generation, entry.Source.Token);
        }
        catch { entry.Return(entry.Generation); throw; }
    }

    /// <summary>释放空闲资源并禁止继续租用；活动操作不受影响。</summary>
    public void Dispose()
    {
        lock (this.m_available)
        {
            this.m_disposed = true;
            while (this.m_available.Count != 0)
            {
                this.m_available.Pop().DisposeSource();
            }
        }
    }

    /// <summary>一次操作的令牌租约；复制或重复释放旧租约不会归还其他操作的资源。</summary>
    public readonly struct Lease : IDisposable
    {
        private readonly Entry m_entry;
        private readonly long m_generation;
        private readonly CancellationToken m_token;

        internal Lease(Entry entry, long generation, CancellationToken token)
        {
            this.m_entry = entry;
            this.m_generation = generation;
            this.m_token = token;
        }

        /// <summary>组合后的令牌；默认租约返回不可取消的令牌。</summary>
        public CancellationToken Token
        {
            get
            {
                if (this.m_entry != null)
                {
                    lock (this.m_entry.Owner.m_available)
                    {
                        if (!this.m_entry.Active || this.m_entry.Generation != this.m_generation)
                        {
                            throw new ObjectDisposedException(nameof(Lease));
                        }
                    }
                }
                return this.m_token;
            }
        }

        /// <summary>排空外部取消回调后归还独占资源；调用前须结束所有令牌使用。</summary>
        public void Dispose() => this.m_entry?.Return(this.m_generation);
    }

    internal sealed class Entry
    {
        internal readonly CancellationTokenPool Owner;
        private readonly Action m_cancel;
        private CancellationTokenRegistration m_first;
        private CancellationTokenRegistration m_second;
        private bool m_timed;
        internal CancellationTokenSource Source;
        internal long Generation;
        internal bool Active;

        internal Entry(CancellationTokenPool owner) { this.Owner = owner; this.m_cancel = this.Cancel; }

        internal void Start(CancellationToken first, CancellationToken second, int timeout)
        {
            this.Source ??= new CancellationTokenSource();
            this.m_timed = timeout != Timeout.Infinite;
            if (first.CanBeCanceled)
            {
                this.m_first = first.Register(this.m_cancel);
            }

            if (second.CanBeCanceled && second != first)
            {
                this.m_second = second.Register(this.m_cancel);
            }

            if (this.m_timed)
            {
                this.Source.CancelAfter(timeout);
            }
        }

        private void Cancel() => this.Source.Cancel();

        internal void Return(long generation)
        {
            lock (this.Owner.m_available)
            {
                if (!this.Active || this.Generation != generation)
                {
                    return;
                }

                this.Active = false;
            }
            // 回调可以访问池，不能持有池锁等待回调退出。
            this.m_first.Dispose();
            this.m_second.Dispose();
            this.m_first = default;
            this.m_second = default;
#if NET6_0_OR_GREATER
            // 有限超时的 CTS 不复用，隔离已经排队或正在执行的定时器回调。
            if (this.m_timed || !this.Source.TryReset())
            {
                this.DisposeSource();
            }
#else
            this.DisposeSource();
#endif
            lock (this.Owner.m_available)
            {
                if (this.Owner.m_disposed || this.Owner.m_available.Count >= this.Owner.m_capacity)
                {
                    this.DisposeSource();
                }
                else
                {
                    this.Owner.m_available.Push(this);
                }
            }
        }

        internal void DisposeSource()
        {
            this.Source?.Dispose();
            this.Source = null;
        }
    }
}
