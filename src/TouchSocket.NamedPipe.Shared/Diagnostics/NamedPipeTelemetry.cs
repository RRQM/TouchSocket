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

namespace TouchSocket.NamedPipe;

/// <summary>
/// 传统命名管道内部可观测性助手。
/// 仅在 .NET 8.0 及以上运行时启用真实 Metrics，旧目标框架下静态内联为空操作。
/// </summary>
internal sealed class NamedPipeTelemetry
{
    internal static readonly NamedPipeTelemetry Default = new();

#if NET8_0_OR_GREATER
    private readonly Meter m_meter;
    private readonly UpDownCounter<long> m_activeConnections;
    private readonly Counter<long> m_connectionsTotal;
    private readonly Histogram<double> m_connectionDuration;
    private readonly Counter<long> m_bytesReceived;
    private readonly Counter<long> m_bytesSent;

    internal NamedPipeTelemetry(IMeterFactory meterFactory = null)
    {
        if (!TouchSocketDiagnostics.MetricsEnabled)
        {
            return;
        }

        this.m_meter = TouchSocketDiagnostics.CreateMeter(TouchSocketDiagnostics.SocketsName, meterFactory);
        this.m_activeConnections = this.m_meter.CreateUpDownCounter<long>(
            "touchsocket.namedpipe.connections.active", "{connection}", "当前活跃传统命名管道连接数");
        this.m_connectionsTotal = this.m_meter.CreateCounter<long>(
            "touchsocket.namedpipe.connections.total", "{connection}", "累计已结束传统命名管道连接数");
        this.m_connectionDuration = this.m_meter.CreateHistogram<double>(
            "touchsocket.namedpipe.connection.duration", "s", "传统命名管道连接存活时长");
        this.m_bytesReceived = this.m_meter.CreateCounter<long>(
            "touchsocket.namedpipe.bytes.received", "By", "传统命名管道累计接收字节数");
        this.m_bytesSent = this.m_meter.CreateCounter<long>(
            "touchsocket.namedpipe.bytes.sent", "By", "传统命名管道累计发送字节数");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal byte RecordOpened(string role, out long startTimestamp)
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
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.NetworkTransport, TouchSocketDiagnostics.Transports.NamedPipe),
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.Role, role));
            state |= 1;
        }

        return state;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordClosed(byte state, string role, long startTimestamp, Exception exception)
    {
        if (state == 0 || !TouchSocketDiagnostics.MetricsEnabled || this.m_meter == null)
        {
            return;
        }

        if ((state & 1) != 0)
        {
            this.m_activeConnections.Add(
                -1,
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.NetworkTransport, TouchSocketDiagnostics.Transports.NamedPipe),
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.Role, role));
        }

        if (this.m_connectionsTotal.Enabled)
        {
            this.m_connectionsTotal.Add(
                1,
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.NetworkTransport, TouchSocketDiagnostics.Transports.NamedPipe),
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.Role, role),
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.CloseKind, exception == null ? "normal" : "error"));
        }

        if (startTimestamp != 0 && this.m_connectionDuration.Enabled)
        {
            this.m_connectionDuration.Record(
                Stopwatch.GetElapsedTime(startTimestamp).TotalSeconds,
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.NetworkTransport, TouchSocketDiagnostics.Transports.NamedPipe),
                new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.Role, role));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordBytesReceived(string role, long bytes)
    {
        if (bytes <= 0 || !TouchSocketDiagnostics.MetricsEnabled || this.m_bytesReceived == null || !this.m_bytesReceived.Enabled)
        {
            return;
        }

        this.m_bytesReceived.Add(
            bytes,
            new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.NetworkTransport, TouchSocketDiagnostics.Transports.NamedPipe),
            new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.Role, role));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordBytesSent(string role, long bytes)
    {
        if (bytes <= 0 || !TouchSocketDiagnostics.MetricsEnabled || this.m_bytesSent == null || !this.m_bytesSent.Enabled)
        {
            return;
        }

        this.m_bytesSent.Add(
            bytes,
            new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.NetworkTransport, TouchSocketDiagnostics.Transports.NamedPipe),
            new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.Role, role));
    }
#else
    private NamedPipeTelemetry()
    {
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal byte RecordOpened(string role, out long startTimestamp)
    {
        startTimestamp = 0;
        return 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordClosed(byte state, string role, long startTimestamp, Exception exception) { }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordBytesReceived(string role, long bytes) { }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordBytesSent(string role, long bytes) { }
#endif
}
