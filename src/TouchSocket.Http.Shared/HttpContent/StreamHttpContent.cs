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
using System.IO.Pipelines;

namespace TouchSocket.Http;

/// <summary>
/// 继承自HttpContent的类，用于将Stream数据转换为可发送的HTTP内容。
/// </summary>
public class StreamHttpContent : HttpContent
{
    private readonly HttpFlowOperator m_flowOperator;
    private readonly Stream m_stream;

    /// <summary>
    /// 初始化StreamHttpContent类的新实例。
    /// </summary>
    /// <param name="stream">要包装的流。</param>
    /// <param name="bufferLength">读取数据时使用的缓冲区长度，默认为64KB。</param>
    public StreamHttpContent(Stream stream, int bufferLength = 1024 * 64) : this(stream, new HttpFlowOperator(), bufferLength)
    {
    }

    /// <summary>
    /// 初始化StreamHttpContent类的新实例。
    /// </summary>
    /// <param name="stream">要包装的流。</param>
    /// <param name="flowOperator">用于控制流操作的HttpFlowOperator实例。</param>
    /// <param name="bufferLength">读取数据时使用的缓冲区长度，默认为64KB。</param>
    public StreamHttpContent(Stream stream, HttpFlowOperator flowOperator, int bufferLength = 1024 * 64)
        : this(stream, flowOperator)
    {
        flowOperator.BlockSize = bufferLength;
    }

    /// <summary>
    /// 初始化StreamHttpContent类的新实例。
    /// </summary>
    /// <param name="stream">要包装的流。</param>
    /// <param name="flowOperator">用于控制流操作的HttpFlowOperator实例。</param>
    public StreamHttpContent(Stream stream, HttpFlowOperator flowOperator)
    {
        // 将提供的流分配给内部变量m_stream
        this.m_stream = stream;
        this.m_flowOperator = flowOperator;
        this.IsChunk = !this.TryComputeLength(out _);
    }

    /// <summary>
    /// 使用Chunk
    /// </summary>
    public bool IsChunk { get; set; }

    /// <inheritdoc/>
    protected override bool OnBuildingContent<TByteBlock>(ref TByteBlock byteBlock)
    {
        return false;
    }

    /// <inheritdoc/>
    protected override void OnBuildingHeader(IHttpHeader header)
    {
        if (this.IsChunk)
        {
            header.Add(HttpHeaders.TransferEncoding, "chunked");
        }
        else if (this.TryComputeLength(out var length))
        {
            header.Add(HttpHeaders.ContentLength, length.ToString());
        }
    }

    private bool TryComputeLength(out long length)
    {
        try
        {
            length = this.m_stream.Length - this.m_stream.Position;
            return true;
        }
        catch
        {
            length = 0;
            return false;
        }
    }

    internal override Func<HttpContent> CaptureReplay()
    {
        if (!this.m_stream.CanSeek)
        {
            return null;
        }

        var position = this.m_stream.Position;
        return () =>
        {
            this.m_stream.Position = position;
            return this;
        };
    }

    internal override async Task WriteHttp2ContentAsync(PipeWriter writer, CancellationToken cancellationToken)
    {
        using var memory = MemoryPool<byte>.Shared.Rent(this.m_flowOperator.BlockSize);
        if (this.TryComputeLength(out var length))
        {
            this.m_flowOperator.SetLength(length);
        }

        try
        {
            while (true)
            {
                var read = await this.m_stream.ReadAsync(memory.Memory, cancellationToken).ConfigureDefaultAwait();
                if (read == 0)
                {
                    break;
                }

                await writer.WriteAsync(memory.Memory.Slice(0, read), cancellationToken).ConfigureDefaultAwait();
                await this.m_flowOperator.AddFlowAsync(read).ConfigureDefaultAwait();
            }
            this.m_flowOperator.SetResult(Result.Success);
        }
        catch (Exception ex)
        {
            this.m_flowOperator.SetResult(Result.FromException(ex));
            throw;
        }
    }

    /// <inheritdoc/>
    protected override async Task WriteContent(PipeWriter writer, CancellationToken cancellationToken)
    {
        // 创建一个缓冲区，用于存储读取的数据

        var blockSize = this.m_flowOperator.BlockSize;
        var bytes = ArrayPool<byte>.Shared.Rent(blockSize);
        var memory = new Memory<byte>(bytes);

        if (this.TryComputeLength(out var length))
        {
            this.m_flowOperator.SetLength(length);
        }

        //this.m_flowOperator.AddCompletedLength(this.GetPosition());

        try
        {
            if (this.IsChunk)
            {
                var byteBlock = new ByteBlock(blockSize + 1024);
                try
                {
                    while (true)
                    {
                        var r = await this.m_stream.ReadAsync(memory, cancellationToken).ConfigureDefaultAwait();
                        if (r == 0)
                        {
                            break;
                        }

                        byteBlock.Reset();

                        var target = memory.Slice(0, r);
                        TouchSocketHttpUtility.AppendHex(ref byteBlock, r);
                        TouchSocketHttpUtility.AppendRn(ref byteBlock);
                        byteBlock.Write(target.Span);
                        TouchSocketHttpUtility.AppendRn(ref byteBlock);
                        await writer.WriteAsync(byteBlock.Memory, cancellationToken).ConfigureDefaultAwait();
                        await this.m_flowOperator.AddFlowAsync(r).ConfigureDefaultAwait();
                    }

                    byteBlock.Reset();
                    // 发送结束标记
                    TouchSocketHttpUtility.AppendHex(ref byteBlock, 0);
                    TouchSocketHttpUtility.AppendRn(ref byteBlock);
                    TouchSocketHttpUtility.AppendRn(ref byteBlock);
                    await writer.WriteAsync(byteBlock.Memory, cancellationToken).ConfigureDefaultAwait();
                }
                finally
                {
                    byteBlock.Dispose();
                }
            }
            else
            {
                while (true)
                {
                    var r = await this.m_stream.ReadAsync(memory, cancellationToken).ConfigureDefaultAwait();
                    if (r == 0)
                    {
                        break;
                    }
                    await writer.WriteAsync(memory.Slice(0, r), cancellationToken).ConfigureDefaultAwait();

                    await this.m_flowOperator.AddFlowAsync(r).ConfigureDefaultAwait();
                }
            }

            this.m_flowOperator.SetResult(Result.Success);
        }
        catch (Exception ex)
        {
            this.m_flowOperator.SetResult(Result.FromException(ex));
            throw;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(bytes);
        }
    }
}
