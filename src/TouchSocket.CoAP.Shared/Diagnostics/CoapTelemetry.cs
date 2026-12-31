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

namespace TouchSocket.CoAP;

/// <summary>
/// CoAP 客户端与服务端内部可观测性助手。
/// 仅在 .NET 8.0 及以上运行时启用真实 Metrics 与 Tracing，旧目标框架下静态内联为空操作。
/// </summary>
internal sealed class CoapTelemetry
{
    internal static readonly CoapTelemetry Default = new();

#if NET8_0_OR_GREATER
    private static readonly ActivitySource s_activitySource = TouchSocketDiagnostics.TracingEnabled
        ? TouchSocketDiagnostics.CreateActivitySource(TouchSocketDiagnostics.CoapName)
        : null;

    private readonly Meter m_meter;
    private readonly Counter<long> m_requestsTotal;
    private readonly Histogram<double> m_requestDuration;

    internal CoapTelemetry(IMeterFactory meterFactory = null)
    {
        if (!TouchSocketDiagnostics.MetricsEnabled)
        {
            return;
        }

        this.m_meter = TouchSocketDiagnostics.CreateMeter(TouchSocketDiagnostics.CoapName, meterFactory);
        this.m_requestsTotal = this.m_meter.CreateCounter<long>(
            "touchsocket.coap.requests.total", "{request}", "CoAP 累计请求数");
        this.m_requestDuration = this.m_meter.CreateHistogram<double>(
            "touchsocket.coap.request.duration", "s", "CoAP 请求耗时");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal RequestScope StartRequest(CoAPRequest request, string role)
    {
        var totalEnabled = TouchSocketDiagnostics.MetricsEnabled && this.m_requestsTotal != null && this.m_requestsTotal.Enabled;
        var durationEnabled = TouchSocketDiagnostics.MetricsEnabled && this.m_requestDuration != null && this.m_requestDuration.Enabled;
        var tracingEnabled = TouchSocketDiagnostics.TracingEnabled && s_activitySource != null && s_activitySource.HasListeners();

        if (!totalEnabled && !durationEnabled && !tracingEnabled)
        {
            return default;
        }

        var method = FormatMethod(request?.Method ?? default);
        Activity activity = null;
        if (tracingEnabled)
        {
            var kind = role == TouchSocketDiagnostics.Roles.Server ? ActivityKind.Server : ActivityKind.Client;
            activity = s_activitySource.StartActivity($"CoAP {method}", kind);
            if (activity != null && activity.IsAllDataRequested)
            {
                activity.SetTag(TouchSocketDiagnostics.TagNames.CoapMethod, method);
                activity.SetTag(TouchSocketDiagnostics.TagNames.Role, role);
            }
        }

        return new RequestScope(this, method, role, durationEnabled ? Stopwatch.GetTimestamp() : 0, totalEnabled, activity);
    }

    private static string FormatMethod(CoAPMethod method)
    {
        return method switch
        {
            CoAPMethod.GET => "GET",
            CoAPMethod.POST => "POST",
            CoAPMethod.PUT => "PUT",
            CoAPMethod.DELETE => "DELETE",
            _ => "OTHER"
        };
    }

    private static string FormatResponseCode(CoAPResponseCode code)
    {
        var raw = (byte)code;
        var cls = raw >> 5;
        var detail = raw & 0x1F;
        return $"{cls}.{detail:D2}";
    }

    private void RecordCompleted(string method, string role, long startTimestamp, bool countEnabled, CoAPResponseCode? responseCode, Exception exception)
    {
        var outcome = exception == null
            ? (responseCode.HasValue && ((byte)responseCode.Value >> 5) >= 4 ? "protocol_error" : "ok")
            : (exception is OperationCanceledException ? "canceled" : (exception is TimeoutException ? "timeout" : "error"));

        var tags = new TagList
        {
            { TouchSocketDiagnostics.TagNames.CoapMethod, method },
            { TouchSocketDiagnostics.TagNames.Role, role },
            { TouchSocketDiagnostics.TagNames.Outcome, outcome }
        };

        if (responseCode.HasValue)
        {
            tags.Add(TouchSocketDiagnostics.TagNames.CoapStatusCode, FormatResponseCode(responseCode.Value));
        }

        if (exception != null)
        {
            tags.Add(TouchSocketDiagnostics.TagNames.ErrorType, TouchSocketDiagnostics.GetErrorType(exception));
        }

        if (countEnabled && this.m_requestsTotal != null && this.m_requestsTotal.Enabled)
        {
            this.m_requestsTotal.Add(1, tags);
        }

        if (startTimestamp != 0 && this.m_requestDuration != null && this.m_requestDuration.Enabled)
        {
            this.m_requestDuration.Record(Stopwatch.GetElapsedTime(startTimestamp).TotalSeconds, tags);
        }
    }

    internal struct RequestScope : IDisposable
    {
        private readonly CoapTelemetry m_telemetry;
        private readonly string m_method;
        private readonly string m_role;
        private readonly long m_startTimestamp;
        private readonly bool m_countEnabled;
        private Activity m_activity;
        private bool m_completed;

        internal RequestScope(CoapTelemetry telemetry, string method, string role, long startTimestamp, bool countEnabled, Activity activity)
        {
            this.m_telemetry = telemetry;
            this.m_method = method;
            this.m_role = role;
            this.m_startTimestamp = startTimestamp;
            this.m_countEnabled = countEnabled;
            this.m_activity = activity;
            this.m_completed = false;
        }

        internal void Complete(CoAPResponseCode? responseCode = null)
        {
            if (this.m_completed)
            {
                return;
            }

            this.m_completed = true;
            this.m_telemetry?.RecordCompleted(this.m_method, this.m_role, this.m_startTimestamp, this.m_countEnabled, responseCode, null);
            if (this.m_activity != null && responseCode.HasValue)
            {
                var codeStr = FormatResponseCode(responseCode.Value);
                if (this.m_activity.IsAllDataRequested)
                {
                    this.m_activity.SetTag(TouchSocketDiagnostics.TagNames.CoapStatusCode, codeStr);
                }

                if (((byte)responseCode.Value >> 5) >= 4)
                {
                    TouchSocketDiagnostics.RecordError(this.m_activity, codeStr);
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
            this.m_telemetry?.RecordCompleted(this.m_method, this.m_role, this.m_startTimestamp, this.m_countEnabled, null, exception);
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
    private CoapTelemetry()
    {
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal RequestScope StartRequest(CoAPRequest request, string role) => default;

    internal struct RequestScope : IDisposable
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Complete(CoAPResponseCode? responseCode = null) { }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Fail(Exception exception) { }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose() { }
    }
#endif
}
