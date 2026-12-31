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

using System.Buffers;
using System.IO.Pipelines;
using System.Net.Sockets;
using System.Security.Authentication;

namespace TouchSocket.Sockets;

/// <summary>直连复用 Socket 收发器。延迟升级通过已建立的双向管道保留预读的密文。</summary>
internal sealed class TcpTlsSession : IDisposable
{
    private const int MaxBatchOutputBytes = 64 * 1024;
    private const int MaxBatchReceiveBytes = 64 * 1024;
    private readonly ITlsEngine m_engine;
    private readonly SemaphoreSlim m_writeLock = new(1, 1);
    private readonly bool m_bufferOnDemand;
    private Socket m_socket;
    private IDuplexPipe m_pipe;
    private SocketReceiver m_receiver;
    private SocketSender m_sender;

    internal TcpTlsSession(ITlsEngine engine, bool bufferOnDemand = false)
    {
        this.m_engine = engine ?? throw new ArgumentNullException(nameof(engine));
        this.m_bufferOnDemand = bufferOnDemand;
    }

    internal string NegotiatedApplicationProtocol => this.m_engine.NegotiatedApplicationProtocol;
    internal SslProtocols NegotiatedProtocol => (this.m_engine as ITlsProtocolEngine)?.NegotiatedProtocol ?? SslProtocols.None;
    internal bool IsSessionResumed => this.m_engine.IsSessionResumed;
    internal TlsEarlyDataStatus EarlyDataStatus => (this.m_engine as ITlsEarlyDataEngine)?.EarlyDataStatus ?? TlsEarlyDataStatus.NotSent;

    public async Task AuthenticateAsync(Socket socket, IDuplexPipe existingPipe, CancellationToken cancellationToken)
    {
        this.m_socket = socket;
        this.m_pipe = existingPipe;
        if (existingPipe == null)
        {
            this.m_receiver = SocketReceiver.Rent();
            this.m_sender = SocketSender.Rent();
        }
        if (this.m_engine.MaxPlaintext <= 0) throw new InvalidOperationException("Invalid TLS plaintext limit.");
        await this.FlushAsync(cancellationToken).ConfigureDefaultAwait();
        while (!this.m_engine.Authenticated)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bool processed;
            try
            {
                processed = this.m_engine.TryProcess(null, out _);
            }
            catch (AuthenticationException) when (!this.m_engine.Output.IsEmpty)
            {
                // 对端可能已经断开，警报发送失败不能覆盖原始认证错误。
                try { await this.FlushAsync(cancellationToken).ConfigureDefaultAwait(); }
                catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException) { }
                throw;
            }
            if (!processed)
            {
                await this.FillAsync(cancellationToken).ConfigureDefaultAwait();
                continue;
            }
            await this.FlushAsync(cancellationToken).ConfigureDefaultAwait();
        }
    }

    public async ValueTask<int> ReceiveAsync(PipeWriter writer, CancellationToken cancellationToken)
    {
        var totalWritten = 0;
        while (!this.m_engine.ReceivedClose)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bool processed;
            int written;
            try
            {
                processed = this.m_engine.TryProcess(writer, out written);
            }
            catch (AuthenticationException)
            {
                await this.TryFlushFatalAlertAsync().ConfigureDefaultAwait();
                throw;
            }
            if (!processed)
            {
                if (totalWritten > 0) return totalWritten;
                await this.FillAsync(cancellationToken).ConfigureDefaultAwait();
                continue;
            }
            totalWritten += written;
            if (this.m_engine.UpdateRequested)
            {
                await this.ControlAsync(false, cancellationToken).ConfigureDefaultAwait();
                if (totalWritten > 0) return totalWritten;
            }
            else if (totalWritten >= MaxBatchReceiveBytes)
            {
                return totalWritten;
            }
        }
        return totalWritten;
    }

    private async ValueTask FillAsync(CancellationToken token)
    {
        var engine = this.m_engine;
        if (this.m_pipe == null)
        {
            if (this.m_bufferOnDemand && engine.Authenticated)
            {
                (engine as ITlsIdleBufferEngine)?.ReleaseIdleInput();
                var waitResult = await this.m_receiver.WaitForDataAsync(this.m_socket).ConfigureDefaultAwait();
                if (waitResult.SocketError != SocketError.Success) throw new SocketException((int)waitResult.SocketError);
            }
            var socketMemory = engine.GetInputMemory();
            if (socketMemory.IsEmpty) throw new InvalidOperationException("No TLS input buffer available.");
            var result = await this.m_receiver.ReceiveAsync(this.m_socket, socketMemory).ConfigureDefaultAwait();
            if (result.SocketError != SocketError.Success) throw new SocketException((int)result.SocketError);
            if (result.BytesTransferred == 0) throw new EndOfStreamException("TLS connection truncated.");
            engine.AdvanceInput(result.BytesTransferred);
            return;
        }
        var memory = engine.GetInputMemory();
        if (memory.IsEmpty) throw new InvalidOperationException("No TLS input buffer available.");
        while (true)
        {
            var read = await this.m_pipe.Input.ReadAsync(token).ConfigureDefaultAwait();
            var data = read.Buffer;
            var count = (int)Math.Min(data.Length, memory.Length);
            try
            {
                if (read.IsCanceled) throw new OperationCanceledException(token);
                if (count > 0)
                {
                    data.Slice(0, count).CopyTo(memory.Span);
                    engine.AdvanceInput(count);
                    return;
                }
                if (read.IsCompleted) throw new EndOfStreamException("TLS tunnel truncated.");
            }
            finally
            {
                this.m_pipe.Input.AdvanceTo(data.GetPosition(count));
            }
        }
    }

    public async ValueTask SendAsync(ReadOnlySequence<byte> data, CancellationToken cancellationToken)
    {
        if (data.IsEmpty) return;
        await this.m_writeLock.WaitAsync(cancellationToken).ConfigureDefaultAwait();
        try
        {
            var maxPlaintext = this.m_engine.MaxPlaintext;
            if (data.IsSingleSegment)
            {
                var remaining = data.First;
                while (!remaining.IsEmpty)
                {
                    var size = Math.Min(maxPlaintext, remaining.Length);
                    this.m_engine.Encrypt(remaining.Span.Slice(0, size));
                    remaining = remaining.Slice(size);
                    if (this.m_engine.Output.Length >= MaxBatchOutputBytes)
                    {
                        await this.FlushAsync(cancellationToken).ConfigureDefaultAwait();
                    }
                }
            }
            else
            {
                using var staging = new ByteBlock(maxPlaintext);
                foreach (var segment in data)
                {
                    var remaining = segment;
                    while (!remaining.IsEmpty)
                    {
                        if (staging.Length == 0 && remaining.Length >= maxPlaintext)
                        {
                            this.m_engine.Encrypt(remaining.Span.Slice(0, maxPlaintext));
                            remaining = remaining.Slice(maxPlaintext);
                        }
                        else
                        {
                            var take = Math.Min(maxPlaintext - staging.Length, remaining.Length);
                            staging.Write(remaining.Span.Slice(0, take));
                            remaining = remaining.Slice(take);
                            if (staging.Length == maxPlaintext)
                            {
                                this.m_engine.Encrypt(staging.Span);
                                staging.Reset();
                            }
                        }
                        if (this.m_engine.Output.Length >= MaxBatchOutputBytes)
                        {
                            await this.FlushAsync(cancellationToken).ConfigureDefaultAwait();
                        }
                    }
                }
                if (staging.Length > 0)
                {
                    this.m_engine.Encrypt(staging.Span);
                }
            }
            await this.FlushAsync(cancellationToken).ConfigureDefaultAwait();
        }
        finally
        {
            this.m_writeLock.Release();
        }
    }

    public Task ShutdownAsync(CancellationToken cancellationToken) => this.ControlAsync(true, cancellationToken);

    private async Task TryFlushFatalAlertAsync()
    {
        if (this.m_engine is not ITlsFatalAlertEngine alerts) return;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        using var registration = deadline.Token.Register(() => this.m_socket.SafeDispose());
        var acquired = false;
        try
        {
            await this.m_writeLock.WaitAsync(deadline.Token).ConfigureDefaultAwait();
            acquired = true;
            if (alerts.TryWriteFatalAlert())
            {
                await this.FlushAsync(deadline.Token).ConfigureDefaultAwait();
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
        {
        }
        finally
        {
            if (acquired) this.m_writeLock.Release();
        }
    }

    private async Task ControlAsync(bool close, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        using var registration = deadline.Token.Register(() => this.m_socket.SafeDispose());
        await this.m_writeLock.WaitAsync(deadline.Token).ConfigureDefaultAwait();
        try
        {
            if (close) this.m_engine.Shutdown();
            else this.m_engine.ReplyToUpdate();
            await this.FlushAsync(deadline.Token).ConfigureDefaultAwait();
        }
        finally
        {
            this.m_writeLock.Release();
        }
    }

    private async ValueTask FlushAsync(CancellationToken token)
    {
        var engine = this.m_engine;
        var data = engine.Output;
        if (data.IsEmpty) return;
        if (this.m_pipe != null)
        {
            var flush = await this.m_pipe.Output.WriteAsync(data, token).ConfigureDefaultAwait();
            if (flush.IsCanceled) throw new OperationCanceledException(token);
            if (flush.IsCompleted) throw new IOException("TLS tunnel closed while sending.");
        }
        else
        {
            while (!data.IsEmpty)
            {
                token.ThrowIfCancellationRequested();
                TcpOperationResult sent;
                try { sent = await this.m_sender.SendAsync(this.m_socket, data).ConfigureDefaultAwait(); }
                finally { this.m_sender.Reset(); }
                if (sent.SocketError != SocketError.Success) throw new SocketException((int)sent.SocketError);
                if (sent.BytesTransferred == 0) throw new IOException("TLS send made no progress.");
                data = data.Slice(sent.BytesTransferred);
            }
        }
        engine.OutputConsumed();
        if (this.m_bufferOnDemand && engine.Authenticated)
        {
            (engine as ITlsIdleBufferEngine)?.ReleaseIdleOutput();
        }
    }

    public void Dispose()
    {
        SocketReceiver.Return(this.m_receiver);
        SocketSender.Return(this.m_sender);
        this.m_engine?.Dispose();
        this.m_writeLock.Dispose();
    }
}
