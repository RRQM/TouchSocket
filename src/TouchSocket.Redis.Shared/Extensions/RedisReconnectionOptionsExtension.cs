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

using TouchSocket.Sockets;

namespace TouchSocket.Redis;

/// <summary>
/// Redis 重连配置扩展。
/// </summary>
public static class RedisReconnectionOptionsExtension
{
    /// <summary>
    /// 配置 Redis 连接检查操作。
    /// </summary>
    /// <typeparam name="TClient">Redis 客户端类型。</typeparam>
    /// <param name="reconnectionOption">重连选项。</param>
    /// <param name="activeTimeSpan">活动时间间隔，默认为 3 秒。</param>
    /// <param name="pingInterval">PING 间隔，默认为 5 秒。</param>
    public static void UseRedisCheckAction<TClient>(
        this ReconnectionOption<TClient> reconnectionOption,
        TimeSpan? activeTimeSpan = null,
        TimeSpan? pingInterval = null)
        where TClient : IRedisClient
    {
        ThrowHelper.ThrowIfNull(reconnectionOption, nameof(reconnectionOption));
        var span = activeTimeSpan ?? TimeSpan.FromSeconds(3);
        var interval = pingInterval ?? TimeSpan.FromSeconds(5);
        var pingOperationTimeout = TimeSpan.FromSeconds(5);

        if (span <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(activeTimeSpan), TouchSocket.Core.Strings.IntervalMustBePositive);
        }

        if (interval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(pingInterval), TouchSocket.Core.Strings.IntervalMustBePositive);
        }

        var lastPingTime = DateTimeOffset.MinValue;

        reconnectionOption.CheckAction = async (client) =>
        {
            if (!client.Online)
            {
                return ConnectionCheckResult.Dead;
            }

            var timeSinceLastPing = DateTimeOffset.UtcNow - lastPingTime;
            var timeSinceLastActivity = DateTimeOffset.UtcNow - client.GetLastActiveTime();

            if (timeSinceLastPing >= interval)
            {
                if (timeSinceLastActivity < span)
                {
                    return ConnectionCheckResult.Skip;
                }

                try
                {
                    using var pingCts = new CancellationTokenSource(pingOperationTimeout);
                    var response = await client.PingAsync(pingCts.Token).ConfigureDefaultAwait();
                    if (!response.IsError && response.AsString() == "PONG")
                    {
                        lastPingTime = DateTimeOffset.UtcNow;
                        return ConnectionCheckResult.Alive;
                    }

                    using var closeCts = new CancellationTokenSource(pingOperationTimeout);
                    await client.CloseAsync(TouchSocket.Core.Strings.RedisPingFailedDisconnect, closeCts.Token).ConfigureDefaultAwait();
                    return ConnectionCheckResult.Dead;
                }
                catch
                {
                    return ConnectionCheckResult.Dead;
                }
            }

            return timeSinceLastActivity < span ? ConnectionCheckResult.Skip : ConnectionCheckResult.Alive;
        };
    }
}
