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

using System.IO.Pipelines;
using TouchSocket.Http.WebSockets;
using TouchSocket.Sockets;

namespace TouchSocket.Http;

/// <summary>
/// HTTP 服务端协议处理器，由 TCP 会话与通用传输会话共用。
/// </summary>
internal sealed partial class HttpSession
{
    private readonly HttpContext m_httpContext;
    private readonly HttpContextEventArgs m_httpContextEventArgs;
    private readonly ServerHttpRequest m_requestRoot;
    private readonly ServerHttpResponse m_serverHttpResponse;
    private readonly WSDataFrameEventArgs m_wsDataFrameEventArgs;
    private bool m_isCustomProtocol;

    /// <summary>
    /// 构造函数
    /// </summary>
    internal HttpSession(IHttpSessionClient owner, Func<ITransport> transport, Action<Protocol> setProtocol)
    {
        this.m_owner = owner;
        this.m_transport = transport;
        this.m_setProtocol = setProtocol;
        this.m_requestRoot = new ServerHttpRequest(owner);
        this.m_serverHttpResponse = new ServerHttpResponse(this.m_requestRoot, transport);
        this.m_httpContext = new HttpContext(this.m_requestRoot, this.m_serverHttpResponse);
        this.m_httpContextEventArgs = new HttpContextEventArgs(this.m_httpContext);
        this.m_wsDataFrameEventArgs = new WSDataFrameEventArgs();
    }

    private readonly IHttpSessionClient m_owner;
    private readonly Func<ITransport> m_transport;
    private readonly Action<Protocol> m_setProtocol;
    internal ITransport InternalTransport => this.m_transport();
    private IPluginManager PluginManager => ((IPluginObject)this.m_owner).PluginManager;
    private IServiceProvider ServiceProvider => this.m_owner.ServiceProvider;
    private ILogger Logger => this.m_owner.Logger;
    private bool DisposedValue => this.m_owner.DisposedValue;
    internal Func<HttpContext, Task> ReceivedHttpRequest { get; set; }
    internal Func<IWebSocket, HttpContextEventArgs, Task> WebSocketConnecting { get; set; }
    internal Func<IWebSocket, HttpContextEventArgs, Task> WebSocketConnected { get; set; }
    internal Func<IWebSocket, WSDataFrameEventArgs, ValueTask> WebSocketReceived { get; set; }
    internal Func<IWebSocket, ClosingEventArgs, Task> WebSocketClosing { get; set; }
    internal Func<IWebSocket, ClosedEventArgs, Task> WebSocketClosed { get; set; }
    private Task<Result> CloseAsync(string message) => this.m_owner.CloseAsync(message);

    /// <summary>
    /// 通过当前连接的作用域分发 HTTP 请求。
    /// </summary>
    internal async Task OnReceivedHttpRequest(HttpContext httpContext)
    {
        // 仅串行的 HTTP/1 请求复用参数。并发请求各自持有插件执行状态。
        var args = ReferenceEquals(httpContext, this.m_httpContext)
            ? this.m_httpContextEventArgs.Reset(httpContext)
            : new HttpContextEventArgs(httpContext);
        await this.PluginManager.RaiseIHttpPluginAsync(this.ServiceProvider, this.m_owner, args).ConfigureDefaultAwait();
    }

    /// <inheritdoc/>
    internal async Task OnClosedAsync(ClosedEventArgs e)
    {
        if (this.m_webSocket != null)
        {
            await this.PrivateWebSocketClosed(e).ConfigureDefaultAwait();
        }

    }

    /// <inheritdoc/>
    /// <remarks>此处直接从 <see cref="ITransport"/> 的 <see cref="PipeReader"/> 读取数据，不再使用适配器机制。</remarks>
    internal async Task ReceiveAsync(ITransport transport)
    {
        if (!await transport.ReadLocker.WaitAsync(0).ConfigureDefaultAwait())
        {
            return;
        }
        try
        {
            await this.HttpPipelineLoopAsync(transport, transport.ClosedToken).ConfigureDefaultAwait();
        }
        finally
        {
            transport.ReadLocker.Release();
            if (this.m_webSocketReceiveTask != null)
            {
                await this.m_webSocketReceiveTask.ConfigureDefaultAwait();
            }
            else if (this.m_isCustomProtocol && !transport.ClosedToken.IsCancellationRequested)
            {
                try { await Task.Delay(-1, transport.ClosedToken).ConfigureDefaultAwait(); }
                catch (OperationCanceledException) { }
            }
        }
    }

    private async Task HttpPipelineLoopAsync(ITransport transport, CancellationToken closedToken)
    {
        var reader = transport.Reader;

        this.m_httpContext.ConnectionAborted = closedToken;
        this.m_httpContext.RequestAborted = closedToken;

        // 检测是否为 HTTP/2 明文连接（h2c）
        if (await this.TryHandleHttp2ConnectionAsync(reader, closedToken).ConfigureDefaultAwait())
        {
            return;
        }

        while (!closedToken.IsCancellationRequested && !this.DisposedValue)
        {
            // 阶段一：解析 HTTP 请求头部
            this.m_requestRoot.Reset();
            while (true)
            {
                var readResult = await reader.ReadAsync(closedToken).ConfigureDefaultAwait();
                var buffer = readResult.Buffer;

                if (readResult.IsCanceled || (readResult.IsCompleted && buffer.Length == 0))
                {
                    reader.AdvanceTo(buffer.Start);
                    return;
                }

                var bytesReader = new BytesReader(buffer);
                bool parsed;
                long headerBytesRead;
                try
                {
                    parsed = this.m_requestRoot.ParsingHeader(ref bytesReader);
                    headerBytesRead = bytesReader.BytesRead;
                }
                finally
                {
                    bytesReader.Dispose();
                }

                if (parsed)
                {
                    var contentLength = this.m_requestRoot.ContentLength;
                    var isChunked = contentLength == 0 && this.m_requestRoot.IsChunk;

                    if (!isChunked && contentLength > 0)
                    {
                        // 尝试内联读取：如果 body 已全部在当前缓冲区，直接推进头部让 PipeReader 流式提供 body
                        var bodySlice = buffer.Slice(buffer.GetPosition(headerBytesRead));
                        if (bodySlice.Length >= contentLength)
                        {
                            reader.AdvanceTo(buffer.GetPosition(headerBytesRead));
                            this.m_requestRoot.InternalSetForPipeReading(reader, contentLength, false);
                            break;
                        }
                    }

                    // 仅推进头部，body 由 PipeReader 流式读取
                    reader.AdvanceTo(buffer.GetPosition(headerBytesRead));

                    this.m_requestRoot.InternalSetForPipeReading(reader, contentLength, isChunked);
                    break;
                }
                else
                {
                    if (readResult.IsCompleted)
                    {
                        reader.AdvanceTo(buffer.End);
                        return;
                    }
                    reader.AdvanceTo(buffer.Start, buffer.End);
                }
            }

            // 阶段二：调度 handler
            using (var requestScope = HttpTelemetry.Default.StartServerRequest(this.m_httpContext.Request, this.m_requestRoot.ProtocolVersion ?? "1.1", this.m_owner.Id))
            {
                try
                {
                    await (this.ReceivedHttpRequest?.Invoke(this.m_httpContext) ?? this.OnReceivedHttpRequest(this.m_httpContext)).ConfigureDefaultAwait();

                    // 若 handler 未响应，兜底返回 404
                    if (!this.m_serverHttpResponse.Responsed)
                    {
                        await this.m_serverHttpResponse.UrlNotFind()
                            .AnswerAsync(closedToken)
                            .ConfigureDefaultAwait();
                    }

                    requestScope.Complete(this.m_serverHttpResponse.StatusCode);
                }
                catch (Exception ex)
                {
                    requestScope.Fail(ex, this.m_serverHttpResponse.Responsed ? this.m_serverHttpResponse.StatusCode : 500);
                    this.Logger?.LogError(ex, ex.Message);
                }
                finally
                {
                    this.m_serverHttpResponse.Reset();
                }
            }

            if (this.m_isCustomProtocol)
            {
                return;
            }

            // 阶段三：处理 body 未被完整消费的情况
            //   - chunked body 未消费 → 断开连接（行为不可预测）
            //   - fixed-length body 剩余 <= 64KB → drain 后继续 keep-alive
            //   - fixed-length body 剩余 > 64KB → 断开连接（避免无谓等待）
            if (!this.m_requestRoot.InternalIsBodyConsumed)
            {
                if (this.m_requestRoot.InternalIsChunkedBody)
                {
                    return;
                }

                const long drainThreshold = 65536L;
                if (this.m_requestRoot.InternalBodyBytesRemaining > drainThreshold)
                {
                    return;
                }

                try
                {
                    await this.m_requestRoot.InternalDrainBodyAsync(closedToken).ConfigureDefaultAwait();
                }
                catch
                {
                    return;
                }
            }

            // 阶段四：若请求不保持连接，断开连接
            if (!this.m_requestRoot.KeepAlive)
            {
                await transport.CompleteSendAsync(closedToken).ConfigureDefaultAwait();
                return;
            }
        }
    }
}
