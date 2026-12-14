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

/// <summary>提供 MQTT 保留消息正文的存储实现。</summary>
/// <remarks>
/// Broker 管理当前实例的主题索引、覆盖、删除及订阅重放。实现可以被多个发布者并发调用，
/// 并可以为正文写入和读取设置自己的资源配额。
/// </remarks>
public interface IMqttRetainedStore
{
    /// <summary>保存一份非空正文，并将该版本的所有权交给 Broker。</summary>
    /// <param name="topicName">保留消息的发布主题。</param>
    /// <param name="qosLevel">发布时的服务质量等级。</param>
    /// <param name="payload">本次调用期间借用的正文，可能由多段内存组成。</param>
    /// <param name="cancellationToken">收到发布连接接收结束通知、连接关闭或代理停止写入时取消的令牌。</param>
    /// <returns>可在后续订阅重放时读取的正文句柄。</returns>
    ValueTask<IMqttRetainedPayload> StoreAsync(string topicName, QosLevel qosLevel, ReadOnlySequence<byte> payload, CancellationToken cancellationToken);
}
