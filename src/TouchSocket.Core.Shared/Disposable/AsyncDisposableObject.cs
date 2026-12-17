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

/// <summary>使同步与异步释放入口共用一次清理。</summary>
public abstract class AsyncDisposableObject : SafetyDisposableObject, IAsyncDisposable
{
    private readonly TaskCompletionSource<bool> m_disposal = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int m_disposalStarted;

    /// <summary>是否已经开始释放。</summary>
    protected bool DisposalStarted => Volatile.Read(ref this.m_disposalStarted) != 0;

    /// <summary>发起释放并等待清理完成。</summary>
    public ValueTask DisposeAsync()
    {
        this.Dispose();
        return this.CanWaitForDisposal ? new ValueTask(this.m_disposal.Task) : default;
    }

    /// <summary>当前调用是否可以等待清理。由被清理的任务自身发起释放时，可返回 false。</summary>
    protected virtual bool CanWaitForDisposal => true;

    /// <summary>执行一次异步清理。</summary>
    protected abstract ValueTask DisposeAsyncCore();

    /// <inheritdoc/>
    protected sealed override void SafetyDispose(bool disposing)
    {
        if (disposing)
        {
            Volatile.Write(ref this.m_disposalStarted, 1);
            _ = this.CompleteDisposalAsync();
        }
    }

    private async Task CompleteDisposalAsync()
    {
        try
        {
            await this.DisposeAsyncCore().ConfigureDefaultAwait();
            this.m_disposal.TrySetResult(true);
        }
        catch (Exception ex)
        {
            this.m_disposal.TrySetException(ex);
        }
    }
}
