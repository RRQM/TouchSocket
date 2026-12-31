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
using System.Security.Authentication;
#if NET8_0_OR_GREATER
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net.Sockets;
#endif

namespace TouchSocket.Sockets;

/// <summary>
/// Sockets、通用传输与 TLS 层的内部可观测性助手。
/// 仅在 .NET 8.0 及以上运行时启用真实 Metrics 与 Tracing，旧目标框架下所有调用静态内联为空操作。
/// </summary>
internal sealed class SocketsTelemetry
{
    internal const string TlsEngineSslStream = "sslstream";
    internal const string TlsEngineTls13 = "tls13";

    internal static readonly SocketsTelemetry Default = new();

#if NET8_0_OR_GREATER
    private static readonly ActivitySource s_activitySource = TouchSocketDiagnostics.TracingEnabled
        ? TouchSocketDiagnostics.CreateActivitySource(TouchSocketDiagnostics.SocketsName)
        : null;

    private readonly Meter m_meter;
    private readonly UpDownCounter<long> m_activeConnections;
    private readonly Counter<long> m_connectionsTotal;
    private readonly Histogram<double> m_connectionDuration;
    private readonly Histogram<double> m_connectDuration;
    private readonly Histogram<double> m_tlsHandshakeDuration;
    private readonly Counter<long> m_bytesReceived;
    private readonly Counter<long> m_bytesSent;
    private readonly Counter<long> m_reconnectsTotal;
    private readonly Counter<long> m_rejectedConnections;

    internal SocketsTelemetry(IMeterFactory meterFactory = null)
    {
        if (!TouchSocketDiagnostics.MetricsEnabled)
        {
            return;
        }

        this.m_meter = TouchSocketDiagnostics.CreateMeter(TouchSocketDiagnostics.SocketsName, meterFactory);
        this.m_activeConnections = this.m_meter.CreateUpDownCounter<long>(
            "touchsocket.connections.active", "{connection}", "当前活跃连接数");
        this.m_connectionsTotal = this.m_meter.CreateCounter<long>(
            "touchsocket.connections.total", "{connection}", "累计已结束连接数");
        this.m_connectionDuration = this.m_meter.CreateHistogram<double>(
            "touchsocket.connection.duration", "s", "连接存活时长");
        this.m_connectDuration = this.m_meter.CreateHistogram<double>(
            "touchsocket.connect.duration", "s", "客户端连接建立耗时");
        this.m_tlsHandshakeDuration = this.m_meter.CreateHistogram<double>(
            "touchsocket.tls.handshake.duration", "s", "TLS 握手耗时");
        this.m_bytesReceived = this.m_meter.CreateCounter<long>(
            "touchsocket.bytes.received", "By", "传输层累计接收字节数");
        this.m_bytesSent = this.m_meter.CreateCounter<long>(
            "touchsocket.bytes.sent", "By", "传输层累计发送字节数");
        this.m_reconnectsTotal = this.m_meter.CreateCounter<long>(
            "touchsocket.reconnects.total", "{attempt}", "客户端重连尝试次数");
        this.m_rejectedConnections = this.m_meter.CreateCounter<long>(
            "touchsocket.server.rejected_connections", "{connection}", "服务端拒绝接入的连接数");
    }

    internal void Dispose()
    {
        this.m_meter?.Dispose();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal byte RecordConnectionOpened(string transport, string role, out long startTimestamp)
    {
        if (!TouchSocketDiagnostics.MetricsEnabled || this.m_meter == null)
        {
            startTimestamp = 0;
            return 0;
        }

        var activeEnabled = this.m_activeConnections.Enabled;
        var durationEnabled = this.m_connectionDuration.Enabled;
        var totalEnabled = this.m_connectionsTotal.Enabled;

        if (!activeEnabled && !durationEnabled && !totalEnabled)
        {
            startTimestamp = 0;
            return 0;
        }

        startTimestamp = durationEnabled ? Stopwatch.GetTimestamp() : 0;
        byte state = 2;
        if (activeEnabled)
        {
            this.m_activeConnections.Add(
                1,
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.NetworkTransport, transport),
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.Role, role));
            state |= 1;
        }

        return state;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordConnectionClosed(byte state, string transport, string role, long startTimestamp, TransportCloseReason reason)
    {
        if (state == 0 || !TouchSocketDiagnostics.MetricsEnabled || this.m_meter == null)
        {
            return;
        }

        if ((state & 1) != 0)
        {
            this.m_activeConnections.Add(
                -1,
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.NetworkTransport, transport),
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.Role, role));
        }

        if (this.m_connectionsTotal.Enabled)
        {
            this.m_connectionsTotal.Add(
                1,
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.NetworkTransport, transport),
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.Role, role),
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.CloseKind, ClassifyCloseKind(reason)));
        }

        if (startTimestamp != 0 && this.m_connectionDuration.Enabled)
        {
            this.m_connectionDuration.Record(
                Stopwatch.GetElapsedTime(startTimestamp).TotalSeconds,
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.NetworkTransport, transport),
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.Role, role));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordBytesReceived(string transport, string role, long bytes)
    {
        if (bytes <= 0 || !TouchSocketDiagnostics.MetricsEnabled || this.m_bytesReceived == null || !this.m_bytesReceived.Enabled)
        {
            return;
        }

        this.m_bytesReceived.Add(
            bytes,
            new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.NetworkTransport, transport),
            new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.Role, role));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordBytesSent(string transport, string role, long bytes)
    {
        if (bytes <= 0 || !TouchSocketDiagnostics.MetricsEnabled || this.m_bytesSent == null || !this.m_bytesSent.Enabled)
        {
            return;
        }

        this.m_bytesSent.Add(
            bytes,
            new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.NetworkTransport, transport),
            new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.Role, role));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordReconnect(string transport, bool succeeded, Exception exception = null)
    {
        if (!TouchSocketDiagnostics.MetricsEnabled || this.m_reconnectsTotal == null || !this.m_reconnectsTotal.Enabled)
        {
            return;
        }

        var outcome = succeeded ? "ok" : "failed";
        if (exception == null)
        {
            this.m_reconnectsTotal.Add(
                1,
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.NetworkTransport, transport),
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.Outcome, outcome));
        }
        else
        {
            this.m_reconnectsTotal.Add(
                1,
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.NetworkTransport, transport),
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.Outcome, outcome),
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.ErrorType, TouchSocketDiagnostics.GetErrorType(exception)));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordConnectionRejected(string reason)
    {
        if (!TouchSocketDiagnostics.MetricsEnabled || this.m_rejectedConnections == null || !this.m_rejectedConnections.Enabled)
        {
            return;
        }

        this.m_rejectedConnections.Add(
            1,
            new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.CloseKind, reason ?? "rejected"));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ConnectScope StartConnect(string transport, string host, int port)
    {
        var metricsEnabled = TouchSocketDiagnostics.MetricsEnabled && this.m_connectDuration != null && this.m_connectDuration.Enabled;
        Activity activity = null;
        if (TouchSocketDiagnostics.TracingEnabled && s_activitySource != null && s_activitySource.HasListeners())
        {
            activity = s_activitySource.StartActivity("touchsocket.connect", ActivityKind.Client);
            if (activity != null && activity.IsAllDataRequested)
            {
                activity.SetTag(TouchSocketDiagnostics.TagNames.NetworkTransport, transport);
                if (!string.IsNullOrEmpty(host))
                {
                    activity.SetTag(TouchSocketDiagnostics.TagNames.NetworkPeerAddress, host);
                }

                if (port > 0)
                {
                    activity.SetTag(TouchSocketDiagnostics.TagNames.NetworkPeerPort, port);
                }
            }
        }

        if (!metricsEnabled && activity == null)
        {
            return default;
        }

        return new ConnectScope(this, transport, metricsEnabled ? Stopwatch.GetTimestamp() : 0, activity);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal TlsHandshakeScope StartTlsHandshake(string role, string engine, string targetHost = null)
    {
        var metricsEnabled = TouchSocketDiagnostics.MetricsEnabled && this.m_tlsHandshakeDuration != null && this.m_tlsHandshakeDuration.Enabled;
        Activity activity = null;
        if (TouchSocketDiagnostics.TracingEnabled && s_activitySource != null && s_activitySource.HasListeners())
        {
            var kind = role == TouchSocketDiagnostics.Roles.Server ? ActivityKind.Server : ActivityKind.Client;
            activity = s_activitySource.StartActivity("touchsocket.tls.handshake", kind);
            if (activity != null && activity.IsAllDataRequested)
            {
                activity.SetTag(TouchSocketDiagnostics.TagNames.Role, role);
                activity.SetTag(TouchSocketDiagnostics.TagNames.TlsEngine, engine);
                if (!string.IsNullOrEmpty(targetHost))
                {
                    activity.SetTag(TouchSocketDiagnostics.TagNames.NetworkPeerAddress, targetHost);
                }
            }
        }

        if (!metricsEnabled && activity == null)
        {
            return default;
        }

        return new TlsHandshakeScope(this, role, engine, metricsEnabled ? Stopwatch.GetTimestamp() : 0, activity);
    }

    private void RecordConnectDuration(string transport, long startTimestamp, Exception exception)
    {
        if (startTimestamp == 0 || this.m_connectDuration == null || !this.m_connectDuration.Enabled)
        {
            return;
        }

        var elapsed = Stopwatch.GetElapsedTime(startTimestamp).TotalSeconds;
        if (exception == null)
        {
            this.m_connectDuration.Record(
                elapsed,
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.NetworkTransport, transport));
        }
        else
        {
            this.m_connectDuration.Record(
                elapsed,
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.NetworkTransport, transport),
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.ErrorType, TouchSocketDiagnostics.GetErrorType(exception)));
        }
    }

    private void RecordTlsHandshakeDuration(string role, string engine, long startTimestamp, SslProtocols protocol, bool resumed, Exception exception)
    {
        if (startTimestamp == 0 || this.m_tlsHandshakeDuration == null || !this.m_tlsHandshakeDuration.Enabled)
        {
            return;
        }

        var elapsed = Stopwatch.GetElapsedTime(startTimestamp).TotalSeconds;
        var tags = new TagList
        {
            { TouchSocketDiagnostics.TagNames.Role, role },
            { TouchSocketDiagnostics.TagNames.TlsEngine, engine }
        };

        if (exception == null)
        {
            tags.Add(TouchSocketDiagnostics.TagNames.TlsProtocolVersion, FormatTlsProtocol(protocol));
            tags.Add(TouchSocketDiagnostics.TagNames.TlsResumed, resumed);
        }
        else
        {
            tags.Add(TouchSocketDiagnostics.TagNames.ErrorType, TouchSocketDiagnostics.GetErrorType(exception));
        }

        this.m_tlsHandshakeDuration.Record(elapsed, tags);
    }

    internal static string FormatTlsProtocol(SslProtocols protocol)
    {
        if ((protocol & SslProtocols.Tls13) != 0)
        {
            return "1.3";
        }

        if ((protocol & SslProtocols.Tls12) != 0)
        {
            return "1.2";
        }

#pragma warning disable SYSLIB0039
        if ((protocol & SslProtocols.Tls11) != 0)
        {
            return "1.1";
        }

        if ((protocol & SslProtocols.Tls) != 0)
        {
            return "1.0";
        }
#pragma warning restore SYSLIB0039

        return "none";
    }

    private static string ClassifyCloseKind(TransportCloseReason reason)
    {
        var ex = reason?.Exception;
        if (ex == null)
        {
            return "normal";
        }

        if (ex is OperationCanceledException)
        {
            return "canceled";
        }

        if (ex is TimeoutException)
        {
            return "timeout";
        }

        if (ex is SocketException se)
        {
            return se.SocketErrorCode switch
            {
                SocketError.ConnectionReset or SocketError.ConnectionAborted or SocketError.Shutdown => "reset",
                SocketError.TimedOut => "timeout",
                _ => "socket_error"
            };
        }

        if (ex is IOException)
        {
            return "io_error";
        }

        return "error";
    }

    internal struct ConnectScope : IDisposable
    {
        private readonly SocketsTelemetry m_telemetry;
        private readonly string m_transport;
        private readonly long m_startTimestamp;
        private Activity m_activity;
        private bool m_completed;

        internal ConnectScope(SocketsTelemetry telemetry, string transport, long startTimestamp, Activity activity)
        {
            this.m_telemetry = telemetry;
            this.m_transport = transport;
            this.m_startTimestamp = startTimestamp;
            this.m_activity = activity;
            this.m_completed = false;
        }

        internal void Complete(TransportConnection connection = null)
        {
            if (this.m_completed)
            {
                return;
            }

            this.m_completed = true;
            this.m_telemetry?.RecordConnectDuration(this.m_transport, this.m_startTimestamp, null);

            if (this.m_activity != null && connection != null && this.m_activity.IsAllDataRequested)
            {
                if (connection.NegotiatedTlsProtocol != SslProtocols.None)
                {
                    this.m_activity.SetTag(TouchSocketDiagnostics.TagNames.TlsProtocolVersion, FormatTlsProtocol(connection.NegotiatedTlsProtocol));
                    this.m_activity.SetTag(TouchSocketDiagnostics.TagNames.TlsResumed, connection.IsSessionResumed);
                }

                if (!string.IsNullOrEmpty(connection.NegotiatedApplicationProtocol))
                {
                    this.m_activity.SetTag(TouchSocketDiagnostics.TagNames.TlsAlpn, connection.NegotiatedApplicationProtocol);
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
            this.m_telemetry?.RecordConnectDuration(this.m_transport, this.m_startTimestamp, exception);
            TouchSocketDiagnostics.RecordError(this.m_activity, exception);
        }

        public void Dispose()
        {
            var activity = this.m_activity;
            this.m_activity = null;
            activity?.Dispose();
        }
    }

    internal struct TlsHandshakeScope : IDisposable
    {
        private readonly SocketsTelemetry m_telemetry;
        private readonly string m_role;
        private readonly string m_engine;
        private readonly long m_startTimestamp;
        private Activity m_activity;
        private bool m_completed;

        internal TlsHandshakeScope(SocketsTelemetry telemetry, string role, string engine, long startTimestamp, Activity activity)
        {
            this.m_telemetry = telemetry;
            this.m_role = role;
            this.m_engine = engine;
            this.m_startTimestamp = startTimestamp;
            this.m_activity = activity;
            this.m_completed = false;
        }

        internal void Complete(SslProtocols protocol, bool resumed, string alpn)
        {
            if (this.m_completed)
            {
                return;
            }

            this.m_completed = true;
            this.m_telemetry?.RecordTlsHandshakeDuration(this.m_role, this.m_engine, this.m_startTimestamp, protocol, resumed, null);

            if (this.m_activity != null && this.m_activity.IsAllDataRequested)
            {
                this.m_activity.SetTag(TouchSocketDiagnostics.TagNames.TlsProtocolVersion, FormatTlsProtocol(protocol));
                this.m_activity.SetTag(TouchSocketDiagnostics.TagNames.TlsResumed, resumed);
                if (!string.IsNullOrEmpty(alpn))
                {
                    this.m_activity.SetTag(TouchSocketDiagnostics.TagNames.TlsAlpn, alpn);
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
            this.m_telemetry?.RecordTlsHandshakeDuration(this.m_role, this.m_engine, this.m_startTimestamp, SslProtocols.None, false, exception);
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
    private SocketsTelemetry()
    {
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Dispose()
    {
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal byte RecordConnectionOpened(string transport, string role, out long startTimestamp)
    {
        startTimestamp = 0;
        return 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordConnectionClosed(byte state, string transport, string role, long startTimestamp, TransportCloseReason reason)
    {
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordBytesReceived(string transport, string role, long bytes)
    {
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordBytesSent(string transport, string role, long bytes)
    {
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordReconnect(string transport, bool succeeded, Exception exception = null)
    {
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordConnectionRejected(string reason)
    {
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ConnectScope StartConnect(string transport, string host, int port) => default;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal TlsHandshakeScope StartTlsHandshake(string role, string engine, string targetHost = null) => default;

    internal struct ConnectScope : IDisposable
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Complete(TransportConnection connection = null) { }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Fail(Exception exception) { }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose() { }
    }

    internal struct TlsHandshakeScope : IDisposable
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Complete(SslProtocols protocol, bool resumed, string alpn) { }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Fail(Exception exception) { }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose() { }
    }
#endif
}
