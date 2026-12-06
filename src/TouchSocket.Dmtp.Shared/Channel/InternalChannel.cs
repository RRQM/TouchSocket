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

using System.Diagnostics;

namespace TouchSocket.Dmtp;

[DebuggerDisplay("Id={Id},Status={Status}")]
internal sealed partial class InternalChannel : SafetyDisposableObject, IDmtpChannel
{
    private readonly DmtpActor m_actor;
    private readonly Lock m_syncRoot = new();
    private volatile bool m_closed;
    private DateTimeOffset m_lastOperationTime;
    private int m_using;
    private int m_reading;
    private ChannelPackage m_readPackage;
    private Task<Result> m_terminalOperation;

    internal void SetId(int id)
    {
        this.Id = id;
    }

    internal void MakeUsing()
    {
        Interlocked.Exchange(ref this.m_using, 1);
    }

    internal bool TryMakeUsing() => !this.DisposedValue && Interlocked.CompareExchange(ref this.m_using, 1, 0) == 0;

    public bool CanRead => !this.m_closed && !this.DisposedValue && this.Status == ChannelStatus.Default;

    public bool CanWrite => this.CanRead && this.m_actor.Online;

    public int Id { get; private set; }

    public string LastOperationMes { get; private set; }

    public DateTimeOffset LastOperationTime => this.m_lastOperationTime;

    public Metadata Metadata { get; private set; }

    public ChannelStatus Status { get; private set; }

    public string TargetId { get; }

    public bool Using => Volatile.Read(ref this.m_using) != 0;

    #region 读取

#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder<>))]
#endif
    public async ValueTask<ReadOnlyMemory<byte>> ReadAsync(CancellationToken cancellationToken = default)
    {
        this.ThrowIfDisposed();
        if (!this.CanRead)
        {
            throw new InvalidOperationException(TouchSocket.Core.Strings.DmtpChannelReadStatusIsInvalid(this.Status));
        }
        if (Interlocked.CompareExchange(ref this.m_reading, 1, 0) != 0)
        {
            throw new InvalidOperationException(TouchSocket.Core.Strings.ConcurrentChannelReadsNotSupported);
        }
        ChannelPackage package = null;
        try
        {
            Interlocked.Exchange(ref this.m_readPackage, null).SafeDispose();
            while (true)
            {
                package = await this.WaitAsync(cancellationToken).ConfigureDefaultAwait();
                if (package.DataType != ChannelDataType.LegacyHoldOn)
                {
                    break;
                }
                package.Dispose();
                package = null;
            }
            lock (this.m_syncRoot)
            {
                if (this.m_closed)
                {
                    throw new ObjectDisposedException(nameof(InternalChannel));
                }
                if (package.DataType == ChannelDataType.Data)
                {
                    if (this.Status == ChannelStatus.Default)
                    {
                        this.LastOperationMes = string.Empty;
                    }
                    Interlocked.Exchange(ref this.m_readPackage, package).SafeDispose();
                    var memory = package.Data;
                    package = null;
                    return memory;
                }
            }
            switch (package.DataType)
            {
                case ChannelDataType.Completed:
                    this.Status = ChannelStatus.Completed;
                    break;
                case ChannelDataType.Canceled:
                    this.Status = ChannelStatus.Cancel;
                    break;
                default:
                    throw new InvalidOperationException(TouchSocket.Core.Strings.UnknownChannelDataType);
            }
            this.LastOperationMes = package.Message;
            this.Dispose();
            return ReadOnlyMemory<byte>.Empty;
        }
        finally
        {
            package.SafeDispose();
            Volatile.Write(ref this.m_reading, 0);
        }
    }

    private void DisposeState()
    {
        lock (this.m_syncRoot)
        {
            this.m_closed = true;
            this.m_actor.RemoveChannel(this.Id, this);
            Interlocked.Exchange(ref this.m_readPackage, null).SafeDispose();
        }
    }

    #endregion 读取

    #region 操作

    public Task<Result> CancelAsync(string operationMes = null, CancellationToken cancellationToken = default)
    {
        return this.SendOperationAsync(ChannelStatus.Cancel, ChannelDataType.Canceled, operationMes, cancellationToken);
    }

    public Task<Result> CompleteAsync(string operationMes = null, CancellationToken cancellationToken = default)
    {
        return this.SendOperationAsync(ChannelStatus.Completed, ChannelDataType.Completed, operationMes, cancellationToken);
    }

    private Task<Result> SendOperationAsync(ChannelStatus status, ChannelDataType dataType, string message, CancellationToken cancellationToken)
    {
        TaskCompletionSource<Result> completion;
        lock (this.m_syncRoot)
        {
            if (this.m_terminalOperation != null)
            {
                return this.m_terminalOperation;
            }
            if (this.Status != ChannelStatus.Default)
            {
                return Task.FromResult(Result.Success);
            }
            completion = new TaskCompletionSource<Result>(TaskCreationOptions.RunContinuationsAsynchronously);
            this.m_terminalOperation = completion.Task;
            this.Status = status;
            this.LastOperationMes = message;
        }
        _ = this.SendOperationCoreAsync(dataType, message, cancellationToken, completion);
        return completion.Task;
    }

    private async Task SendOperationCoreAsync(ChannelDataType dataType, string message, CancellationToken cancellationToken, TaskCompletionSource<Result> completion)
    {
        var result = Result.Success;
        try
        {
            var channelPackage = new ChannelPackage()
            {
                ChannelId = this.Id,
                DataType = dataType,
                Message = message,
                SourceId = this.m_actor.Id,
                TargetId = this.TargetId
            };
            await this.m_actor.SendChannelPackageAsync(channelPackage, cancellationToken).ConfigureDefaultAwait();
            this.m_lastOperationTime = DateTimeOffset.UtcNow;
        }
        catch (Exception ex)
        {
            result = Result.FromException(ex);
        }
        finally
        {
            this.Dispose();
            completion.TrySetResult(result);
        }
    }

    #endregion 操作

#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    public async ValueTask WriteAsync(ReadOnlyMemory<byte> memory, CancellationToken cancellationToken = default)
    {
        this.ThrowIfDisposed();
        if (!this.m_actor.Online)
        {
            ThrowHelper.ThrowClientNotConnectedException();
        }
        if (!this.CanWrite)
        {
            throw new InvalidOperationException(TouchSocket.Core.Strings.DmtpChannelStatusIsInvalid(this.Status));
        }
        var channelPackage = new ChannelPackage()
        {
            ChannelId = this.Id,
            DataType = ChannelDataType.Data,
            SourceId = this.m_actor.Id,
            TargetId = this.TargetId,
            Data = memory
        };
        await this.m_actor.SendChannelPackageAsync(channelPackage, cancellationToken).ConfigureDefaultAwait();
        this.m_lastOperationTime = DateTimeOffset.UtcNow;
    }
}
