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

namespace TouchSocket.Mqtt;

/// <summary>
/// 表示 <see cref="MqttBroker"/> 的配置选项。
/// </summary>
public sealed class MqttBrokerOption
{
    /// <summary>启动前配置的独占存储。空值使用内存，外部存储由调用方管理。</summary>
    public IMqttRetainedStore RetainedStore { get; set; }

    /// <summary>单次保留消息读写（含排队）的超时，默认 30 秒。存储必须响应取消。</summary>
    public TimeSpan RetainedStoreTimeout { get; set; } = TimeSpan.FromSeconds(30);

    private int m_messageCapacity = 1000;
    private QueueOverflowPolicy m_queueOverflowPolicy = QueueOverflowPolicy.DropNewest;

    /// <summary>
    /// 每个会话的实时消息上限，也是待处理保留重放批次的独立上限，默认 1000。
    /// 实时消息按 QueueOverflowPolicy 处理。重放批次满时通过 SUBACK 拒绝需要重放的订阅。
    /// </summary>
    public int MessageCapacity
    {
        get => this.m_messageCapacity;
        set => this.m_messageCapacity = value > 0 ? value : 1000;
    }

    /// <summary>
    /// 获取或设置消息的过期时间。从服务端接收到消息起计算，超过此时间的消息将被丢弃。
    /// 设置为 <see cref="TimeSpan.Zero"/> 时表示永不过期。
    /// </summary>
    public TimeSpan MessageExpiry { get; set; }

    /// <summary>
    /// 每个连接发布消息时的并发度。默认值为 1，表示每个连接一次只能发布一条消息。增加此值可以提高发布性能，但可能会增加资源消耗和消息乱序的风险。
    /// </summary>
    public int PublishConcurrency { get; set; } = 1;

    /// <summary>
    /// 获取或设置消息队列达到上限时的处理策略。默认值为 <see cref="QueueOverflowPolicy.DropNewest"/>。
    /// </summary>
    public QueueOverflowPolicy QueueOverflowPolicy
    {
        get => this.m_queueOverflowPolicy;
        set => this.m_queueOverflowPolicy = value;
    }

    /// <summary>
    /// 获取或设置离线会话的过期时长。超过该时长的离线会话将自动从代理中移除。
    /// 设置为 <see cref="TimeSpan.Zero"/> 时禁用自动清除。
    /// </summary>
    public TimeSpan SessionExpiry { get; set; }

    /// <summary>
    /// 获取或设置保留消息的正文存储。空值使用内置内存存储。
    /// </summary>
    /// <remarks>
    /// 调用方管理存储实例的生命周期，Broker 管理返回的正文句柄。加载不同的存储实例会清空当前保留索引，
    /// 已经排队的重放继续持有其正文版本。
    /// </remarks>
    public IMqttRetainedStore RetainedStore { get; set; }
}
