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
using TouchSocket.Rpc;
#if NET8_0_OR_GREATER
using System.Diagnostics;
using System.Diagnostics.Metrics;
#endif

namespace TouchSocket.Mqtt.Rpc;

/// <summary>
/// MqttRpc 客户端与服务端内部可观测性助手。
/// 仅在 .NET 8.0 及以上运行时启用真实 Metrics 与 Tracing，旧目标框架下静态内联为空操作。
/// </summary>
internal sealed class MqttRpcTelemetry
{
    internal static readonly MqttRpcTelemetry Default = new();

#if NET8_0_OR_GREATER
    private static readonly ActivitySource s_activitySource = TouchSocketDiagnostics.TracingEnabled
        ? TouchSocketDiagnostics.CreateActivitySource(TouchSocketDiagnostics.RpcName)
        : null;

    private readonly Meter m_meter;
    private readonly Counter<long> m_callsTotal;
    private readonly Histogram<double> m_callDuration;

    internal MqttRpcTelemetry(IMeterFactory meterFactory = null)
    {
        if (!TouchSocketDiagnostics.MetricsEnabled)
        {
            return;
        }

        this.m_meter = TouchSocketDiagnostics.CreateMeter(TouchSocketDiagnostics.RpcName, meterFactory);
        this.m_callsTotal = this.m_meter.CreateCounter<long>(
            "touchsocket.mqttrpc.calls.total", "{call}", "MqttRpc 累计调用次数");
        this.m_callDuration = this.m_meter.CreateHistogram<double>(
            "touchsocket.mqttrpc.call.duration", "s", "MqttRpc 调用耗时");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal CallScope StartCall(string role, string methodName, bool registeredMethod = true)
    {
        var totalEnabled = TouchSocketDiagnostics.MetricsEnabled && this.m_callsTotal != null && this.m_callsTotal.Enabled;
        var durationEnabled = TouchSocketDiagnostics.MetricsEnabled && this.m_callDuration != null && this.m_callDuration.Enabled;
        var tracingEnabled = TouchSocketDiagnostics.TracingEnabled && s_activitySource != null && s_activitySource.HasListeners();

        if (!totalEnabled && !durationEnabled && !tracingEnabled)
        {
            return default;
        }

        var safeMetricMethod = registeredMethod && !string.IsNullOrEmpty(methodName) ? methodName : "unmapped";
        Activity activity = null;
        if (tracingEnabled)
        {
            var kind = role == TouchSocketDiagnostics.Roles.Server ? ActivityKind.Server : ActivityKind.Client;
            activity = s_activitySource.StartActivity($"MQTT-RPC {methodName ?? "unknown"}", kind);
            if (activity != null && activity.IsAllDataRequested)
            {
                activity.SetTag(TouchSocketDiagnostics.TagNames.RpcSystem, "mqttrpc");
                activity.SetTag(TouchSocketDiagnostics.TagNames.RpcMethod, methodName ?? "unknown");
                activity.SetTag(TouchSocketDiagnostics.TagNames.Role, role);
            }
        }

        return new CallScope(this, role, safeMetricMethod, durationEnabled ? Stopwatch.GetTimestamp() : 0, totalEnabled, activity);
    }

    private void RecordCompleted(string role, string methodName, long startTimestamp, bool countEnabled, string status, Exception exception)
    {
        var tags = new TagList
        {
            { TouchSocketDiagnostics.TagNames.RpcSystem, "mqttrpc" },
            { TouchSocketDiagnostics.TagNames.Role, role },
            { TouchSocketDiagnostics.TagNames.RpcMethod, methodName },
            { TouchSocketDiagnostics.TagNames.RpcStatus, status }
        };

        if (exception != null)
        {
            tags.Add(TouchSocketDiagnostics.TagNames.ErrorType, TouchSocketDiagnostics.GetErrorType(exception));
        }

        if (countEnabled && this.m_callsTotal != null && this.m_callsTotal.Enabled)
        {
            this.m_callsTotal.Add(1, tags);
        }

        if (startTimestamp != 0 && this.m_callDuration != null && this.m_callDuration.Enabled)
        {
            this.m_callDuration.Record(Stopwatch.GetElapsedTime(startTimestamp).TotalSeconds, tags);
        }
    }

    internal struct CallScope : IDisposable
    {
        private readonly MqttRpcTelemetry m_telemetry;
        private readonly string m_role;
        private readonly string m_methodName;
        private readonly long m_startTimestamp;
        private readonly bool m_countEnabled;
        private Activity m_activity;
        private bool m_completed;

        internal CallScope(MqttRpcTelemetry telemetry, string role, string methodName, long startTimestamp, bool countEnabled, Activity activity)
        {
            this.m_telemetry = telemetry;
            this.m_role = role;
            this.m_methodName = methodName;
            this.m_startTimestamp = startTimestamp;
            this.m_countEnabled = countEnabled;
            this.m_activity = activity;
            this.m_completed = false;
        }

        internal void Complete(InvokeStatus status = InvokeStatus.Success, Exception exception = null)
        {
            if (this.m_completed)
            {
                return;
            }

            this.m_completed = true;
            var statusStr = status == InvokeStatus.Success ? "ok" : status.ToString().ToLowerInvariant();
            this.m_telemetry?.RecordCompleted(this.m_role, this.m_methodName, this.m_startTimestamp, this.m_countEnabled, statusStr, exception);
            if (exception != null)
            {
                TouchSocketDiagnostics.RecordError(this.m_activity, exception);
            }
            else if (status != InvokeStatus.Success)
            {
                TouchSocketDiagnostics.RecordError(this.m_activity, statusStr);
            }
        }

        internal void Fail(Exception exception)
        {
            if (this.m_completed)
            {
                return;
            }

            this.m_completed = true;
            this.m_telemetry?.RecordCompleted(this.m_role, this.m_methodName, this.m_startTimestamp, this.m_countEnabled, "error", exception);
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
    private MqttRpcTelemetry()
    {
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal CallScope StartCall(string role, string methodName, bool registeredMethod = true) => default;

    internal struct CallScope : IDisposable
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Complete(InvokeStatus status = InvokeStatus.Success, Exception exception = null) { }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Fail(Exception exception) { }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose() { }
    }
#endif
}
