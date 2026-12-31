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

using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography.X509Certificates;

namespace TouchSocket.Sockets;

/// <summary>监听 TCP Socket 并将已建立的连接交给上层协议。</summary>
/// <remarks>启用 TLS 时各连接独立握手，<see cref="AcceptAsync"/> 按握手完成的先后返回，慢连接不影响其他连接。</remarks>
public sealed class TcpTransportListener : ITransportListener
{
    /// <summary>握手中与等待领取的 TLS 连接总数上限，达到后暂停接收，由系统监听队列承接。</summary>
    private const int MaxPendingTlsConnections = 256;
    private readonly IPEndPoint m_endPoint;
    private readonly bool m_requiresSsl;
    private TimeSpan m_handshakeTimeout;
    private ServiceSslOption m_ssl;
    private Func<ServiceSslOption, ITlsEngine> m_createEngine;
    private readonly CancellationTokenSource m_stopped = new();
    private readonly object m_sync = new();
    private readonly AsyncQueue<TlsAcceptResult> m_tlsResults = new();
    private readonly SemaphoreSlim m_tlsSlots = new(MaxPendingTlsConnections, MaxPendingTlsConnections);
    private Task m_tlsAcceptTask;
#if !NET6_0_OR_GREATER
    private readonly SemaphoreSlim m_acceptGate = new(1, 1);
    private Task<Socket> m_pendingAccept;
#endif
    private Socket m_listener;
    private bool m_isStopped;
    private bool m_noDelay;

    /// <summary>监听队列长度，在启动时读取。</summary>
    public int Backlog { get; set; } = int.MaxValue;
    /// <summary>是否禁用已接受连接的 Nagle 算法，在启动时读取。</summary>
    public bool NoDelay { get; set; } = true;
    /// <summary>是否允许复用本地地址，在启动时读取。</summary>
    public bool ReuseAddress { get; set; }

    /// <summary>创建监听器。地址必须是 IP，端口 0 由系统分配。</summary>
    public TcpTransportListener(IPHost host)
        : this(GetEndPoint(host))
    {
        this.m_requiresSsl = host.IsSsl;
    }

    /// <summary>使用 IP 端点创建监听器，支持 IPv4、IPv6 和端口 0；提供证书选项时启用 TLS。</summary>
    /// <param name="endPoint">本地 IP 端点；不支持 DNS 或其他端点类型。</param>
    public TcpTransportListener(EndPoint endPoint)
    {
        if (endPoint is null)
        {
            throw new ArgumentNullException(nameof(endPoint));
        }
        if (endPoint is not IPEndPoint ipEndPoint)
        {
            throw new ArgumentException(TouchSocket.Core.Strings.TcpListenerEndpointMustBeIp, nameof(endPoint));
        }
        // 保存构造时的地址与端口，避免调用方修改端点后改变尚未启动的监听。
        this.m_endPoint = new IPEndPoint(ipEndPoint.Address, ipEndPoint.Port);
    }

    private static EndPoint GetEndPoint(IPHost host)
    {
        if (host is null)
        {
            throw new ArgumentNullException(nameof(host));
        }

        return host.EndPoint as IPEndPoint ?? throw new ArgumentException(TouchSocket.Core.Strings.TcpListenerAddressMustBeIp, nameof(host));
    }

    /// <summary>可选的服务器 TLS 配置；启动时复制，默认不启用 TLS。</summary>
    public ServiceSslOption ServiceSslOption { get; set; }

    /// <summary>按服务端偏好排序的 TLS 应用协议。非 null 时覆盖 ServiceSslOption 中的列表，启动时复制。</summary>
    public IList<string> ApplicationProtocols { get; set; }

    /// <summary>启动时保存的 TLS 引擎工厂。指定后为每条连接创建独立引擎，连接负责释放引擎。</summary>
    public Func<ServiceSslOption, ITlsEngine> TlsEngineFactory { get; set; }

    /// <summary>TLS 握手超时，默认 10 秒；启动时校验并复制。</summary>
    public TimeSpan HandshakeTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>启动后的实际监听地址。</summary>
    public EndPoint LocalEndPoint
    {
        get
        {
            lock (this.m_sync)
            {
                return this.m_listener?.LocalEndPoint ?? this.m_endPoint;
            }
        }
    }

    /// <inheritdoc/>
    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (this.m_sync)
        {
            if (this.m_isStopped)
            {
                throw new InvalidOperationException(TouchSocket.Core.Strings.ListenerCannotRestart);
            }
            if (this.m_listener != null)
            {
                return Task.CompletedTask;
            }

            var timeout = this.HandshakeTimeout;
            if (timeout <= TimeSpan.Zero || timeout.TotalMilliseconds > int.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(this.HandshakeTimeout));
            }

            var ssl = this.ServiceSslOption;
            var createEngine = this.TlsEngineFactory;
            if (createEngine != null) ssl ??= new ServiceSslOption();
            if (this.m_requiresSsl && ssl is null)
            {
                throw new InvalidOperationException(TouchSocket.Core.Strings.TlsServerCertificateRequired);
            }

            if (ssl != null)
            {
                ssl = new ServiceSslOption
                {
                    ApplicationProtocols = (this.ApplicationProtocols ?? ssl.ApplicationProtocols)?.ToArray(),
                    AllowTlsResume = ssl.AllowTlsResume,
                    MaxEarlyDataSize = ssl.MaxEarlyDataSize,
                    Certificate = ssl.Certificate,
                    ClientCertificateRequired = ssl.ClientCertificateRequired,
                    SslProtocols = ssl.SslProtocols,
                    CheckCertificateRevocation = ssl.CheckCertificateRevocation,
                    CertificateValidationCallback = ssl.CertificateValidationCallback,
#if NET6_0_OR_GREATER
                    ServerCertificateSelectionCallback = ssl.ServerCertificateSelectionCallback,
#endif
                };
            }
            var socket = new Socket(this.m_endPoint.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, this.ReuseAddress);
                socket.Bind(this.m_endPoint);
                socket.Listen(this.Backlog);
                this.m_noDelay = this.NoDelay;
                this.m_ssl = ssl;
                this.m_createEngine = createEngine;
                this.m_handshakeTimeout = timeout;
                this.m_listener = socket;
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public async Task<TransportConnection> AcceptAsync(CancellationToken cancellationToken = default)
    {
        Socket listener;
        CancellationTokenSource linked = null;
        lock (this.m_sync)
        {
            if (this.m_isStopped)
            {
                return null;
            }
            listener = this.m_listener ?? throw new InvalidOperationException(TouchSocket.Core.Strings.ListenerNotStarted);
            if (this.m_ssl is null)
            {
                linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, this.m_stopped.Token);
            }
            else if (this.m_tlsAcceptTask is null)
            {
                var stoppedToken = this.m_stopped.Token;
                this.m_tlsAcceptTask = Task.Run(() => this.AcceptTlsLoopAsync(listener, stoppedToken));
            }
        }

        if (linked is null)
        {
            // 停止监听会完成队列，使等待中的调用取消。
            var result = await this.m_tlsResults.DequeueAsync(cancellationToken).ConfigureDefaultAwait();
            return result.Claim(this.m_tlsSlots);
        }

        using (linked)
        {
            var token = linked.Token;
            token.ThrowIfCancellationRequested();
            Socket socket;
            try
            {
                socket = await this.AcceptCoreAsync(listener, token).ConfigureDefaultAwait();
            }
            catch (Exception) when (token.IsCancellationRequested)
            {
                throw new OperationCanceledException(token);
            }

            try
            {
                token.ThrowIfCancellationRequested();
                socket.NoDelay = this.m_noDelay;
                return new TcpTransportConnection(socket, null, null, TouchSocketDiagnostics.Roles.Server);
            }
            catch
            {
                socket.SafeDispose();
                throw;
            }
        }
    }

    private Task<Socket> AcceptCoreAsync(Socket listener, CancellationToken cancellationToken)
    {
#if NET6_0_OR_GREATER
        return listener.AcceptAsync(cancellationToken).AsTask();
#else
        return this.AcceptSocketAsync(listener, cancellationToken);
#endif
    }

    private async Task AcceptTlsLoopAsync(Socket listener, CancellationToken stoppedToken)
    {
        try
        {
            while (true)
            {
                await this.m_tlsSlots.WaitAsync(stoppedToken).ConfigureDefaultAwait();
                Socket socket;
                try
                {
                    socket = await this.AcceptCoreAsync(listener, stoppedToken).ConfigureDefaultAwait();
                }
                catch (Exception ex) when (!stoppedToken.IsCancellationRequested)
                {
                    // 监听错误交给一次 AcceptAsync，被领取后再重试，既不会空转也不会丢失后续连接。
                    var failure = new TlsAcceptResult(ex);
                    if (!this.m_tlsResults.TryEnqueue(failure))
                    {
                        return;
                    }
                    await failure.Claimed.WithCancellation(stoppedToken).ConfigureDefaultAwait();
                    continue;
                }

                _ = this.HandshakeAsync(socket, stoppedToken);
            }
        }
        catch (Exception) when (stoppedToken.IsCancellationRequested)
        {
            // 停止监听。
        }
    }

    private async Task HandshakeAsync(Socket socket, CancellationToken stoppedToken)
    {
        TcpTransportConnection connection;
        SslStream ssl = null;
        try
        {
            socket.NoDelay = this.m_noDelay;
            var option = this.m_ssl;
            if (this.m_createEngine != null)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppedToken);
                timeout.CancelAfter(this.m_handshakeTimeout);
                connection = await TcpTransportConnection.CreateTlsAsync(socket, this.m_createEngine(option), null, timeout.Token, null, TouchSocketDiagnostics.Roles.Server).ConfigureDefaultAwait();
            }
            else
            {
                ssl = new SslStream(new NetworkStream(socket), false, option.CertificateValidationCallback);
                await this.AuthenticateAsync(socket, ssl, option, stoppedToken).ConfigureDefaultAwait();
                connection = new TcpTransportConnection(socket, ssl, null, TouchSocketDiagnostics.Roles.Server);
            }
        }
        catch
        {
            // 单个连接握手失败不影响其他连接。
            ssl.SafeDispose();
            socket.SafeDispose();
            this.m_tlsSlots.Release();
            return;
        }

        // 连接被领取后才归还名额，未领取的连接不会无限堆积。
        if (!this.m_tlsResults.TryEnqueue(new TlsAcceptResult(connection)))
        {
            await DisposeUnclaimedAsync(connection).ConfigureDefaultAwait();
        }
    }

    private static async Task DisposeUnclaimedAsync(TransportConnection connection)
    {
        try
        {
            connection.Abort(new ObjectDisposedException(nameof(TcpTransportListener)));
            try
            {
                await connection.Transport.Input.CompleteAsync().ConfigureDefaultAwait();
                await connection.Transport.Output.CompleteAsync().ConfigureDefaultAwait();
            }
            finally
            {
                await connection.DisposeAsync().ConfigureDefaultAwait();
            }
        }
        catch
        {
            // 连接未交给上层，关闭错误无处通知。
        }
    }

    /// <summary>一次 TLS 接收的结果：握手完成的连接，或监听错误。</summary>
    private sealed class TlsAcceptResult
    {
        private readonly TransportConnection m_connection;
        private readonly ExceptionDispatchInfo m_error;
        private readonly TaskCompletionSource<bool> m_claimed;

        public TlsAcceptResult(TransportConnection connection)
        {
            this.m_connection = connection;
        }

        public TlsAcceptResult(Exception error)
        {
            this.m_error = ExceptionDispatchInfo.Capture(error);
            this.m_claimed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        public Task Claimed => this.m_claimed.Task;

        public TransportConnection Claim(SemaphoreSlim slots)
        {
            slots.Release();
            this.m_claimed?.TrySetResult(true);
            this.m_error?.Throw();
            return this.m_connection;
        }

        public void Discard()
        {
            if (this.m_connection != null)
            {
                _ = DisposeUnclaimedAsync(this.m_connection);
            }
        }
    }

    /// <inheritdoc/>
    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        this.Dispose();
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Socket listener;
#if !NET6_0_OR_GREATER
        Task<Socket> pending;
#endif
        lock (this.m_sync)
        {
            if (this.m_isStopped)
            {
                return;
            }
            this.m_isStopped = true;
            listener = this.m_listener;
            this.m_listener = null;
#if !NET6_0_OR_GREATER
            pending = this.m_pendingAccept;
            this.m_pendingAccept = null;
#endif
        }

        this.m_stopped.SafeCancel();
        listener.SafeDispose();
        this.m_stopped.Dispose();
        this.m_tlsResults.Complete();
        while (this.m_tlsResults.TryDequeue(out var result))
        {
            result.Discard();
        }
#if !NET6_0_OR_GREATER
        if (pending != null)
        {
            _ = DisposePendingAcceptAsync(pending);
        }
#endif
    }

    private async Task AuthenticateAsync(Socket socket, SslStream ssl, ServiceSslOption option, CancellationToken cancellationToken)
    {
        using var tlsScope = SocketsTelemetry.Default.StartTlsHandshake(TouchSocketDiagnostics.Roles.Server, SocketsTelemetry.TlsEngineSslStream);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(this.m_handshakeTimeout);
        try
        {
#if NET6_0_OR_GREATER
            var selectCertificate = option.ServerCertificateSelectionCallback;
            await ssl.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
            {
                ServerCertificate = selectCertificate is null ? option.Certificate : null,
#if NET8_0_OR_GREATER
                AllowTlsResume = option.AllowTlsResume,
#endif
                ApplicationProtocols = option.GetNativeApplicationProtocols(),
                ServerCertificateSelectionCallback = selectCertificate is null ? null : (sender, name) => selectCertificate(sender, name) ?? option.Certificate,
                ClientCertificateRequired = option.ClientCertificateRequired,
                EnabledSslProtocols = option.SslProtocols,
                CertificateRevocationCheckMode = option.CheckCertificateRevocation ? X509RevocationMode.Online : X509RevocationMode.NoCheck
            }, timeout.Token).ConfigureDefaultAwait();
            timeout.Token.ThrowIfCancellationRequested();
            tlsScope.Complete(ssl.SslProtocol, false, InternalTcpTransport.GetNegotiatedApplicationProtocol(ssl));
#else
            using (timeout.Token.Register(() => socket.SafeDispose()))
            {
                await ssl.AuthenticateAsServerAsync(option.Certificate, option.ClientCertificateRequired, option.SslProtocols,
                    option.CheckCertificateRevocation).ConfigureDefaultAwait();
            }
            timeout.Token.ThrowIfCancellationRequested();
            tlsScope.Complete(ssl.SslProtocol, false, null);
#endif
        }
        catch (Exception ex)
        {
            tlsScope.Fail(ex);
            throw;
        }
    }

#if !NET6_0_OR_GREATER
    private async Task<Socket> AcceptSocketAsync(Socket listener, CancellationToken cancellationToken)
    {
        await this.m_acceptGate.WaitAsync(cancellationToken).ConfigureDefaultAwait();
        Task<Socket> pending = null;
        try
        {
            lock (this.m_sync)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (this.m_isStopped)
                {
                    throw new OperationCanceledException(cancellationToken);
                }
                // 旧框架无法取消 Socket Accept。保留挂起操作供下一次调用接管。
                pending = this.m_pendingAccept ??= Task.Factory.FromAsync(listener.BeginAccept, listener.EndAccept, null);
            }

            var socket = await pending.WithCancellation(cancellationToken).ConfigureDefaultAwait();
            lock (this.m_sync)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (this.m_pendingAccept != pending)
                {
                    throw new OperationCanceledException(cancellationToken);
                }
                this.m_pendingAccept = null;
            }
            return socket;
        }
        finally
        {
            if (pending is { IsFaulted: true })
            {
                lock (this.m_sync)
                {
                    if (this.m_pendingAccept == pending)
                    {
                        this.m_pendingAccept = null;
                    }
                }
            }
            this.m_acceptGate.Release();
        }
    }

    private static async Task DisposePendingAcceptAsync(Task<Socket> pending)
    {
        try
        {
            var socket = await pending.ConfigureDefaultAwait();
            socket.SafeDispose();
        }
        catch
        {
            // 关闭监听 Socket 会使挂起的 Accept 失败。
        }
    }
#endif
}
