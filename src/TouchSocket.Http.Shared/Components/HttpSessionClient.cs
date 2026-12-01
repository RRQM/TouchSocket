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

using TouchSocket.Sockets;

namespace TouchSocket.Http;

/// <summary>基于 TCP 的 HTTP 服务端会话。</summary>
public abstract partial class HttpSessionClient : TcpSessionClientBase, ITcpHttpSessionClient
{
    private readonly HttpSession m_session;

    /// <summary>初始化 HTTP 会话及共用的协议处理器。</summary>
    protected HttpSessionClient()
    {
        this.Protocol = Protocol.Http;
        this.m_session = new HttpSession(this, () => this.InternalTransport, protocol => this.Protocol = protocol)
        {
            ReceivedHttpRequest = this.OnReceivedHttpRequest,
            WebSocketConnecting = this.OnWebSocketConnecting,
            WebSocketConnected = this.OnWebSocketConnected,
            WebSocketReceived = this.OnWebSocketReceived,
            WebSocketClosing = this.OnWebSocketClosing,
            WebSocketClosed = this.OnWebSocketClosed
        };
    }

    internal ITransport InternalTransport => this.Transport;

    /// <summary>收到 HTTP 请求时触发；覆盖后可自行处理请求。</summary>
    protected virtual Task OnReceivedHttpRequest(HttpContext httpContext)
        => this.m_session.OnReceivedHttpRequest(httpContext);

    /// <inheritdoc/>
    protected override async Task OnTcpClosed(ClosedEventArgs e)
    {
        await this.m_session.OnClosedAsync(e).ConfigureDefaultAwait();
        await base.OnTcpClosed(e).ConfigureDefaultAwait();
    }

    /// <inheritdoc/>
    protected sealed override Task ReceiveLoopAsync(ITransport transport) => this.m_session.ReceiveAsync(transport);
}
