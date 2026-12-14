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

namespace TouchSocket.Http;

/// <summary>
/// Http上下文
/// </summary>
public class HttpContext
{
    /// <summary>
    /// 初始化 <see cref="HttpContext"/> 类的新实例。
    /// </summary>
    /// <param name="request">Http请求</param>
    /// <param name="response">Http响应</param>
    public HttpContext(HttpRequest request, HttpResponse response)
    {
        this.Request = request;
        this.Response = response;
    }

    /// <summary>
    /// Http请求
    /// </summary>
    public HttpRequest Request { get; }

    /// <summary>
    /// Http响应
    /// </summary>
    public HttpResponse Response { get; }

    /// <summary>服务端连接终止时取消。同一 HTTP/2 连接上的请求共享此令牌。</summary>
    public CancellationToken ConnectionAborted { get; internal set; }

    /// <summary>请求终止时取消，包含 HTTP/2 流重置。没有独立请求信号时与连接令牌相同。</summary>
    /// <remarks>HTTP/1 对端停止发送仍允许返回响应。如需监听半关闭，可通过客户端的 IReceiveClosed 获取接收结束令牌。</remarks>
    public CancellationToken RequestAborted { get; internal set; }
}