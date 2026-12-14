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

namespace TouchSocket.Mqtt;

/// <summary>表示已保存的单个保留正文版本。</summary>
/// <remarks>
/// 同一主题被覆盖或删除后，已排队的重放仍可读取原版本。Broker 在索引和队列均释放引用后
/// 调用 <see cref="IDisposable.Dispose"/>。释放可能发生在不同线程上，且应正常完成。
/// </remarks>
public interface IMqttRetainedPayload : IDisposable
{
    /// <summary>为一次重放租借正文，允许对同一版本并发读取。</summary>
    /// <param name="cancellationToken">订阅连接关闭或会话释放时取消的令牌。</param>
    /// <returns>
    /// 正文从返回缓冲的起始位置开始，缓冲至少有写入时的正文长度。Broker 在本次投递结束后释放租约。
    /// </returns>
    ValueTask<IMemoryOwner<byte>> ReadAsync(CancellationToken cancellationToken);
}