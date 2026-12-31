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
using System.Diagnostics.Metrics;
#endif

namespace TouchSocket.Rpc.RateLimiting;

/// <summary>
/// RPC 限流内部可观测性助手。
/// 仅在 .NET 8.0 及以上运行时启用真实 Metrics，旧目标框架下静态内联为空操作。
/// </summary>
internal sealed class RateLimitingTelemetry
{
    internal static readonly RateLimitingTelemetry Default = new();

#if NET8_0_OR_GREATER
    private readonly Meter m_meter;
    private readonly Counter<long> m_acquiredTotal;
    private readonly Counter<long> m_rejectedTotal;

    internal RateLimitingTelemetry(IMeterFactory meterFactory = null)
    {
        if (!TouchSocketDiagnostics.MetricsEnabled)
        {
            return;
        }

        this.m_meter = TouchSocketDiagnostics.CreateMeter(TouchSocketDiagnostics.RpcName, meterFactory);
        this.m_acquiredTotal = this.m_meter.CreateCounter<long>(
            "touchsocket.rpc.rate_limit.acquired.total", "{request}", "RPC 限流放行次数");
        this.m_rejectedTotal = this.m_meter.CreateCounter<long>(
            "touchsocket.rpc.rate_limit.rejected.total", "{request}", "RPC 限流拒绝次数");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordLease(string policyName, bool acquired)
    {
        if (!TouchSocketDiagnostics.MetricsEnabled)
        {
            return;
        }

        var counter = acquired ? this.m_acquiredTotal : this.m_rejectedTotal;
        if (counter == null || !counter.Enabled)
        {
            return;
        }

        counter.Add(
            1,
            new KeyValuePair<string, object>(TouchSocketDiagnostics.TagNames.RpcRateLimitPolicy, policyName ?? "default"));
    }
#else
    private RateLimitingTelemetry()
    {
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RecordLease(string policyName, bool acquired) { }
#endif
}
