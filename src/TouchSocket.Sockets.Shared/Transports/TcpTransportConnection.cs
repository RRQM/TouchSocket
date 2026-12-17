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

using System.IO.Pipelines;
using System.Net.Security;
using System.Net.Sockets;

namespace TouchSocket.Sockets;

internal sealed class TcpTransportConnection : TransportConnection
{
    private const int DefaultReceiveBufferSize = 4096;
    private const int DefaultMaxReceiveBufferSize = 64 * 1024;
    private readonly CancellationTokenSource m_closed = new();
    private readonly Pipe m_input;
    private readonly Pipe m_output;
    private readonly Socket m_socket;
    private readonly System.Net.EndPoint m_localEndPoint;
    private readonly System.Net.EndPoint m_remoteEndPoint;
    private readonly SslStream m_sslStream;
    private readonly Task m_sendTask;
    private readonly bool m_bufferOnDemand;
    private readonly int m_minBufferSize;
    private readonly int m_maxBufferSize;
    private long m_lastReceivedTicks;
    private long m_lastSentTicks;
    private TransportCloseReason m_closeReason;
    private int m_sendCompleted;

    internal TcpTransportConnection(Socket socket, SslStream sslStream = null, TransportOption option = null)
    {
        this.m_socket = socket ?? throw new ArgumentNullException(nameof(socket));
        this.m_localEndPoint = socket.LocalEndPoint;
        this.m_remoteEndPoint = socket.RemoteEndPoint;
        this.m_sslStream = sslStream;
        var nowTicks = DateTimeOffset.UtcNow.Ticks;
        this.m_lastReceivedTicks = nowTicks;
        this.m_lastSentTicks = nowTicks;
        if (option != null)
        {
            this.m_input = option.ReceivePipeOptions == null ? new Pipe() : new Pipe(option.ReceivePipeOptions);
            this.m_output = option.SendPipeOptions == null ? new Pipe() : new Pipe(option.SendPipeOptions);
            this.m_bufferOnDemand = option.BufferOnDemand;
            this.m_minBufferSize = Math.Max(1, option.MinBufferSize);
            this.m_maxBufferSize = Math.Max(this.m_minBufferSize, option.MaxBufferSize);
        }
        else
        {
            this.m_input = new Pipe();
            this.m_output = new Pipe();
            this.m_bufferOnDemand = false;
            this.m_minBufferSize = DefaultReceiveBufferSize;
            this.m_maxBufferSize = DefaultMaxReceiveBufferSize;
        }
        this.Transport = new DuplexPipe(this.m_input.Reader, this.m_output.Writer);
        var receiveTask = this.ReceiveAsync();
        this.m_sendTask = this.SendAsync();
        this.Completion = Task.WhenAll(receiveTask, this.m_sendTask);
    }

    internal bool UseSsl => this.m_sslStream != null;

    internal DateTimeOffset LastReceivedTime
    {
        get
        {
            var ticks = Volatile.Read(ref this.m_lastReceivedTicks);
            return ticks == 0 ? default : new DateTimeOffset(ticks, TimeSpan.Zero);
        }
    }

    internal DateTimeOffset LastSentTime
    {
        get
        {
            var ticks = Volatile.Read(ref this.m_lastSentTicks);
            return ticks == 0 ? default : new DateTimeOffset(ticks, TimeSpan.Zero);
        }
    }

    internal bool TrySetCloseReason(TransportCloseReason reason)
    {
        return Interlocked.CompareExchange(ref this.m_closeReason, reason, null) == null;
    }

    public override IDuplexPipe Transport { get; }

    /// <inheritdoc/>
    public override System.Net.EndPoint LocalEndPoint => this.m_localEndPoint;

    /// <inheritdoc/>
    public override System.Net.EndPoint RemoteEndPoint => this.m_remoteEndPoint;

    public override bool SupportsDirectWrite => true;

    public override CancellationToken ReceiveClosedToken => this.m_receiveClosed.Token;

    private ReceiveClosedSignal m_receiveClosed;

    /// <inheritdoc/>
    public override CancellationToken ConnectionClosed => this.m_closed.Token;

    public override Task Completion { get; }

    public override TransportCloseReason CloseReason => Volatile.Read(ref this.m_closeReason);

    public override async Task CompleteSendAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Interlocked.Exchange(ref this.m_sendCompleted, 1) == 0)
        {
            await this.m_output.Writer.CompleteAsync().ConfigureDefaultAwait();
        }
        await this.m_sendTask.WithCancellation(cancellationToken).ConfigureDefaultAwait();
        if (this.CloseReason?.Exception is { } exception)
        {
            throw new IOException(TouchSocket.Core.Strings.TransportSendFailed, exception);
        }
    }

    public override async Task CloseAsync(string message, CancellationToken cancellationToken = default)
    {
        this.SignalClose(new TransportCloseReason(message));
        await this.Completion.WithCancellation(cancellationToken).ConfigureDefaultAwait();
    }

    public override void Abort(Exception exception)
    {
        if (exception is null)
        {
            throw new ArgumentNullException(nameof(exception));
        }
        this.SignalClose(new TransportCloseReason(exception.Message, exception));
    }

    private int m_closeSignaled;

    private void SignalClose(TransportCloseReason reason)
    {
        this.TrySetCloseReason(reason);
        if (Interlocked.CompareExchange(ref this.m_closeSignaled, 1, 0) != 0)
        {
            return;
        }

        this.m_closed.SafeCancel();
        this.m_input.Reader.CancelPendingRead();
        this.m_input.Writer.CancelPendingFlush();
        this.m_output.Reader.CancelPendingRead();
        this.m_output.Writer.CancelPendingFlush();
        try
        {
            // 先关闭 TCP 两个方向，保留对端可观察到的正常 EOF。
            this.m_socket.Shutdown(SocketShutdown.Both);
        }
        catch (SocketException)
        {
            // 对端可能已经关闭连接。
        }
        catch (ObjectDisposedException)
        {
        }
        this.m_socket.SafeDispose();
        this.m_sslStream.SafeDispose();
    }

    private async Task ReceiveAsync()
    {
        var writer = this.m_input.Writer;
        var cancellationToken = this.ConnectionClosed;
        var receiveBufferSize = Math.Min(this.m_maxBufferSize, Math.Max(this.m_minBufferSize, 2048));
        Exception error = null;
        SocketReceiver receiver = null;
        try
        {
            receiver = this.m_sslStream is null ? SocketReceiver.Rent() : null;
            while (!cancellationToken.IsCancellationRequested)
            {
                if (this.m_bufferOnDemand && receiver != null)
                {
                    var waitResult = await receiver.WaitForDataAsync(this.m_socket).ConfigureDefaultAwait();
                    if (waitResult.SocketError != SocketError.Success)
                    {
                        throw new SocketException((int)waitResult.SocketError);
                    }
                }

                // 使用管道提供的整块可写内存；持续填满时按需扩容，减少大包接收次数。
                var memory = writer.GetMemory(receiveBufferSize);
                int count;
                if (receiver != null)
                {
                    var receiveTask = receiver.ReceiveAsync(this.m_socket, memory);
                    var result = receiveTask.IsCompleted ? receiveTask.Result : await receiveTask.ConfigureDefaultAwait();
                    if (result.SocketError != SocketError.Success)
                    {
                        throw new SocketException((int)result.SocketError);
                    }
                    count = result.BytesTransferred;
                }
                else
                {
                    count = await this.m_sslStream.ReadAsync(memory, cancellationToken).ConfigureDefaultAwait();
                }
                if (count == 0)
                {
                    // 对端发出 FIN 后，仍可处理剩余输入并发送响应。
                    this.TrySetCloseReason(new TransportCloseReason(TouchSocket.Core.Strings.RemoteEndpointDisconnected));
                    break;
                }

                Volatile.Write(ref this.m_lastReceivedTicks, DateTimeOffset.UtcNow.Ticks);

                if (count == memory.Length && receiveBufferSize < this.m_maxBufferSize)
                {
                    receiveBufferSize = Math.Min(this.m_maxBufferSize, Math.Max(receiveBufferSize, memory.Length) * 2);
                }

                writer.Advance(count);
                var flushTask = writer.FlushAsync(cancellationToken);
                var flush = flushTask.IsCompleted ? flushTask.Result : await flushTask.ConfigureDefaultAwait();
                if (flush.IsCompleted || flush.IsCanceled)
                {
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                error = ex;
                this.Abort(ex);
            }
        }
        finally
        {
            SocketReceiver.Return(receiver);
            this.m_receiveClosed.Complete();
            await writer.CompleteAsync(error).ConfigureDefaultAwait();
        }
    }

    private async Task SendAsync()
    {
        var reader = this.m_output.Reader;
        var cancellationToken = this.ConnectionClosed;
        Exception error = null;
        SocketSender sender = null;
        try
        {
            sender = this.m_sslStream is null ? SocketSender.Rent() : null;
            while (!cancellationToken.IsCancellationRequested)
            {
                var readTask = reader.ReadAsync(cancellationToken);
                var result = readTask.IsCompleted ? readTask.Result : await readTask.ConfigureDefaultAwait();
                var buffer = result.Buffer;
                try
                {
                    if (result.IsCanceled)
                    {
                        break;
                    }
                    if (!buffer.IsEmpty)
                    {
                        if (sender is null)
                        {
                            foreach (var segment in buffer)
                            {
                                await this.m_sslStream.WriteAsync(segment, cancellationToken).ConfigureDefaultAwait();
                            }
                        }
                        else
                        {
                            // 复用聚合发送，头部与正文无需逐段发起 Socket 操作。
                            var remaining = buffer;
                            while (!remaining.IsEmpty)
                            {
                                TcpOperationResult sent;
                                try { sent = await sender.SendAsync(this.m_socket, remaining).ConfigureDefaultAwait(); }
                                finally { sender.Reset(); }
                                if (sent.SocketError != SocketError.Success)
                                {
                                    throw new SocketException((int)sent.SocketError);
                                }
                                if (sent.BytesTransferred == 0)
                                {
                                    throw new IOException(TouchSocket.Core.Strings.TcpPacketNotFullySent);
                                }
                                remaining = remaining.Slice(sent.BytesTransferred);
                            }
                        }

                        Volatile.Write(ref this.m_lastSentTicks, DateTimeOffset.UtcNow.Ticks);
                    }
                    if (result.IsCompleted)
                    {
                        if (this.m_sslStream != null)
                        {
                            await this.m_sslStream.FlushAsync(cancellationToken).ConfigureDefaultAwait();
                        }
                        break;
                    }
                }
                finally
                {
                    reader.AdvanceTo(buffer.End);
                }
            }
        }
        catch (Exception ex)
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                error = ex;
                this.Abort(ex);
            }
        }
        finally
        {
            SocketSender.Return(sender);
            await reader.CompleteAsync(error).ConfigureDefaultAwait();
            this.m_output.Writer.Complete();
            this.m_input.Writer.CancelPendingFlush();
        }
    }
}
