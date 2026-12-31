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

namespace TouchSocket.Semi;

/// <summary>
/// SEMI HSMS/SECS-II 内部可观测性助手。
/// 仅在 .NET 8.0 及以上运行时启用真实 Metrics 与 Tracing，旧目标框架下静态内联为空操作。
/// </summary>
internal sealed class SemiTelemetry
{
    internal static readonly SemiTelemetry Default = new();

#if NET8_0_OR_GREATER
    private static readonly ActivitySource s_activitySource = TouchSocketDiagnostics.TracingEnabled
        ? TouchSocketDiagnostics.CreateActivitySource(TouchSocketDiagnostics.IndustrialName)
        : null;

    private readonly Meter m_meter;
    private readonly Counter<long> m_messagesTotal;
    private readonly Histogram<double> m_requestDuration;

    internal SemiTelemetry(IMeterFactory meterFactory = null)
    {
        if (!TouchSocketDiagnostics.MetricsEnabled)
        {
            return;
        }

        this.m_meter = TouchSocketDiagnostics.CreateMeter(TouchSocketDiagnostics.IndustrialName, meterFactory);
        this.m_messagesTotal = this.m_meter.CreateCounter<long>(
            "touchsocket.semi.messages.total", "{message}", "SEMI HSMS 累计处理消息数");
        this.m_requestDuration = this.m_meter.CreateHistogram<double>(
            "touchsocket.semi.request.duration", "s", "SEMI HSMS 请求耗时");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal MessageScope StartMessage(HsmsMessage message, string role)
    {
        var totalEnabled = TouchSocketDiagnostics.MetricsEnabled && this.m_messagesTotal != null && this.m_messagesTotal.Enabled;
        var durationEnabled = TouchSocketDiagnostics.MetricsEnabled && this.m_requestDuration != null && this.m_requestDuration.Enabled;
        var tracingEnabled = TouchSocketDiagnostics.TracingEnabled && s_activitySource != null && s_activitySource.HasListeners();

        if (!totalEnabled && !durationEnabled && !tracingEnabled)
        {
            return default;
        }

        var operation = FormatMetricOperation(message);
        Activity activity = null;
        if (tracingEnabled)
        {
            var kind = role == TouchSocketDiagnostics.Roles.Server ? ActivityKind.Server : ActivityKind.Client;
            var spanOp = FormatSpanOperation(message);
            activity = s_activitySource.StartActivity($"HSMS {spanOp}", kind);
            if (activity != null && activity.IsAllDataRequested)
            {
                activity.SetTag(TouchSocketDiagnostics.TagNames.IndustrialProtocol, "hsms");
                activity.SetTag(TouchSocketDiagnostics.TagNames.IndustrialOperation, spanOp);
                activity.SetTag(TouchSocketDiagnostics.TagNames.Role, role);
            }
        }

        return new MessageScope(this, operation, role, durationEnabled ? Stopwatch.GetTimestamp() : 0, totalEnabled, activity);
    }

    private static string FormatMetricOperation(HsmsMessage message)
    {
        if (message == null)
        {
            return "other";
        }

        return message.MessageType switch
        {
            HsmsMessageType.DataMessage => message.ReplyExpected ? "data_request" : "data_notify",
            HsmsMessageType.SelectRequest => "select",
            HsmsMessageType.SelectResponse => "select",
            HsmsMessageType.DeselectRequest => "deselect",
            HsmsMessageType.DeselectResponse => "deselect",
            HsmsMessageType.LinkTestRequest => "linktest",
            HsmsMessageType.LinkTestResponse => "linktest",
            HsmsMessageType.RejectRequest => "reject",
            HsmsMessageType.SeparateRequest => "separate",
            _ => "other"
        };
    }

    private static string FormatSpanOperation(HsmsMessage message)
    {
        if (message == null)
        {
            return "other";
        }

        if (message.MessageType == HsmsMessageType.DataMessage)
        {
            return $"S{message.S}F{message.F}";
        }

        return FormatMetricOperation(message);
    }

    private void RecordCompleted(string operation, string role, long startTimestamp, bool countEnabled, Exception exception)
    {
        var outcome = exception == null
            ? "ok"
            : (exception is TimeoutException ? "timeout" : "error");

        var tags = new TagList
        {
            { TouchSocketDiagnostics.TagNames.IndustrialProtocol, "hsms" },
            { TouchSocketDiagnostics.TagNames.IndustrialOperation, operation },
            { TouchSocketDiagnostics.TagNames.Role, role },
            { TouchSocketDiagnostics.TagNames.Outcome, outcome }
        };

        if (exception != null)
        {
            tags.Add(TouchSocketDiagnostics.TagNames.ErrorType, TouchSocketDiagnostics.GetErrorType(exception));
        }

        if (countEnabled && this.m_messagesTotal != null && this.m_messagesTotal.Enabled)
        {
            this.m_messagesTotal.Add(1, tags);
        }

        if (startTimestamp != 0 && this.m_requestDuration != null && this.m_requestDuration.Enabled)
        {
            this.m_requestDuration.Record(Stopwatch.GetElapsedTime(startTimestamp).TotalSeconds, tags);
        }
    }

    internal struct MessageScope : IDisposable
    {
        private readonly SemiTelemetry m_telemetry;
        private readonly string m_operation;
        private readonly string m_role;
        private readonly long m_startTimestamp;
        private readonly bool m_countEnabled;
        private Activity m_activity;
        private bool m_completed;

        internal MessageScope(SemiTelemetry telemetry, string operation, string role, long startTimestamp, bool countEnabled, Activity activity)
        {
            this.m_telemetry = telemetry;
            this.m_operation = operation;
            this.m_role = role;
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
            this.m_telemetry?.RecordCompleted(this.m_operation, this.m_role, this.m_startTimestamp, this.m_countEnabled, null);
        }

        internal void Fail(Exception exception)
        {
            if (this.m_completed)
            {
                return;
            }

            this.m_completed = true;
            this.m_telemetry?.RecordCompleted(this.m_operation, this.m_role, this.m_startTimestamp, this.m_countEnabled, exception);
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
    private SemiTelemetry()
    {
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal MessageScope StartMessage(HsmsMessage message, string role) => default;

    internal struct MessageScope : IDisposable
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
