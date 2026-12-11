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

/// <summary>管理按签名登记的异步等待，并复用等待项和登记表存储。</summary>
/// <typeparam name="T">带签名的请求或响应类型。</typeparam>
/// <remarks>等待项从登记到 Dispose 始终保留签名；取消与完成均不提前释放所有者的登记。</remarks>
public sealed class WaitHandlePool<T> where T : class, IWaitHandle
{
    private readonly object m_sync = new();
    private readonly int m_minSign;
    private readonly int m_maxSign;
    private readonly Dictionary<int, AsyncWaitData<T>> m_waitDic = new();
    private readonly Stack<AsyncWaitData<T>> m_pool = new();
    private readonly Action<AsyncWaitData<T>> m_remove;
    private int m_currentSign;

    /// <summary>创建等待池，设置包含端点的签名范围。</summary>
    public WaitHandlePool(int minSign = 1, int maxSign = int.MaxValue)
    {
        if (minSign > maxSign)
        {
            throw new ArgumentOutOfRangeException(nameof(maxSign));
        }

        this.m_minSign = minSign;
        this.m_maxSign = maxSign;
        this.m_currentSign = minSign;
        this.m_remove = this.Remove;
    }

    /// <summary>取消全部已登记等待；所有者 Dispose 后才归还签名与等待项。</summary>
    public void CancelAll()
    {
        lock (this.m_sync)
        {
            foreach (var wait in this.m_waitDic.Values)
            {
                wait.SetCore(WaitDataStatus.Canceled, default);
            }
        }
    }

    /// <summary>登记请求，可自动分配签名或使用请求已有签名。</summary>
    /// <exception cref="InvalidOperationException">签名已占用或范围已耗尽。</exception>
    public AsyncWaitData<T> GetWaitDataAsync(T result, bool autoSign = true)
    {
        if (result is null)
        {
            throw new ArgumentNullException(nameof(result));
        }

        lock (this.m_sync)
        {
            var sign = autoSign ? this.GetSign() : result.Sign;
            if (this.m_waitDic.ContainsKey(sign))
            {
                throw new InvalidOperationException(Strings.SignIsAlreadyInUse(sign));
            }

            if (autoSign)
            {
                result.Sign = sign;
            }

            return this.Rent(sign, result);
        }
    }

    /// <summary>登记不携带请求数据的等待，返回自动分配的签名。</summary>
    public AsyncWaitData<T> GetWaitDataAsync(out int sign)
    {
        lock (this.m_sync)
        {
            sign = this.GetSign();
            return this.Rent(sign, default);
        }
    }

    /// <summary>按响应签名完成等待。</summary>
    public bool Set(T result)
    {
        if (result is null)
        {
            throw new ArgumentNullException(nameof(result));
        }

        return this.Set(result.Sign, result);
    }

    /// <summary>按签名完成等待；通知型完成允许不构造响应对象。</summary>
    public bool Set(int sign, T result)
    {
        lock (this.m_sync)
        {
            return this.m_waitDic.TryGetValue(sign, out var wait) && wait.SetCore(WaitDataStatus.Success, result);
        }
    }

    /// <summary>在同一次同步操作中检查请求状态并完成等待，防止阶段重置与确认交错。</summary>
    /// <remarks>match 必须是短时同步判断，不得等待其他线程或修改等待池。</remarks>
    public bool Set<TState>(int sign, T result, TState state, Func<T, TState, bool> match)
    {
        if (match is null)
        {
            throw new ArgumentNullException(nameof(match));
        }

        lock (this.m_sync)
        {
            return this.m_waitDic.TryGetValue(sign, out var wait) && wait.Status == WaitDataStatus.Default &&
                match(wait.PendingData, state) && wait.SetCore(WaitDataStatus.Success, result);
        }
    }

    /// <summary>消费当前阶段的 ValueTask 后原位重置，保留签名、登记与取消注册。</summary>
    public void Rearm(AsyncWaitData<T> wait, T pendingData)
    {
        if (wait is null)
        {
            throw new ArgumentNullException(nameof(wait));
        }

        lock (this.m_sync)
        {
            if (!this.m_waitDic.TryGetValue(wait.Sign, out var current) || !ReferenceEquals(current, wait))
            {
                throw new InvalidOperationException(Strings.TheWaitIsNotOwnedByThisPool);
            }

            if (wait.Status == WaitDataStatus.Canceled)
            {
                throw new OperationCanceledException();
            }

            if (!wait.Consumed)
            {
                throw new InvalidOperationException(Strings.ConsumeThePreviousWaitBeforeRearmingIt);
            }

            if (pendingData != null)
            {
                pendingData.Sign = wait.Sign;
            }

            wait.RearmCore(pendingData);
        }
    }

    /// <summary>查询仍由所有者持有的等待项，包括已完成或已取消的等待。</summary>
    public bool TryGetDataAsync(int sign, out AsyncWaitData<T> waitDataAsync)
    {
        lock (this.m_sync)
        {
            return this.m_waitDic.TryGetValue(sign, out waitDataAsync);
        }
    }

    private AsyncWaitData<T> Rent(int sign, T pending)
    {
        var wait = this.m_pool.Count == 0 ? new AsyncWaitData<T>(this.m_sync, this.m_remove) : this.m_pool.Pop();
        wait.Initialize(sign, pending);
        this.m_waitDic.Add(sign, wait);
        return wait;
    }

    private int GetSign()
    {
        if (this.m_waitDic.Count >= (long)this.m_maxSign - this.m_minSign + 1)
        {
            throw new InvalidOperationException(Strings.AllWaitSignaturesAreInUse);
        }

        do
        {
            this.m_currentSign = this.m_currentSign >= this.m_maxSign ? this.m_minSign : this.m_currentSign + 1;
        }
        while (this.m_waitDic.ContainsKey(this.m_currentSign));
        return this.m_currentSign;
    }

    private void Remove(AsyncWaitData<T> wait)
    {
        // AsyncWaitData 归还前已排空取消回调，并持有相同同步锁。
        if (this.m_waitDic.TryGetValue(wait.Sign, out var current) && ReferenceEquals(current, wait))
        {
            this.m_waitDic.Remove(wait.Sign);
            this.m_pool.Push(wait);
        }
    }
}
