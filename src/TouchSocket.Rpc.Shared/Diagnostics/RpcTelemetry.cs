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

namespace TouchSocket.Rpc;

/// <summary>
/// Core RPC 服务端执行内部可观测性助手。
/// 仅在 .NET 8.0 及以上运行时启用真实 Metrics，旧目标框架下静态内联为空操作。
/// </summary>
internal sealed class RpcTelemetry
{
    internal static readonly RpcTelemetry Default = new();

#if NET8_0_OR_GREATER
    private readonly Meter m_meter;
    private readonly Counter<long> m_executionsTotal;
    private readonly Histogram<double> m_executionDuration;

    internal RpcTelemetry(IMeterFactory meterFactory = null)
    {
        if (!TouchSocketDiagnostics.MetricsEnabled)
        {
            return;
        }

        this.m_meter = TouchSocketDiagnostics.CreateMeter(TouchSocketDiagnostics.RpcName, meterFactory);
        this.m_executionsTotal = this.m_meter.CreateCounter<long>(
            "touchsocket.rpc.executions.total", "{call}", "Core RPC 服务端累计执行次数");
        this.m_executionDuration = this.m_meter.CreateHistogram<double>(
            "touchsocket.rpc.execution.duration", "s", "Core RPC 服务端方法执行耗时");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ExecutionScope StartExecution(RpcMethod rpcMethod)
    {
        var totalEnabled = TouchSocketDiagnostics.MetricsEnabled && this.m_executionsTotal != null && this.m_executionsTotal.Enabled;
        var durationEnabled = TouchSocketDiagnostics.MetricsEnabled && this.m_executionDuration != null && this.m_executionDuration.Enabled;

        if (!totalEnabled && !durationEnabled)
        {
            return default;
        }

        var methodName = rpcMethod == null ? "unknown" : rpcMethod.Name;
        return new ExecutionScope(this, methodName, durationEnabled ? Stopwatch.GetTimestamp() : 0, totalEnabled);
    }

    private void RecordCompleted(string methodName, long startTimestamp, bool countEnabled, InvokeResult invokeResult)
    {
        var status = FormatStatus(invokeResult.Status);
        var tags = new TagList
        {
            { TouchSocketDiagnostics.TagNames.RpcMethod, methodName },
            { TouchSocketDiagnostics.TagNames.RpcStatus, status }
        };

        if (invokeResult.Exception != null)
        {
            tags.Add(TouchSocketDiagnostics.TagNames.ErrorType, TouchSocketDiagnostics.GetErrorType(invokeResult.Exception));
        }

        if (countEnabled && this.m_executionsTotal != null && this.m_executionsTotal.Enabled)
        {
            this.m_executionsTotal.Add(1, tags);
        }

        if (startTimestamp != 0 && this.m_executionDuration != null && this.m_executionDuration.Enabled)
        {
            this.m_executionDuration.Record(Stopwatch.GetElapsedTime(startTimestamp).TotalSeconds, tags);
        }
    }

    private static string FormatStatus(InvokeStatus status)
    {
        return status switch
        {
            InvokeStatus.Success => "success",
            InvokeStatus.Ready => "ready",
            InvokeStatus.UnFound => "not_found",
            InvokeStatus.UnEnable => "disabled",
            InvokeStatus.InvocationException => "invocation_exception",
            InvokeStatus.Exception => "exception",
            _ => "other"
        };
    }

    internal struct ExecutionScope
    {
        private readonly RpcTelemetry m_telemetry;
        private readonly string m_methodName;
        private readonly long m_startTimestamp;
        private readonly bool m_countEnabled;

        internal ExecutionScope(RpcTelemetry telemetry, string methodName, long startTimestamp, bool countEnabled)
        {
            this.m_telemetry = telemetry;
            this.m_methodName = methodName;
            this.m_startTimestamp = startTimestamp;
            this.m_countEnabled = countEnabled;
        }

        internal void Complete(InvokeResult invokeResult)
        {
            this.m_telemetry?.RecordCompleted(this.m_methodName, this.m_startTimestamp, this.m_countEnabled, invokeResult);
        }
    }
#else
    private RpcTelemetry()
    {
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ExecutionScope StartExecution(RpcMethod rpcMethod) => default;

    internal struct ExecutionScope
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Complete(InvokeResult invokeResult) { }
    }
#endif
}
