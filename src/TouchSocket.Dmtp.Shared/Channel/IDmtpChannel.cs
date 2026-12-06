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

namespace TouchSocket.Dmtp;

/// <summary>
/// 表示一个支持独立读写的双工 DMTP 通道。
/// </summary>
public partial interface IDmtpChannel : IDisposableObject
{
    /// <summary>
    /// 获取一个值，该值指示通道当前是否可以读取。
    /// </summary>
    bool CanRead { get; }

    /// <summary>
    /// 获取一个值，该值指示通道当前是否可以写入。
    /// </summary>
    bool CanWrite { get; }

    /// <summary>
    /// 通道Id
    /// </summary>
    int Id { get; }

    /// <summary>
    /// 获取最近一次通道控制操作附带的消息。
    /// </summary>
    string LastOperationMes { get; }

    /// <summary>
    /// 获取最近一次通道活动的时间。
    /// </summary>
    DateTimeOffset LastOperationTime { get; }

    /// <summary>
    /// 元数据
    /// </summary>
    Metadata Metadata { get; }

    /// <summary>
    /// 状态
    /// </summary>
    ChannelStatus Status { get; }

    /// <summary>
    /// 目的Id地址。仅当该通道由两个客户端打通时有效。
    /// </summary>
    string TargetId { get; }

    /// <summary>
    /// 异步发送取消通知并结束通道。
    /// </summary>
    /// <param name="operationMes">附带的消息。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>发送取消通知的结果。</returns>
    Task<Result> CancelAsync(string operationMes = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// 异步发送完成通知并结束通道。
    /// </summary>
    /// <param name="operationMes">附带的消息。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>发送完成通知的结果。</returns>
    Task<Result> CompleteAsync(string operationMes = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// 异步读取下一条数据或终止通知。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>读取到的数据。收到终止通知时返回空内存，可通过<see cref="Status"/>和<see cref="LastOperationMes"/>查看通知。</returns>
    /// <remarks>
    /// 返回的内存在下一次读取开始或通道释放前有效。需要长期保存时，请复制到自行管理的内存。
    /// </remarks>
    /// <exception cref="InvalidOperationException">通道当前不可读，或已有读取操作正在进行。</exception>
    /// <exception cref="ObjectDisposedException">通道已被释放。</exception>
    /// <exception cref="OperationCanceledException">操作被取消。</exception>
    ValueTask<ReadOnlyMemory<byte>> ReadAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 异步写入数据。
    /// <para>将指定的字节数据写入通道。当通道状态不允许写入或出现错误时会抛出相应异常。</para>
    /// </summary>
    /// <param name="memory">要写入的数据内容。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>表示异步写入操作的任务。</returns>
    /// <exception cref="InvalidOperationException">通道状态不允许写入数据。</exception>
    /// <exception cref="ObjectDisposedException">通道已被释放。</exception>
    /// <exception cref="OperationCanceledException">操作被取消。</exception>
    /// <exception cref="Exception">其他异常。</exception>
    ValueTask WriteAsync(ReadOnlyMemory<byte> memory, CancellationToken cancellationToken = default);
}
