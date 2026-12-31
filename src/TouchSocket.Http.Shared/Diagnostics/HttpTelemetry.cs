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

namespace TouchSocket.Http;

/// <summary>
/// HTTP 与 WebSocket 层的内部可观测性助手。
/// 仅在 .NET 8.0 及以上运行时启用真实 Metrics 与 W3C Tracing，旧目标框架下所有调用静态内联为空操作。
/// </summary>
internal sealed class HttpTelemetry
{
    internal static readonly HttpTelemetry Default = new();

#if NET8_0_OR_GREATER
    private static readonly ActivitySource s_activitySource = TouchSocketDiagnostics.TracingEnabled
        ? TouchSocketDiagnostics.CreateActivitySource(TouchSocketDiagnostics.HttpName)
        : null;

    private readonly Meter m_meter;
    private readonly UpDownCounter<long> m_serverActiveRequests;
    private readonly Histogram<double> m_serverRequestDuration;
    private readonly Histogram<double> m_clientRequestDuration;
    private readonly UpDownCounter<long> m_activeWebSockets;

    internal HttpTelemetry(IMeterFactory meterFactory = null)
    {
        if (!TouchSocketDiagnostics.MetricsEnabled)
        {
            return;
        }

        this.m_meter = TouchSocketDiagnostics.CreateMeter(TouchSocketDiagnostics.HttpName, meterFactory);
        this.m_serverActiveRequests = this.m_meter.CreateUpDownCounter<long>(
            "touchsocket.http.server.active_requests", "{request}", "HTTP 服务端当前正在处理的请求数");
        this.m_serverRequestDuration = this.m_meter.CreateHistogram<double>(
            "touchsocket.http.server.request.duration", "s", "HTTP 服务端请求处理耗时");
        this.m_clientRequestDuration = this.m_meter.CreateHistogram<double>(
            "touchsocket.http.client.request.duration", "s", "HTTP 客户端请求耗时");
        this.m_activeWebSockets = this.m_meter.CreateUpDownCounter<long>(
            "touchsocket.websocket.connections.active", "{connection}", "当前活跃 WebSocket 连接数");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int RecordWebSocketOpened(string role)
    {
        if (!TouchSocketDiagnostics.MetricsEnabled || this.m_activeWebSockets == null || !this.m_activeWebSockets.Enabled)
        {
            return 0;
        }

        this.m_activeWebSockets.Add(1, new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.Role, role));
        return 1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordWebSocketClosed(string role)
    {
        if (!TouchSocketDiagnostics.MetricsEnabled || this.m_activeWebSockets == null)
        {
            return;
        }

        this.m_activeWebSockets.Add(-1, new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.Role, role));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ServerRequestScope StartServerRequest(HttpRequest request, string protocolVersion, string sessionId)
    {
        var activeEnabled = TouchSocketDiagnostics.MetricsEnabled && this.m_serverActiveRequests != null && this.m_serverActiveRequests.Enabled;
        var durationEnabled = TouchSocketDiagnostics.MetricsEnabled && this.m_serverRequestDuration != null && this.m_serverRequestDuration.Enabled;
        var tracingEnabled = TouchSocketDiagnostics.TracingEnabled && s_activitySource != null && s_activitySource.HasListeners();

        if (!activeEnabled && !durationEnabled && !tracingEnabled)
        {
            return default;
        }

        var method = NormalizeHttpMethod(request?.Method.ToString());
        if (activeEnabled)
        {
            this.m_serverActiveRequests.Add(
                1,
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.HttpMethod, method),
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.NetworkProtocolVersion, protocolVersion));
        }

        Activity activity = null;
        if (tracingEnabled)
        {
            var traceParent = request?.Headers?.Get(TouchSocketDiagnostics.TraceParentName).First;
            var traceState = request?.Headers?.Get(TouchSocketDiagnostics.TraceStateName).First;
            var hasParent = TouchSocketDiagnostics.TryParseTraceContext(traceParent, traceState, out var parentContext);

            activity = hasParent
                ? s_activitySource.StartActivity($"HTTP {method}", ActivityKind.Server, parentContext)
                : s_activitySource.StartActivity($"HTTP {method}", ActivityKind.Server);

            if (activity != null && activity.IsAllDataRequested)
            {
                activity.SetTag(TouchSocketDiagnostics.TagNames.HttpMethod, method);
                activity.SetTag(TouchSocketDiagnostics.TagNames.NetworkProtocolVersion, protocolVersion);
                if (!string.IsNullOrEmpty(request?.URL))
                {
                    activity.SetTag(TouchSocketDiagnostics.TagNames.UrlPath, request.URL);
                }

                if (!string.IsNullOrEmpty(sessionId))
                {
                    activity.SetTag(TouchSocketDiagnostics.TagNames.SessionId, sessionId);
                }
            }
        }

        return new ServerRequestScope(
            this,
            method,
            protocolVersion,
            activeEnabled,
            durationEnabled ? Stopwatch.GetTimestamp() : 0,
            activity);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ClientRequestScope StartClientRequest(HttpRequest request, string protocolVersion)
    {
        var durationEnabled = TouchSocketDiagnostics.MetricsEnabled && this.m_clientRequestDuration != null && this.m_clientRequestDuration.Enabled;
        var tracingEnabled = TouchSocketDiagnostics.TracingEnabled && s_activitySource != null && s_activitySource.HasListeners();

        if (!durationEnabled && !tracingEnabled)
        {
            return default;
        }

        var method = NormalizeHttpMethod(request?.Method.ToString());
        Activity activity = null;
        if (tracingEnabled)
        {
            activity = s_activitySource.StartActivity($"HTTP {method}", ActivityKind.Client);
            if (activity != null)
            {
                if (request?.Headers != null && !string.IsNullOrEmpty(activity.Id))
                {
                    if (!request.Headers.ContainsKey(TouchSocketDiagnostics.TraceParentName))
                    {
                        request.Headers.Add(TouchSocketDiagnostics.TraceParentName, activity.Id);
                    }

                    if (!string.IsNullOrEmpty(activity.TraceStateString) && !request.Headers.ContainsKey(TouchSocketDiagnostics.TraceStateName))
                    {
                        request.Headers.Add(TouchSocketDiagnostics.TraceStateName, activity.TraceStateString);
                    }
                }

                if (activity.IsAllDataRequested)
                {
                    activity.SetTag(TouchSocketDiagnostics.TagNames.HttpMethod, method);
                    activity.SetTag(TouchSocketDiagnostics.TagNames.NetworkProtocolVersion, protocolVersion);
                    if (!string.IsNullOrEmpty(request?.URL))
                    {
                        activity.SetTag(TouchSocketDiagnostics.TagNames.UrlPath, request.URL);
                    }
                }
            }
        }

        return new ClientRequestScope(
            this,
            method,
            protocolVersion,
            durationEnabled ? Stopwatch.GetTimestamp() : 0,
            activity);
    }

    private void RecordServerCompleted(string method, string protocolVersion, bool activeIncremented, long startTimestamp, int statusCode, Exception exception)
    {
        if (activeIncremented && this.m_serverActiveRequests != null)
        {
            this.m_serverActiveRequests.Add(
                -1,
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.HttpMethod, method),
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.NetworkProtocolVersion, protocolVersion));
        }

        if (startTimestamp != 0 && this.m_serverRequestDuration != null && this.m_serverRequestDuration.Enabled)
        {
            var elapsed = Stopwatch.GetElapsedTime(startTimestamp).TotalSeconds;
            var tags = new TagList
            {
                { TouchSocketDiagnostics.TagNames.HttpMethod, method },
                { TouchSocketDiagnostics.TagNames.NetworkProtocolVersion, protocolVersion }
            };

            if (statusCode > 0)
            {
                tags.Add(TouchSocketDiagnostics.TagNames.HttpStatusCode, statusCode);
            }

            if (exception != null)
            {
                tags.Add(TouchSocketDiagnostics.TagNames.ErrorType, TouchSocketDiagnostics.GetErrorType(exception));
            }
            else if (statusCode >= 500)
            {
                tags.Add(TouchSocketDiagnostics.TagNames.ErrorType, statusCode.ToString());
            }

            this.m_serverRequestDuration.Record(elapsed, tags);
        }
    }

    private void RecordClientCompleted(string method, string protocolVersion, long startTimestamp, int statusCode, Exception exception)
    {
        if (startTimestamp == 0 || this.m_clientRequestDuration == null || !this.m_clientRequestDuration.Enabled)
        {
            return;
        }

        var elapsed = Stopwatch.GetElapsedTime(startTimestamp).TotalSeconds;
        var tags = new TagList
        {
            { TouchSocketDiagnostics.TagNames.HttpMethod, method },
            { TouchSocketDiagnostics.TagNames.NetworkProtocolVersion, protocolVersion }
        };

        if (statusCode > 0)
        {
            tags.Add(TouchSocketDiagnostics.TagNames.HttpStatusCode, statusCode);
        }

        if (exception != null)
        {
            tags.Add(TouchSocketDiagnostics.TagNames.ErrorType, TouchSocketDiagnostics.GetErrorType(exception));
        }
        else if (statusCode >= 400)
        {
            tags.Add(TouchSocketDiagnostics.TagNames.ErrorType, statusCode.ToString());
        }

        this.m_clientRequestDuration.Record(elapsed, tags);
    }

    private static string NormalizeHttpMethod(string method)
    {
        if (string.IsNullOrEmpty(method))
        {
            return "_OTHER";
        }

        return method.ToUpperInvariant() switch
        {
            "GET" => "GET",
            "POST" => "POST",
            "PUT" => "PUT",
            "DELETE" => "DELETE",
            "PATCH" => "PATCH",
            "HEAD" => "HEAD",
            "OPTIONS" => "OPTIONS",
            "CONNECT" => "CONNECT",
            "TRACE" => "TRACE",
            _ => "_OTHER"
        };
    }

    internal struct ServerRequestScope : IDisposable
    {
        private readonly HttpTelemetry m_telemetry;
        private readonly string m_method;
        private readonly string m_protocolVersion;
        private readonly bool m_activeIncremented;
        private readonly long m_startTimestamp;
        private Activity m_activity;
        private bool m_completed;

        internal ServerRequestScope(HttpTelemetry telemetry, string method, string protocolVersion, bool activeIncremented, long startTimestamp, Activity activity)
        {
            this.m_telemetry = telemetry;
            this.m_method = method;
            this.m_protocolVersion = protocolVersion;
            this.m_activeIncremented = activeIncremented;
            this.m_startTimestamp = startTimestamp;
            this.m_activity = activity;
            this.m_completed = false;
        }

        internal void Complete(int statusCode)
        {
            if (this.m_completed)
            {
                return;
            }

            this.m_completed = true;
            this.m_telemetry?.RecordServerCompleted(this.m_method, this.m_protocolVersion, this.m_activeIncremented, this.m_startTimestamp, statusCode, null);

            if (this.m_activity != null)
            {
                if (this.m_activity.IsAllDataRequested && statusCode > 0)
                {
                    this.m_activity.SetTag(TouchSocketDiagnostics.TagNames.HttpStatusCode, statusCode);
                }

                if (statusCode >= 500)
                {
                    TouchSocketDiagnostics.RecordError(this.m_activity, statusCode.ToString());
                }
            }
        }

        internal void Fail(Exception exception, int statusCode = 500)
        {
            if (this.m_completed)
            {
                return;
            }

            this.m_completed = true;
            this.m_telemetry?.RecordServerCompleted(this.m_method, this.m_protocolVersion, this.m_activeIncremented, this.m_startTimestamp, statusCode, exception);
            if (this.m_activity != null && this.m_activity.IsAllDataRequested && statusCode > 0)
            {
                this.m_activity.SetTag(TouchSocketDiagnostics.TagNames.HttpStatusCode, statusCode);
            }
            TouchSocketDiagnostics.RecordError(this.m_activity, exception);
        }

        public void Dispose()
        {
            if (!this.m_completed && this.m_telemetry != null)
            {
                this.m_completed = true;
                this.m_telemetry.RecordServerCompleted(this.m_method, this.m_protocolVersion, this.m_activeIncremented, this.m_startTimestamp, 0, null);
            }

            var activity = this.m_activity;
            this.m_activity = null;
            activity?.Dispose();
        }
    }

    internal struct ClientRequestScope : IDisposable
    {
        private readonly HttpTelemetry m_telemetry;
        private readonly string m_method;
        private readonly string m_protocolVersion;
        private readonly long m_startTimestamp;
        private Activity m_activity;
        private bool m_completed;

        internal ClientRequestScope(HttpTelemetry telemetry, string method, string protocolVersion, long startTimestamp, Activity activity)
        {
            this.m_telemetry = telemetry;
            this.m_method = method;
            this.m_protocolVersion = protocolVersion;
            this.m_startTimestamp = startTimestamp;
            this.m_activity = activity;
            this.m_completed = false;
        }

        internal void Complete(int statusCode)
        {
            if (this.m_completed)
            {
                return;
            }

            this.m_completed = true;
            this.m_telemetry?.RecordClientCompleted(this.m_method, this.m_protocolVersion, this.m_startTimestamp, statusCode, null);

            if (this.m_activity != null)
            {
                if (this.m_activity.IsAllDataRequested && statusCode > 0)
                {
                    this.m_activity.SetTag(TouchSocketDiagnostics.TagNames.HttpStatusCode, statusCode);
                }

                if (statusCode >= 400)
                {
                    TouchSocketDiagnostics.RecordError(this.m_activity, statusCode.ToString());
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
            this.m_telemetry?.RecordClientCompleted(this.m_method, this.m_protocolVersion, this.m_startTimestamp, 0, exception);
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
    private HttpTelemetry()
    {
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int RecordWebSocketOpened(string role) => 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordWebSocketClosed(string role) { }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ServerRequestScope StartServerRequest(HttpRequest request, string protocolVersion, string sessionId) => default;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ClientRequestScope StartClientRequest(HttpRequest request, string protocolVersion) => default;

    internal struct ServerRequestScope : IDisposable
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Complete(int statusCode) { }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Fail(Exception exception, int statusCode = 500) { }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose() { }
    }

    internal struct ClientRequestScope : IDisposable
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Complete(int statusCode) { }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Fail(Exception exception) { }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose() { }
    }
#endif
}
