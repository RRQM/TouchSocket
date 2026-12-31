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

using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

namespace TouchSocket.Sockets;

/// <summary>
/// Ssl配置
/// </summary>
public abstract class SslOption
{
    /// <summary>允许复用已认证的 TLS 会话，默认为 true。自研引擎按配置实例隔离票据，0-RTT 需单独启用。</summary>
    /// <remarks>设为 false 后重新开启时从完整握手开始。系统 SSL 路径在 .NET 8 及以上传递此设置。</remarks>
    public bool AllowTlsResume
    {
        get => this.SessionScope != null;
        set
        {
            if (!value) this.SessionScope = null;
            else this.SessionScope ??= new object();
        }
    }

    // 仅表示本配置的会话范围。每次连接复制配置时保留标识，不在配置内保存密钥或引擎。
    internal object SessionScope { get; private set; } = new object();

    /// <summary>TLS 应用协议列表，按本端优先级排列，例如 h2、http/1.1。为空时不启用 ALPN。</summary>
    /// <remarks>自研 TLS 1.3 支持 net462。系统 SSL 路径需要 .NET 6 或更高版本。</remarks>
    public IList<string> ApplicationProtocols { get; set; }

#if NET6_0_OR_GREATER
    internal List<SslApplicationProtocol> GetNativeApplicationProtocols()
    {
        return this.ApplicationProtocols?.Count > 0
            ? this.ApplicationProtocols.Select(protocol => new SslApplicationProtocol(protocol)).ToList()
            : null;
    }
#endif

    internal bool HasCustomValidation => this.CertificateValidationCallback != null &&
        !(this.CertificateValidationCallback.Target is SslOption owner &&
          this.CertificateValidationCallback == owner.OnCertificateValidationCallback);

    /// <summary>
    /// 构造函数，初始化Ssl配置
    /// </summary>
    public SslOption()
    {
        // 默认设置证书验证回调
        this.CertificateValidationCallback = this.OnCertificateValidationCallback;
    }

    /// <summary>
    /// 默认的证书验证回调实现
    /// </summary>
    /// <param name="sender">发送者对象</param>
    /// <param name="certificate">客户端证书</param>
    /// <param name="chain">证书链</param>
    /// <param name="sslPolicyErrors">SSL策略错误</param>
    /// <returns>总是返回<see langword="true"/>，表示接受证书</returns>
    private bool OnCertificateValidationCallback(object sender, X509Certificate certificate, X509Chain chain, SslPolicyErrors sslPolicyErrors)
    {
        return true;
    }

    /// <summary>
    /// 协议版本
    /// </summary>
    public SslProtocols SslProtocols { get; set; } = SslProtocols.None;

    /// <summary>
    /// 该值指定身份验证期间是否检查证书吊销列表
    /// </summary>
    public bool CheckCertificateRevocation { get; set; }

    /// <summary>
    /// SSL验证回调。
    /// 用于自定义证书验证逻辑
    /// </summary>
    public RemoteCertificateValidationCallback CertificateValidationCallback { get; set; } = (sender, certificate, chain, sslPolicyErrors) => true;
}
