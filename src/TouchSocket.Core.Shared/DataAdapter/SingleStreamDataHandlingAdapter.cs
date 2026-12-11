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

namespace TouchSocket.Core;

/// <summary>
/// 单线程状况的流式数据处理适配器。
/// </summary>
public abstract class SingleStreamDataHandlingAdapter : DataHandlingAdapter
{
    private long m_cacheSize;
    private bool m_hasCache;

    private volatile bool m_needReset = false;

    /// <summary>
    /// 缓存超时时间。默认1秒。
    /// </summary>
    public TimeSpan CacheTimeout { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// 是否启用缓存超时。默认<see langword="false"/>。
    /// </summary>
    public bool CacheTimeoutEnable { get; set; } = false;

    /// <inheritdoc/>
    public override bool CanSendRequestInfo => false;

    /// <summary>
    /// 当接收数据处理完成后，回调该函数执行接收
    /// </summary>
    public Func<ReadOnlyMemory<byte>, IRequestInfo, ValueTask> ReceivedAsyncCallBack { get; set; }

    /// <summary>
    /// 最后缓存的时间
    /// </summary>
    protected DateTimeOffset LastCacheTime { get; set; }

    /// <summary>
    /// 收到数据的切入点，该方法由框架自动调用。
    /// </summary>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    public async ValueTask ReceivedInputAsync<TReader>(TReader reader)
        where TReader : class, IBytesReader
    {
        this.CacheVerify(ref reader);
        await this.PreviewReceivedAsync(reader).ConfigureDefaultAwait();
        this.UpdateCache(reader.BytesRemaining, reader.BytesRemaining > 0 || this.HasCachedRequest, true);
    }

    /// <summary>
    /// 校验并处理缓存数据的有效性。
    /// </summary>
    /// <typeparam name="TReader">实现了 <see cref="IBytesReader"/> 接口的类型。</typeparam>
    /// <param name="reader">字节读取器的引用。</param>
    protected void CacheVerify<TReader>(ref TReader reader)
        where TReader : IBytesReader
    {
        var resetRequested = this.m_needReset;
        this.m_needReset = false;
        if (this.m_hasCache && (resetRequested || (this.CacheTimeoutEnable && this.LastCacheTime + this.CacheTimeout <= DateTimeOffset.UtcNow)))
        {
            if (this.m_cacheSize > reader.BytesRemaining)
            {
                throw new IOException(TouchSocket.Core.Strings.SingleStreamInputMissingPartialPacket);
            }

            reader.Advance((int)this.m_cacheSize);
            // 超时也要重置派生适配器缓存的请求对象或已解析头部状态。
            if (!resetRequested)
            {
                this.Reset();
            }

            this.m_needReset = false;
            this.m_cacheSize = 0;
            this.m_hasCache = false;
        }
    }

    /// <summary>是否还保存了已经消费头部的半包请求。</summary>
    protected virtual bool HasCachedRequest => false;

    /// <summary>记录未消费缓存，供接收回调和主动解析共用。</summary>
    protected void UpdateCache(long length, bool hasCache, bool refreshTime = false)
    {
        if (refreshTime || !hasCache || !this.m_hasCache || length != this.m_cacheSize)
        {
            this.LastCacheTime = DateTimeOffset.UtcNow;
        }

        this.m_cacheSize = length;
        this.m_hasCache = hasCache;
    }

    #region SendInput

    /// <summary>
    /// 发送输入数据到指定的写入器。
    /// </summary>
    /// <typeparam name="TWriter">实现了 <see cref="IBytesWriter"/> 接口的写入器类型。</typeparam>
    /// <param name="writer">写入器的引用。</param>
    /// <param name="sequence">要写入的只读分段字节序列。</param>
    public virtual void SendInput<TWriter>(ref TWriter writer, in ReadOnlySequence<byte> sequence)
        where TWriter : IBytesWriter
    {
        foreach (var memory in sequence)
        {
            writer.Write(memory.Span);
        }
    }

    /// <summary>
    /// 发送输入数据到指定的写入器。
    /// </summary>
    /// <typeparam name="TWriter">实现了 <see cref="IBytesWriter"/> 接口的写入器类型。</typeparam>
    /// <param name="writer">写入器的引用。</param>
    /// <param name="requestInfo">要写入的请求信息。</param>
    public virtual void SendInput<TWriter>(ref TWriter writer, IRequestInfo requestInfo)
        where TWriter : IBytesWriter
    {
        throw new NotImplementedException();
    }

    #endregion SendInput

    /// <summary>
    /// 处理已经经过预先处理后的数据
    /// </summary>
    /// <param name="memory">以二进制形式传递</param>
    /// <param name="requestInfo">以解析实例传递</param>
    protected virtual ValueTask GoReceivedAsync(ReadOnlyMemory<byte> memory, IRequestInfo requestInfo)
    {
        return this.ReceivedAsyncCallBack == null ? default : this.ReceivedAsyncCallBack.Invoke(memory, requestInfo);
    }

    /// <summary>
    /// 当接收到数据后预先处理数据,然后调用<see cref="GoReceivedAsync(ReadOnlyMemory{byte}, IRequestInfo)"/>处理数据
    /// </summary>
    protected abstract ValueTask PreviewReceivedAsync<TReader>(TReader reader)
        where TReader : class, IBytesReader;


    /// <inheritdoc/>
    protected override void Reset()
    {
        this.m_needReset = true;
    }

    /// <inheritdoc/>
    protected override void SafetyDispose(bool disposing)
    {
    }
}
