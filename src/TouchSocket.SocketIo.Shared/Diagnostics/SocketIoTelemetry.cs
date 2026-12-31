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

namespace TouchSocket.SocketIo;

/// <summary>
/// Socket.IO 客户端与服务端内部可观测性助手。
/// 仅在 .NET 8.0 及以上运行时启用真实 Metrics 与 Tracing，旧目标框架下静态内联为空操作。
/// </summary>
internal sealed class SocketIoTelemetry
{
    internal static readonly SocketIoTelemetry Default = new();

#if NET8_0_OR_GREATER
    private static readonly ActivitySource s_activitySource = TouchSocketDiagnostics.TracingEnabled
        ? TouchSocketDiagnostics.CreateActivitySource(TouchSocketDiagnostics.SocketIoName)
        : null;

    private readonly Meter m_meter;
    private readonly Counter<long> m_eventsTotal;
    private readonly Histogram<double> m_ackDuration;

    internal SocketIoTelemetry(IMeterFactory meterFactory = null)
    {
        if (!TouchSocketDiagnostics.MetricsEnabled)
        {
            return;
        }

        this.m_meter = TouchSocketDiagnostics.CreateMeter(TouchSocketDiagnostics.SocketIoName, meterFactory);
        this.m_eventsTotal = this.m_meter.CreateCounter<long>(
            "touchsocket.socketio.events.total", "{event}", "Socket.IO 累计发送事件/ACK 数");
        this.m_ackDuration = this.m_meter.CreateHistogram<double>(
            "touchsocket.socketio.ack.duration", "s", "Socket.IO 带 ACK 事件往返耗时");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal EventScope StartEvent(string role, string packetType, string eventName, bool measureDuration)
    {
        var totalEnabled = TouchSocketDiagnostics.MetricsEnabled && this.m_eventsTotal != null && this.m_eventsTotal.Enabled;
        var durationEnabled = measureDuration && TouchSocketDiagnostics.MetricsEnabled && this.m_ackDuration != null && this.m_ackDuration.Enabled;
        var tracingEnabled = TouchSocketDiagnostics.TracingEnabled && s_activitySource != null && s_activitySource.HasListeners();

        if (!totalEnabled && !durationEnabled && !tracingEnabled)
        {
            return default;
        }

        Activity activity = null;
        if (tracingEnabled)
        {
            var kind = role == TouchSocketDiagnostics.Roles.Server ? ActivityKind.Server : ActivityKind.Client;
            var name = string.IsNullOrEmpty(eventName) ? $"SocketIO {packetType}" : $"SocketIO {eventName}";
            activity = s_activitySource.StartActivity(name, kind);
            if (activity != null && activity.IsAllDataRequested)
            {
                activity.SetTag(TouchSocketDiagnostics.TagNames.Role, role);
                activity.SetTag(TouchSocketDiagnostics.TagNames.SocketIoPacketType, packetType);
                if (!string.IsNullOrEmpty(eventName))
                {
                    activity.SetTag(TouchSocketDiagnostics.TagNames.SocketIoEvent, eventName);
                }
            }
        }

        return new EventScope(this, role, packetType, durationEnabled ? Stopwatch.GetTimestamp() : 0, totalEnabled, activity);
    }

    private void RecordCompleted(string role, string packetType, long startTimestamp, bool countEnabled, Exception exception)
    {
        var outcome = exception == null
            ? "ok"
            : (exception is OperationCanceledException ? "canceled" : (exception is TimeoutException ? "timeout" : "error"));

        var tags = new TagList
        {
            { TouchSocketDiagnostics.TagNames.Role, role },
            { TouchSocketDiagnostics.TagNames.SocketIoPacketType, packetType },
            { TouchSocketDiagnostics.TagNames.Outcome, outcome }
        };

        if (exception != null)
        {
            tags.Add(TouchSocketDiagnostics.TagNames.ErrorType, TouchSocketDiagnostics.GetErrorType(exception));
        }

        if (countEnabled && this.m_eventsTotal != null && this.m_eventsTotal.Enabled)
        {
            this.m_eventsTotal.Add(1, tags);
        }

        if (startTimestamp != 0 && this.m_ackDuration != null && this.m_ackDuration.Enabled)
        {
            this.m_ackDuration.Record(Stopwatch.GetElapsedTime(startTimestamp).TotalSeconds, tags);
        }
    }

    internal struct EventScope : IDisposable
    {
        private readonly SocketIoTelemetry m_telemetry;
        private readonly string m_role;
        private readonly string m_packetType;
        private readonly long m_startTimestamp;
        private readonly bool m_countEnabled;
        private Activity m_activity;
        private bool m_completed;

        internal EventScope(SocketIoTelemetry telemetry, string role, string packetType, long startTimestamp, bool countEnabled, Activity activity)
        {
            this.m_telemetry = telemetry;
            this.m_role = role;
            this.m_packetType = packetType;
            this.m_startTimestamp = startTimestamp;
            this.m_countEnabled = countEnabled;
            this.m_activity = activity;
            this.m_completed = false;
        }

        internal void Complete()
        {
            if (this.m_completed)
            {
                return;
            }

            this.m_completed = true;
            this.m_telemetry?.RecordCompleted(this.m_role, this.m_packetType, this.m_startTimestamp, this.m_countEnabled, null);
        }

        internal void Fail(Exception exception)
        {
            if (this.m_completed)
            {
                return;
            }

            this.m_completed = true;
            this.m_telemetry?.RecordCompleted(this.m_role, this.m_packetType, this.m_startTimestamp, this.m_countEnabled, exception);
            TouchSocketDiagnostics.RecordError(this.m_activity, exception);
        }

        public void Dispose()
        {
            var activity = this.m_activity;
            this.m_activity = null;
            activity?.Dispose();
        }
    }
#else
    private SocketIoTelemetry()
    {
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal EventScope StartEvent(string role, string packetType, string eventName, bool measureDuration) => default;

    internal struct EventScope : IDisposable
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Complete() { }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Fail(Exception exception) { }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose() { }
    }
#endif
}
