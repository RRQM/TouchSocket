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
using System.Text.Json;
#if NET8_0_OR_GREATER
using System.Diagnostics;
using System.Diagnostics.Metrics;
#endif

namespace TouchSocket.Mcp;

/// <summary>
/// MCP 客户端与服务端内部可观测性助手。
/// 仅在 .NET 8.0 及以上运行时启用真实 Metrics 与 Tracing，旧目标框架下静态内联为空操作。
/// </summary>
internal sealed class McpTelemetry
{
    internal static readonly McpTelemetry Default = new();

#if NET8_0_OR_GREATER
    private static readonly ActivitySource s_activitySource = TouchSocketDiagnostics.TracingEnabled
        ? TouchSocketDiagnostics.CreateActivitySource(TouchSocketDiagnostics.McpName)
        : null;

    private readonly Meter m_meter;
    private readonly UpDownCounter<long> m_activeRequests;
    private readonly Histogram<double> m_requestDuration;

    internal McpTelemetry(IMeterFactory meterFactory = null)
    {
        if (!TouchSocketDiagnostics.MetricsEnabled)
        {
            return;
        }

        this.m_meter = TouchSocketDiagnostics.CreateMeter(TouchSocketDiagnostics.McpName, meterFactory);
        this.m_activeRequests = this.m_meter.CreateUpDownCounter<long>(
            "touchsocket.mcp.requests.active", "{request}", "当前处理中的 MCP 请求数");
        this.m_requestDuration = this.m_meter.CreateHistogram<double>(
            "touchsocket.mcp.request.duration", "s", "MCP 请求耗时");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal RequestScope StartClientRequest(string method, object paramObj)
    {
        var activeEnabled = TouchSocketDiagnostics.MetricsEnabled && this.m_activeRequests != null && this.m_activeRequests.Enabled;
        var durationEnabled = TouchSocketDiagnostics.MetricsEnabled && this.m_requestDuration != null && this.m_requestDuration.Enabled;
        var tracingEnabled = TouchSocketDiagnostics.TracingEnabled && s_activitySource != null && s_activitySource.HasListeners();

        if (!activeEnabled && !durationEnabled && !tracingEnabled)
        {
            return default;
        }

        var toolName = paramObj is McpCallToolParams toolParams ? toolParams.Name : null;
        if (activeEnabled)
        {
            this.m_activeRequests.Add(1, new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.Role, TouchSocketDiagnostics.Roles.Client));
        }

        Activity activity = null;
        if (tracingEnabled)
        {
            var spanName = string.IsNullOrEmpty(toolName) ? $"MCP {method}" : $"MCP {method} {toolName}";
            activity = s_activitySource.StartActivity(spanName, ActivityKind.Client);
            if (activity != null && activity.IsAllDataRequested)
            {
                activity.SetTag(TouchSocketDiagnostics.TagNames.McpMethod, method);
                if (!string.IsNullOrEmpty(toolName))
                {
                    activity.SetTag(TouchSocketDiagnostics.TagNames.McpToolName, toolName);
                }
            }
        }

        return new RequestScope(this, TouchSocketDiagnostics.Roles.Client, method, toolName, activeEnabled, durationEnabled ? Stopwatch.GetTimestamp() : 0, activity);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal RequestScope StartServerRequest(McpRequest request)
    {
        var activeEnabled = TouchSocketDiagnostics.MetricsEnabled && this.m_activeRequests != null && this.m_activeRequests.Enabled;
        var durationEnabled = TouchSocketDiagnostics.MetricsEnabled && this.m_requestDuration != null && this.m_requestDuration.Enabled;
        var tracingEnabled = TouchSocketDiagnostics.TracingEnabled && s_activitySource != null && s_activitySource.HasListeners();

        if (!activeEnabled && !durationEnabled && !tracingEnabled)
        {
            return default;
        }

        var method = request?.Method ?? "_unknown";
        string toolName = null;
        string traceParent = null;
        string traceState = null;

        if (request?.Params is { ValueKind: JsonValueKind.Object } paramsElement)
        {
            if (method == McpMethods.ToolsCall
                && paramsElement.TryGetProperty("name", out var nameProp)
                && nameProp.ValueKind == JsonValueKind.String)
            {
                toolName = nameProp.GetString();
            }

            if (tracingEnabled
                && paramsElement.TryGetProperty("_meta", out var metaProp)
                && metaProp.ValueKind == JsonValueKind.Object)
            {
                if (metaProp.TryGetProperty(TouchSocketDiagnostics.TraceParentName, out var tpProp)
                    && tpProp.ValueKind == JsonValueKind.String)
                {
                    traceParent = tpProp.GetString();
                }

                if (metaProp.TryGetProperty(TouchSocketDiagnostics.TraceStateName, out var tsProp)
                    && tsProp.ValueKind == JsonValueKind.String)
                {
                    traceState = tsProp.GetString();
                }
            }
        }

        if (activeEnabled)
        {
            this.m_activeRequests.Add(1, new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.Role, TouchSocketDiagnostics.Roles.Server));
        }

        Activity activity = null;
        if (tracingEnabled)
        {
            var spanName = string.IsNullOrEmpty(toolName) ? $"MCP {method}" : $"MCP {method} {toolName}";
            if (TouchSocketDiagnostics.TryParseTraceContext(traceParent, traceState, out var parentContext))
            {
                activity = s_activitySource.StartActivity(spanName, ActivityKind.Server, parentContext);
            }
            else
            {
                activity = s_activitySource.StartActivity(spanName, ActivityKind.Server);
            }

            if (activity != null && activity.IsAllDataRequested)
            {
                activity.SetTag(TouchSocketDiagnostics.TagNames.McpMethod, method);
                if (!string.IsNullOrEmpty(toolName))
                {
                    activity.SetTag(TouchSocketDiagnostics.TagNames.McpToolName, toolName);
                }
            }
        }

        return new RequestScope(this, TouchSocketDiagnostics.Roles.Server, method, toolName, activeEnabled, durationEnabled ? Stopwatch.GetTimestamp() : 0, activity);
    }

    private void RecordCompleted(string role, string method, string toolName, bool activeIncremented, long startTimestamp, Exception exception)
    {
        if (activeIncremented && this.m_activeRequests != null)
        {
            this.m_activeRequests.Add(-1, new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.Role, role));
        }

        if (startTimestamp != 0 && this.m_requestDuration != null && this.m_requestDuration.Enabled)
        {
            var elapsed = Stopwatch.GetElapsedTime(startTimestamp).TotalSeconds;
            var tags = new TagList
            {
                { TouchSocketDiagnostics.TagNames.Role, role },
                { TouchSocketDiagnostics.TagNames.McpMethod, method ?? "_unknown" }
            };

            if (!string.IsNullOrEmpty(toolName))
            {
                tags.Add(TouchSocketDiagnostics.TagNames.McpToolName, toolName);
            }

            if (exception != null)
            {
                tags.Add(TouchSocketDiagnostics.TagNames.ErrorType, TouchSocketDiagnostics.GetErrorType(exception));
            }

            this.m_requestDuration.Record(elapsed, tags);
        }
    }

    internal struct RequestScope : IDisposable
    {
        private readonly McpTelemetry m_telemetry;
        private readonly string m_role;
        private readonly string m_method;
        private readonly string m_toolName;
        private readonly bool m_activeIncremented;
        private readonly long m_startTimestamp;
        private Activity m_activity;
        private bool m_completed;

        internal RequestScope(McpTelemetry telemetry, string role, string method, string toolName, bool activeIncremented, long startTimestamp, Activity activity)
        {
            this.m_telemetry = telemetry;
            this.m_role = role;
            this.m_method = method;
            this.m_toolName = toolName;
            this.m_activeIncremented = activeIncremented;
            this.m_startTimestamp = startTimestamp;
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
            this.m_telemetry?.RecordCompleted(this.m_role, this.m_method, this.m_toolName, this.m_activeIncremented, this.m_startTimestamp, null);
        }

        internal void Fail(Exception exception)
        {
            if (this.m_completed)
            {
                return;
            }

            this.m_completed = true;
            this.m_telemetry?.RecordCompleted(this.m_role, this.m_method, this.m_toolName, this.m_activeIncremented, this.m_startTimestamp, exception);
            TouchSocketDiagnostics.RecordError(this.m_activity, exception);
        }

        public void Dispose()
        {
            if (!this.m_completed && this.m_telemetry != null)
            {
                this.m_completed = true;
                this.m_telemetry.RecordCompleted(this.m_role, this.m_method, this.m_toolName, this.m_activeIncremented, this.m_startTimestamp, null);
            }

            var activity = this.m_activity;
            this.m_activity = null;
            activity?.Dispose();
        }
    }
#else
    private McpTelemetry()
    {
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal RequestScope StartClientRequest(string method, object paramObj) => default;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal RequestScope StartServerRequest(McpRequest request) => default;

    internal struct RequestScope : IDisposable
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
