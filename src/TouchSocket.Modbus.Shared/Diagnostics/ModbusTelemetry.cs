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

namespace TouchSocket.Modbus;

/// <summary>
/// Modbus 主站与从站内部可观测性助手。
/// 仅在 .NET 8.0 及以上运行时启用真实 Metrics 与 Tracing，旧目标框架下静态内联为空操作。
/// </summary>
internal sealed class ModbusTelemetry
{
    internal static readonly ModbusTelemetry Default = new();

#if NET8_0_OR_GREATER
    private static readonly ActivitySource s_activitySource = TouchSocketDiagnostics.TracingEnabled
        ? TouchSocketDiagnostics.CreateActivitySource(TouchSocketDiagnostics.IndustrialName)
        : null;

    private readonly Meter m_meter;
    private readonly Counter<long> m_requestsTotal;
    private readonly Histogram<double> m_requestDuration;

    internal ModbusTelemetry(IMeterFactory meterFactory = null)
    {
        if (!TouchSocketDiagnostics.MetricsEnabled)
        {
            return;
        }

        this.m_meter = TouchSocketDiagnostics.CreateMeter(TouchSocketDiagnostics.IndustrialName, meterFactory);
        this.m_requestsTotal = this.m_meter.CreateCounter<long>(
            "touchsocket.modbus.requests.total", "{request}", "Modbus 累计请求数");
        this.m_requestDuration = this.m_meter.CreateHistogram<double>(
            "touchsocket.modbus.request.duration", "s", "Modbus 请求耗时");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal RequestScope StartRequest(FunctionCode functionCode, string protocolName, string role = TouchSocketDiagnostics.Roles.Client)
    {
        var totalEnabled = TouchSocketDiagnostics.MetricsEnabled && this.m_requestsTotal != null && this.m_requestsTotal.Enabled;
        var durationEnabled = TouchSocketDiagnostics.MetricsEnabled && this.m_requestDuration != null && this.m_requestDuration.Enabled;
        var tracingEnabled = TouchSocketDiagnostics.TracingEnabled && s_activitySource != null && s_activitySource.HasListeners();

        if (!totalEnabled && !durationEnabled && !tracingEnabled)
        {
            return default;
        }

        var operation = FormatOperation(functionCode);
        var effectiveRole = role ?? TouchSocketDiagnostics.Roles.Client;
        Activity activity = null;
        if (tracingEnabled)
        {
            var kind = effectiveRole == TouchSocketDiagnostics.Roles.Server ? ActivityKind.Server : ActivityKind.Client;
            activity = s_activitySource.StartActivity($"Modbus {operation}", kind);
            if (activity != null && activity.IsAllDataRequested)
            {
                activity.SetTag(TouchSocketDiagnostics.TagNames.IndustrialProtocol, "modbus");
                activity.SetTag(TouchSocketDiagnostics.TagNames.IndustrialOperation, operation);
                activity.SetTag(TouchSocketDiagnostics.TagNames.Role, effectiveRole);
                if (!string.IsNullOrEmpty(protocolName))
                {
                    activity.SetTag(TouchSocketDiagnostics.TagNames.NetworkProtocolName, protocolName);
                }
            }
        }

        return new RequestScope(this, operation, effectiveRole, durationEnabled ? Stopwatch.GetTimestamp() : 0, totalEnabled, activity);
    }

    private static string FormatOperation(FunctionCode code)
    {
        return code switch
        {
            FunctionCode.ReadCoils => "read_coils",
            FunctionCode.ReadDiscreteInputs => "read_discrete_inputs",
            FunctionCode.ReadHoldingRegisters => "read_holding_registers",
            FunctionCode.ReadInputRegisters => "read_input_registers",
            FunctionCode.WriteSingleCoil => "write_single_coil",
            FunctionCode.WriteSingleRegister => "write_single_register",
            FunctionCode.WriteMultipleCoils => "write_multiple_coils",
            FunctionCode.WriteMultipleRegisters => "write_multiple_registers",
            FunctionCode.ReadWriteMultipleRegisters => "read_write_multiple_registers",
            _ => "other"
        };
    }

    private void RecordCompleted(string operation, string role, long startTimestamp, bool countEnabled, string outcome, Exception exception)
    {
        var tags = new TagList
        {
            { TouchSocketDiagnostics.TagNames.IndustrialProtocol, "modbus" },
            { TouchSocketDiagnostics.TagNames.IndustrialOperation, operation },
            { TouchSocketDiagnostics.TagNames.Role, role },
            { TouchSocketDiagnostics.TagNames.Outcome, outcome }
        };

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
        private readonly ModbusTelemetry m_telemetry;
        private readonly string m_operation;
        private readonly string m_role;
        private readonly long m_startTimestamp;
        private readonly bool m_countEnabled;
        private Activity m_activity;
        private bool m_completed;

        internal RequestScope(ModbusTelemetry telemetry, string operation, string role, long startTimestamp, bool countEnabled, Activity activity)
        {
            this.m_telemetry = telemetry;
            this.m_operation = operation;
            this.m_role = role;
            this.m_startTimestamp = startTimestamp;
            this.m_countEnabled = countEnabled;
            this.m_activity = activity;
            this.m_completed = false;
        }

        internal void Complete(ModbusErrorCode errorCode = ModbusErrorCode.Success)
        {
            if (this.m_completed)
            {
                return;
            }

            this.m_completed = true;
            var outcome = errorCode == ModbusErrorCode.Success ? "ok" : "protocol_error";
            this.m_telemetry?.RecordCompleted(this.m_operation, this.m_role, this.m_startTimestamp, this.m_countEnabled, outcome, null);
            if (errorCode != ModbusErrorCode.Success)
            {
                TouchSocketDiagnostics.RecordError(this.m_activity, errorCode.ToString());
            }
        }

        internal void Fail(Exception exception)
        {
            if (this.m_completed)
            {
                return;
            }

            this.m_completed = true;
            var outcome = exception is TimeoutException
                ? "timeout"
                : (exception is ModbusResponseException ? "protocol_error" : "error");
            this.m_telemetry?.RecordCompleted(this.m_operation, this.m_role, this.m_startTimestamp, this.m_countEnabled, outcome, exception);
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
    private ModbusTelemetry()
    {
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal RequestScope StartRequest(FunctionCode functionCode, string protocolName, string role = TouchSocketDiagnostics.Roles.Client) => default;

    internal struct RequestScope : IDisposable
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Complete(ModbusErrorCode errorCode = ModbusErrorCode.Success) { }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Fail(Exception exception) { }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose() { }
    }
#endif
}
