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

/// <summary>
/// 表示一个Mqtt发布消息。
/// </summary>
public sealed partial class MqttPublishMessage : MqttIdentifierMessage
{
    private MqttPubRelMessage m_release;
    internal MqttPubRelMessage GetReleaseMessage()
    {
        var release = this.m_release ??= new MqttPubRelMessage();
        release.ReasonCode = MqttReasonCode.Success;
        release.ReasonString = null;
        release.ClearUserProperties();
        return release;
    }
    /// <summary>
    /// 初始化 <see cref="MqttPublishMessage"/> 类的新实例。
    /// </summary>
    /// <param name="topicName">主题名称。</param>
    /// <param name="retain">是否保留消息。</param>
    /// <param name="qosLevel">服务质量级别。</param>
    /// <param name="payload">消息负载。</param>
    public MqttPublishMessage(string topicName, bool retain, QosLevel qosLevel, ReadOnlySequence<byte> payload)
    {
        this.TopicName = topicName;
        this.Payload = payload;
        this.SetFlags(retain, qosLevel, false);
    }

    /// <summary>
    /// 初始化 <see cref="MqttPublishMessage"/> 类的新实例。
    /// </summary>
    /// <param name="topicName">主题名称。</param>
    /// <param name="retain">是否保留消息。</param>
    /// <param name="qosLevel">服务质量级别。</param>
    /// <param name="payload">消息负载。</param>
    public MqttPublishMessage(string topicName, bool retain, QosLevel qosLevel, ReadOnlyMemory<byte> payload)
    {
        this.TopicName = topicName;
        this.Payload = new ReadOnlySequence<byte>(payload);
        this.SetFlags(retain, qosLevel, false);
    }

    /// <summary>
    /// 初始化 <see cref="MqttPublishMessage"/> 类的新实例。
    /// </summary>
    public MqttPublishMessage()
    {
    }


    internal MqttPublishMessage(string topicName, ReadOnlySequence<byte> payload)
    {
        this.TopicName = topicName;
        this.Payload = payload;
    }

    internal MqttPublishMessage(string topicName, ReadOnlyMemory<byte> payload)
    {
        this.TopicName = topicName;
        this.Payload = new ReadOnlySequence<byte>(payload);
    }

    /// <summary>
    /// 获取一个值，该值指示是否为重复消息。
    /// </summary>
    public bool DUP => base.Flags.GetBit(3);

    /// <summary>
    /// 获取消息类型。
    /// </summary>
    public override MqttMessageType MessageType => MqttMessageType.Publish;

    /// <summary>
    /// 获取消息负载。
    /// </summary>
    public ReadOnlySequence<byte> Payload { get; private set; }

    /// <summary>
    /// 获取服务质量级别。
    /// </summary>
    public QosLevel QosLevel => base.Flags.GetQosLevel(1);

    /// <summary>
    /// 获取一个值，该值指示是否保留消息。
    /// </summary>
    public bool Retain => base.Flags.GetBit(0);

    /// <summary>
    /// 获取主题名称。
    /// </summary>
    public string TopicName { get; private set; }

    /// <inheritdoc/>
    protected override void UnpackWithMqtt3<TReader>(ref TReader reader)
    {
        this.TopicName = MqttExtension.ReadMqttInt16String(ref reader);
        if (this.QosLevel != QosLevel.AtMostOnce)
        {
            this.MessageId = ReaderExtension.ReadValue<TReader, ushort>(ref reader, EndianType.Big);
        }

        this.Payload = this.ReadPayload(ref reader);
    }

    private ReadOnlySequence<byte> ReadPayload<TReader>(ref TReader reader)
        where TReader : IBytesReader
    {
        var payloadLength = (int)(this.EndPosition - reader.BytesRead);
        var sequence = reader.Sequence.Slice(0, payloadLength);
        reader.Advance(payloadLength);
        return sequence;
    }


    // 长期 Worker 独占并复用消息；发送和确认完成后及时清除负载引用。
    internal void SetPublishData(string topicName, bool retain, QosLevel qosLevel, ReadOnlySequence<byte> payload)
    {
        this.TopicName = topicName;
        this.Payload = payload;
        this.MessageId = 0;
        this.ContentType = null;
        this.CorrelationData = default;
        this.MessageExpiryInterval = 0;
        this.PayloadFormatIndicator = MqttPayloadFormatIndicator.Unspecified;
        this.ResponseTopic = null;
        this.TopicAlias = 0;
        this.m_subscriptionIdentifiers?.Clear();
        this.ClearUserProperties();
        this.SetFlags(retain, qosLevel, false);
    }

    internal void SetFlags(bool retain, QosLevel qosLevel, bool dup)
    {
        byte flags = 0;
        flags = flags.SetBit(0, retain);
        flags = flags.SetQosLevel(1, qosLevel);
        flags = flags.SetBit(3, dup);
        base.SetFlags(flags);
    }

    /// <inheritdoc/>
    protected override void BuildVariableBodyWithMqtt3<TWriter>(ref TWriter writer)
    {
        MqttExtension.WriteMqttInt16String(ref writer, this.TopicName);
        if (this.QosLevel != QosLevel.AtMostOnce)
        {
            WriterExtension.WriteValue<TWriter, ushort>(ref writer, this.MessageId, EndianType.Big);
        }
        foreach (var item in this.Payload)
        {
            writer.Write(item.Span);
        }
    }

    /// <inheritdoc/>
    protected override int GetMinimumRemainingLength()
    {
        return (int)this.Payload.Length;
    }
}