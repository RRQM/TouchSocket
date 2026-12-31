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

using System.Runtime.CompilerServices;
#if NET8_0_OR_GREATER
using System.Diagnostics;
using System.Diagnostics.Metrics;
#endif

namespace TouchSocket.Mqtt;

/// <summary>
/// MQTT 客户端与 Broker 层的内部可观测性助手。
/// 仅在 .NET 8.0 及以上运行时启用真实 Metrics 与 Tracing，旧目标框架下静态内联为空操作。
/// </summary>
internal sealed class MqttTelemetry
{
    internal static readonly MqttTelemetry Default = new();

#if NET8_0_OR_GREATER
    private static readonly ActivitySource s_activitySource = TouchSocketDiagnostics.TracingEnabled
        ? TouchSocketDiagnostics.CreateActivitySource(TouchSocketDiagnostics.MqttName)
        : null;

    private readonly Meter m_meter;
    private readonly UpDownCounter<long> m_activeSessions;
    private readonly UpDownCounter<long> m_activeSubscriptions;
    private readonly Counter<long> m_messagesPublished;
    private readonly Counter<long> m_messagesDelivered;
    private readonly Counter<long> m_messagesDropped;

    internal MqttTelemetry(IMeterFactory meterFactory = null)
    {
        if (!TouchSocketDiagnostics.MetricsEnabled)
        {
            return;
        }

        this.m_meter = TouchSocketDiagnostics.CreateMeter(TouchSocketDiagnostics.MqttName, meterFactory);
        this.m_activeSessions = this.m_meter.CreateUpDownCounter<long>(
            "touchsocket.mqtt.sessions.active", "{session}", "当前活跃 MQTT Broker 会话数");
        this.m_activeSubscriptions = this.m_meter.CreateUpDownCounter<long>(
            "touchsocket.mqtt.subscriptions.active", "{subscription}", "当前活跃 MQTT 主题订阅数");
        this.m_messagesPublished = this.m_meter.CreateCounter<long>(
            "touchsocket.mqtt.messages.published", "{message}", "MQTT Broker 接收发布的累计消息数");
        this.m_messagesDelivered = this.m_meter.CreateCounter<long>(
            "touchsocket.mqtt.messages.delivered", "{message}", "MQTT Broker 投递给订阅者的累计消息数");
        this.m_messagesDropped = this.m_meter.CreateCounter<long>(
            "touchsocket.mqtt.messages.dropped", "{message}", "MQTT Broker 丢弃的累计消息数");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int RecordSessionOpened()
    {
        if (!TouchSocketDiagnostics.MetricsEnabled || this.m_activeSessions == null || !this.m_activeSessions.Enabled)
        {
            return 0;
        }

        this.m_activeSessions.Add(1);
        return 1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordSessionClosed()
    {
        if (!TouchSocketDiagnostics.MetricsEnabled || this.m_activeSessions == null)
        {
            return;
        }

        this.m_activeSessions.Add(-1);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool RecordSubscriptionAdded()
    {
        if (!TouchSocketDiagnostics.MetricsEnabled || this.m_activeSubscriptions == null || !this.m_activeSubscriptions.Enabled)
        {
            return false;
        }

        this.m_activeSubscriptions.Add(1);
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordSubscriptionsRemoved(long count)
    {
        if (count <= 0 || !TouchSocketDiagnostics.MetricsEnabled || this.m_activeSubscriptions == null)
        {
            return;
        }

        this.m_activeSubscriptions.Add(-count);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordBrokerPublished(QosLevel qosLevel, int deliveredCount)
    {
        if (!TouchSocketDiagnostics.MetricsEnabled || this.m_meter == null)
        {
            return;
        }

        var qos = (int)qosLevel;
        if (this.m_messagesPublished != null && this.m_messagesPublished.Enabled)
        {
            this.m_messagesPublished.Add(1, new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.MqttQos, qos));
        }

        if (deliveredCount > 0 && this.m_messagesDelivered != null && this.m_messagesDelivered.Enabled)
        {
            this.m_messagesDelivered.Add(deliveredCount, new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.MqttQos, qos));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordMessageDropped(DiscardReason reason)
    {
        if (!TouchSocketDiagnostics.MetricsEnabled || this.m_messagesDropped == null || !this.m_messagesDropped.Enabled)
        {
            return;
        }

        var reasonText = reason switch
        {
            DiscardReason.QueueFull => "queue_full",
            DiscardReason.Expired => "expired",
            _ => "other"
        };

        this.m_messagesDropped.Add(1, new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.MqttDropReason, reasonText));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Activity StartPublishActivity(MqttPublishMessage message, MqttProtocolVersion version)
    {
        if (!TouchSocketDiagnostics.TracingEnabled || s_activitySource == null || !s_activitySource.HasListeners())
        {
            return null;
        }

        var activity = s_activitySource.StartActivity("MQTT publish", ActivityKind.Producer);
        if (activity != null)
        {
            if (version == MqttProtocolVersion.V500 && message != null && !string.IsNullOrEmpty(activity.Id))
            {
                var hasTraceParent = false;
                var hasTraceState = false;
                var props = message.UserProperties;
                for (var i = 0; i < props.Count; i++)
                {
                    if (props[i].Name == TouchSocketDiagnostics.TraceParentName)
                    {
                        hasTraceParent = true;
                    }
                    else if (props[i].Name == TouchSocketDiagnostics.TraceStateName)
                    {
                        hasTraceState = true;
                    }
                }

                if (!hasTraceParent)
                {
                    message.AddUserProperty(TouchSocketDiagnostics.TraceParentName, activity.Id);
                }

                if (!hasTraceState && !string.IsNullOrEmpty(activity.TraceStateString))
                {
                    message.AddUserProperty(TouchSocketDiagnostics.TraceStateName, activity.TraceStateString);
                }
            }

            if (activity.IsAllDataRequested && message != null)
            {
                activity.SetTag(TouchSocketDiagnostics.TagNames.MqttTopic, message.TopicName);
                activity.SetTag(TouchSocketDiagnostics.TagNames.MqttQos, (int)message.QosLevel);
            }
        }

        return activity;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void CopyTraceContext(MqttPublishMessage source, MqttArrivedMessage target)
    {
        if (!TouchSocketDiagnostics.TracingEnabled || s_activitySource == null || !s_activitySource.HasListeners() || source == null || target == null)
        {
            return;
        }

        var props = source.UserProperties;
        for (var i = 0; i < props.Count; i++)
        {
            if (props[i].Name == TouchSocketDiagnostics.TraceParentName)
            {
                target.TraceParent = props[i].Value;
            }
            else if (props[i].Name == TouchSocketDiagnostics.TraceStateName)
            {
                target.TraceState = props[i].Value;
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Activity StartForwardActivity(MqttArrivedMessage message)
    {
        if (!TouchSocketDiagnostics.TracingEnabled || s_activitySource == null || !s_activitySource.HasListeners())
        {
            return null;
        }

        var hasParent = TouchSocketDiagnostics.TryParseTraceContext(message?.TraceParent, message?.TraceState, out var parentContext);
        var activity = hasParent
            ? s_activitySource.StartActivity("MQTT forward", ActivityKind.Server, parentContext)
            : s_activitySource.StartActivity("MQTT forward", ActivityKind.Server);

        if (activity != null && activity.IsAllDataRequested && message != null)
        {
            activity.SetTag(TouchSocketDiagnostics.TagNames.MqttTopic, message.TopicName);
            activity.SetTag(TouchSocketDiagnostics.TagNames.MqttQos, (int)message.QosLevel);
        }

        return activity;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void CompleteActivity(Activity activity, Exception exception = null)
    {
        if (activity == null)
        {
            return;
        }

        if (exception != null)
        {
            TouchSocketDiagnostics.RecordError(activity, exception);
        }

        activity.Dispose();
    }
#else
    private MqttTelemetry()
    {
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int RecordSessionOpened() => 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordSessionClosed() { }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool RecordSubscriptionAdded() => false;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordSubscriptionsRemoved(long count) { }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordBrokerPublished(QosLevel qosLevel, int deliveredCount) { }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordMessageDropped(DiscardReason reason) { }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal object StartPublishActivity(MqttPublishMessage message, MqttProtocolVersion version) => null;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void CopyTraceContext(MqttPublishMessage source, MqttArrivedMessage target) { }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal object StartForwardActivity(MqttArrivedMessage message) => null;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void CompleteActivity(object activity, Exception exception = null) { }
#endif
}
