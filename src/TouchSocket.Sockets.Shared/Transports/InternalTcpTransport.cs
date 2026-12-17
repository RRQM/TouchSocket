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

/// <summary>
/// 将 <see cref="TcpTransportConnection"/> 适配为传统 TCP 会话使用的 <see cref="ITransport"/>。
/// </summary>
internal sealed class InternalTcpTransport : SafetyDisposableObject, ITransport, IReceiveClosed
{
    private static readonly ClosedEventArgs s_defaultClosedEventArgs = new(TouchSocket.Core.Strings.RemoteEndpointDisconnected);
    private readonly TcpTransportConnection m_connection;
    private readonly SemaphoreSlim m_readLocker = new(1, 1);
    private readonly SemaphoreSlim m_writeLocker = new(1, 1);
    private readonly object m_closeTaskLock = new();
    private ClosedEventArgs m_closedEventArgs;
    private int m_closeSignaled;
    private Task m_shutdownTask;
    private PipeReader m_sslReader;
    private PipeWriter m_sslWriter;
    private SslStream m_upgradedSslStream;
    private bool m_useSsl;

    public InternalTcpTransport(TcpTransportConnection connection)
    {
        this.m_connection = connection ?? throw new ArgumentNullException(nameof(connection));
        this.m_useSsl = connection.UseSsl;
    }

    public PipeReader Reader => this.m_sslReader ?? this.m_connection.Transport.Input;

    public PipeWriter Writer => this.m_sslWriter ?? this.m_connection.Transport.Output;

    public SemaphoreSlim ReadLocker => this.m_readLocker;

    public SemaphoreSlim WriteLocker => this.m_writeLocker;

    public CancellationToken ClosedToken => this.m_connection.ConnectionClosed;

    public CancellationToken ReceiveClosedToken => this.m_connection.ReceiveClosedToken;

    public bool UseSsl => this.m_useSsl;

    public DateTimeOffset LastReceivedTime => this.m_connection.LastReceivedTime;

    public DateTimeOffset LastSentTime => this.m_connection.LastSentTime;

    public ClosedEventArgs ClosedEventArgs
    {
        get
        {
            if (this.m_closedEventArgs != null)
            {
                return this.m_closedEventArgs;
            }

            if (this.m_connection.CloseReason is { } reason)
            {
                return new ClosedEventArgs(reason.Message, reason.Exception);
            }

            return s_defaultClosedEventArgs;
        }
    }

    public bool TrySetClosedEventArgs(ClosedEventArgs e)
    {
        if (Interlocked.CompareExchange(ref this.m_closedEventArgs, e, null) == null)
        {
            this.m_connection.TrySetCloseReason(new TransportCloseReason(e.Message, e.Exception));
            return true;
        }

        return false;
    }

    /// <summary>
    /// 在建立 <see cref="TcpTransportConnection"/> 前执行客户端单 Pipe TLS 握手。
    /// </summary>
    public static async Task<SslStream> AuthenticateAsClientAsync(Socket socket, ClientSslOption sslOption, CancellationToken cancellationToken = default)
    {
        var sslStream = sslOption.CertificateValidationCallback != null
            ? new SslStream(new NetworkStream(socket), false, sslOption.CertificateValidationCallback)
            : new SslStream(new NetworkStream(socket), false);

        try
        {
#if NET6_0_OR_GREATER
            await sslStream.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
            {
                TargetHost = sslOption.TargetHost,
                ClientCertificates = sslOption.ClientCertificates,
                EnabledSslProtocols = sslOption.SslProtocols,
                CertificateRevocationCheckMode = sslOption.CheckCertificateRevocation ? X509RevocationMode.Online : X509RevocationMode.NoCheck
            }, cancellationToken).ConfigureDefaultAwait();
#else
            using (cancellationToken.Register(() => socket.SafeDispose()))
            {
                await sslStream.AuthenticateAsClientAsync(
                    sslOption.TargetHost,
                    sslOption.ClientCertificates,
                    sslOption.SslProtocols,
                    sslOption.CheckCertificateRevocation).ConfigureDefaultAwait();
            }
#endif
            return sslStream;
        }
        catch
        {
            sslStream.SafeDispose();
            throw;
        }
    }

    /// <summary>
    /// 在建立 <see cref="TcpTransportConnection"/> 前执行服务端单 Pipe TLS 握手。
    /// </summary>
    public static async Task<SslStream> AuthenticateAsServerAsync(Socket socket, ServiceSslOption sslOption, CancellationToken cancellationToken = default)
    {
        var sslStream = sslOption.CertificateValidationCallback != null
            ? new SslStream(new NetworkStream(socket), false, sslOption.CertificateValidationCallback)
            : new SslStream(new NetworkStream(socket), false);

        try
        {
#if NET6_0_OR_GREATER
            if (sslOption.ServerCertificateSelectionCallback != null)
            {
                var serverCertificate = sslOption.Certificate;
                var serverCertificateSelectionCallback = sslOption.ServerCertificateSelectionCallback;
                await sslStream.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
                {
                    ServerCertificateSelectionCallback = (sender, hostName) => serverCertificateSelectionCallback(sender, hostName) ?? serverCertificate,
                    RemoteCertificateValidationCallback = sslOption.CertificateValidationCallback,
                    ClientCertificateRequired = sslOption.ClientCertificateRequired,
                    EnabledSslProtocols = sslOption.SslProtocols,
                    CertificateRevocationCheckMode = sslOption.CheckCertificateRevocation ? X509RevocationMode.Online : X509RevocationMode.NoCheck
                }, cancellationToken).ConfigureDefaultAwait();
            }
            else
            {
                await sslStream.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
                {
                    ServerCertificate = sslOption.Certificate,
                    RemoteCertificateValidationCallback = sslOption.CertificateValidationCallback,
                    ClientCertificateRequired = sslOption.ClientCertificateRequired,
                    EnabledSslProtocols = sslOption.SslProtocols,
                    CertificateRevocationCheckMode = sslOption.CheckCertificateRevocation ? X509RevocationMode.Online : X509RevocationMode.NoCheck
                }, cancellationToken).ConfigureDefaultAwait();
            }
#else
            using (cancellationToken.Register(() => socket.SafeDispose()))
            {
                await sslStream.AuthenticateAsServerAsync(
                    sslOption.Certificate,
                    sslOption.ClientCertificateRequired,
                    sslOption.SslProtocols,
                    sslOption.CheckCertificateRevocation).ConfigureDefaultAwait();
            }
#endif
            return sslStream;
        }
        catch
        {
            sslStream.SafeDispose();
            throw;
        }
    }

    /// <summary>
    /// 延迟客户端 TLS 升级（用于代理隧道 CONNECT 等已建立明文连接后升级的场景）。
    /// </summary>
    public async Task AuthenticateAsync(ClientSslOption sslOption)
    {
        if (this.m_useSsl)
        {
            return;
        }

        var sourceStream = new TransportStream(this);
        var sslStream = sslOption.CertificateValidationCallback != null
            ? new SslStream(sourceStream, false, sslOption.CertificateValidationCallback)
            : new SslStream(sourceStream, false);

        try
        {
            await sslStream.AuthenticateAsClientAsync(
                sslOption.TargetHost,
                sslOption.ClientCertificates,
                sslOption.SslProtocols,
                sslOption.CheckCertificateRevocation).ConfigureDefaultAwait();

            this.m_upgradedSslStream = sslStream;
            this.m_sslReader = PipeReader.Create(sslStream);
            this.m_sslWriter = PipeWriter.Create(sslStream);
            this.m_useSsl = true;
        }
        catch
        {
            sslStream.SafeDispose();
            throw;
        }
    }

    public Task CompleteSendAsync(CancellationToken cancellationToken = default)
    {
        return this.m_connection.CompleteSendAsync(cancellationToken);
    }

    public async Task<Result> CloseAsync(string msg, CancellationToken cancellationToken = default)
    {
        try
        {
            this.TrySetClosedEventArgs(new ClosedEventArgs(msg));

            if (Interlocked.CompareExchange(ref this.m_closeSignaled, 1, 0) == 0)
            {
                try
                {
                    await this.m_writeLocker.WaitAsync(cancellationToken).ConfigureDefaultAwait();
                    try
                    {
                        if (this.m_sslWriter != null)
                        {
                            await this.m_sslWriter.FlushAsync(cancellationToken).ConfigureDefaultAwait();
                        }

                        await this.m_connection.CompleteSendAsync(cancellationToken).ConfigureDefaultAwait();
                    }
                    finally
                    {
                        this.m_writeLocker.Release();
                    }
                }
                catch
                {
                }
                finally
                {
                    this.m_sslReader?.CancelPendingRead();
                    this.m_sslWriter?.CancelPendingFlush();
                    await this.m_connection.CloseAsync(msg, cancellationToken).ConfigureDefaultAwait();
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

    private async Task ShutdownAsync()
    {
        await this.m_connection.Completion.ConfigureDefaultAwait();

        if (this.m_sslWriter != null)
        {
            await this.m_sslWriter.CompleteAsync().ConfigureDefaultAwait();
        }

        if (this.m_sslReader != null)
        {
            await this.m_sslReader.CompleteAsync().ConfigureDefaultAwait();
        }

        this.m_upgradedSslStream.SafeDispose();
    }

    protected override void SafetyDispose(bool disposing)
    {
        if (disposing)
        {
            this.m_connection.Abort(new ObjectDisposedException(nameof(InternalTcpTransport)));
            this.m_sslReader?.CancelPendingRead();
            this.m_sslWriter?.CancelPendingFlush();
            this.m_upgradedSslStream.SafeDispose();
        }
    }
}
