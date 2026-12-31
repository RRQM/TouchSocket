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

using System.Buffers;
using System.Security.Authentication;

namespace TouchSocket.Sockets;

/// <summary>TLS 握手完成后确认的早期数据状态。未发送或已拒绝时，传输层不会自动重发。</summary>
public enum TlsEarlyDataStatus
{
    /// <summary>未尝试 0-RTT，或传输未提供早期数据状态。</summary>
    NotSent,
    /// <summary>服务端确认接受了早期数据。</summary>
    Accepted,
    /// <summary>服务端拒绝早期数据，握手仍可完成。</summary>
    Rejected
}

/// <summary>可报告 TLS 1.3 早期数据协商结果的引擎。</summary>
public interface ITlsEarlyDataEngine : ITlsEngine
{
    /// <summary>认证成功后读取。Accepted 不表示应用已处理请求。</summary>
    TlsEarlyDataStatus EarlyDataStatus { get; }
}

/// <summary>支持在按需缓冲模式下释放空闲池化缓冲区的内部协议引擎扩展。</summary>
internal interface ITlsIdleBufferEngine
{
    /// <summary>在输入缓冲已完全消费且等待下次网络可读前归还池化输入缓冲。</summary>
    void ReleaseIdleInput();

    /// <summary>在输出缓冲已完全刷新且无待发送数据时归还池化输出缓冲。</summary>
    void ReleaseIdleOutput();
}

/// <summary>支持在握手后由发送锁持有者安全写入致命警报的内部协议引擎扩展。</summary>
internal interface ITlsFatalAlertEngine
{
    /// <summary>若有待发送的致命警报，在发送侧写入记录并停止后续应用发送。</summary>
    bool TryWriteFatalAlert();
}

/// <summary>可报告已协商 TLS 协议版本的内部协议引擎扩展。</summary>
internal interface ITlsProtocolEngine
{
    /// <summary>握手成功后协商的实际 TLS 版本（如 Tls12 或 Tls13）。</summary>
    SslProtocols NegotiatedProtocol { get; }
}

/// <summary>
/// 每个连接独占的 TLS 协议引擎。传输层负责收发和释放。握手完成后允许单读单写并行，所有输出操作串行执行。
/// </summary>
public interface ITlsEngine : IDisposable
{
    /// <summary>是否已经完成对端认证和握手。</summary>
    bool Authenticated { get; }

    /// <summary>仅在使用会话票据成功完成恢复握手后返回 true。</summary>
    bool IsSessionResumed { get; }

    /// <summary>握手成功后协商的 ALPN 协议标识。握手未完成或未协商时返回 null。</summary>
    string NegotiatedApplicationProtocol { get; }

    /// <summary>是否收到对端的关闭通知。</summary>
    bool ReceivedClose { get; }

    /// <summary>是否需要在发送侧应答密钥更新。</summary>
    bool UpdateRequested { get; }

    /// <summary>单次加密允许的最大明文字节数，必须大于零。</summary>
    int MaxPlaintext { get; }

    /// <summary>获取非空的密文接收缓冲区。</summary>
    Memory<byte> GetInputMemory();

    /// <summary>提交已写入接收缓冲区的密文字节数。</summary>
    void AdvanceInput(int count);

    /// <summary>待发送的 TLS 记录。客户端引擎创建时应已生成首个握手消息。认证异常时仅允许保留待发送的致命警报。</summary>
    ReadOnlyMemory<byte> Output { get; }

    /// <summary>确认本次输出已经全部发送。</summary>
    void OutputConsumed();

    /// <summary>处理一条记录，需要更多输入时返回 false。握手期间 plaintext 为空，完成后 written 为产出的明文字节数。</summary>
    bool TryProcess(IBufferWriter<byte> plaintext, out int written);

    /// <summary>将一段明文加密到输出缓冲区。</summary>
    void Encrypt(ReadOnlySpan<byte> data);

    /// <summary>在发送侧生成待处理的密钥更新应答。</summary>
    void ReplyToUpdate();

    /// <summary>生成关闭通知，停止发送应用数据。</summary>
    void Shutdown();
}
