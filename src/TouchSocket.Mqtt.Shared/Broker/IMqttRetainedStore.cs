using System.Buffers;

namespace TouchSocket.Mqtt;

/// <summary>持久化的保留发布元数据。发布者用于 MQTT 5 的 No Local 判断。</summary>
public readonly record struct MqttRetainedInfo(string Topic, QosLevel QosLevel, string PublisherId);

/// <summary>单个 Broker 独占的保留消息存储。由配置方持有，Broker 释放时保留数据。</summary>
/// <remarks>启动时只加载索引。Broker 串行调用存储，不在路由锁内执行 I/O。
/// 写入在成功返回时提交，异常或取消必须保留旧版本。实现不得回调 Broker。</remarks>
public interface IMqttRetainedStore
{
    /// <summary>加载所有现存主题的元数据，不加载正文。</summary>
    IEnumerable<MqttRetainedInfo> LoadIndex();

    /// <summary>原子替换指定主题，空正文表示删除。正文只在调用期间有效。</summary>
    ValueTask WriteAsync(MqttRetainedInfo info, ReadOnlySequence<byte> payload, CancellationToken cancellationToken);

    /// <summary>返回独立的只读正文。调用方可持有至消息投递结束。</summary>
    ValueTask<ReadOnlyMemory<byte>> ReadAsync(string topic, CancellationToken cancellationToken);

    /// <summary>清空所有保留消息。</summary>
    void Clear();
}
