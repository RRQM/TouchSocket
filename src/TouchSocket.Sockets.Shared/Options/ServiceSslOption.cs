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
using System.Security.Cryptography.X509Certificates;

namespace TouchSocket.Sockets;

/// <summary>
/// 服务器Ssl设置
/// </summary>
public class ServiceSslOption : SslOption
{
    private int m_maxEarlyDataSize;

    /// <summary>自研 TLS 1.3 服务端允许的 0-RTT 明文字节数，范围 0 至 16384，默认 0 表示关闭。</summary>
    /// <remarks>仅对允许会话恢复的连接生效。早期数据可能重放，仅用于可安全重复执行的请求。握手通过后才交付应用层。</remarks>
    public int MaxEarlyDataSize
    {
        get => this.m_maxEarlyDataSize;
        set
        {
            if ((uint)value > 16384) throw new ArgumentOutOfRangeException(nameof(value));
            this.m_maxEarlyDataSize = value;
        }
    }

    /// <summary>
    /// 证书
    /// </summary>
    public X509Certificate Certificate { get; set; }

#if NET6_0_OR_GREATER
    /// <summary>
    /// 服务器证书选择回调，可根据客户端提供的SNI主机名选择证书。
    /// </summary>
    public ServerCertificateSelectionCallback ServerCertificateSelectionCallback { get; set; }
#endif

    /// <summary>
    /// 该值指定是否向客户端请求证书用于进行身份验证。 请注意，这只是一个请求 - 如果没有提供任何证书，服务器仍然可接受连接请求
    /// </summary>
    public bool ClientCertificateRequired { get; set; }
}
