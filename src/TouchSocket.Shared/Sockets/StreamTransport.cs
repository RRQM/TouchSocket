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

using System.Diagnostics;

namespace TouchSocket.Sockets;

internal class StreamTransport : BaseTransport, IReceiveClosed
{
    private readonly Stream m_stream;
    private ReceiveClosedSignal m_receiveClosed;
    private int m_runningLoops = 2;

    public StreamTransport(Stream stream, TransportOption option) : this(stream, option, true)
    {
    }

    protected StreamTransport(Stream stream, TransportOption option, bool autoStart) : base(option)
    {
        this.m_stream = stream;

        if (autoStart)
        {
            this.Start();
        }
    }

    protected virtual void OnBytesReceived(long bytes)
    {
    }

    protected virtual void OnBytesSent(long bytes)
    {
    }

    protected virtual void OnTransportCompleted()
    {
    }

    private void OnLoopCompleted()
    {
        if (Interlocked.Decrement(ref this.m_runningLoops) == 0)
        {
            this.OnTransportCompleted();
        }
    }

    public CancellationToken ReceiveClosedToken => this.m_receiveClosed.Token;

    public override async Task<Result> CloseAsync(string msg, CancellationToken cancellationToken = default)
    {
        try
        {
            if (this.TryBeginClose(msg))
            {
                try
                {
                    await this.WriteLocker.WaitAsync(cancellationToken).ConfigureDefaultAwait();
                    try
                    {
                        await this.CompleteSendAsync(cancellationToken).ConfigureDefaultAwait();
                    }
                    finally
                    {
                        this.WriteLocker.Release();
                    }
                }
                finally
                {
                    // .NET Framework 的管道读取不能仅靠取消令牌退出，先关闭流再等待循环。
                    this.SignalClose();
                    this.m_stream.Close();
                }
            }
            await this.WaitForTransportClosedAsync(cancellationToken).ConfigureDefaultAwait();
            return Result.Success;
        }
        catch (Exception ex)
        {
            return Result.FromException(ex.Message);
        }
    }

    protected override async Task RunReceive(CancellationToken cancellationToken)
    {
        try
        {
            var pipeWriter = this.m_pipeReceive.Writer;
            while (!cancellationToken.IsCancellationRequested)
            {
                var memory = pipeWriter.GetMemory(this.ReceiveBufferSize);
                Debug.WriteLine($"StreamTransport RunReceive GetMemory Size:{memory.Length}");
                var result = await this.m_stream.ReadAsync(memory, cancellationToken).ConfigureDefaultAwait();

                if (result == 0)
                {
                    this.TrySetClosedEventArgs(new ClosedEventArgs(TouchSocket.Core.Strings.RemoteEndpointDisconnected));
                    return;
                }

                this.m_receiveCounter.Increment(result);
                this.OnBytesReceived(result);

                pipeWriter.Advance(result);
                var flushResult = await pipeWriter.FlushAsync(cancellationToken).ConfigureDefaultAwait();
                if (flushResult.IsCompleted || flushResult.IsCanceled)
                {
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            this.TrySetClosedEventArgs(new ClosedEventArgs(ex.Message, ex));
        }
        finally
        {
            // 回调可能仍在等待对端输入，先通知接收结束，再交由上层处理剩余数据。
            this.m_receiveClosed.Complete();
            await this.m_pipeReceive.Writer.CompleteAsync().ConfigureDefaultAwait();
            this.OnLoopCompleted();
        }
    }

    protected override async Task RunSend(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var readResult = await this.m_pipeSend.Reader.ReadAsync(cancellationToken).ConfigureDefaultAwait();
                if (readResult.IsCanceled)
                {
                    break;
                }

                if (readResult.IsCompleted && readResult.Buffer.IsEmpty)
                {
                    break;
                }

                try
                {
                    foreach (var item in readResult.Buffer)
                    {
                        await this.m_stream.WriteAsync(item, cancellationToken).ConfigureDefaultAwait();
                    }

                    this.m_pipeSend.Reader.AdvanceTo(readResult.Buffer.End);

                    this.m_sentCounter.Increment(readResult.Buffer.Length);
                    this.OnBytesSent(readResult.Buffer.Length);
                }
                catch (Exception ex)
                {
                    // 处理发送失败的情况
                    this.m_pipeSend.Reader.Complete(ex);
                    break;
                }

                if (readResult.IsCompleted)
                {
                    break;
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            this.m_pipeSend.Reader.Complete(ex);
        }
        finally
        {
            this.m_pipeSend.Reader.Complete();
            this.OnLoopCompleted();
        }
    }

    protected override void SafetyDispose(bool disposing)
    {
        this.m_stream.Dispose();
        base.SafetyDispose(disposing);
    }
}
