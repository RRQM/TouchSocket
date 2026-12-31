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

namespace TouchSocket.Redis;

/// <summary>
/// Redis 客户端与服务端内部可观测性助手。
/// 仅在 .NET 8.0 及以上运行时启用真实 Metrics 与 Tracing，旧目标框架下静态内联为空操作。
/// </summary>
internal sealed class RedisTelemetry
{
    internal static readonly RedisTelemetry Default = new();

#if NET8_0_OR_GREATER
    private static readonly ActivitySource s_activitySource = TouchSocketDiagnostics.TracingEnabled
        ? TouchSocketDiagnostics.CreateActivitySource(TouchSocketDiagnostics.RedisName)
        : null;

    private readonly Meter m_meter;
    private readonly Counter<long> m_commandsTotal;
    private readonly Histogram<double> m_commandDuration;

    internal RedisTelemetry(IMeterFactory meterFactory = null)
    {
        if (!TouchSocketDiagnostics.MetricsEnabled)
        {
            return;
        }

        this.m_meter = TouchSocketDiagnostics.CreateMeter(TouchSocketDiagnostics.RedisName, meterFactory);
        this.m_commandsTotal = this.m_meter.CreateCounter<long>(
            "touchsocket.redis.commands.total", "{command}", "Redis 累计执行命令数");
        this.m_commandDuration = this.m_meter.CreateHistogram<double>(
            "touchsocket.redis.command.duration", "s", "Redis 命令执行耗时");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal CommandScope StartCommand(RedisValue command, string role)
    {
        var totalEnabled = TouchSocketDiagnostics.MetricsEnabled && this.m_commandsTotal != null && this.m_commandsTotal.Enabled;
        var durationEnabled = TouchSocketDiagnostics.MetricsEnabled && this.m_commandDuration != null && this.m_commandDuration.Enabled;
        var tracingEnabled = TouchSocketDiagnostics.TracingEnabled && s_activitySource != null && s_activitySource.HasListeners();

        if (!totalEnabled && !durationEnabled && !tracingEnabled)
        {
            return default;
        }

        var operation = ExtractOperationName(command);
        Activity activity = null;
        if (tracingEnabled)
        {
            var kind = role == TouchSocketDiagnostics.Roles.Server ? ActivityKind.Server : ActivityKind.Client;
            activity = s_activitySource.StartActivity($"Redis {operation}", kind);
            if (activity != null && activity.IsAllDataRequested)
            {
                activity.SetTag(TouchSocketDiagnostics.TagNames.DbSystem, "redis");
                activity.SetTag(TouchSocketDiagnostics.TagNames.DbOperationName, operation);
                activity.SetTag(TouchSocketDiagnostics.TagNames.Role, role);
            }
        }

        return new CommandScope(this, operation, role, durationEnabled ? Stopwatch.GetTimestamp() : 0, totalEnabled, activity);
    }

    private static string ExtractOperationName(RedisValue command)
    {
        if (command == null || !command.TryGetStringArgument(0, out var raw) || string.IsNullOrEmpty(raw) || raw.Length > 24)
        {
            return "OTHER";
        }

        for (var i = 0; i < raw.Length; i++)
        {
            var ch = raw[i];
            var valid = (ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch == '-' || ch == '_' || ch == '.';
            if (!valid)
            {
                return "OTHER";
            }
        }

        return raw.ToUpperInvariant();
    }

    private void RecordCompleted(string operation, string role, long startTimestamp, bool countEnabled, string outcome, Exception exception)
    {
        var tags = new TagList
        {
            { TouchSocketDiagnostics.TagNames.DbSystem, "redis" },
            { TouchSocketDiagnostics.TagNames.DbOperationName, operation },
            { TouchSocketDiagnostics.TagNames.Role, role },
            { TouchSocketDiagnostics.TagNames.Outcome, outcome }
        };

        if (exception != null)
        {
            tags.Add(TouchSocketDiagnostics.TagNames.ErrorType, TouchSocketDiagnostics.GetErrorType(exception));
        }

        if (countEnabled && this.m_commandsTotal != null && this.m_commandsTotal.Enabled)
        {
            this.m_commandsTotal.Add(1, tags);
        }

        if (startTimestamp != 0 && this.m_commandDuration != null && this.m_commandDuration.Enabled)
        {
            this.m_commandDuration.Record(Stopwatch.GetElapsedTime(startTimestamp).TotalSeconds, tags);
        }
    }

    internal struct CommandScope : IDisposable
    {
        private readonly RedisTelemetry m_telemetry;
        private readonly string m_operation;
        private readonly string m_role;
        private readonly long m_startTimestamp;
        private readonly bool m_countEnabled;
        private Activity m_activity;
        private bool m_completed;

        internal CommandScope(RedisTelemetry telemetry, string operation, string role, long startTimestamp, bool countEnabled, Activity activity)
        {
            this.m_telemetry = telemetry;
            this.m_operation = operation;
            this.m_role = role;
            this.m_startTimestamp = startTimestamp;
            this.m_countEnabled = countEnabled;
            this.m_activity = activity;
            this.m_completed = false;
        }

        internal void Complete(bool isErrorResponse = false)
        {
            if (this.m_completed)
            {
                return;
            }

            this.m_completed = true;
            this.m_telemetry?.RecordCompleted(this.m_operation, this.m_role, this.m_startTimestamp, this.m_countEnabled, isErrorResponse ? "protocol_error" : "ok", null);
            if (isErrorResponse)
            {
                TouchSocketDiagnostics.RecordError(this.m_activity, "redis_error");
            }
        }

        internal void Fail(Exception exception)
        {
            if (this.m_completed)
            {
                return;
            }

            this.m_completed = true;
            var outcome = exception is OperationCanceledException
                ? "canceled"
                : (exception is TimeoutException ? "timeout" : "error");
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
    private RedisTelemetry()
    {
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal CommandScope StartCommand(RedisValue command, string role) => default;

    internal struct CommandScope : IDisposable
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Complete(bool isErrorResponse = false) { }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Fail(Exception exception) { }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose() { }
    }
#endif
}
