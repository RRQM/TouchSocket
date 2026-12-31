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

using System.Buffers;
using System.Buffers.Binary;
using System.IO.Pipelines;

namespace TouchSocket.Http;

/// <summary>
/// http辅助类 - HTTP/2 服务器端处理
/// </summary>
internal sealed partial class HttpSession
{
    // RFC 7540 §3.5 客户端连接前言（24 字节）
    private static ReadOnlySpan<byte> Http2Preface => "PRI * HTTP/2.0\r\n\r\nSM\r\n\r\n"u8;

    #region HTTP/2 连接状态字段

    private Http2FrameWriter m_http2ServerWriter = null!;
    private HpackDecoder m_http2ServerDecoder = null!;
    private HpackEncoder m_http2ServerEncoder = null!;
    private readonly Http2PeerSettings m_http2LocalSettings = new Http2PeerSettings();
    private readonly Http2PeerSettings m_http2RemoteSettings = new Http2PeerSettings();
    private Dictionary<int, ServerStreamState> m_http2Streams = null!;
    private int m_http2LastStreamId;
    private bool m_http2GoAwaySent;
    private CancellationToken m_http2ClosedToken;
    private PipeReader m_http2ServerReader = null!;
    // 已分发的流仍可收到 RST_STREAM，读帧与请求结束并发访问此表。
    private readonly Dictionary<int, CancellationTokenSource> m_http2ActiveStreams = new();
    private readonly List<Task> m_http2Requests = new();
    private readonly SemaphoreSlim m_http2ResponseLock = new(1, 1);

    #endregion

    /// <summary>
    /// 检测是否为 HTTP/2 连接，若是则处理整个 HTTP/2 连接并返回 <see langword="true"/>
    /// </summary>
    private async Task<bool> TryHandleHttp2ConnectionAsync(PipeReader reader, CancellationToken closedToken)
    {
        var prefaceLen = Http2Preface.Length;

        // 非消耗性地读取足够字节进行判断
        while (true)
        {
            var result = await reader.ReadAsync(closedToken).ConfigureDefaultAwait();
            var buffer = result.Buffer;

            if (result.IsCanceled || (result.IsCompleted && buffer.Length == 0))
            {
                reader.AdvanceTo(buffer.Start);
                return false;
            }

            var available = (int)Math.Min(buffer.Length, prefaceLen);
            Span<byte> headBytes = stackalloc byte[prefaceLen];
            buffer.Slice(0, available).CopyTo(headBytes);
            if (!headBytes.Slice(0, available).SequenceEqual(Http2Preface.Slice(0, available)))
            {
                reader.AdvanceTo(buffer.Start);
                return false;
            }

            if (available < prefaceLen)
            {
                if (result.IsCompleted)
                {
                    // 数据不足且不再有新数据，按 HTTP/1.1 处理
                    reader.AdvanceTo(buffer.Start);
                    return false;
                }
                // 等待更多数据
                reader.AdvanceTo(buffer.Start, buffer.End);
                continue;
            }

            // 消耗前言字节，进入 HTTP/2 模式
            reader.AdvanceTo(buffer.GetPosition(prefaceLen));
            break;
        }

        // 进入 HTTP/2 连接处理
        await this.RunHttp2ServerConnectionAsync(reader, this.InternalTransport.Writer, closedToken).ConfigureDefaultAwait();
        return true;
    }

    private async Task RunHttp2ServerConnectionAsync(PipeReader reader, PipeWriter writer, CancellationToken closedToken)
    {
        using var requestsClosed = CancellationTokenSource.CreateLinkedTokenSource(closedToken);
        closedToken = requestsClosed.Token;
        this.m_http2ServerWriter = new Http2FrameWriter(writer);
        this.m_http2ServerDecoder = new HpackDecoder(this.m_http2LocalSettings.HeaderTableSize);
        this.m_http2ServerEncoder = new HpackEncoder(this.m_http2RemoteSettings.HeaderTableSize);
        this.m_http2Streams = new Dictionary<int, ServerStreamState>();
        this.m_http2LastStreamId = 0;
        this.m_http2GoAwaySent = false;
        this.m_http2ClosedToken = closedToken;
        this.m_http2ServerReader = reader;

        try
        {
            await this.m_http2ServerWriter.WriteSettingsAsync(this.m_http2LocalSettings, isAck: false, closedToken).ConfigureDefaultAwait();

            while (!closedToken.IsCancellationRequested)
            {
                using var frame = await this.Http2ServerReadNextFrameAsync(closedToken).ConfigureDefaultAwait();
                await this.Http2ProcessFrameAsync(frame.Header, frame.Payload).ConfigureDefaultAwait();
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Http2ConnectionException ex)
        {
            await this.Http2ServerCloseAsync(ex.ErrorCode).ConfigureDefaultAwait();
        }
        catch (Exception ex)
        {
            this.Logger?.LogError(ex, ex.Message);
            await this.Http2ServerCloseAsync(Http2ErrorCode.InternalError).ConfigureDefaultAwait();
        }
        finally
        {
            requestsClosed.SafeCancel();
            try
            {
                await this.Http2ServerCloseAsync().ConfigureDefaultAwait();
                await Task.WhenAll(this.m_http2Requests).ConfigureDefaultAwait();
            }
            finally
            {
                foreach (var state in this.m_http2Streams.Values)
                {
                    state.Dispose();
                }

                this.m_http2Streams.Clear();
                this.m_http2Requests.Clear();
            }
        }
    }

    private async Task HandleHttp2RequestAsync(int streamId, ServerStreamState state, CancellationToken closedToken)
    {
        using var requestState = state;
        try
        {
            var request = new Http2HttpRequest(this.m_owner, streamId, state.Headers, state.BodyBuffer.Memory);
            var response = new Http2HttpResponse(streamId, this, closedToken);
            var httpContext = new HttpContext(request, response)
            {
                ConnectionAborted = this.m_http2ClosedToken,
                RequestAborted = closedToken
            };

            using var requestScope = HttpTelemetry.Default.StartServerRequest(request, "2", this.m_owner.Id);
            try
            {
                closedToken.ThrowIfCancellationRequested();
                await (this.ReceivedHttpRequest?.Invoke(httpContext) ?? this.OnReceivedHttpRequest(httpContext)).ConfigureDefaultAwait();
                if (!response.Responsed && !closedToken.IsCancellationRequested)
                {
                    await this.Http2SendResponseAsync(streamId,
                        new[] { new Http2Header(":status", "200") },
                        ReadOnlyMemory<byte>.Empty,
                        closedToken).ConfigureDefaultAwait();
                    requestScope.Complete(200);
                }
                else
                {
                    requestScope.Complete(response.StatusCode);
                }
            }
            catch (OperationCanceledException ex) when (closedToken.IsCancellationRequested)
            {
                requestScope.Fail(ex, response.Responsed ? response.StatusCode : 0);
            }
            catch (Exception ex)
            {
                requestScope.Fail(ex, response.Responsed ? response.StatusCode : 500);
                this.Logger?.LogError(ex, ex.Message);
                if (!response.Responsed && !closedToken.IsCancellationRequested)
                {
                    try
                    {
                        await this.Http2SendResponseAsync(streamId,
                            new[] { new Http2Header(":status", "500") },
                            ReadOnlyMemory<byte>.Empty,
                            closedToken).ConfigureDefaultAwait();
                    }
                    catch
                    {
                    }
                }
            }
        }
        catch (Exception ex)
        {
            this.Logger?.LogError(ex, ex.Message);
        }
    }

    #region HTTP/2 发送方法（供 Http2HttpResponse 调用）

    /// <summary>
    /// 发送完整响应（HEADERS + DATA）。
    /// </summary>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    internal async ValueTask Http2SendResponseAsync(int streamId, IList<Http2Header> headers, ReadOnlyMemory<byte> body, CancellationToken ct)
    {
        var endStream = body.IsEmpty;
        await this.Http2SendResponseHeadersOnlyAsync(streamId, headers, endStream, ct).ConfigureDefaultAwait();
        if (!endStream)
        {
            await this.m_http2ServerWriter.WriteDataAsync(streamId, body, true, ct).ConfigureDefaultAwait();
        }
    }

    /// <summary>
    /// 仅发送 HEADERS 帧（流式响应第一帧）。
    /// </summary>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    internal async ValueTask Http2SendResponseHeadersOnlyAsync(int streamId, IList<Http2Header> headers, bool endStream, CancellationToken ct)
    {
        await this.m_http2ResponseLock.WaitAsync(ct).ConfigureDefaultAwait();
        try
        {
            using var encodeBuf = new SegmentedBytesWriter(512);
            this.m_http2ServerEncoder.Encode(headers, encodeBuf);
            await this.m_http2ServerWriter.WriteHeadersAsync(streamId, encodeBuf.Sequence, endStream, ct).ConfigureDefaultAwait();
        }
        finally { this.m_http2ResponseLock.Release(); }
    }

    /// <summary>
    /// 发送单个 DATA 帧（流式响应数据块）。
    /// </summary>
    internal ValueTask Http2SendStreamDataAsync(int streamId, ReadOnlyMemory<byte> data, bool endStream, CancellationToken ct)
        => this.m_http2ServerWriter.WriteDataAsync(streamId, data, endStream, ct);

    #endregion

    private async Task Http2ServerCloseAsync(Http2ErrorCode errorCode = Http2ErrorCode.NoError)
    {
        if (this.m_http2GoAwaySent)
        {
            return;
        }

        this.m_http2GoAwaySent = true;
        try
        {
            await this.m_http2ServerWriter.WriteGoAwayAsync(this.m_http2LastStreamId, errorCode, ReadOnlyMemory<byte>.Empty, this.m_http2ClosedToken).ConfigureDefaultAwait();
        }
        catch
        {
        }
    }

    #region HTTP/2 帧处理

#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    private async ValueTask Http2ProcessFrameAsync(Http2FrameHeader header, ReadOnlyMemory<byte> payload)
    {
        if (header.PayloadLength > this.m_http2LocalSettings.MaxFrameSize)
        {
            throw new Http2ConnectionException(Http2ErrorCode.FrameSizeError,
                TouchSocket.Core.Strings.Http2FrameSizeExceeded(header.PayloadLength, this.m_http2LocalSettings.MaxFrameSize));
        }

        switch (header.Type)
        {
            case Http2FrameType.Data:
                await this.Http2ProcessDataFrameAsync(header, payload).ConfigureDefaultAwait();
                break;
            case Http2FrameType.Headers:
                this.Http2ProcessHeadersFrame(header, payload);
                break;
            case Http2FrameType.Continuation:
                this.Http2ProcessContinuationFrame(header, payload);
                break;
            case Http2FrameType.Settings:
                await this.Http2ProcessSettingsFrameAsync(header, payload).ConfigureDefaultAwait();
                break;
            case Http2FrameType.Ping:
                await this.Http2ProcessPingFrameAsync(header, payload).ConfigureDefaultAwait();
                break;
            case Http2FrameType.RstStream:
                this.Http2ProcessRstStreamFrame(header);
                break;
            case Http2FrameType.GoAway:
                throw new OperationCanceledException(TouchSocket.Core.Strings.Http2GoawayConnectionClosed);
            case Http2FrameType.WindowUpdate:
            case Http2FrameType.Priority:
            default:
                break;
        }
    }

#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    private async ValueTask Http2ProcessDataFrameAsync(Http2FrameHeader header, ReadOnlyMemory<byte> payload)
    {
        if (header.StreamId == 0)
        {
            throw new Http2ConnectionException(Http2ErrorCode.ProtocolError, TouchSocket.Core.Strings.Http2DataFrameStreamZero);
        }

        if (!this.m_http2Streams!.TryGetValue(header.StreamId, out var state))
        {
            await this.m_http2ServerWriter.WriteRstStreamAsync(header.StreamId, Http2ErrorCode.StreamClosed, this.m_http2ClosedToken).ConfigureDefaultAwait();
            return;
        }

        var data = payload;
        if (header.HasFlag(Http2Flags.Padded))
        {
            var padLen = payload.Span[0];
            data = payload.Slice(1, payload.Length - 1 - padLen);
        }

        if (data.Length > 0)
        {
            await this.m_http2ServerWriter.WriteWindowUpdateAsync(0, (uint)data.Length, this.m_http2ClosedToken).ConfigureDefaultAwait();
            await this.m_http2ServerWriter.WriteWindowUpdateAsync(header.StreamId, (uint)data.Length, this.m_http2ClosedToken).ConfigureDefaultAwait();
            state.BodyBuffer.Write(data.Span);
        }

        if (header.HasFlag(Http2Flags.EndStreamOrAck))
        {
            state.RemoteHalfClosed = true;
            this.Http2TryDispatch(header.StreamId, state);
        }
    }

    private void Http2ProcessHeadersFrame(Http2FrameHeader header, ReadOnlyMemory<byte> payload)
    {
        if (header.StreamId == 0)
        {
            throw new Http2ConnectionException(Http2ErrorCode.ProtocolError, TouchSocket.Core.Strings.Http2HeadersFrameStreamZero);
        }

        if (!this.m_http2Streams!.TryGetValue(header.StreamId, out var state))
        {
            state = new ServerStreamState();
            this.m_http2Streams[header.StreamId] = state;
            this.m_http2LastStreamId = header.StreamId;
        }

        var fragment = Http2ExtractServerHeaderFragment(header, payload);
        state.HeaderBlockBuffer.Write(fragment.Span);
        state.ExpectingContinuation = !header.HasFlag(Http2Flags.EndHeaders);

        if (header.HasFlag(Http2Flags.EndHeaders))
        {
            this.m_http2ServerDecoder.Decode(state.HeaderBlockBuffer.Span, state.Headers);
            state.HeaderBlockBuffer.Reset();
            state.HeadersComplete = true;

            if (header.HasFlag(Http2Flags.EndStreamOrAck))
            {
                state.RemoteHalfClosed = true;
                this.Http2TryDispatch(header.StreamId, state);
            }
        }
    }

    private void Http2ProcessContinuationFrame(Http2FrameHeader header, ReadOnlyMemory<byte> payload)
    {
        if (header.StreamId == 0)
        {
            throw new Http2ConnectionException(Http2ErrorCode.ProtocolError, TouchSocket.Core.Strings.Http2ContinuationFrameStreamZero);
        }

        if (!this.m_http2Streams!.TryGetValue(header.StreamId, out var state) || !state.ExpectingContinuation)
        {
            throw new Http2ConnectionException(Http2ErrorCode.ProtocolError, TouchSocket.Core.Strings.Http2UnexpectedContinuationFrame);
        }

        state.HeaderBlockBuffer.Write(payload.Span);
        state.ExpectingContinuation = !header.HasFlag(Http2Flags.EndHeaders);

        if (header.HasFlag(Http2Flags.EndHeaders))
        {
            this.m_http2ServerDecoder.Decode(state.HeaderBlockBuffer.Span, state.Headers);
            state.HeaderBlockBuffer.Reset();
            state.HeadersComplete = true;

            if (state.RemoteHalfClosed)
            {
                this.Http2TryDispatch(header.StreamId, state);
            }
        }
    }

#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    private async ValueTask Http2ProcessSettingsFrameAsync(Http2FrameHeader header, ReadOnlyMemory<byte> payload)
    {
        if (header.StreamId != 0)
        {
            throw new Http2ConnectionException(Http2ErrorCode.ProtocolError, TouchSocket.Core.Strings.Http2SettingsFrameStreamZero);
        }

        if (header.HasFlag(Http2Flags.EndStreamOrAck))
        {
            return;
        }

        if (payload.Length % 6 != 0)
        {
            throw new Http2ConnectionException(Http2ErrorCode.FrameSizeError, TouchSocket.Core.Strings.Http2SettingsPayloadSizeInvalid);
        }

        var span = payload.Span;
        for (var i = 0; i < span.Length; i += 6)
        {
            var paramId = (Http2SettingsParameter)BinaryPrimitives.ReadUInt16BigEndian(span.Slice(i));
            var value = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(i + 2));
            this.m_http2RemoteSettings.ApplySetting(paramId, value);
        }

        await this.m_http2ResponseLock.WaitAsync(this.m_http2ClosedToken).ConfigureDefaultAwait();
        try { this.m_http2ServerEncoder!.UpdateMaxDynamicTableSize(this.m_http2RemoteSettings.HeaderTableSize); }
        finally { this.m_http2ResponseLock.Release(); }
        await this.m_http2ServerWriter.WriteSettingsAsync(this.m_http2LocalSettings, isAck: true, this.m_http2ClosedToken).ConfigureDefaultAwait();
    }

#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    private async ValueTask Http2ProcessPingFrameAsync(Http2FrameHeader header, ReadOnlyMemory<byte> payload)
    {
        if (header.StreamId != 0)
        {
            throw new Http2ConnectionException(Http2ErrorCode.ProtocolError, TouchSocket.Core.Strings.Http2PingFrameStreamZero);
        }

        if (payload.Length != 8)
        {
            throw new Http2ConnectionException(Http2ErrorCode.FrameSizeError, TouchSocket.Core.Strings.Http2PingPayloadSizeInvalid);
        }

        if (!header.HasFlag(Http2Flags.EndStreamOrAck))
        {
            await this.m_http2ServerWriter.WritePingAsync(payload, isAck: true, this.m_http2ClosedToken).ConfigureDefaultAwait();
        }
    }

    private void Http2ProcessRstStreamFrame(Http2FrameHeader header)
    {
        if (this.m_http2Streams!.TryGetValue(header.StreamId, out var state))
        {
            this.m_http2Streams.Remove(header.StreamId);
            state.Dispose();
        }
        CancellationTokenSource active;
        lock (this.m_http2ActiveStreams)
        {
            this.m_http2ActiveStreams.TryGetValue(header.StreamId, out active);
        }
        active?.SafeCancel();
    }

    private void Http2TryDispatch(int streamId, ServerStreamState state)
    {
        if (!state.HeadersComplete || !state.RemoteHalfClosed)
        {
            return;
        }

        var aborted = CancellationTokenSource.CreateLinkedTokenSource(this.m_http2ClosedToken);
        lock (this.m_http2ActiveStreams)
        {
            this.m_http2ActiveStreams.Add(streamId, aborted);
        }
        this.m_http2Streams.Remove(streamId);
        this.m_http2Requests.RemoveAll(static task => task.IsCompleted);
        this.m_http2Requests.Add(Task.Run(async () =>
        {
            try
            {
                await this.HandleHttp2RequestAsync(streamId, state, aborted.Token).ConfigureDefaultAwait();
            }
            finally
            {
                lock (this.m_http2ActiveStreams)
                {
                    this.m_http2ActiveStreams.Remove(streamId);
                }
                aborted.Dispose();
            }
        }));
    }

    private static ReadOnlyMemory<byte> Http2ExtractServerHeaderFragment(Http2FrameHeader header, ReadOnlyMemory<byte> payload)
    {
        var offset = 0;
        var padLength = 0;
        if (header.HasFlag(Http2Flags.Padded))
        {
            padLength = payload.Span[offset++];
        }

        if (header.HasFlag(Http2Flags.Priority))
        {
            offset += 5;
        }

        return payload.Slice(offset, payload.Length - offset - padLength);
    }

#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder<>))]
#endif
    private async ValueTask<Http2Frame> Http2ServerReadNextFrameAsync(CancellationToken ct)
    {
        var reader = this.m_http2ServerReader;
        while (true)
        {
            var result = await reader.ReadAsync(ct).ConfigureDefaultAwait();
            var buffer = result.Buffer;

            if (result.IsCanceled || (result.IsCompleted && buffer.Length == 0))
            {
                reader.AdvanceTo(buffer.Start);
                throw new OperationCanceledException(TouchSocket.Core.Strings.Http2ConnectionClosed);
            }

            if (buffer.Length >= Http2FrameHeader.Size)
            {
                if (Http2FrameHeader.TryRead(buffer, out var frameHeader))
                {
                    var totalSize = Http2FrameHeader.Size + frameHeader.PayloadLength;
                    if (buffer.Length >= totalSize)
                    {
                        if (frameHeader.PayloadLength == 0)
                        {
                            reader.AdvanceTo(buffer.GetPosition(totalSize));
                            return new Http2Frame(frameHeader);
                        }
                        var owner = MemoryPool<byte>.Shared.Rent(frameHeader.PayloadLength);
                        buffer.Slice(Http2FrameHeader.Size, frameHeader.PayloadLength).CopyTo(owner.Memory.Span);
                        reader.AdvanceTo(buffer.GetPosition(totalSize));
                        return new Http2Frame(frameHeader, owner, frameHeader.PayloadLength);
                    }
                }
            }

            if (result.IsCompleted)
            {
                reader.AdvanceTo(buffer.End);
                throw new IOException(TouchSocket.Core.Strings.Http2FrameNotFullyReceived);
            }
            reader.AdvanceTo(buffer.Start, buffer.End);
        }
    }

    #endregion

    private sealed class ServerStreamState : IDisposable
    {
        public readonly ByteBlock HeaderBlockBuffer = new(1024);
        public bool ExpectingContinuation;
        public readonly List<Http2Header> Headers = new List<Http2Header>(16);
        public readonly ByteBlock BodyBuffer = new(1024);
        public bool HeadersComplete;
        public bool RemoteHalfClosed;
        public void Dispose()
        {
            this.HeaderBlockBuffer.Dispose();
            this.BodyBuffer.Dispose();
        }
    }
}
