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
using TouchSocket.Sockets;

namespace TouchSocket.Http;

/// <summary>
/// HTTP/2 服务器端响应，通过 <see cref="HttpSession"/> 发送 HTTP/2 帧，实现与 <see cref="HttpResponse"/> 统一的接口。
/// </summary>
internal sealed class Http2HttpResponse : HttpResponse
{
    private readonly int m_streamId;
    private readonly HttpSession m_session;
    private readonly CancellationToken m_closedToken;
    private bool m_headersSent;

    internal Http2HttpResponse(int streamId, HttpSession session, CancellationToken closedToken)
    {
        this.m_streamId = streamId;
        this.m_session = session;
        this.m_closedToken = closedToken;
        this.StatusCode = 200;
        this.StatusMessage = "OK";
        this.ProtocolVersion = "2";
        this.Protocols = Protocol.Http;
    }

    /// <inheritdoc/>
    public override bool IsServer => true;

    /// <inheritdoc/>
    public override async Task AnswerAsync(CancellationToken cancellationToken = default)
    {
        if (this.Responsed)
        {
            return;
        }

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(this.m_closedToken, cancellationToken);
        var ct = cts.Token;

        var content = this.Content;
        if (content != null)
        {
            content.InternalBuildingHeader(this.Headers);
        }

        using var body = content is null ? null : await CollectBodyAsync(content, ct).ConfigureDefaultAwait();
        var headers = this.BuildHttp2ResponseHeaders();
        await this.m_session.Http2SendResponseAsync(this.m_streamId, headers, body?.Memory ?? ReadOnlyMemory<byte>.Empty, ct).ConfigureDefaultAwait();
        this.Responsed = true;
    }

    /// <inheritdoc/>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> memory, CancellationToken cancellationToken = default)
    {
        if (this.Responsed)
        {
            return;
        }

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(this.m_closedToken, cancellationToken);
        var ct = cts.Token;

        if (!this.m_headersSent)
        {
            var headers = this.BuildHttp2ResponseHeaders();
            await this.m_session.Http2SendResponseHeadersOnlyAsync(this.m_streamId, headers, false, ct).ConfigureDefaultAwait();
            this.m_headersSent = true;
        }

        if (!memory.IsEmpty)
        {
            await this.m_session.Http2SendStreamDataAsync(this.m_streamId, memory, false, ct).ConfigureDefaultAwait();
        }
    }

    /// <inheritdoc/>
    public override async Task CompleteChunkAsync(CancellationToken cancellationToken = default)
    {
        if (this.Responsed)
        {
            return;
        }

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(this.m_closedToken, cancellationToken);
        var ct = cts.Token;

        if (!this.m_headersSent)
        {
            var headers = this.BuildHttp2ResponseHeaders();
            await this.m_session.Http2SendResponseHeadersOnlyAsync(this.m_streamId, headers, true, ct).ConfigureDefaultAwait();
        }
        else
        {
            await this.m_session.Http2SendStreamDataAsync(this.m_streamId, ReadOnlyMemory<byte>.Empty, true, ct).ConfigureDefaultAwait();
        }

        this.Responsed = true;
    }

    /// <inheritdoc/>
    public override ValueTask<ReadOnlyMemory<byte>> GetContentAsync(CancellationToken cancellationToken = default)
        => throw new NotSupportedException(TouchSocket.Core.Strings.Http2ServerResponseCannotReadContent);

    /// <inheritdoc/>
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        => throw new NotSupportedException(TouchSocket.Core.Strings.Http2ServerResponseCannotRead);

    /// <inheritdoc/>
    protected override void ReadRequestLine(ReadOnlySpan<byte> responseLineSpan)
    {
        // HTTP/2 无响应行
    }

    private List<Http2Header> BuildHttp2ResponseHeaders()
    {
        var headers = new List<Http2Header>
        {
            new Http2Header(":status", this.StatusCode.ToString())
        };

        foreach (var h in this.Headers)
        {
            var key = h.Key;
            if (key.Length > 0 && key[0] != ':')
            {
                headers.Add(new Http2Header(key.ToLowerInvariant(), h.Value));
            }
        }

        return headers;
    }

    private static async Task<ByteBlock> CollectBodyAsync(HttpContent content, CancellationToken ct)
    {
        var body = new ByteBlock(1024);
        try
        {
            if (content.InternalBuildingContent(ref body))
            {
                return body;
            }

            body.Reset();
            using var writingClosed = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var pipe = new Pipe();
            var writing = WriteContentAsync(content, pipe.Writer, writingClosed.Token);
            try
            {
                while (true)
                {
                    var result = await pipe.Reader.ReadAsync(ct).ConfigureDefaultAwait();
                    try
                    {
                        foreach (var memory in result.Buffer)
                        {
                            body.Write(memory.Span);
                        }
                    }
                    finally { pipe.Reader.AdvanceTo(result.Buffer.End); }
                    if (result.IsCompleted)
                    {
                        break;
                    }
                }
            }
            finally
            {
                writingClosed.SafeCancel();
                await pipe.Reader.CompleteAsync().ConfigureDefaultAwait();
                await writing.ConfigureDefaultAwait();
            }
            return body;
        }
        catch
        {
            body.Dispose();
            throw;
        }
    }

    private static async Task WriteContentAsync(HttpContent content, PipeWriter writer, CancellationToken ct)
    {
        Exception error = null;
        try { await content.InternalWriteContent(writer, ct).ConfigureDefaultAwait(); }
        catch (Exception ex) { error = ex; throw; }
        finally { await writer.CompleteAsync(error).ConfigureDefaultAwait(); }
    }
}
