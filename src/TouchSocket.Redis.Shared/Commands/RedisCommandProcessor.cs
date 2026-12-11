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

namespace TouchSocket.Redis;

/// <summary>
/// 为 <see cref="RedisService"/> 处理 Redis 命令。
/// </summary>
public class RedisCommandProcessor
{
    /// <summary>
    /// 处理 RESP 命令。
    /// </summary>
    public virtual RedisValue Process(RedisSessionClient session, RedisDatabase database, RedisValue request, RedisServerOption option = null)
        => this.Process((IRedisServerSession)session, database, request, option);

    /// <summary>处理与承载无关的 RESP 命令。</summary>
    public virtual RedisValue Process(IRedisServerSession session, RedisDatabase database, RedisValue request, RedisServerOption option = null)
    {
        if (request.Kind != RedisValueKind.Array || request.Items.Count == 0)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrProtocolErrorExpectedArrayCommand);
        }

        try
        {
            if (request.ArgumentEquals(0, "AUTH"))
            {
                return session is RedisSessionClient legacy ? this.Auth(legacy, request, option) : this.Auth(session, request, option);
            }

            if (option?.Password is not null && !session.IsAuthenticated)
            {
                return RedisValue.Error(TouchSocket.Core.Strings.RedisNoAuthAuthenticationRequired);
            }

            if (request.ArgumentEquals(0, "PING"))
            {
                return this.Ping(request);
            }
            if (request.ArgumentEquals(0, "ECHO"))
            {
                return this.Echo(request);
            }
            if (request.ArgumentEquals(0, "GET"))
            {
                return this.Get(database, request);
            }
            if (request.ArgumentEquals(0, "SET"))
            {
                return this.Set(database, request);
            }
            if (request.ArgumentEquals(0, "DEL"))
            {
                return this.Delete(database, request);
            }
            if (request.ArgumentEquals(0, "EXISTS"))
            {
                return this.Exists(database, request);
            }
            if (request.ArgumentEquals(0, "INCR"))
            {
                return this.Increment(database, request, 1);
            }
            if (request.ArgumentEquals(0, "DECR"))
            {
                return this.Increment(database, request, -1);
            }
            if (request.ArgumentEquals(0, "INCRBY"))
            {
                return this.IncrementBy(database, request, 1);
            }
            if (request.ArgumentEquals(0, "DECRBY"))
            {
                return this.IncrementBy(database, request, -1);
            }
            if (request.ArgumentEquals(0, "MGET"))
            {
                return this.MGet(database, request);
            }
            if (request.ArgumentEquals(0, "MSET"))
            {
                return this.MSet(database, request);
            }
            if (request.ArgumentEquals(0, "EXPIRE"))
            {
                return this.Expire(database, request);
            }
            if (request.ArgumentEquals(0, "TTL"))
            {
                return this.Ttl(database, request);
            }
            if (request.ArgumentEquals(0, "KEYS"))
            {
                return this.Keys(database, request);
            }
            if (request.ArgumentEquals(0, "LPUSH"))
            {
                return this.ListPush(database, request, true);
            }
            if (request.ArgumentEquals(0, "RPUSH"))
            {
                return this.ListPush(database, request, false);
            }
            if (request.ArgumentEquals(0, "LLEN"))
            {
                return this.ListLength(database, request);
            }
            if (request.ArgumentEquals(0, "LRANGE"))
            {
                return this.ListRange(database, request);
            }
            if (request.ArgumentEquals(0, "ZADD"))
            {
                return this.SortedSetAdd(database, request);
            }
            if (request.ArgumentEquals(0, "ZCARD"))
            {
                return this.SortedSetLength(database, request);
            }
            if (request.ArgumentEquals(0, "ZREM"))
            {
                return this.SortedSetRemove(database, request);
            }
            if (request.ArgumentEquals(0, "DBSIZE"))
            {
                return RedisValue.IntegerValue(database.Count);
            }
            if (request.ArgumentEquals(0, "FLUSHDB"))
            {
                database.Clear();
                return RedisValue.Ok;
            }
            if (request.ArgumentEquals(0, "SELECT"))
            {
                return option?.AcceptSelectCommand != false ? RedisValue.Ok : RedisValue.Error(TouchSocket.Core.Strings.RedisErrSelectIsDisabled);
            }
            if (request.ArgumentEquals(0, "INFO"))
            {
                return this.Info(request);
            }
            if (request.ArgumentEquals(0, "SAVE"))
            {
                return RedisValue.Ok;
            }
            if (request.ArgumentEquals(0, "REPLICAOF"))
            {
                return RedisValue.Ok;
            }
            if (request.ArgumentEquals(0, "FAILOVER"))
            {
                return RedisValue.Ok;
            }
            if (request.ArgumentEquals(0, "QUIT"))
            {
                return RedisValue.Ok;
            }

            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrUnknownCommand);
        }
        catch (Exception ex)
        {
            return RedisValue.Error(ex.Message);
        }
    }

    /// <summary>
    /// 处理 AUTH 命令。
    /// </summary>
    protected virtual RedisValue Auth(RedisSessionClient session, RedisValue request, RedisServerOption option)
        => this.Auth((IRedisServerSession)session, request, option);

    /// <summary>认证与承载无关的会话。</summary>
    protected virtual RedisValue Auth(IRedisServerSession session, RedisValue request, RedisServerOption option)
    {
        if (option?.Password is null)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrAuthCalledWithoutPassword);
        }

        if (request.Items.Count == 2)
        {
            if (string.IsNullOrEmpty(option.UserName) && request.TryGetStringArgument(1, out var password) && password == option.Password)
            {
                session.IsAuthenticated = true;
                return RedisValue.Ok;
            }
        }
        else if (request.Items.Count == 3)
        {
            if (request.TryGetStringArgument(1, out var userName)
                && request.TryGetStringArgument(2, out var password)
                && string.Equals(userName, option.UserName, StringComparison.Ordinal)
                && password == option.Password)
            {
                session.IsAuthenticated = true;
                return RedisValue.Ok;
            }
        }
        else
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("auth"));
        }

        return RedisValue.Error(TouchSocket.Core.Strings.RedisWrongPassInvalidCredentials);
    }

    /// <summary>
    /// 处理 PING 命令。
    /// </summary>
    protected virtual RedisValue Ping(RedisValue request)
    {
        if (request.Items.Count == 1)
        {
            return RedisValue.Pong;
        }

        return request.TryGetBytesArgument(1, out var bytes) ? RedisValue.BulkString(bytes) : RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("ping"));
    }

    /// <summary>
    /// 处理 ECHO 命令。
    /// </summary>
    protected virtual RedisValue Echo(RedisValue request)
    {
        return request.Items.Count == 2 && request.TryGetBytesArgument(1, out var bytes)
            ? RedisValue.BulkString(bytes)
            : RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("echo"));
    }

    /// <summary>
    /// 处理 GET 命令。
    /// </summary>
    protected virtual RedisValue Get(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 2 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("get"));
        }

        return database.TryGet(key, out var value) ? RedisValue.BulkString(value) : RedisValue.NullBulkString;
    }

    /// <summary>
    /// 处理 SET 命令。
    /// </summary>
    protected virtual RedisValue Set(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count < 3 || !request.TryGetStringArgument(1, out var key) || !request.TryGetBytesArgument(2, out var value))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("set"));
        }

        TimeSpan? expiry = null;
        if (request.Items.Count > 3)
        {
            if (request.Items.Count != 5)
            {
                return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
            }

            if (request.ArgumentEquals(3, "EX") && request.TryGetInt64Argument(4, out var seconds))
            {
                expiry = TimeSpan.FromSeconds(seconds);
            }
            else if (request.ArgumentEquals(3, "PX") && request.TryGetInt64Argument(4, out var milliseconds))
            {
                expiry = TimeSpan.FromMilliseconds(milliseconds);
            }
            else
            {
                return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
            }
        }

        database.Set(key, value, expiry);
        return RedisValue.Ok;
    }

    /// <summary>
    /// 处理 DEL 命令。
    /// </summary>
    protected virtual RedisValue Delete(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count < 2)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("del"));
        }

        var keys = new List<string>(request.Items.Count - 1);
        for (var i = 1; i < request.Items.Count; i++)
        {
            if (request.TryGetStringArgument(i, out var key))
            {
                keys.Add(key);
            }
        }

        return RedisValue.IntegerValue(database.Delete(keys));
    }

    /// <summary>
    /// 处理 EXISTS 命令。
    /// </summary>
    protected virtual RedisValue Exists(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count < 2)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("exists"));
        }

        long count = 0;
        for (var i = 1; i < request.Items.Count; i++)
        {
            if (request.TryGetStringArgument(i, out var key) && database.Exists(key))
            {
                count++;
            }
        }

        return RedisValue.IntegerValue(count);
    }

    /// <summary>
    /// 处理 INCR 和 DECR 命令。
    /// </summary>
    protected virtual RedisValue Increment(RedisDatabase database, RedisValue request, long delta)
    {
        if (request.Items.Count != 2 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrWrongNumberOfArgumentsForIncrement);
        }

        return RedisValue.IntegerValue(database.Increment(key, delta));
    }

    /// <summary>
    /// 处理 INCRBY 和 DECRBY 命令。
    /// </summary>
    protected virtual RedisValue IncrementBy(RedisDatabase database, RedisValue request, long sign)
    {
        if (request.Items.Count != 3 || !request.TryGetStringArgument(1, out var key) || !request.TryGetInt64Argument(2, out var delta))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrWrongNumberOfArgumentsForIncrement);
        }

        return RedisValue.IntegerValue(database.Increment(key, delta * sign));
    }

    /// <summary>
    /// 处理 MGET 命令。
    /// </summary>
    protected virtual RedisValue MGet(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count < 2)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("mget"));
        }

        var values = new RedisValue[request.Items.Count - 1];
        for (var i = 1; i < request.Items.Count; i++)
        {
            if (request.TryGetStringArgument(i, out var key) && database.TryGet(key, out var value))
            {
                values[i - 1] = RedisValue.BulkString(value);
            }
            else
            {
                values[i - 1] = RedisValue.NullBulkString;
            }
        }

        return RedisValue.Array(values);
    }

    /// <summary>
    /// 处理 MSET 命令。
    /// </summary>
    protected virtual RedisValue MSet(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count < 3 || (request.Items.Count - 1) % 2 != 0)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("mset"));
        }

        for (var i = 1; i < request.Items.Count; i += 2)
        {
            if (request.TryGetStringArgument(i, out var key) && request.TryGetBytesArgument(i + 1, out var value))
            {
                database.Set(key, value);
            }
        }

        return RedisValue.Ok;
    }

    /// <summary>
    /// 处理 EXPIRE 命令。
    /// </summary>
    protected virtual RedisValue Expire(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 3 || !request.TryGetStringArgument(1, out var key) || !request.TryGetInt64Argument(2, out var seconds))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("expire"));
        }

        return RedisValue.IntegerValue(database.Expire(key, seconds) ? 1 : 0);
    }

    /// <summary>
    /// 处理 TTL 命令。
    /// </summary>
    protected virtual RedisValue Ttl(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 2 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("ttl"));
        }

        return RedisValue.IntegerValue(database.Ttl(key));
    }

    /// <summary>
    /// 处理 KEYS 命令。
    /// </summary>
    protected virtual RedisValue Keys(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 2 || !request.TryGetStringArgument(1, out var pattern))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("keys"));
        }

        var keys = database.Keys(pattern);
        var values = new RedisValue[keys.Length];
        for (var i = 0; i < keys.Length; i++)
        {
            values[i] = RedisValue.BulkString(keys[i]);
        }

        return RedisValue.Array(values);
    }

    /// <summary>
    /// 处理 LPUSH 和 RPUSH 命令。
    /// </summary>
    protected virtual RedisValue ListPush(RedisDatabase database, RedisValue request, bool left)
    {
        if (request.Items.Count < 3 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrWrongNumberOfArgumentsForListPush);
        }

        var values = new List<byte[]>(request.Items.Count - 2);
        for (var i = 2; i < request.Items.Count; i++)
        {
            if (!request.TryGetBytesArgument(i, out var value))
            {
                return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
            }

            values.Add(value);
        }

        return RedisValue.IntegerValue(left ? database.ListLeftPush(key, values) : database.ListRightPush(key, values));
    }

    /// <summary>
    /// 处理 LLEN 命令。
    /// </summary>
    protected virtual RedisValue ListLength(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 2 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("llen"));
        }

        return RedisValue.IntegerValue(database.ListLength(key));
    }

    /// <summary>
    /// 处理 LRANGE 命令。
    /// </summary>
    protected virtual RedisValue ListRange(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 4
            || !request.TryGetStringArgument(1, out var key)
            || !request.TryGetInt64Argument(2, out var start)
            || !request.TryGetInt64Argument(3, out var stop))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("lrange"));
        }

        var bytes = database.ListRange(key, (int)start, (int)stop);
        var values = new RedisValue[bytes.Length];
        for (var i = 0; i < bytes.Length; i++)
        {
            values[i] = RedisValue.BulkString(bytes[i]);
        }

        return RedisValue.Array(values);
    }

    /// <summary>
    /// 处理 ZADD 命令。
    /// </summary>
    protected virtual RedisValue SortedSetAdd(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count < 4 || (request.Items.Count - 2) % 2 != 0 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("zadd"));
        }

        long count = 0;
        for (var i = 2; i < request.Items.Count; i += 2)
        {
            if (!request.TryGetStringArgument(i, out var scoreText)
                || !double.TryParse(scoreText, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var score)
                || !request.TryGetStringArgument(i + 1, out var member))
            {
                return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
            }

            count += database.SortedSetAdd(key, member, score);
        }

        return RedisValue.IntegerValue(count);
    }

    /// <summary>
    /// 处理 ZCARD 命令。
    /// </summary>
    protected virtual RedisValue SortedSetLength(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 2 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("zcard"));
        }

        return RedisValue.IntegerValue(database.SortedSetLength(key));
    }

    /// <summary>
    /// 处理 ZREM 命令。
    /// </summary>
    protected virtual RedisValue SortedSetRemove(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count < 3 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("zrem"));
        }

        var members = new List<string>(request.Items.Count - 2);
        for (var i = 2; i < request.Items.Count; i++)
        {
            if (request.TryGetStringArgument(i, out var member))
            {
                members.Add(member);
            }
        }

        return RedisValue.IntegerValue(database.SortedSetRemove(key, members));
    }

    /// <summary>
    /// 处理 INFO 命令。
    /// </summary>
    protected virtual RedisValue Info(RedisValue request)
    {
        if (request.Items.Count > 2)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("info"));
        }

        return RedisValue.BulkString("# Server\r\nredis_version:touchsocket\r\n");
    }
}
