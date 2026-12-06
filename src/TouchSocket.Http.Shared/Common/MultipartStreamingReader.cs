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
using System.Collections.Specialized;

namespace TouchSocket.Http;

/// <summary>
/// 基于滑动窗口的 multipart 流式解析器。
/// 通过 <see cref="HttpBase.ReadAsync"/> 按需读取数据，不会将请求体整体加载到内存。
/// </summary>
internal sealed class MultipartStreamingReader : IDisposable
{
    // 每次从请求体读取的块大小
    private const int c_readChunkSize = 8192;

    private readonly HttpRequest m_request;

    // 分隔符: "\r\n--{boundary}"，部分数据末尾到下一部分之间的边界标记
    private readonly byte[] m_delimiter;

    // 内部缓冲区: 大小为 c_readChunkSize + delimiter.Length，确保每次读取后都有足够的"安全"数据可输出
    private byte[] m_buffer;
    private int m_bufferStart;
    private int m_bufferLength;
    private bool m_isEof;
    private bool m_partDone;
    private bool m_disposed;

    public MultipartStreamingReader(HttpRequest request, string boundaryString)
    {
        this.m_request = request;
        this.m_delimiter = Encoding.UTF8.GetBytes($"\r\n--{boundaryString}");
        this.m_buffer = ArrayPool<byte>.Shared.Rent(c_readChunkSize + (this.m_delimiter.Length * 2));
    }

    private static readonly byte[] s_crlf = { (byte)'\r', (byte)'\n' };
    private static readonly byte[] s_crlfcrlf = { (byte)'\r', (byte)'\n', (byte)'\r', (byte)'\n' };
    private static readonly byte[] s_finalSuffix = { (byte)'-', (byte)'-' };
    private static readonly byte[] s_moreSuffix = { (byte)'\r', (byte)'\n' };

    /// <summary>
    /// 跳过请求体开头的 <c>--{boundary}\r\n</c> 行，定位到第一个 part 的头部。
    /// </summary>
    public async Task SkipToFirstBoundaryAsync(CancellationToken cancellationToken)
    {
        // 搜索第一行末尾的 \r\n（即 --{boundary}\r\n 中的 \r\n）
        while (true)
        {
            await this.EnsureDataAsync(2, cancellationToken).ConfigureDefaultAwait();

            if (this.m_bufferLength == 0 || this.m_isEof)
            {
                return;
            }

            var span = this.GetUnprocessedSpan();
            // IndexOfFirst 返回模式最后一字节的下标，未找到返回 -1
            var endIdx = span.IndexOfFirst(0, this.m_bufferLength, s_crlf);
            if (endIdx >= 0)
            {
                this.Advance(endIdx + 1);
                return;
            }

            if (this.m_isEof)
            {
                return;
            }

            // 未找到 \r\n：跳过除最后一字节（可能是 \r）之外的所有数据
            var skip = Math.Max(0, this.m_bufferLength - 1);
            if (skip > 0)
            {
                this.Advance(skip);
            }
            else
            {
                await this.ReadMoreAsync(cancellationToken).ConfigureDefaultAwait();
            }
        }
    }

    /// <summary>
    /// 读取当前 part 的头部，直到 <c>\r\n\r\n</c>，并返回解析后的键值对集合。
    /// </summary>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder<>))]
#endif
    public async ValueTask<NameValueCollection> ReadPartHeadersAsync(CancellationToken cancellationToken)
    {
        const int maxHeaderSize = 1024 * 64;

        while (true)
        {
            var span = this.GetUnprocessedSpan();
            // IndexOfFirst 返回 \r\n\r\n 最后一字节（第二个 \n）的下标
            var endIdx = span.IndexOfFirst(0, this.m_bufferLength, s_crlfcrlf);
            if (endIdx >= 0)
            {
                var headerStart = endIdx - s_crlfcrlf.Length + 1;
                var headerText = Encoding.UTF8.GetString(span.Slice(0, headerStart).ToArray());
                this.Advance(endIdx + 1);
                this.m_partDone = false;
                return ParsePartHeaders(headerText);
            }

            if (this.m_isEof)
            {
                ThrowHelper.ThrowException(TouchSocket.Core.Strings.MultipartHeaderTerminatorNotFound);
            }

            if (this.m_bufferLength >= maxHeaderSize)
            {
                ThrowHelper.ThrowException(TouchSocket.Core.Strings.MultipartHeaderExceedsMaximum(maxHeaderSize));
            }

            await this.ReadMoreAsync(cancellationToken).ConfigureDefaultAwait();
        }
    }

    /// <summary>
    /// 读取当前 part 的数据块。返回实际读取字节数；返回 <see langword="0"/> 表示当前 part 数据已读完（遇到边界）。
    /// </summary>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder<>))]
#endif
    public async ValueTask<int> ReadPartDataAsync(Memory<byte> output, CancellationToken cancellationToken)
    {
        if (this.m_partDone || output.IsEmpty)
        {
            return 0;
        }

        var written = 0;

        while (written < output.Length)
        {
            if (this.m_bufferLength == 0)
            {
                if (this.m_isEof)
                {
                    this.m_partDone = true;
                    break;
                }
                await this.ReadMoreAsync(cancellationToken).ConfigureDefaultAwait();
                if (this.m_bufferLength == 0)
                {
                    this.m_partDone = true;
                    break;
                }
            }

            var span = this.GetUnprocessedSpan();
            // IndexOfFirst 返回 delimiter 最后一字节的下标，delimStart 为边界起始位置
            var delimEndIdx = span.IndexOfFirst(0, this.m_bufferLength, this.m_delimiter);

            if (delimEndIdx >= 0)
            {
                // 找到边界：输出边界前的所有数据
                var delimStart = delimEndIdx - this.m_delimiter.Length + 1;
                var canCopy = Math.Min(delimStart, output.Length - written);
                span.Slice(0, canCopy).CopyTo(output.Span.Slice(written));
                written += canCopy;
                this.Advance(canCopy);

                // 若已将边界前数据全部输出，则标记当前 part 结束
                if (canCopy == delimStart)
                {
                    this.m_partDone = true;
                }

                break;
            }
            else
            {
                // 未找到完整边界：安全输出的范围为 [0, bufferLength - (delimLen - 1))
                // 保留末尾 delimLen-1 字节，防止边界跨越读取窗口
                var safeCount = this.m_bufferLength - (this.m_delimiter.Length - 1);

                if (safeCount <= 0)
                {
                    if (this.m_isEof)
                    {
                        // 到达流末尾但没有找到边界（格式错误），输出剩余数据
                        var copy = Math.Min(this.m_bufferLength, output.Length - written);
                        span.Slice(0, copy).CopyTo(output.Span.Slice(written));
                        written += copy;
                        this.Advance(copy);
                        if (this.m_bufferLength == 0)
                        {
                            this.m_partDone = true;
                        }
                        break;
                    }
                    await this.ReadMoreAsync(cancellationToken).ConfigureDefaultAwait();
                    continue;
                }

                var copyCount = Math.Min(safeCount, output.Length - written);
                span.Slice(0, copyCount).CopyTo(output.Span.Slice(written));
                written += copyCount;
                this.Advance(copyCount);
            }
        }

        return written;
    }

    /// <summary>
    /// 在当前 part 数据读取完毕后，跳过边界标记并判断是否还有更多 part。
    /// </summary>
    /// <returns>如果还有更多 part 则返回 <see langword="true"/>，否则返回 <see langword="false"/>。</returns>
    public async Task<bool> MoveToNextPartAsync(CancellationToken cancellationToken)
    {
        // 跳过 "\r\n--{boundary}"
        await this.EnsureDataAsync(this.m_delimiter.Length, cancellationToken).ConfigureDefaultAwait();
        if (this.m_bufferLength < this.m_delimiter.Length)
        {
            return false;
        }

        this.Advance(this.m_delimiter.Length);

        // 读取边界后的 2 字节后缀："\r\n"（还有更多 part）或 "--"（最终边界）
        await this.EnsureDataAsync(2, cancellationToken).ConfigureDefaultAwait();
        if (this.m_bufferLength < 2)
        {
            return false;
        }

        var span = this.GetUnprocessedSpan();
        if (span[0] == s_finalSuffix[0] && span[1] == s_finalSuffix[1])
        {
            // 最终边界 "--"
            return false;
        }

        if (span[0] == s_moreSuffix[0] && span[1] == s_moreSuffix[1])
        {
            // 还有更多 part "\r\n"
            this.Advance(2);
            return true;
        }

        return false;
    }

    /// <summary>
    /// 丢弃当前 part 剩余的未读数据（用于文件回调未完整读取的情况）。
    /// </summary>
    public async Task DrainCurrentPartAsync(CancellationToken cancellationToken)
    {
        if (this.m_partDone)
        {
            return;
        }

        using var owner = MemoryPool<byte>.Shared.Rent(c_readChunkSize);
        while (true)
        {
            var read = await this.ReadPartDataAsync(owner.Memory, cancellationToken).ConfigureDefaultAwait();
            if (read == 0)
            {
                break;
            }
        }
    }

    private ReadOnlySpan<byte> GetUnprocessedSpan()
        => this.m_buffer.AsSpan(this.m_bufferStart, this.m_bufferLength);

    private void Advance(int count)
    {
        this.m_bufferStart += count;
        this.m_bufferLength -= count;
    }

    private async Task EnsureDataAsync(int minBytes, CancellationToken cancellationToken)
    {
        while (this.m_bufferLength < minBytes && !this.m_isEof)
        {
            await this.ReadMoreAsync(cancellationToken).ConfigureDefaultAwait();
        }
    }

#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    private async ValueTask ReadMoreAsync(CancellationToken cancellationToken)
    {
        if (this.m_isEof)
        {
            return;
        }

        // 压缩缓冲区：将未处理的数据移至起始位置
        if (this.m_bufferStart > 0)
        {
            if (this.m_bufferLength > 0)
            {
                this.m_buffer.AsSpan(this.m_bufferStart, this.m_bufferLength).CopyTo(this.m_buffer);
            }
            this.m_bufferStart = 0;
        }

        var available = this.m_buffer.Length - this.m_bufferLength;
        if (available <= 0)
        {
            // 缓冲区已满（通常仅在读取超大头部时发生），扩展缓冲区
            var newBuffer = ArrayPool<byte>.Shared.Rent(this.m_buffer.Length * 2);
            this.m_buffer.AsSpan(0, this.m_bufferLength).CopyTo(newBuffer);
            ArrayPool<byte>.Shared.Return(this.m_buffer);
            this.m_buffer = newBuffer;
            available = this.m_buffer.Length - this.m_bufferLength;
        }

        var read = await this.m_request.ReadAsync(
            this.m_buffer.AsMemory(this.m_bufferLength, available),
            cancellationToken).ConfigureDefaultAwait();

        if (read == 0)
        {
            this.m_isEof = true;
        }
        else
        {
            this.m_bufferLength += read;
        }
    }

    private static NameValueCollection ParsePartHeaders(string headerText)
    {
        var result = new NameValueCollection();
        var items = headerText.Split(new[] { ";", "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var item in items)
        {
            // 与 InternalFormCollection 保持相同的解析逻辑：先按 ':' 再按 '=' 分割
            var kv = item.Split(new[] { ':', '=' }, 2);
            if (kv.Length == 2)
            {
                var key = kv[0].Trim();
                var value = kv[1].Replace("\"", string.Empty).Trim();
                if (!string.IsNullOrEmpty(key))
                {
                    result.Add(key, value);
                }
            }
        }
        return result;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (!this.m_disposed)
        {
            this.m_disposed = true;
            if (this.m_buffer != null)
            {
                ArrayPool<byte>.Shared.Return(this.m_buffer);
                this.m_buffer = null;
            }
        }
    }
}

/// <summary>
/// multipart part 段的流式实现，封装 <see cref="MultipartStreamingReader"/> 的数据读取。
/// </summary>
internal sealed class InternalStreamFormSection : IStreamFormSection
{
    private readonly MultipartStreamingReader m_reader;

    public InternalStreamFormSection(MultipartStreamingReader reader, NameValueCollection dataPair)
    {
        this.m_reader = reader;
        this.DataPair = dataPair;
    }

    /// <inheritdoc/>
    public string ContentDisposition => this.DataPair["Content-Disposition"];

    /// <inheritdoc/>
    public string ContentType => this.DataPair["Content-Type"];

    /// <inheritdoc/>
    public NameValueCollection DataPair { get; }

    /// <inheritdoc/>
    public string FileName => this.DataPair["filename"];

    /// <inheritdoc/>
    public string Name => this.DataPair["name"];

    /// <inheritdoc/>
    public bool IsFile => !this.FileName.IsNullOrEmpty();

    /// <inheritdoc/>
    public async Task CopyToAsync(Stream destination, CancellationToken cancellationToken = default)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(8192);
        try
        {
            while (true)
            {
                var read = await this.m_reader.ReadPartDataAsync(buffer.AsMemory(), cancellationToken).ConfigureDefaultAwait();
                if (read == 0)
                {
                    break;
                }
                await destination.WriteAsync(buffer, 0, read, cancellationToken).ConfigureDefaultAwait();
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <inheritdoc/>
    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        => this.m_reader.ReadPartDataAsync(buffer, cancellationToken);

    /// <inheritdoc/>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder<>))]
#endif
    public async ValueTask<string> ReadAsStringAsync(CancellationToken cancellationToken = default)
    {
        using var ms = new MemoryStream();
        await this.CopyToAsync(ms, cancellationToken).ConfigureDefaultAwait();
        return Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
    }
}

/// <summary>
/// multipart/form-data 的流式表单读取器。
/// </summary>
internal sealed class InternalMultipartFormReader : IStreamingFormReader
{
    private readonly HttpRequest m_request;
    private readonly string m_boundaryString;
    private MultipartStreamingReader m_reader;
    private bool m_initialized;
    private bool m_done;
    private bool m_disposed;

    public InternalMultipartFormReader(HttpRequest request, string boundaryString)
    {
        this.m_request = request;
        this.m_boundaryString = boundaryString;
    }

    /// <inheritdoc/>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder<>))]
#endif
    public async ValueTask<IStreamFormSection> ReadNextSectionAsync(CancellationToken cancellationToken = default)
    {
        if (this.m_done)
        {
            return null;
        }

        if (!this.m_initialized)
        {
            this.m_reader = new MultipartStreamingReader(this.m_request, this.m_boundaryString);
            await this.m_reader.SkipToFirstBoundaryAsync(cancellationToken).ConfigureDefaultAwait();
            this.m_initialized = true;
        }
        else
        {
            // 丢弃上一段未读完的数据，再移动到下一个 part
            await this.m_reader.DrainCurrentPartAsync(cancellationToken).ConfigureDefaultAwait();
            var hasMore = await this.m_reader.MoveToNextPartAsync(cancellationToken).ConfigureDefaultAwait();
            if (!hasMore)
            {
                this.m_done = true;
                return null;
            }
        }

        var headers = await this.m_reader.ReadPartHeadersAsync(cancellationToken).ConfigureDefaultAwait();
        return new InternalStreamFormSection(this.m_reader, headers);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (!this.m_disposed)
        {
            this.m_disposed = true;
            this.m_reader?.Dispose();
        }
    }
}

/// <summary>
/// application/x-www-form-urlencoded 的表单读取器（整体加载后逐字段返回）。
/// </summary>
internal sealed class InternalUrlEncodedFormReader : IStreamingFormReader
{
    private readonly HttpRequest m_request;
    private readonly Encoding m_encoding;
    private List<IStreamFormSection> m_sections;
    private int m_index;

    public InternalUrlEncodedFormReader(HttpRequest request, Encoding encoding)
    {
        this.m_request = request;
        this.m_encoding = encoding;
    }

    /// <inheritdoc/>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder<>))]
#endif
    public async ValueTask<IStreamFormSection> ReadNextSectionAsync(CancellationToken cancellationToken = default)
    {
        if (this.m_sections == null)
        {
            this.m_sections = new List<IStreamFormSection>();
            var bytes = await this.m_request.GetContentAsync(cancellationToken).ConfigureDefaultAwait();
            if (!bytes.IsEmpty)
            {
                var form = new InternalFormCollection(bytes, this.m_encoding);
                foreach (var kv in form)
                {
                    this.m_sections.Add(new InternalUrlEncodedSection(kv.Key, kv.Value));
                }
            }
        }

        if (this.m_index >= this.m_sections.Count)
        {
            return null;
        }

        return this.m_sections[this.m_index++];
    }

    /// <inheritdoc/>
    public void Dispose() { }
}

/// <summary>
/// urlencoded 文本字段的 <see cref="IStreamFormSection"/> 实现。
/// </summary>
internal sealed class InternalUrlEncodedSection : IStreamFormSection
{
    private byte[] m_encodedValue;
    private int m_position;

    public InternalUrlEncodedSection(string name, string value)
    {
        this.Name = name;
        var dataPair = new NameValueCollection();
        dataPair.Add("name", name);
        this.DataPair = dataPair;
        // 延迟编码
        this.m_encodedValue = null;
        this.ReadAsStringAsync_Value = value;
    }

    // 仅供 ReadAsStringAsync 快速返回，避免重新解码
    private string ReadAsStringAsync_Value { get; }

    /// <inheritdoc/>
    public string ContentDisposition => $"form-data; name=\"{this.Name}\"";

    /// <inheritdoc/>
    public string ContentType => "text/plain";

    /// <inheritdoc/>
    public NameValueCollection DataPair { get; }

    /// <inheritdoc/>
    public string FileName => null;

    /// <inheritdoc/>
    public string Name { get; }

    /// <inheritdoc/>
    public bool IsFile => false;

    /// <inheritdoc/>
    public async Task CopyToAsync(Stream destination, CancellationToken cancellationToken = default)
    {
        var bytes = this.GetEncodedBytes();
        await destination.WriteAsync(bytes, this.m_position, bytes.Length - this.m_position, cancellationToken).ConfigureDefaultAwait();
        this.m_position = bytes.Length;
    }

    /// <inheritdoc/>
    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var bytes = this.GetEncodedBytes();
        var remaining = bytes.Length - this.m_position;
        if (remaining <= 0)
        {
            return EasyValueTask.FromResult(0);
        }
        var toCopy = Math.Min(remaining, buffer.Length);
        bytes.AsSpan(this.m_position, toCopy).CopyTo(buffer.Span);
        this.m_position += toCopy;
        return EasyValueTask.FromResult(toCopy);
    }

    /// <inheritdoc/>
    public ValueTask<string> ReadAsStringAsync(CancellationToken cancellationToken = default)
        => EasyValueTask.FromResult(this.ReadAsStringAsync_Value);

    private byte[] GetEncodedBytes()
        => this.m_encodedValue ??= Encoding.UTF8.GetBytes(this.ReadAsStringAsync_Value);
}

/// <summary>
/// 无表单内容时的空读取器。
/// </summary>
internal sealed class InternalEmptyFormReader : IStreamingFormReader
{
    /// <inheritdoc/>
    public ValueTask<IStreamFormSection> ReadNextSectionAsync(CancellationToken cancellationToken = default)
        => EasyValueTask.FromResult<IStreamFormSection>(null);

    /// <inheritdoc/>
    public void Dispose() { }
}

