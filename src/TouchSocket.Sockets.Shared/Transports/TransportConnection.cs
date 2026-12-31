// ------------------------------------------------------------------------------
// 此代码版权（除特别声明或在XREF结尾的命名空间的代码）归作者本人若汝棋茗所有
// 源代码使用协议遵循本仓库的开源协议及附加协议，若本仓库没有设置，则按MIT开源协议授权
// CSDN博客：https://blog.csdn.net/qq_40374647
// 哔哩哔哩视频：https://space.bilibili.com/94253567
// Gitee源代码仓库：https://gitee.com/RRQM_Home
// Github源代码仓库：https://github.com/RRQM
// API首页：https://touchsocket.net/
// 交流QQ群：234762506
// 感谢您的下载和使用
// ------------------------------------------------------------------------------

using System.IO.Pipelines;
using System.Security.Authentication;

namespace TouchSocket.Sockets;

/// <summary>已经建立的双向通信连接。默认提供可靠、有序的字节流。</summary>
/// <remarks>协议独占并完成 Transport 的 Input 和 Output。关闭只通知和解除挂起操作，不并发完成协议正在使用的端点。</remarks>
public abstract class TransportConnection : AsyncDisposableObject, IReceiveClosed
{
    /// <summary>本连接通过 ALPN 协商的应用协议标识，未协商时返回 null。</summary>
    public virtual string NegotiatedApplicationProtocol => null;

    /// <summary>本连接实际协商的 TLS 协议版本，非 TLS 连接返回 None。</summary>
    public virtual SslProtocols NegotiatedTlsProtocol => SslProtocols.None;

    /// <summary>自定义 TLS 引擎确认恢复了会话时为 true。未提供恢复状态的传输返回 false。</summary>
    public virtual bool IsSessionResumed => false;

    /// <summary>当前连接的 0-RTT 协商结果。未提供早期数据状态时返回 NotSent。</summary>
    public virtual TlsEarlyDataStatus EarlyDataStatus => TlsEarlyDataStatus.NotSent;

    /// <summary>接收方向结束。没有独立接收循环的承载默认使用连接关闭通知。</summary>
    public virtual CancellationToken ReceiveClosedToken => this.ConnectionClosed;

    /// <summary>承载提供的本地地址；无网络地址的承载返回空。</summary>
    public virtual System.Net.EndPoint LocalEndPoint => null;

    /// <summary>承载提供的远程地址；无网络地址的承载返回空。</summary>
    public virtual System.Net.EndPoint RemoteEndPoint => null;

    /// <summary>承载是否提供可靠、有序的传输。数据报承载不提供此保证。</summary>
    public virtual bool IsReliable => true;

    /// <summary>是否允许协议直接写入并刷新 <see cref="Transport"/> 的 Output；默认通过 <see cref="SendAsync"/> 发送。</summary>
    /// <remarks>启用后，关闭连接必须解除 Output 上挂起的刷新。仅支持消息发送的承载保持默认值。</remarks>
    public virtual bool SupportsDirectWrite => false;

    /// <summary>交给协议独占使用的双向管道。</summary>
    public abstract IDuplexPipe Transport { get; }

    /// <summary>连接开始终止的通知。</summary>
    public abstract CancellationToken ConnectionClosed { get; }

    /// <summary>承载自身的任务全部退出。</summary>
    public abstract Task Completion { get; }

    /// <summary>第一次生效的关闭原因，连接未关闭时为空。</summary>
    public abstract TransportCloseReason CloseReason { get; }

    /// <summary>发送一次上层提交的数据。消息型承载可重写此方法保留本次发送的边界。</summary>
    /// <remarks>默认写入 Output 并等待背压解除；返回前必须消费或复制传入的借用内存。</remarks>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    public virtual async ValueTask SendAsync(ReadOnlyMemory<byte> memory, CancellationToken cancellationToken = default)
    {
        var result = await this.Transport.Output.WriteAsync(memory, cancellationToken).ConfigureDefaultAwait();
        if (result.IsCanceled)
        {
            throw new OperationCanceledException(cancellationToken);
        }

        if (result.IsCompleted)
        {
            throw new IOException(TouchSocket.Core.Strings.TransportPeerStoppedReceiving);
        }
    }

    /// <summary>停止新增发送并排空已提交输出。调用者必须先结束并发写入。</summary>
    public abstract Task CompleteSendAsync(CancellationToken cancellationToken = default);

    /// <summary>终止连接并等待承载任务退出。</summary>
    /// <remarks>需要协议关闭握手的承载须自行限制等待时间，即使调用方未提供截止时间；立即中断使用 Abort。</remarks>
    public abstract Task CloseAsync(string message, CancellationToken cancellationToken = default);

    /// <summary>异常终止并立即解除挂起读写。</summary>
    public abstract void Abort(Exception exception);

    /// <inheritdoc/>
    protected sealed override ValueTask DisposeAsyncCore()
    {
        this.Abort(new ObjectDisposedException(this.GetType().Name));
        return new ValueTask(this.Completion);
    }
}
