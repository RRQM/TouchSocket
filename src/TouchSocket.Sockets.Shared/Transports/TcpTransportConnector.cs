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

using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;

namespace TouchSocket.Sockets;

/// <summary>使用指定的远程地址建立 TCP 字节连接，可通过属性配置 TLS。</summary>
public sealed class TcpTransportConnector : ITransportConnector
{
    /// <summary>创建连接器并指定远程地址。</summary>
    /// <param name="remoteIPHost">远程地址。</param>
    public TcpTransportConnector(IPHost remoteIPHost)
    {
        this.RemoteIPHost = remoteIPHost ?? throw new ArgumentNullException(nameof(remoteIPHost));
    }

    /// <summary>构造时指定的远程地址。</summary>
    public IPHost RemoteIPHost { get; }

    /// <summary>可选本地绑定地址；在发起连接前绑定。</summary>
    public IPHost BindIPHost { get; set; }

    /// <summary>TCP 已建立且尚未进行 TLS 握手时的通知。</summary>
    public Action SocketConnected { get; set; }

    /// <summary>客户端 TLS 选项。</summary>
    public ClientSslOption ClientSslOption { get; set; }

    /// <summary>TLS 应用协议协商列表，例如 h2；需要 .NET 6 或更高版本的 TLS 实现。</summary>
    public IList<string> ApplicationProtocols { get; set; }

    /// <inheritdoc/>
    public async Task<TransportConnection> ConnectAsync(CancellationToken cancellationToken = default)
    {
        var host = this.RemoteIPHost;
        var option = this.ClientSslOption;
        cancellationToken.ThrowIfCancellationRequested();
        var socket = host.HostNameType == UriHostNameType.Dns
            ? new Socket(SocketType.Stream, ProtocolType.Tcp)
            : new Socket(host.EndPoint.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
        SslStream ssl = null;
        try
        {
            socket.NoDelay = true;
            if (this.BindIPHost != null)
            {
                socket.Bind(this.BindIPHost.EndPoint);
            }
            using (cancellationToken.Register(() => socket.SafeDispose()))
            {
#if NET6_0_OR_GREATER
                await socket.ConnectAsync(host.DnsSafeHost, host.Port, cancellationToken).ConfigureDefaultAwait();
#else
                await Task.Factory.FromAsync(socket.BeginConnect, socket.EndConnect, host.DnsSafeHost, host.Port, null).ConfigureDefaultAwait();
#endif
                this.SocketConnected?.Invoke();
                if (option != null || host.IsSsl)
                {
                    option ??= new ClientSslOption();
                    ssl = new SslStream(new NetworkStream(socket), false, option.CertificateValidationCallback);
                    var targetHost = option.TargetHost ?? host.DnsSafeHost;
#if NET6_0_OR_GREATER
                    await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
                    {
                        TargetHost = targetHost,
                        ClientCertificates = option.ClientCertificates,
                        EnabledSslProtocols = option.SslProtocols,
                        CertificateRevocationCheckMode = option.CheckCertificateRevocation ? X509RevocationMode.Online : X509RevocationMode.NoCheck,
                        ApplicationProtocols = this.ApplicationProtocols?.Select(protocol => new SslApplicationProtocol(protocol)).ToList()
                    }, cancellationToken).ConfigureDefaultAwait();
#else
                    await ssl.AuthenticateAsClientAsync(targetHost, option.ClientCertificates, option.SslProtocols,
                        option.CheckCertificateRevocation).ConfigureDefaultAwait();
#endif
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            return new TcpTransportConnection(socket, ssl);
        }
        catch
        {
            ssl.SafeDispose();
            socket.SafeDispose();
            cancellationToken.ThrowIfCancellationRequested();
            throw;
        }
    }
}
