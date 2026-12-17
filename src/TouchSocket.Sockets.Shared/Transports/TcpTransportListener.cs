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
using System.Security.Cryptography.X509Certificates;

namespace TouchSocket.Sockets;

/// <summary>监听 TCP Socket 并将已建立的连接交给上层协议。</summary>
public sealed class TcpTransportListener : ITransportListener
{
    private readonly IPEndPoint m_endPoint;
    private readonly bool m_requiresSsl;
    private TimeSpan m_handshakeTimeout;
    private ServiceSslOption m_ssl;
    private readonly CancellationTokenSource m_stopped = new();
    private readonly object m_sync = new();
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
            if (this.m_requiresSsl && ssl is null)
            {
                throw new InvalidOperationException(TouchSocket.Core.Strings.TlsServerCertificateRequired);
            }

            if (ssl != null)
            {
                ssl = new ServiceSslOption
                {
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
        CancellationTokenSource linked;
        lock (this.m_sync)
        {
            if (this.m_isStopped)
            {
                return null;
            }
            listener = this.m_listener ?? throw new InvalidOperationException(TouchSocket.Core.Strings.ListenerNotStarted);
            linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, this.m_stopped.Token);
        }

        using (linked)
        {
            var token = linked.Token;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                Socket socket;
                try
                {
#if NET6_0_OR_GREATER
                    socket = await listener.AcceptAsync(token).ConfigureDefaultAwait();
#else
                    socket = await this.AcceptSocketAsync(listener, token).ConfigureDefaultAwait();
#endif
                }
                catch (Exception) when (token.IsCancellationRequested)
                {
                    throw new OperationCanceledException(token);
                }

                SslStream ssl = null;
                try
                {
                    token.ThrowIfCancellationRequested();
                    socket.NoDelay = this.m_noDelay;
                    if (this.m_ssl is { } option)
                    {
                        ssl = new SslStream(new NetworkStream(socket), false, option.CertificateValidationCallback);
                        await this.AuthenticateAsync(socket, ssl, option, token).ConfigureDefaultAwait();
                    }

                    token.ThrowIfCancellationRequested();
                    return new TcpTransportConnection(socket, ssl);
                }
                catch
                {
                    ssl.SafeDispose();
                    socket.SafeDispose();
                    token.ThrowIfCancellationRequested();
                    if (this.m_ssl is null)
                    {
                        throw;
                    }
                    // TLS 握手失败后可以继续接受其他连接。
                }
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
#if !NET6_0_OR_GREATER
        if (pending != null)
        {
            _ = DisposePendingAcceptAsync(pending);
        }
#endif
    }

    private async Task AuthenticateAsync(Socket socket, SslStream ssl, ServiceSslOption option, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(this.m_handshakeTimeout);
#if NET6_0_OR_GREATER
        var selectCertificate = option.ServerCertificateSelectionCallback;
        await ssl.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
        {
            ServerCertificate = selectCertificate is null ? option.Certificate : null,
            ServerCertificateSelectionCallback = selectCertificate is null ? null : (sender, name) => selectCertificate(sender, name) ?? option.Certificate,
            ClientCertificateRequired = option.ClientCertificateRequired,
            EnabledSslProtocols = option.SslProtocols,
            CertificateRevocationCheckMode = option.CheckCertificateRevocation ? X509RevocationMode.Online : X509RevocationMode.NoCheck
        }, timeout.Token).ConfigureDefaultAwait();
#else
        using (timeout.Token.Register(() => socket.SafeDispose()))
        {
            await ssl.AuthenticateAsServerAsync(option.Certificate, option.ClientCertificateRequired, option.SslProtocols,
                option.CheckCertificateRevocation).ConfigureDefaultAwait();
        }
#endif
        timeout.Token.ThrowIfCancellationRequested();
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
