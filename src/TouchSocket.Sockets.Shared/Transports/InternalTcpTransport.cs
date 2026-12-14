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
using System.Security.Cryptography.X509Certificates;

namespace TouchSocket.Sockets;

internal sealed class InternalTcpTransport : BaseTransport, IReceiveClosedClient
{
    private readonly bool m_bufferOnDemand;
    private readonly object m_closeTaskLock = new object();
    private readonly TcpCore m_tcpCore;
    private PipeReader m_reader;
    /// <summary>缓存按需创建的接收令牌，调用方可在连接关闭后继续使用它。</summary>
    private CancellationToken m_receiveClosedToken;
    private Task m_shutdownTask;
    /// <summary>待关闭的套接字，由取得引用的调用方负责释放。</summary>
    private Socket m_socket;
    private PipeWriter m_writer;

    public InternalTcpTransport(TcpCore tcpCore, TransportOption option) : base(option)
    {
        this.m_tcpCore = tcpCore ?? throw new ArgumentNullException(nameof(tcpCore));
        this.m_socket = tcpCore.Socket;
        this.m_bufferOnDemand = option.BufferOnDemand;
        this.Start();
        // 注意：DebugLog 在 Start() 之后由外部注入，Start() 内的日志不会记录
    }

    /// <summary>
    /// 获取用于读取数据的管道读取器
    /// </summary>
    public override PipeReader Reader => this.m_reader ?? base.Reader;

    /// <inheritdoc/>
    /// <remarks>在线程池执行取消回调，使套接字收发任务可以独立退出。</remarks>
    public CancellationToken ReceiveClosedToken
    {
        get
        {
            lock (this.m_closeTaskLock)
            {
                if (this.m_receiveClosedToken.CanBeCanceled)
                {
                    return this.m_receiveClosedToken;
                }

                var receiveTask = this.ReceiveTask;
                if (receiveTask.IsCompleted)
                {
                    return new CancellationToken(canceled: true);
                }

                var source = new CancellationTokenSource();
                this.m_receiveClosedToken = source.Token;
                _ = receiveTask.ContinueWith(static (_, state) => { ((CancellationTokenSource)state).SafeCancel(); },
                    source, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
                return this.m_receiveClosedToken;
            }
        }
    }

    /// <summary>
    /// 获取是否使用SSL
    /// </summary>
    public bool UseSsl { get; private set; }

    /// <summary>
    /// 获取用于写入数据的管道写入器
    /// </summary>
    public override PipeWriter Writer => this.m_writer ?? base.Writer;

    /// <summary>
    /// 服务端SSL认证
    /// </summary>
    /// <param name="sslOption">SSL配置选项</param>
    public async Task AuthenticateAsync(ServiceSslOption sslOption)
    {
        if (this.UseSsl)
        {
            return;
        }
        var sourceStream = new TransportStream(this);
        SslStream sslStream;
#if NET6_0_OR_GREATER
        if (sslOption.ServerCertificateSelectionCallback != null)
        {
            sslStream = new SslStream(sourceStream, false);
        }
        else
#endif
        if (sslOption.CertificateValidationCallback != null)
        {
            sslStream = new SslStream(sourceStream, false, sslOption.CertificateValidationCallback);
        }
        else
        {
            sslStream = new SslStream(sourceStream, false);
        }

#if NET6_0_OR_GREATER
        if (sslOption.ServerCertificateSelectionCallback != null)
        {
            var serverCertificate = sslOption.Certificate;
            var serverCertificateSelectionCallback = sslOption.ServerCertificateSelectionCallback;
            await sslStream.AuthenticateAsServerAsync(new SslServerAuthenticationOptions()
            {
                ServerCertificateSelectionCallback = (sender, hostName) => serverCertificateSelectionCallback(sender, hostName) ?? serverCertificate,
                RemoteCertificateValidationCallback = sslOption.CertificateValidationCallback,
                ClientCertificateRequired = sslOption.ClientCertificateRequired,
                EnabledSslProtocols = sslOption.SslProtocols,
                CertificateRevocationCheckMode = sslOption.CheckCertificateRevocation ? X509RevocationMode.Online : X509RevocationMode.NoCheck
            }).ConfigureDefaultAwait();
        }
        else
#endif
        {
            await sslStream.AuthenticateAsServerAsync(sslOption.Certificate, sslOption.ClientCertificateRequired
                , sslOption.SslProtocols
                , sslOption.CheckCertificateRevocation).ConfigureDefaultAwait();
        }

        this.m_reader = PipeReader.Create(sslStream);
        this.m_writer = PipeWriter.Create(sslStream);
        this.UseSsl = true;
    }

    /// <summary>
    /// 客户端SSL认证
    /// </summary>
    /// <param name="sslOption">SSL配置选项</param>
    public async Task AuthenticateAsync(ClientSslOption sslOption)
    {
        if (this.UseSsl)
        {
            return;
        }
        var sourceStream = new TransportStream(this);
        SslStream sslStream;
        if (sslOption.CertificateValidationCallback != null)
        {
            sslStream = new SslStream(sourceStream, false, sslOption.CertificateValidationCallback);
        }
        else
        {
            sslStream = new SslStream(sourceStream, false);
        }

        await sslStream.AuthenticateAsClientAsync(sslOption.TargetHost, sslOption.ClientCertificates, sslOption.SslProtocols, sslOption.CheckCertificateRevocation).ConfigureDefaultAwait();

        this.m_reader = PipeReader.Create(sslStream);
        this.m_writer = PipeWriter.Create(sslStream);
        this.UseSsl = true;
    }

    /// <summary>停止底层收发并唤醒明文和 TLS 的挂起读写。传输故障可中止正在排空的主动关闭。</summary>
    /// <param name="error">传输故障。正常关闭时发送 FIN 并给剩余数据留出发送时间。</param>
    private void StopTransport(Exception error = null)
    {
        if (error != null)
        {
            var message = error is SocketException ? TouchSocket.Core.Strings.RemoteEndpointDisconnected : error.Message;
            this.TrySetClosedEventArgs(new ClosedEventArgs(message, error));
        }

        var socket = Interlocked.Exchange(ref this.m_socket, null);
        if (socket == null)
        {
            return;
        }

        try
        {
            this.SignalClose();
        }
        finally
        {
            try
            {
                if (error == null && socket.Connected)
                {
                    socket.LingerState = new LingerOption(true, 1);
                    socket.Shutdown(SocketShutdown.Send);
                }
            }
            catch
            {
            }

            try
            {
                socket.Close(error == null ? 1000 : 0);
            }
            catch
            {
            }

            this.m_reader?.CancelPendingRead();
            this.m_writer?.CancelPendingFlush();
        }
    }

    /// <inheritdoc/>
    public override async Task<Result> CloseAsync(string msg, CancellationToken cancellationToken = default)
    {
        try
        {
            if (this.TryBeginClose(msg) && Volatile.Read(ref this.m_socket) != null)
            {
                try
                {
                    // SendAsync 完成仅表示写入管道，关闭前必须等待底层发送完成。
                    await this.WriteLocker.WaitAsync(cancellationToken).ConfigureDefaultAwait();
                    try
                    {
                        if (this.m_writer != null)
                        {
                            await this.m_writer.FlushAsync(cancellationToken).ConfigureDefaultAwait();
                        }
                        await this.CompleteSendAsync(cancellationToken).ConfigureDefaultAwait();
                    }
                    finally
                    {
                        this.WriteLocker.Release();
                    }
                }
                finally
                {
                    this.StopTransport();
                }
            }

            Task shutdownTask;
            lock (this.m_closeTaskLock)
            {
                this.m_shutdownTask ??= this.ShutdownAsync();
                shutdownTask = this.m_shutdownTask;
            }

            await shutdownTask.WithCancellation(cancellationToken).ConfigureDefaultAwait();
            return Result.Success;
        }
        catch (Exception ex)
        {
            return Result.FromException(ex);
        }
    }

    /// <summary>
    /// 运行底层接收循环。远端 FIN 完成接收方向，收发故障终止整条连接。
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    protected override async Task RunReceive(CancellationToken cancellationToken)
    {
        var pipeWriter = this.m_pipeReceive.Writer;
        Exception error = null;

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                if (this.m_bufferOnDemand)
                {
                    var waitResult = await this.m_tcpCore.WaitForDataAsync().ConfigureDefaultAwait();

                    if (waitResult.SocketError != SocketError.Success)
                    {
                        error = new SocketException((int)waitResult.SocketError);
                        break;
                    }
                }

                var memory = pipeWriter.GetMemory(this.ReceiveBufferSize);
                var receiveTask = this.m_tcpCore.ReceiveAsync(memory);

                TcpOperationResult result;

                // 快速路径：如果操作同步完成，避免异步机制的开销
                if (receiveTask.IsCompleted)
                {
                    result = receiveTask.Result;
                }
                else
                {
                    // 慢速路径：异步等待
                    result = await receiveTask.ConfigureDefaultAwait();
                }

                if (result.SocketError != SocketError.Success)
                {
                    error = new SocketException((int)result.SocketError);
                    break;
                }

                if (result.BytesTransferred == 0)
                {
                    // 远程连接已断开（收到 FIN）
                    this.TrySetClosedEventArgs(new ClosedEventArgs(TouchSocket.Core.Strings.RemoteEndpointDisconnected));
                    break;
                }

                // 更新接收计数器
                this.m_receiveCounter.Increment(result.BytesTransferred);

                // 推进缓冲区指针
                pipeWriter.Advance(result.BytesTransferred);

                var flushTask = pipeWriter.FlushAsync(cancellationToken);
                var flushResult = flushTask.IsCompleted
                    ? flushTask.Result
                    : await flushTask.ConfigureDefaultAwait();
                if (flushResult.IsCompleted || flushResult.IsCanceled)
                {
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            error = ex;
        }
        finally
        {
            // 无论以何种方式退出（break、return、异常），始终完成管道写入器。
            // 这确保 ReceiveLoopAsync 中的 ReadAsync(CancellationToken.None) 不会永久阻塞：
            // 当 FlushAsync 因 CancelPendingFlush() 返回 IsCanceled=true 而 break 退出时，
            // 若不在此处 Complete，而 CancelPendingRead() 标志已被消费，则 ReceiveLoopAsync 将死锁。
            try
            {
                if (error != null && !cancellationToken.IsCancellationRequested)
                {
                    this.StopTransport(error);
                }
            }
            finally
            {
                await pipeWriter.CompleteAsync(error).ConfigureDefaultAwait();
            }
        }
    }

    /// <summary>
    /// 运行发送循环，写入失败时通知连接关闭。
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    protected override async Task RunSend(CancellationToken cancellationToken)
    {
        var pipeReader = this.m_pipeSend.Reader;
        Exception error = null;

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                //不订阅取消令牌，安全退出。
                var readTask = pipeReader.ReadAsync(CancellationToken.None);

                ReadResult readResult;

                // 快速路径：如果读取同步完成
                if (readTask.IsCompleted)
                {
                    readResult = readTask.Result;
                }
                else
                {
                    // 慢速路径：异步等待
                    readResult = await readTask.ConfigureDefaultAwait();
                }

                if (readResult.IsCanceled)
                {
                    break;
                }

                if (readResult.IsCompleted && readResult.Buffer.IsEmpty)
                {
                    break;
                }

                // 发送数据
                await this.m_tcpCore.SendAsync(readResult.Buffer).ConfigureDefaultAwait();

                // 推进读取位置
                pipeReader.AdvanceTo(readResult.Buffer.End);

                // 更新发送计数器
                this.m_sentCounter.Increment(readResult.Buffer.Length);

                if (readResult.IsCompleted)
                {
                    break;
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            error = ex;
            if (!cancellationToken.IsCancellationRequested)
            {
                this.StopTransport(ex);
            }
        }
        finally
        {
            pipeReader.Complete(error);
            // 完成写入器，确保连接关闭后任何写入操作都会立即抛出异常而不是静默成功。
            // 若不在此处 Complete，pipeReader.Complete() 后 Writer.FlushAsync() 仅返回 IsCompleted=true，
            // 导致调用方误认为写入成功，实际上数据已被丢弃。
            this.m_pipeSend.Writer.Complete();
            // 发送循环退出时取消接收管道的挂起 Flush，
            // 确保 RunReceive 在背压场景（消费方慢导致 FlushAsync 阻塞）下也能立即解除阻塞。
            this.m_pipeReceive.Writer.CancelPendingFlush();
        }
    }

    private async Task ShutdownAsync()
    {

        await this.WaitForTransportClosedAsync().ConfigureDefaultAwait();

        if (this.m_writer != null)
        {
            await this.m_writer.CompleteAsync().ConfigureDefaultAwait();
        }

        if (this.m_reader != null)
        {
            await this.m_reader.CompleteAsync().ConfigureDefaultAwait();
        }

    }
}
