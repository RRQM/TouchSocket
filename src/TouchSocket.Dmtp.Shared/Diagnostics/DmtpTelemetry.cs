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
using TouchSocket.Rpc;

namespace TouchSocket.Dmtp;

/// <summary>
/// DMTP 会话与 DMTP RPC 层的内部可观测性助手。
/// 仅在 .NET 8.0 及以上运行时启用真实 Metrics 与 W3C Tracing，旧目标框架下静态内联为空操作。
/// </summary>
internal sealed class DmtpTelemetry
{
    internal static readonly DmtpTelemetry Default = new();

#if NET8_0_OR_GREATER
    private static readonly ActivitySource s_activitySource = TouchSocketDiagnostics.TracingEnabled
        ? TouchSocketDiagnostics.CreateActivitySource(TouchSocketDiagnostics.DmtpName)
        : null;

    private readonly Meter m_meter;
    private readonly UpDownCounter<long> m_activeSessions;
    private readonly UpDownCounter<long> m_activeRpcCalls;
    private readonly Histogram<double> m_rpcDuration;

    internal DmtpTelemetry(IMeterFactory meterFactory = null)
    {
        if (!TouchSocketDiagnostics.MetricsEnabled)
        {
            return;
        }

        this.m_meter = TouchSocketDiagnostics.CreateMeter(TouchSocketDiagnostics.DmtpName, meterFactory);
        this.m_activeSessions = this.m_meter.CreateUpDownCounter<long>(
            "touchsocket.dmtp.sessions.active", "{session}", "当前活跃 DMTP 会话数");
        this.m_activeRpcCalls = this.m_meter.CreateUpDownCounter<long>(
            "touchsocket.dmtp.rpc.active", "{call}", "当前执行中的 DMTP RPC 调用数");
        this.m_rpcDuration = this.m_meter.CreateHistogram<double>(
            "touchsocket.dmtp.rpc.duration", "s", "DMTP RPC 调用耗时");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int RecordSessionOpened(string role)
    {
        if (!TouchSocketDiagnostics.MetricsEnabled || this.m_activeSessions == null || !this.m_activeSessions.Enabled)
        {
            return 0;
        }

        this.m_activeSessions.Add(1, new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.Role, role));
        return 1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordSessionClosed(string role)
    {
        if (!TouchSocketDiagnostics.MetricsEnabled || this.m_activeSessions == null)
        {
            return;
        }

        this.m_activeSessions.Add(-1, new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.Role, role));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal RpcScope StartRpcClient(string invokeKey, string targetId, ref Metadata metadata)
    {
        var activeEnabled = TouchSocketDiagnostics.MetricsEnabled && this.m_activeRpcCalls != null && this.m_activeRpcCalls.Enabled;
        var durationEnabled = TouchSocketDiagnostics.MetricsEnabled && this.m_rpcDuration != null && this.m_rpcDuration.Enabled;
        var tracingEnabled = TouchSocketDiagnostics.TracingEnabled && s_activitySource != null && s_activitySource.HasListeners();

        if (!activeEnabled && !durationEnabled && !tracingEnabled)
        {
            return default;
        }

        if (activeEnabled)
        {
            this.m_activeRpcCalls.Add(1, new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.Role, TouchSocketDiagnostics.Roles.Client));
        }

        Activity activity = null;
        if (tracingEnabled)
        {
            activity = s_activitySource.StartActivity($"DMTP {invokeKey}", ActivityKind.Client);
            if (activity != null)
            {
                if (!string.IsNullOrEmpty(activity.Id))
                {
                    // 克隆 Metadata 避免污染调用方持有的 DmtpInvokeOption.Metadata 实例。
                    var cloned = CloneMetadata(metadata);
                    if (string.IsNullOrEmpty(cloned[TouchSocketDiagnostics.TraceParentName]))
                    {
                        cloned[TouchSocketDiagnostics.TraceParentName] = activity.Id;
                    }

                    if (!string.IsNullOrEmpty(activity.TraceStateString) && string.IsNullOrEmpty(cloned[TouchSocketDiagnostics.TraceStateName]))
                    {
                        cloned[TouchSocketDiagnostics.TraceStateName] = activity.TraceStateString;
                    }

                    metadata = cloned;
                }

                if (activity.IsAllDataRequested)
                {
                    activity.SetTag(TouchSocketDiagnostics.TagNames.RpcSystem, "dmtp");
                    activity.SetTag(TouchSocketDiagnostics.TagNames.RpcMethod, invokeKey);
                    if (!string.IsNullOrEmpty(targetId))
                    {
                        activity.SetTag(TouchSocketDiagnostics.TagNames.SessionId, targetId);
                    }
                }
            }
        }

        return new RpcScope(this, TouchSocketDiagnostics.Roles.Client, invokeKey, activeEnabled, durationEnabled ? Stopwatch.GetTimestamp() : 0, activity);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal RpcScope StartRpcServer(string invokeKey, Metadata metadata, string sessionId)
    {
        var activeEnabled = TouchSocketDiagnostics.MetricsEnabled && this.m_activeRpcCalls != null && this.m_activeRpcCalls.Enabled;
        var durationEnabled = TouchSocketDiagnostics.MetricsEnabled && this.m_rpcDuration != null && this.m_rpcDuration.Enabled;
        var tracingEnabled = TouchSocketDiagnostics.TracingEnabled && s_activitySource != null && s_activitySource.HasListeners();

        if (!activeEnabled && !durationEnabled && !tracingEnabled)
        {
            return default;
        }

        if (activeEnabled)
        {
            this.m_activeRpcCalls.Add(1, new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.Role, TouchSocketDiagnostics.Roles.Server));
        }

        Activity activity = null;
        if (tracingEnabled)
        {
            var traceParent = metadata?[TouchSocketDiagnostics.TraceParentName];
            var traceState = metadata?[TouchSocketDiagnostics.TraceStateName];
            var hasParent = TouchSocketDiagnostics.TryParseTraceContext(traceParent, traceState, out var parentContext);

            activity = hasParent
                ? s_activitySource.StartActivity($"DMTP {invokeKey}", ActivityKind.Server, parentContext)
                : s_activitySource.StartActivity($"DMTP {invokeKey}", ActivityKind.Server);

            if (activity != null && activity.IsAllDataRequested)
            {
                activity.SetTag(TouchSocketDiagnostics.TagNames.RpcSystem, "dmtp");
                activity.SetTag(TouchSocketDiagnostics.TagNames.RpcMethod, invokeKey);
                if (!string.IsNullOrEmpty(sessionId))
                {
                    activity.SetTag(TouchSocketDiagnostics.TagNames.SessionId, sessionId);
                }
            }
        }

        return new RpcScope(this, TouchSocketDiagnostics.Roles.Server, invokeKey, activeEnabled, durationEnabled ? Stopwatch.GetTimestamp() : 0, activity);
    }

    private static Metadata CloneMetadata(Metadata source)
    {
        var copy = new Metadata();
        if (source != null)
        {
            foreach (var item in source)
            {
                copy[item.Key] = item.Value;
            }
        }

        return copy;
    }

    private void RecordRpcCompleted(string role, string method, bool activeIncremented, long startTimestamp, string status, Exception exception)
    {
        if (activeIncremented && this.m_activeRpcCalls != null)
        {
            this.m_activeRpcCalls.Add(-1, new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.Role, role));
        }

        if (startTimestamp != 0 && this.m_rpcDuration != null && this.m_rpcDuration.Enabled)
        {
            var elapsed = Stopwatch.GetElapsedTime(startTimestamp).TotalSeconds;
            var tags = new TagList
            {
                { TouchSocketDiagnostics.TagNames.Role, role },
                { TouchSocketDiagnostics.TagNames.RpcMethod, method ?? "_unknown" },
                { TouchSocketDiagnostics.TagNames.RpcStatus, status ?? "ok" }
            };

            if (exception != null)
            {
                tags.Add(TouchSocketDiagnostics.TagNames.ErrorType, TouchSocketDiagnostics.GetErrorType(exception));
            }

            this.m_rpcDuration.Record(elapsed, tags);
        }
    }

    internal struct RpcScope : IDisposable
    {
        private readonly DmtpTelemetry m_telemetry;
        private readonly string m_role;
        private readonly string m_method;
        private readonly bool m_activeIncremented;
        private readonly long m_startTimestamp;
        private Activity m_activity;
        private bool m_completed;

        internal RpcScope(DmtpTelemetry telemetry, string role, string method, bool activeIncremented, long startTimestamp, Activity activity)
        {
            this.m_telemetry = telemetry;
            this.m_role = role;
            this.m_method = method;
            this.m_activeIncremented = activeIncremented;
            this.m_startTimestamp = startTimestamp;
            this.m_activity = activity;
            this.m_completed = false;
        }

        internal void Complete(InvokeStatus status = InvokeStatus.Success)
        {
            if (this.m_completed)
            {
                return;
            }

            this.m_completed = true;
            var statusText = status switch
            {
                InvokeStatus.Success => "ok",
                InvokeStatus.UnFound => "unfound",
                InvokeStatus.UnEnable => "disabled",
                InvokeStatus.InvocationException => "invocation_error",
                InvokeStatus.Exception => "error",
                _ => "other"
            };

            this.m_telemetry?.RecordRpcCompleted(this.m_role, this.m_method, this.m_activeIncremented, this.m_startTimestamp, statusText, null);
            if (this.m_activity != null)
            {
                if (this.m_activity.IsAllDataRequested)
                {
                    this.m_activity.SetTag(TouchSocketDiagnostics.TagNames.RpcStatus, statusText);
                }

                if (status != InvokeStatus.Success)
                {
                    TouchSocketDiagnostics.RecordError(this.m_activity, statusText);
                }
            }
        }

        internal void Fail(Exception exception)
        {
            if (this.m_completed)
            {
                return;
            }

            this.m_completed = true;
            this.m_telemetry?.RecordRpcCompleted(this.m_role, this.m_method, this.m_activeIncremented, this.m_startTimestamp, "error", exception);
            TouchSocketDiagnostics.RecordError(this.m_activity, exception);
        }

        public void Dispose()
        {
            if (!this.m_completed && this.m_telemetry != null)
            {
                this.m_completed = true;
                this.m_telemetry.RecordRpcCompleted(this.m_role, this.m_method, this.m_activeIncremented, this.m_startTimestamp, "ok", null);
            }

            var activity = this.m_activity;
            this.m_activity = null;
            activity?.Dispose();
        }
    }
#else
    private DmtpTelemetry()
    {
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int RecordSessionOpened(string role) => 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordSessionClosed(string role) { }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal RpcScope StartRpcClient(string invokeKey, string targetId, ref Metadata metadata) => default;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal RpcScope StartRpcServer(string invokeKey, Metadata metadata, string sessionId) => default;

    internal struct RpcScope : IDisposable
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Complete(InvokeStatus status = InvokeStatus.Success) { }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Fail(Exception exception) { }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose() { }
    }
#endif
}
