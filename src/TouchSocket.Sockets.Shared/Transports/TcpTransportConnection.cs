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
using System.Security.Authentication;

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
    private readonly TcpTlsSession m_tls;
    private readonly TcpTransportConnection m_underlying;
    private readonly SslStream m_sslStream;
    private readonly Task m_sendTask;
    private readonly bool m_bufferOnDemand;
    private readonly int m_minBufferSize;
    private readonly int m_maxBufferSize;
    private long m_lastReceivedTicks;
    private long m_lastSentTicks;
    private TransportCloseReason m_closeReason;
    private int m_sendCompleted;
    private volatile bool m_carriesTls;
    private readonly string m_telemetryTransport;
    private readonly string m_telemetryRole;
    private readonly byte m_telemetryState;
    private readonly long m_openedTimestamp;
    private int m_runningLoops = 2;

    internal TcpTransportConnection(Socket socket, SslStream sslStream = null, TransportOption option = null, string telemetryRole = null)
        : this(socket, sslStream, option, null, null, telemetryRole)
    {
    }

    internal static async Task<TcpTransportConnection> CreateTlsAsync(Socket socket, ITlsEngine engine,
        TransportOption option, CancellationToken token, TcpTransportConnection underlying = null, string telemetryRole = null)
    {
        var role = telemetryRole ?? TouchSocketDiagnostics.Roles.Client;
        using var tlsScope = SocketsTelemetry.Default.StartTlsHandshake(role, SocketsTelemetry.TlsEngineTls13);
        var tls = new TcpTlsSession(engine, option?.BufferOnDemand == true);
        try
        {
            token.ThrowIfCancellationRequested();
            using (token.Register(() =>
            {
                if (underlying == null) socket.SafeDispose();
                else underlying.Abort(new OperationCanceledException(token));
            }))
            {
                await tls.AuthenticateAsync(socket, underlying?.Transport, token).ConfigureDefaultAwait();
            }
            token.ThrowIfCancellationRequested();
            tlsScope.Complete(tls.NegotiatedProtocol, tls.IsSessionResumed, tls.NegotiatedApplicationProtocol);
            return new TcpTransportConnection(socket, null, option, tls, underlying, role);
        }
        catch (Exception ex)
        {
            tlsScope.Fail(ex);
            tls.Dispose();
            token.ThrowIfCancellationRequested();
            throw;
        }
    }

    internal Task<TcpTransportConnection> UpgradeAsync(ITlsEngine engine, CancellationToken token)
    {
        this.m_carriesTls = true;
        return CreateTlsAsync(this.m_socket, engine, null, token, this, this.m_telemetryRole);
    }

    private TcpTransportConnection(Socket socket, SslStream sslStream, TransportOption option,
        TcpTlsSession tls, TcpTransportConnection underlying, string telemetryRole)
    {
        this.m_tls = tls;
        this.NegotiatedApplicationProtocol = tls?.NegotiatedApplicationProtocol;
        this.NegotiatedTlsProtocol = tls != null ? tls.NegotiatedProtocol : (sslStream?.SslProtocol ?? SslProtocols.None);
        this.IsSessionResumed = tls?.IsSessionResumed == true;
        this.EarlyDataStatus = tls?.EarlyDataStatus ?? TlsEarlyDataStatus.NotSent;
#if NET6_0_OR_GREATER
        if (sslStream != null)
            this.NegotiatedApplicationProtocol = InternalTcpTransport.GetNegotiatedApplicationProtocol(sslStream);
#endif
        this.m_underlying = underlying;
        this.m_socket = socket ?? throw new ArgumentNullException(nameof(socket));
        this.m_localEndPoint = socket.LocalEndPoint;
        this.m_remoteEndPoint = socket.RemoteEndPoint;
        this.m_sslStream = sslStream;
        this.m_telemetryTransport = socket.AddressFamily == AddressFamily.Unix
            ? TouchSocketDiagnostics.Transports.Unix
            : TouchSocketDiagnostics.Transports.Tcp;
        this.m_telemetryRole = telemetryRole ?? TouchSocketDiagnostics.Roles.Client;
        if (underlying == null)
        {
            this.m_telemetryState = SocketsTelemetry.Default.RecordConnectionOpened(
                this.m_telemetryTransport,
                this.m_telemetryRole,
                out this.m_openedTimestamp);
        }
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
        var completion = Task.WhenAll(receiveTask, this.m_sendTask);
        this.Completion = tls == null ? completion : this.CompleteTlsAsync(completion);
    }

    private async Task CompleteTlsAsync(Task completion)
    {
        try
        {
            await completion.ConfigureDefaultAwait();
        }
        finally
        {
            this.m_tls.Dispose();
            if (this.m_underlying != null)
            {
                await this.m_underlying.Transport.Input.CompleteAsync().ConfigureDefaultAwait();
                await this.m_underlying.CloseAsync("TLS closed").ConfigureDefaultAwait();
            }
        }
    }

    internal bool UseSsl => this.m_tls != null || this.m_sslStream != null;

    /// <inheritdoc/>
    public override string NegotiatedApplicationProtocol { get; }

    /// <inheritdoc/>
    public override SslProtocols NegotiatedTlsProtocol { get; }

    /// <inheritdoc/>
    public override bool IsSessionResumed { get; }

    /// <inheritdoc/>
    public override TlsEarlyDataStatus EarlyDataStatus { get; }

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
        if (this.m_tls != null && Volatile.Read(ref this.m_closeSignaled) == 0)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(5));
            try
            {
                await this.CompleteSendAsync(deadline.Token).ConfigureDefaultAwait();
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                // 关闭阶段对端可能已断开或超时，继续触发关闭并等待收尾与 TLS 资源释放。
            }
            finally
            {
                this.SignalClose(new TransportCloseReason(message));
            }
        }
        else
        {
            this.SignalClose(new TransportCloseReason(message));
        }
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
        this.m_underlying?.Abort(reason.Exception ?? new IOException(reason.Message));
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
            receiver = !this.UseSsl ? SocketReceiver.Rent() : null;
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
                var memory = this.m_tls == null ? writer.GetMemory(receiveBufferSize) : default;
                int count;
                if (this.m_tls != null)
                {
                    count = await this.m_tls.ReceiveAsync(writer, cancellationToken).ConfigureDefaultAwait();
                }
                else if (receiver != null)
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
                if (this.m_underlying == null)
                {
                    SocketsTelemetry.Default.RecordBytesReceived(this.m_telemetryTransport, this.m_telemetryRole, count);
                }

                if (count == memory.Length && receiveBufferSize < this.m_maxBufferSize)
                {
                    receiveBufferSize = Math.Min(this.m_maxBufferSize, Math.Max(receiveBufferSize, memory.Length) * 2);
                }

                if (this.m_tls == null) writer.Advance(count);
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
            if (Interlocked.Decrement(ref this.m_runningLoops) == 0)
            {
                this.RecordConnectionClosedOnce();
            }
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
            sender = !this.UseSsl ? SocketSender.Rent() : null;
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
                        if (this.m_tls != null)
                        {
                            await this.m_tls.SendAsync(buffer, cancellationToken).ConfigureDefaultAwait();
                        }
                        else if (sender is null)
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
                        if (this.m_underlying == null)
                        {
                            SocketsTelemetry.Default.RecordBytesSent(this.m_telemetryTransport, this.m_telemetryRole, buffer.Length);
                        }
                    }
                    if (result.IsCompleted)
                    {
                        if (this.m_tls != null)
                        {
                            await this.m_tls.ShutdownAsync(cancellationToken).ConfigureDefaultAwait();
                            if (this.m_underlying != null)
                                await this.m_underlying.CompleteSendAsync(cancellationToken).ConfigureDefaultAwait();
                        }
                        else if (this.m_sslStream != null)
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
            // TLS 双向独立关闭。发送 close_notify 后仍允许对端发完剩余的应用数据。
            if (this.m_tls == null && !this.m_carriesTls)
                this.m_input.Writer.CancelPendingFlush();
            if (Interlocked.Decrement(ref this.m_runningLoops) == 0)
            {
                this.RecordConnectionClosedOnce();
            }
        }
    }

    private void RecordConnectionClosedOnce()
    {
        if (this.m_telemetryState != 0)
        {
            SocketsTelemetry.Default.RecordConnectionClosed(
                this.m_telemetryState,
                this.m_telemetryTransport,
                this.m_telemetryRole,
                this.m_openedTimestamp,
                this.CloseReason);
        }
    }
}
