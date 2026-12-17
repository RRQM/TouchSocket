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

using System.Globalization;

namespace TouchSocket.Redis;

/// <summary>
/// 为 <see cref="RedisService"/> 处理 Redis 命令。
/// </summary>
public class RedisCommandProcessor
{
    private const string RedisCompatVersion = "7.0.0";
    private readonly DateTime m_startedUtc = DateTime.UtcNow;
    private long m_totalCommandsProcessed;

    private static readonly CommandMetadata[] s_commands = new CommandMetadata[]
    {
        // Connection / Server
        new CommandMetadata("auth", -2, new[] { "noscript", "fast", "no_auth" }, 0, 0, 0),
        new CommandMetadata("hello", -1, new[] { "noscript", "fast", "no_auth" }, 0, 0, 0),
        new CommandMetadata("ping", -1, new[] { "fast" }, 0, 0, 0),
        new CommandMetadata("echo", 2, new[] { "fast" }, 0, 0, 0),
        new CommandMetadata("quit", 1, new[] { "fast", "no_auth" }, 0, 0, 0),
        new CommandMetadata("reset", 1, new[] { "noscript", "fast", "no_auth" }, 0, 0, 0),
        new CommandMetadata("select", 2, new[] { "fast" }, 0, 0, 0),
        new CommandMetadata("client", -2, new[] { "admin", "noscript" }, 0, 0, 0),
        new CommandMetadata("config", -2, new[] { "admin", "noscript" }, 0, 0, 0),
        new CommandMetadata("command", -1, new[] { "readonly" }, 0, 0, 0),
        new CommandMetadata("cluster", -2, new[] { "admin" }, 0, 0, 0),
        new CommandMetadata("info", -1, new[] { "readonly" }, 0, 0, 0),
        new CommandMetadata("role", 1, new[] { "readonly", "fast" }, 0, 0, 0),
        new CommandMetadata("time", 1, new[] { "readonly", "fast" }, 0, 0, 0),
        new CommandMetadata("module", -2, new[] { "admin" }, 0, 0, 0),
        new CommandMetadata("acl", -2, new[] { "admin", "noscript" }, 0, 0, 0),
        new CommandMetadata("memory", -2, new[] { "readonly" }, 0, 0, 0),
        new CommandMetadata("object", -2, new[] { "readonly" }, 2, 2, 1),
        new CommandMetadata("dbsize", 1, new[] { "readonly", "fast" }, 0, 0, 0),
        new CommandMetadata("flushdb", -1, new[] { "write" }, 0, 0, 0),
        new CommandMetadata("flushall", -1, new[] { "write" }, 0, 0, 0),
        new CommandMetadata("save", 1, new[] { "admin" }, 0, 0, 0),
        new CommandMetadata("bgsave", -1, new[] { "admin" }, 0, 0, 0),
        new CommandMetadata("lastsave", 1, new[] { "readonly", "fast" }, 0, 0, 0),
        new CommandMetadata("replicaof", 3, new[] { "admin" }, 0, 0, 0),
        new CommandMetadata("slaveof", 3, new[] { "admin" }, 0, 0, 0),
        new CommandMetadata("failover", -1, new[] { "admin" }, 0, 0, 0),
        new CommandMetadata("readonly", 1, new[] { "fast" }, 0, 0, 0),
        new CommandMetadata("readwrite", 1, new[] { "fast" }, 0, 0, 0),

        // Key
        new CommandMetadata("del", -2, new[] { "write" }, 1, -1, 1),
        new CommandMetadata("unlink", -2, new[] { "write", "fast" }, 1, -1, 1),
        new CommandMetadata("exists", -2, new[] { "readonly", "fast" }, 1, -1, 1),
        new CommandMetadata("type", 2, new[] { "readonly", "fast" }, 1, 1, 1),
        new CommandMetadata("expire", -3, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("pexpire", -3, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("expireat", -3, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("pexpireat", -3, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("ttl", 2, new[] { "readonly", "fast" }, 1, 1, 1),
        new CommandMetadata("pttl", 2, new[] { "readonly", "fast" }, 1, 1, 1),
        new CommandMetadata("persist", 2, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("keys", 2, new[] { "readonly" }, 0, 0, 0),
        new CommandMetadata("scan", -2, new[] { "readonly" }, 0, 0, 0),
        new CommandMetadata("rename", 3, new[] { "write" }, 1, 2, 1),
        new CommandMetadata("renamenx", 3, new[] { "write", "fast" }, 1, 2, 1),
        new CommandMetadata("randomkey", 1, new[] { "readonly" }, 0, 0, 0),

        // String
        new CommandMetadata("get", 2, new[] { "readonly", "fast" }, 1, 1, 1),
        new CommandMetadata("set", -3, new[] { "write" }, 1, 1, 1),
        new CommandMetadata("setex", 4, new[] { "write" }, 1, 1, 1),
        new CommandMetadata("psetex", 4, new[] { "write" }, 1, 1, 1),
        new CommandMetadata("setnx", 3, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("getset", 3, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("getdel", 2, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("getex", -2, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("mget", -2, new[] { "readonly", "fast" }, 1, -1, 1),
        new CommandMetadata("mset", -3, new[] { "write" }, 1, -1, 2),
        new CommandMetadata("msetnx", -3, new[] { "write" }, 1, -1, 2),
        new CommandMetadata("incr", 2, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("decr", 2, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("incrby", 3, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("decrby", 3, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("incrbyfloat", 3, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("append", 3, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("strlen", 2, new[] { "readonly", "fast" }, 1, 1, 1),
        new CommandMetadata("getrange", 4, new[] { "readonly" }, 1, 1, 1),
        new CommandMetadata("setrange", 4, new[] { "write" }, 1, 1, 1),

        // List
        new CommandMetadata("lpush", -3, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("rpush", -3, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("lpushx", -3, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("rpushx", -3, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("lpop", -2, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("rpop", -2, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("llen", 2, new[] { "readonly", "fast" }, 1, 1, 1),
        new CommandMetadata("lrange", 4, new[] { "readonly" }, 1, 1, 1),
        new CommandMetadata("lindex", 3, new[] { "readonly" }, 1, 1, 1),
        new CommandMetadata("lset", 4, new[] { "write" }, 1, 1, 1),
        new CommandMetadata("lrem", 4, new[] { "write" }, 1, 1, 1),
        new CommandMetadata("ltrim", 4, new[] { "write" }, 1, 1, 1),
        new CommandMetadata("rpoplpush", 3, new[] { "write" }, 1, 2, 1),
        new CommandMetadata("lmove", 5, new[] { "write" }, 1, 2, 1),

        // Hash
        new CommandMetadata("hset", -4, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("hmset", -4, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("hsetnx", 4, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("hget", 3, new[] { "readonly", "fast" }, 1, 1, 1),
        new CommandMetadata("hmget", -3, new[] { "readonly", "fast" }, 1, 1, 1),
        new CommandMetadata("hdel", -3, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("hexists", 3, new[] { "readonly", "fast" }, 1, 1, 1),
        new CommandMetadata("hlen", 2, new[] { "readonly", "fast" }, 1, 1, 1),
        new CommandMetadata("hkeys", 2, new[] { "readonly" }, 1, 1, 1),
        new CommandMetadata("hvals", 2, new[] { "readonly" }, 1, 1, 1),
        new CommandMetadata("hgetall", 2, new[] { "readonly" }, 1, 1, 1),
        new CommandMetadata("hincrby", 4, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("hincrbyfloat", 4, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("hscan", -3, new[] { "readonly" }, 1, 1, 1),

        // Set
        new CommandMetadata("sadd", -3, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("srem", -3, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("smembers", 2, new[] { "readonly" }, 1, 1, 1),
        new CommandMetadata("sismember", 3, new[] { "readonly", "fast" }, 1, 1, 1),
        new CommandMetadata("smismember", -3, new[] { "readonly", "fast" }, 1, 1, 1),
        new CommandMetadata("scard", 2, new[] { "readonly", "fast" }, 1, 1, 1),
        new CommandMetadata("spop", -2, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("srandmember", -2, new[] { "readonly" }, 1, 1, 1),
        new CommandMetadata("sunion", -2, new[] { "readonly" }, 1, -1, 1),
        new CommandMetadata("sinter", -2, new[] { "readonly" }, 1, -1, 1),
        new CommandMetadata("sdiff", -2, new[] { "readonly" }, 1, -1, 1),
        new CommandMetadata("sscan", -3, new[] { "readonly" }, 1, 1, 1),

        // SortedSet
        new CommandMetadata("zadd", -4, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("zcard", 2, new[] { "readonly", "fast" }, 1, 1, 1),
        new CommandMetadata("zrem", -3, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("zscore", 3, new[] { "readonly", "fast" }, 1, 1, 1),
        new CommandMetadata("zrank", 3, new[] { "readonly", "fast" }, 1, 1, 1),
        new CommandMetadata("zrevrank", 3, new[] { "readonly", "fast" }, 1, 1, 1),
        new CommandMetadata("zrange", -4, new[] { "readonly" }, 1, 1, 1),
        new CommandMetadata("zrevrange", -4, new[] { "readonly" }, 1, 1, 1),
        new CommandMetadata("zrangebyscore", -4, new[] { "readonly" }, 1, 1, 1),
        new CommandMetadata("zrevrangebyscore", -4, new[] { "readonly" }, 1, 1, 1),
        new CommandMetadata("zcount", 4, new[] { "readonly", "fast" }, 1, 1, 1),
        new CommandMetadata("zincrby", 4, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("zpopmin", -2, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("zpopmax", -2, new[] { "write", "fast" }, 1, 1, 1),
        new CommandMetadata("zscan", -3, new[] { "readonly" }, 1, 1, 1)
    };

    /// <summary>
    /// 处理 RESP 命令。
    /// </summary>
    public virtual RedisValue Process(RedisSessionClient session, RedisDatabase database, RedisValue request, RedisServerOption option = null)
        => this.Process((IRedisServerSession)session, database, request, option);

    /// <summary>处理与承载无关的 RESP 命令。</summary>
    public virtual RedisValue Process(IRedisServerSession session, RedisDatabase database, RedisValue request, RedisServerOption option = null)
    {
        if (request is null)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrProtocolErrorExpectedArrayCommand);
        }

        if (request.IsError)
        {
            return request;
        }

        if (request.Kind != RedisValueKind.Array || request.Items.Count == 0 || !request.TryGetStringArgument(0, out var rawCommand))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrProtocolErrorExpectedArrayCommand);
        }

        Interlocked.Increment(ref this.m_totalCommandsProcessed);
        var command = rawCommand.ToUpperInvariant();

        try
        {
            if (command == "AUTH")
            {
                return session is RedisSessionClient legacy ? this.Auth(legacy, request, option) : this.Auth(session, request, option);
            }

            if (command == "HELLO")
            {
                return this.Hello(session, request, option);
            }

            if (command == "QUIT")
            {
                return RedisValue.Ok;
            }

            if (command == "RESET")
            {
                return this.Reset(session);
            }

            if (option?.Password is not null && session is not null && !session.IsAuthenticated)
            {
                return RedisValue.Error(TouchSocket.Core.Strings.RedisNoAuthAuthenticationRequired);
            }

            var activeDb = database.GetDatabase(session?.DatabaseIndex ?? 0);

            switch (command)
            {
                // Connection / Server
                case "PING": return this.Ping(request);
                case "ECHO": return this.Echo(request);
                case "SELECT": return this.Select(session, request, option);
                case "CLIENT": return this.Client(session, request);
                case "CONFIG": return this.Config(request, option);
                case "COMMAND": return this.Command(request);
                case "CLUSTER": return this.Cluster(request);
                case "INFO": return this.Info(database, request);
                case "ROLE": return this.Role(request);
                case "TIME": return this.Time(request);
                case "MODULE": return this.Module(request);
                case "ACL": return this.Acl(request, option);
                case "MEMORY": return this.Memory(activeDb, request);
                case "OBJECT": return this.ObjectCommand(activeDb, request);
                case "DBSIZE": return RedisValue.IntegerValue(activeDb.Count);
                case "FLUSHDB":
                    activeDb.Clear();
                    return RedisValue.Ok;
                case "FLUSHALL":
                    database.ClearAll();
                    return RedisValue.Ok;
                case "SAVE": return RedisValue.Ok;
                case "BGSAVE": return RedisValue.SimpleString("Background saving started");
                case "LASTSAVE": return RedisValue.IntegerValue(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                case "REPLICAOF":
                case "SLAVEOF":
                case "FAILOVER":
                case "READONLY":
                case "READWRITE":
                    return RedisValue.Ok;

                // Key
                case "DEL":
                case "UNLINK": return this.Delete(activeDb, request);
                case "EXISTS": return this.Exists(activeDb, request);
                case "TYPE": return this.Type(activeDb, request);
                case "EXPIRE": return this.Expire(activeDb, request);
                case "PEXPIRE": return this.PExpire(activeDb, request);
                case "EXPIREAT": return this.ExpireAt(activeDb, request, false);
                case "PEXPIREAT": return this.ExpireAt(activeDb, request, true);
                case "TTL": return this.Ttl(activeDb, request);
                case "PTTL": return this.PTtl(activeDb, request);
                case "PERSIST": return this.Persist(activeDb, request);
                case "KEYS": return this.Keys(activeDb, request);
                case "SCAN": return this.Scan(activeDb, request);
                case "RENAME": return this.Rename(activeDb, request, false);
                case "RENAMENX": return this.Rename(activeDb, request, true);
                case "RANDOMKEY": return this.RandomKey(activeDb, request);

                // String
                case "GET": return this.Get(activeDb, request);
                case "SET": return this.Set(activeDb, request);
                case "SETEX": return this.SetEx(activeDb, request, false);
                case "PSETEX": return this.SetEx(activeDb, request, true);
                case "SETNX": return this.SetNx(activeDb, request);
                case "GETSET": return this.GetSet(activeDb, request);
                case "GETDEL": return this.GetDel(activeDb, request);
                case "GETEX": return this.GetEx(activeDb, request);
                case "MGET": return this.MGet(activeDb, request);
                case "MSET": return this.MSet(activeDb, request);
                case "MSETNX": return this.MSetNx(activeDb, request);
                case "INCR": return this.Increment(activeDb, request, 1);
                case "DECR": return this.Increment(activeDb, request, -1);
                case "INCRBY": return this.IncrementBy(activeDb, request, 1);
                case "DECRBY": return this.IncrementBy(activeDb, request, -1);
                case "INCRBYFLOAT": return this.IncrementByFloat(activeDb, request);
                case "APPEND": return this.Append(activeDb, request);
                case "STRLEN": return this.StrLen(activeDb, request);
                case "GETRANGE": return this.GetRange(activeDb, request);
                case "SETRANGE": return this.SetRange(activeDb, request);

                // List
                case "LPUSH": return this.ListPush(activeDb, request, true);
                case "RPUSH": return this.ListPush(activeDb, request, false);
                case "LPUSHX": return this.ListPushEx(activeDb, request, true, true);
                case "RPUSHX": return this.ListPushEx(activeDb, request, false, true);
                case "LPOP": return this.ListPop(activeDb, request, true);
                case "RPOP": return this.ListPop(activeDb, request, false);
                case "LLEN": return this.ListLength(activeDb, request);
                case "LRANGE": return this.ListRange(activeDb, request);
                case "LINDEX": return this.ListIndex(activeDb, request);
                case "LSET": return this.ListSet(activeDb, request);
                case "LREM": return this.ListRemove(activeDb, request);
                case "LTRIM": return this.ListTrim(activeDb, request);
                case "RPOPLPUSH": return this.RightPopLeftPush(activeDb, request);
                case "LMOVE": return this.ListMove(activeDb, request);

                // Hash
                case "HSET": return this.HashSet(activeDb, request, false);
                case "HMSET": return this.HashSet(activeDb, request, true);
                case "HSETNX": return this.HashSetNx(activeDb, request);
                case "HGET": return this.HashGet(activeDb, request);
                case "HMGET": return this.HashMultiGet(activeDb, request);
                case "HDEL": return this.HashDelete(activeDb, request);
                case "HEXISTS": return this.HashExists(activeDb, request);
                case "HLEN": return this.HashLength(activeDb, request);
                case "HKEYS": return this.HashKeys(activeDb, request);
                case "HVALS": return this.HashValues(activeDb, request);
                case "HGETALL": return this.HashGetAll(activeDb, request);
                case "HINCRBY": return this.HashIncrementBy(activeDb, request);
                case "HINCRBYFLOAT": return this.HashIncrementByFloat(activeDb, request);
                case "HSCAN": return this.HashScan(activeDb, request);

                // Set
                case "SADD": return this.SetAdd(activeDb, request);
                case "SREM": return this.SetRemove(activeDb, request);
                case "SMEMBERS": return this.SetMembers(activeDb, request);
                case "SISMEMBER": return this.SetIsMember(activeDb, request);
                case "SMISMEMBER": return this.SetMultiIsMember(activeDb, request);
                case "SCARD": return this.SetCard(activeDb, request);
                case "SPOP": return this.SetPop(activeDb, request);
                case "SRANDMEMBER": return this.SetRandomMember(activeDb, request);
                case "SUNION": return this.SetCombine(activeDb, request, 0);
                case "SINTER": return this.SetCombine(activeDb, request, 1);
                case "SDIFF": return this.SetCombine(activeDb, request, 2);
                case "SSCAN": return this.SetScan(activeDb, request);

                // SortedSet
                case "ZADD": return this.SortedSetAdd(activeDb, request);
                case "ZCARD": return this.SortedSetLength(activeDb, request);
                case "ZREM": return this.SortedSetRemove(activeDb, request);
                case "ZSCORE": return this.SortedSetScore(activeDb, request);
                case "ZRANK": return this.SortedSetRank(activeDb, request, false);
                case "ZREVRANK": return this.SortedSetRank(activeDb, request, true);
                case "ZRANGE": return this.SortedSetRange(activeDb, request, false);
                case "ZREVRANGE": return this.SortedSetRange(activeDb, request, true);
                case "ZRANGEBYSCORE": return this.SortedSetRangeByScore(activeDb, request, false);
                case "ZREVRANGEBYSCORE": return this.SortedSetRangeByScore(activeDb, request, true);
                case "ZCOUNT": return this.SortedSetCount(activeDb, request);
                case "ZINCRBY": return this.SortedSetIncrementBy(activeDb, request);
                case "ZPOPMIN": return this.SortedSetPop(activeDb, request, false);
                case "ZPOPMAX": return this.SortedSetPop(activeDb, request, true);
                case "ZSCAN": return this.SortedSetScan(activeDb, request);

                default:
                    return BuildUnknownCommandError(rawCommand, request);
            }
        }
        catch (Exception ex)
        {
            return RedisValue.Error(ex.Message);
        }
    }

    #region Connection & Server Commands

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
            if ((string.IsNullOrEmpty(option.UserName) || string.Equals(option.UserName, "default", StringComparison.Ordinal))
                && request.TryGetStringArgument(1, out var password)
                && password == option.Password)
            {
                if (session is not null)
                {
                    session.IsAuthenticated = true;
                }
                return RedisValue.Ok;
            }
        }
        else if (request.Items.Count == 3)
        {
            var expectedUser = string.IsNullOrEmpty(option.UserName) ? "default" : option.UserName;
            if (request.TryGetStringArgument(1, out var userName)
                && request.TryGetStringArgument(2, out var password)
                && string.Equals(userName, expectedUser, StringComparison.Ordinal)
                && password == option.Password)
            {
                if (session is not null)
                {
                    session.IsAuthenticated = true;
                }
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
    /// 处理 HELLO 命令（支持 RESP2 握手与内联 AUTH/SETNAME，遇到 RESP3 返回 NOPROTO 以便客户端回退）。
    /// </summary>
    protected virtual RedisValue Hello(IRedisServerSession session, RedisValue request, RedisServerOption option)
    {
        long protoVersion = 2;
        if (request.Items.Count >= 2)
        {
            if (!request.TryGetInt64Argument(1, out protoVersion) || protoVersion != 2)
            {
                return RedisValue.Error(TouchSocket.Core.Strings.RedisErrNoProto);
            }
        }

        string clientName = null;
        var hasClientName = false;
        var authenticatedInHello = false;

        for (var i = 2; i < request.Items.Count;)
        {
            if (request.ArgumentEquals(i, "AUTH"))
            {
                if (i + 2 >= request.Items.Count
                    || !request.TryGetStringArgument(i + 1, out var userName)
                    || !request.TryGetStringArgument(i + 2, out var password))
                {
                    return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
                }

                if (option?.Password is null)
                {
                    if (!string.Equals(userName, "default", StringComparison.Ordinal) || !string.IsNullOrEmpty(password))
                    {
                        return RedisValue.Error(TouchSocket.Core.Strings.RedisWrongPassInvalidCredentials);
                    }
                }
                else
                {
                    var expectedUser = string.IsNullOrEmpty(option.UserName) ? "default" : option.UserName;
                    if (!string.Equals(userName, expectedUser, StringComparison.Ordinal) || password != option.Password)
                    {
                        return RedisValue.Error(TouchSocket.Core.Strings.RedisWrongPassInvalidCredentials);
                    }
                    authenticatedInHello = true;
                }

                i += 3;
            }
            else if (request.ArgumentEquals(i, "SETNAME"))
            {
                if (i + 1 >= request.Items.Count || !request.TryGetStringArgument(i + 1, out clientName))
                {
                    return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
                }

                hasClientName = true;
                i += 2;
            }
            else
            {
                return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
            }
        }

        if (authenticatedInHello && session is not null)
        {
            session.IsAuthenticated = true;
        }

        if (option?.Password is not null && session is not null && !session.IsAuthenticated)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisNoAuthHelloRequired);
        }

        if (hasClientName && session is not null)
        {
            session.ClientName = clientName;
        }

        var clientId = session?.ClientId ?? 1;
        return RedisValue.Array(
            RedisValue.BulkString("server"), RedisValue.BulkString("redis"),
            RedisValue.BulkString("version"), RedisValue.BulkString(RedisCompatVersion),
            RedisValue.BulkString("proto"), RedisValue.IntegerValue(protoVersion),
            RedisValue.BulkString("id"), RedisValue.IntegerValue(clientId),
            RedisValue.BulkString("mode"), RedisValue.BulkString("standalone"),
            RedisValue.BulkString("role"), RedisValue.BulkString("master"),
            RedisValue.BulkString("modules"), RedisValue.Array());
    }

    /// <summary>
    /// 处理 RESET 命令。
    /// </summary>
    protected virtual RedisValue Reset(IRedisServerSession session)
    {
        if (session is not null)
        {
            session.DatabaseIndex = 0;
            session.ClientName = null;
            session.IsAuthenticated = false;
        }

        return RedisValue.SimpleString("RESET");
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

        if (request.Items.Count == 2 && request.TryGetBytesArgument(1, out var bytes))
        {
            return RedisValue.BulkString(bytes);
        }

        return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("ping"));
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
    /// 处理 SELECT 命令。
    /// </summary>
    protected virtual RedisValue Select(IRedisServerSession session, RedisValue request, RedisServerOption option)
    {
        if (option?.AcceptSelectCommand == false)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSelectIsDisabled);
        }

        if (request.Items.Count != 2)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("select"));
        }

        if (!request.TryGetInt64Argument(1, out var dbIndex))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
        }

        var dbCount = GetDatabaseCount(option);
        if (dbIndex < 0 || dbIndex >= dbCount)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrDbIndexOutOfRange);
        }

        if (session is not null)
        {
            session.DatabaseIndex = (int)dbIndex;
        }

        return RedisValue.Ok;
    }

    /// <summary>
    /// 处理 CLIENT 子命令。
    /// </summary>
    protected virtual RedisValue Client(IRedisServerSession session, RedisValue request)
    {
        if (request.Items.Count < 2 || !request.TryGetStringArgument(1, out var subCommand))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("client"));
        }

        switch (subCommand.ToUpperInvariant())
        {
            case "ID":
                if (request.Items.Count != 2)
                {
                    return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("client|id"));
                }
                return RedisValue.IntegerValue(session?.ClientId ?? 1);

            case "SETNAME":
                if (request.Items.Count != 3 || !request.TryGetStringArgument(2, out var name))
                {
                    return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("client|setname"));
                }
                if (session is not null)
                {
                    session.ClientName = name;
                }
                return RedisValue.Ok;

            case "GETNAME":
                if (request.Items.Count != 2)
                {
                    return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("client|getname"));
                }
                return string.IsNullOrEmpty(session?.ClientName) ? RedisValue.NullBulkString : RedisValue.BulkString(session.ClientName);

            case "SETINFO":
                if (request.Items.Count != 4
                    || !request.TryGetStringArgument(2, out var attr)
                    || !request.TryGetStringArgument(3, out var attrVal))
                {
                    return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("client|setinfo"));
                }
                if (session is not null)
                {
                    if (string.Equals(attr, "LIB-NAME", StringComparison.OrdinalIgnoreCase))
                    {
                        session.ClientLibName = attrVal;
                    }
                    else if (string.Equals(attr, "LIB-VER", StringComparison.OrdinalIgnoreCase))
                    {
                        session.ClientLibVersion = attrVal;
                    }
                }
                return RedisValue.Ok;

            case "INFO":
            case "LIST":
                return RedisValue.BulkString(FormatClientInfoLine(session));

            case "CAPA":
            case "NO-EVICT":
            case "NO-TOUCH":
            case "REPLY":
            case "TRACKING":
                return RedisValue.Ok;

            case "HELP":
                return RedisValue.Array(
                    RedisValue.BulkString("CLIENT ID"),
                    RedisValue.BulkString("CLIENT GETNAME"),
                    RedisValue.BulkString("CLIENT SETNAME <name>"),
                    RedisValue.BulkString("CLIENT SETINFO <LIB-NAME|LIB-VER> <value>"),
                    RedisValue.BulkString("CLIENT INFO"),
                    RedisValue.BulkString("CLIENT LIST"));

            default:
                return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisUnknownSubcommand(subCommand, "CLIENT"));
        }
    }

    /// <summary>
    /// 处理 CONFIG 子命令。
    /// </summary>
    protected virtual RedisValue Config(RedisValue request, RedisServerOption option)
    {
        if (request.Items.Count < 2 || !request.TryGetStringArgument(1, out var subCommand))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("config"));
        }

        switch (subCommand.ToUpperInvariant())
        {
            case "GET":
                if (request.Items.Count < 3)
                {
                    return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("config|get"));
                }

                var configs = GetServerConfigs(option);
                var result = new List<RedisValue>();
                for (var p = 2; p < request.Items.Count; p++)
                {
                    if (!request.TryGetStringArgument(p, out var pattern))
                    {
                        continue;
                    }

                    for (var i = 0; i < configs.Length; i++)
                    {
                        if (RedisGlob.IsMatch(configs[i].Key, pattern, true))
                        {
                            result.Add(RedisValue.BulkString(configs[i].Key));
                            result.Add(RedisValue.BulkString(configs[i].Value));
                        }
                    }
                }

                return RedisValue.Array(result.ToArray());

            case "SET":
                if (request.Items.Count < 4 || (request.Items.Count - 2) % 2 != 0)
                {
                    return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("config|set"));
                }
                return RedisValue.Ok;

            case "RESETSTAT":
            case "REWRITE":
                return RedisValue.Ok;

            case "HELP":
                return RedisValue.Array(
                    RedisValue.BulkString("CONFIG GET <pattern>"),
                    RedisValue.BulkString("CONFIG SET <parameter> <value>"),
                    RedisValue.BulkString("CONFIG RESETSTAT"));

            default:
                return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisUnknownSubcommand(subCommand, "CONFIG"));
        }
    }

    /// <summary>
    /// 处理 COMMAND 子命令。
    /// </summary>
    protected virtual RedisValue Command(RedisValue request)
    {
        if (request.Items.Count == 1)
        {
            var all = new RedisValue[s_commands.Length];
            for (var i = 0; i < s_commands.Length; i++)
            {
                all[i] = s_commands[i].ToRedisValue();
            }
            return RedisValue.Array(all);
        }

        if (!request.TryGetStringArgument(1, out var subCommand))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
        }

        switch (subCommand.ToUpperInvariant())
        {
            case "COUNT":
                return RedisValue.IntegerValue(s_commands.Length);

            case "LIST":
                var names = new RedisValue[s_commands.Length];
                for (var i = 0; i < s_commands.Length; i++)
                {
                    names[i] = RedisValue.BulkString(s_commands[i].Name);
                }
                return RedisValue.Array(names);

            case "INFO":
                var infos = new RedisValue[request.Items.Count - 2];
                for (var i = 2; i < request.Items.Count; i++)
                {
                    if (request.TryGetStringArgument(i, out var name))
                    {
                        infos[i - 2] = FindCommandInfo(name) ?? RedisValue.NullArray;
                    }
                    else
                    {
                        infos[i - 2] = RedisValue.NullArray;
                    }
                }
                return RedisValue.Array(infos);

            case "DOCS":
            case "GETKEYS":
                return RedisValue.Array();

            default:
                return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisUnknownSubcommand(subCommand, "COMMAND"));
        }
    }

    /// <summary>
    /// 处理 CLUSTER 命令（单机模式返回标准禁用错误以便客户端识别非集群实例）。
    /// </summary>
    protected virtual RedisValue Cluster(RedisValue request)
    {
        if (request.Items.Count < 2)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("cluster"));
        }

        return RedisValue.Error(TouchSocket.Core.Strings.RedisErrClusterDisabled);
    }

    /// <summary>
    /// 处理 INFO 命令。
    /// </summary>
    protected virtual RedisValue Info(RedisValue request)
        => this.Info(null, request);

    /// <summary>
    /// 处理带数据库统计的 INFO 命令。
    /// </summary>
    protected virtual RedisValue Info(RedisDatabase database, RedisValue request)
    {
        var sections = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (request.Items.Count == 1)
        {
            sections.Add("default");
        }
        else
        {
            for (var i = 1; i < request.Items.Count; i++)
            {
                if (request.TryGetStringArgument(i, out var sec))
                {
                    sections.Add(sec);
                }
            }
        }

        var includeAll = sections.Contains("default") || sections.Contains("all") || sections.Contains("everything");
        var uptimeSeconds = Math.Max(0, (long)(DateTime.UtcNow - this.m_startedUtc).TotalSeconds);
        var sb = new StringBuilder(512);

        if (includeAll || sections.Contains("server"))
        {
            AppendSectionHeader(sb, "Server");
            sb.Append("redis_version:").Append(RedisCompatVersion).Append("\r\n");
            sb.Append("redis_mode:standalone\r\n");
            sb.Append("os:TouchSocket\r\n");
            sb.Append("arch_bits:").Append(IntPtr.Size * 8).Append("\r\n");
            sb.Append("tcp_port:6379\r\n");
            sb.Append("uptime_in_seconds:").Append(uptimeSeconds).Append("\r\n");
            sb.Append("uptime_in_days:").Append(uptimeSeconds / 86400).Append("\r\n");
            sb.Append("hz:10\r\n");
        }

        if (includeAll || sections.Contains("clients"))
        {
            AppendSectionHeader(sb, "Clients");
            sb.Append("connected_clients:1\r\n");
            sb.Append("blocked_clients:0\r\n");
        }

        if (includeAll || sections.Contains("memory"))
        {
            var memory = GC.GetTotalMemory(false);
            AppendSectionHeader(sb, "Memory");
            sb.Append("used_memory:").Append(memory).Append("\r\n");
            sb.Append("used_memory_human:").AppendFormat(CultureInfo.InvariantCulture, "{0:F2}M", memory / (1024.0 * 1024.0)).Append("\r\n");
            sb.Append("maxmemory:0\r\n");
            sb.Append("maxmemory_policy:noeviction\r\n");
        }

        if (includeAll || sections.Contains("persistence"))
        {
            AppendSectionHeader(sb, "Persistence");
            sb.Append("loading:0\r\n");
            sb.Append("rdb_changes_since_last_save:0\r\n");
            sb.Append("aof_enabled:0\r\n");
        }

        if (includeAll || sections.Contains("stats"))
        {
            AppendSectionHeader(sb, "Stats");
            sb.Append("total_connections_received:1\r\n");
            sb.Append("total_commands_processed:").Append(Interlocked.Read(ref this.m_totalCommandsProcessed)).Append("\r\n");
        }

        if (includeAll || sections.Contains("replication"))
        {
            AppendSectionHeader(sb, "Replication");
            sb.Append("role:master\r\n");
            sb.Append("connected_slaves:0\r\n");
        }

        if (includeAll || sections.Contains("cpu"))
        {
            AppendSectionHeader(sb, "CPU");
            sb.Append("used_cpu_sys:0.000000\r\n");
            sb.Append("used_cpu_user:0.000000\r\n");
        }

        if (includeAll || sections.Contains("modules"))
        {
            AppendSectionHeader(sb, "Modules");
        }

        if (includeAll || sections.Contains("cluster"))
        {
            AppendSectionHeader(sb, "Cluster");
            sb.Append("cluster_enabled:0\r\n");
        }

        if (includeAll || sections.Contains("keyspace"))
        {
            AppendSectionHeader(sb, "Keyspace");
            if (database is not null)
            {
                var stats = database.GetKeyspaceStats();
                for (var i = 0; i < stats.Count; i++)
                {
                    sb.Append("db").Append(stats[i].DatabaseIndex)
                        .Append(":keys=").Append(stats[i].Keys)
                        .Append(",expires=").Append(stats[i].Expires)
                        .Append(",avg_ttl=0\r\n");
                }
            }
        }

        return RedisValue.BulkString(sb.ToString());
    }

    /// <summary>
    /// 处理 ROLE 命令。
    /// </summary>
    protected virtual RedisValue Role(RedisValue request)
    {
        if (request.Items.Count != 1)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("role"));
        }

        return RedisValue.Array(
            RedisValue.BulkString("master"),
            RedisValue.IntegerValue(0),
            RedisValue.Array());
    }

    /// <summary>
    /// 处理 TIME 命令。
    /// </summary>
    protected virtual RedisValue Time(RedisValue request)
    {
        if (request.Items.Count != 1)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("time"));
        }

        var now = DateTimeOffset.UtcNow;
        var seconds = now.ToUnixTimeSeconds();
        var microseconds = (now.Ticks % TimeSpan.TicksPerSecond) / 10;
        return RedisValue.Array(
            RedisValue.BulkString(seconds.ToString(CultureInfo.InvariantCulture)),
            RedisValue.BulkString(microseconds.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>
    /// 处理 MODULE 命令。
    /// </summary>
    protected virtual RedisValue Module(RedisValue request)
    {
        if (request.Items.Count < 2 || !request.TryGetStringArgument(1, out var subCommand))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("module"));
        }

        if (string.Equals(subCommand, "LIST", StringComparison.OrdinalIgnoreCase))
        {
            return RedisValue.Array();
        }

        return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisUnknownSubcommand(subCommand, "MODULE"));
    }

    /// <summary>
    /// 处理 ACL 命令。
    /// </summary>
    protected virtual RedisValue Acl(RedisValue request, RedisServerOption option)
    {
        if (request.Items.Count < 2 || !request.TryGetStringArgument(1, out var subCommand))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("acl"));
        }

        var user = string.IsNullOrEmpty(option?.UserName) ? "default" : option.UserName;
        switch (subCommand.ToUpperInvariant())
        {
            case "WHOAMI":
                return RedisValue.BulkString(user);
            case "USERS":
                return RedisValue.Array(RedisValue.BulkString(user));
            case "LIST":
                var passFlag = option?.Password is null ? "nopass" : "#configured";
                return RedisValue.Array(RedisValue.BulkString($"user {user} on {passFlag} ~* &* +@all"));
            case "CAT":
                return RedisValue.Array(
                    RedisValue.BulkString("read"),
                    RedisValue.BulkString("write"),
                    RedisValue.BulkString("string"),
                    RedisValue.BulkString("list"),
                    RedisValue.BulkString("hash"),
                    RedisValue.BulkString("set"),
                    RedisValue.BulkString("sortedset"),
                    RedisValue.BulkString("keyspace"),
                    RedisValue.BulkString("connection"),
                    RedisValue.BulkString("admin"));
            default:
                return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisUnknownSubcommand(subCommand, "ACL"));
        }
    }

    /// <summary>
    /// 处理 MEMORY 命令。
    /// </summary>
    protected virtual RedisValue Memory(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count < 2 || !request.TryGetStringArgument(1, out var subCommand))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("memory"));
        }

        switch (subCommand.ToUpperInvariant())
        {
            case "USAGE":
                if (request.Items.Count < 3 || !request.TryGetStringArgument(2, out var key))
                {
                    return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("memory|usage"));
                }
                var usage = database.EstimateMemoryUsage(key);
                return usage.HasValue ? RedisValue.IntegerValue(usage.Value) : RedisValue.NullBulkString;

            case "DOCTOR":
                return RedisValue.BulkString("Sam, I have no memory problems");

            case "PURGE":
                return RedisValue.Ok;

            default:
                return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisUnknownSubcommand(subCommand, "MEMORY"));
        }
    }

    /// <summary>
    /// 处理 OBJECT 命令。
    /// </summary>
    protected virtual RedisValue ObjectCommand(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count < 3 || !request.TryGetStringArgument(1, out var subCommand) || !request.TryGetStringArgument(2, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("object"));
        }

        switch (subCommand.ToUpperInvariant())
        {
            case "ENCODING":
                var encoding = database.GetKeyEncoding(key);
                return encoding is null ? RedisValue.NullBulkString : RedisValue.BulkString(encoding);

            case "IDLETIME":
                return database.Exists(key) ? RedisValue.IntegerValue(0) : RedisValue.NullBulkString;

            case "REFCOUNT":
                return database.Exists(key) ? RedisValue.IntegerValue(1) : RedisValue.NullBulkString;

            case "FREQ":
                return database.Exists(key) ? RedisValue.IntegerValue(0) : RedisValue.NullBulkString;

            default:
                return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisUnknownSubcommand(subCommand, "OBJECT"));
        }
    }

    #endregion

    #region Key Commands

    /// <summary>
    /// 处理 DEL 与 UNLINK 命令。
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
    /// 处理 TYPE 命令。
    /// </summary>
    protected virtual RedisValue Type(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 2 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("type"));
        }

        return RedisValue.SimpleString(database.GetKeyType(key));
    }

    /// <summary>
    /// 处理 EXPIRE 命令。
    /// </summary>
    protected virtual RedisValue Expire(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count < 3 || request.Items.Count > 4 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("expire"));
        }

        if (!request.TryGetInt64Argument(2, out var seconds))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
        }

        if (!TryParseExpireCondition(request, 3, out var condition))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
        }

        var expireAtTicks = DateTime.UtcNow.AddSeconds(seconds).Ticks;
        return RedisValue.IntegerValue(database.SetExpireAt(key, expireAtTicks, condition) ? 1 : 0);
    }

    /// <summary>
    /// 处理 PEXPIRE 命令。
    /// </summary>
    protected virtual RedisValue PExpire(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count < 3 || request.Items.Count > 4 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("pexpire"));
        }

        if (!request.TryGetInt64Argument(2, out var milliseconds))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
        }

        if (!TryParseExpireCondition(request, 3, out var condition))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
        }

        var expireAtTicks = DateTime.UtcNow.AddMilliseconds(milliseconds).Ticks;
        return RedisValue.IntegerValue(database.SetExpireAt(key, expireAtTicks, condition) ? 1 : 0);
    }

    /// <summary>
    /// 处理 EXPIREAT 与 PEXPIREAT 命令。
    /// </summary>
    protected virtual RedisValue ExpireAt(RedisDatabase database, RedisValue request, bool milliseconds)
    {
        var cmdName = milliseconds ? "pexpireat" : "expireat";
        if (request.Items.Count < 3 || request.Items.Count > 4 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments(cmdName));
        }

        if (!request.TryGetInt64Argument(2, out var timestamp))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
        }

        if (!TryParseExpireCondition(request, 3, out var condition))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
        }

        var expireAtTicks = milliseconds
            ? DateTimeOffset.FromUnixTimeMilliseconds(timestamp).UtcTicks
            : DateTimeOffset.FromUnixTimeSeconds(timestamp).UtcTicks;
        return RedisValue.IntegerValue(database.SetExpireAt(key, expireAtTicks, condition) ? 1 : 0);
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
    /// 处理 PTTL 命令。
    /// </summary>
    protected virtual RedisValue PTtl(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 2 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("pttl"));
        }

        return RedisValue.IntegerValue(database.PTtl(key));
    }

    /// <summary>
    /// 处理 PERSIST 命令。
    /// </summary>
    protected virtual RedisValue Persist(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 2 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("persist"));
        }

        return RedisValue.IntegerValue(database.Persist(key) ? 1 : 0);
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
    /// 处理 SCAN 命令。
    /// </summary>
    protected virtual RedisValue Scan(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count < 2)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("scan"));
        }

        if (!request.TryGetInt64Argument(1, out var cursor) || cursor < 0)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrInvalidCursor);
        }

        if (!TryParseScanOptions(request, 2, true, out var pattern, out var count, out var typeFilter))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
        }

        var keys = database.Scan(cursor, pattern, count, typeFilter, out var nextCursor);
        var keyValues = new RedisValue[keys.Length];
        for (var i = 0; i < keys.Length; i++)
        {
            keyValues[i] = RedisValue.BulkString(keys[i]);
        }

        return RedisValue.Array(
            RedisValue.BulkString(nextCursor.ToString(CultureInfo.InvariantCulture)),
            RedisValue.Array(keyValues));
    }

    /// <summary>
    /// 处理 RENAME 与 RENAMENX 命令。
    /// </summary>
    protected virtual RedisValue Rename(RedisDatabase database, RedisValue request, bool onlyIfNotExists)
    {
        var cmdName = onlyIfNotExists ? "renamenx" : "rename";
        if (request.Items.Count != 3
            || !request.TryGetStringArgument(1, out var key)
            || !request.TryGetStringArgument(2, out var newKey))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments(cmdName));
        }

        var renamed = database.Rename(key, newKey, onlyIfNotExists);
        return onlyIfNotExists ? RedisValue.IntegerValue(renamed ? 1 : 0) : RedisValue.Ok;
    }

    /// <summary>
    /// 处理 RANDOMKEY 命令。
    /// </summary>
    protected virtual RedisValue RandomKey(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 1)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("randomkey"));
        }

        var key = database.RandomKey();
        return key is null ? RedisValue.NullBulkString : RedisValue.BulkString(key);
    }

    #endregion

    #region String Commands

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
    /// 处理 SET 命令（支持 NX/XX/GET/EX/PX/EXAT/PXAT/KEEPTTL）。
    /// </summary>
    protected virtual RedisValue Set(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count < 3 || !request.TryGetStringArgument(1, out var key) || !request.TryGetBytesArgument(2, out var value))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("set"));
        }

        long? expireAtTicks = null;
        var hasExpiryOption = false;
        var keepTtl = false;
        var nx = false;
        var xx = false;
        var get = false;

        for (var i = 3; i < request.Items.Count;)
        {
            if (request.ArgumentEquals(i, "NX"))
            {
                if (xx)
                {
                    return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
                }
                nx = true;
                i++;
            }
            else if (request.ArgumentEquals(i, "XX"))
            {
                if (nx)
                {
                    return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
                }
                xx = true;
                i++;
            }
            else if (request.ArgumentEquals(i, "GET"))
            {
                get = true;
                i++;
            }
            else if (request.ArgumentEquals(i, "KEEPTTL"))
            {
                if (hasExpiryOption)
                {
                    return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
                }
                hasExpiryOption = true;
                keepTtl = true;
                i++;
            }
            else if (request.ArgumentEquals(i, "EX"))
            {
                if (hasExpiryOption || i + 1 >= request.Items.Count)
                {
                    return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
                }
                if (!request.TryGetInt64Argument(i + 1, out var seconds))
                {
                    return RedisValue.Error(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
                }
                if (seconds <= 0)
                {
                    return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisInvalidExpireTime("set"));
                }
                hasExpiryOption = true;
                expireAtTicks = DateTime.UtcNow.AddSeconds(seconds).Ticks;
                i += 2;
            }
            else if (request.ArgumentEquals(i, "PX"))
            {
                if (hasExpiryOption || i + 1 >= request.Items.Count)
                {
                    return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
                }
                if (!request.TryGetInt64Argument(i + 1, out var milliseconds))
                {
                    return RedisValue.Error(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
                }
                if (milliseconds <= 0)
                {
                    return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisInvalidExpireTime("set"));
                }
                hasExpiryOption = true;
                expireAtTicks = DateTime.UtcNow.AddMilliseconds(milliseconds).Ticks;
                i += 2;
            }
            else if (request.ArgumentEquals(i, "EXAT"))
            {
                if (hasExpiryOption || i + 1 >= request.Items.Count)
                {
                    return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
                }
                if (!request.TryGetInt64Argument(i + 1, out var ts))
                {
                    return RedisValue.Error(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
                }
                if (ts <= 0)
                {
                    return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisInvalidExpireTime("set"));
                }
                hasExpiryOption = true;
                expireAtTicks = DateTimeOffset.FromUnixTimeSeconds(ts).UtcTicks;
                i += 2;
            }
            else if (request.ArgumentEquals(i, "PXAT"))
            {
                if (hasExpiryOption || i + 1 >= request.Items.Count)
                {
                    return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
                }
                if (!request.TryGetInt64Argument(i + 1, out var tsMs))
                {
                    return RedisValue.Error(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
                }
                if (tsMs <= 0)
                {
                    return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisInvalidExpireTime("set"));
                }
                hasExpiryOption = true;
                expireAtTicks = DateTimeOffset.FromUnixTimeMilliseconds(tsMs).UtcTicks;
                i += 2;
            }
            else
            {
                return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
            }
        }

        var written = database.SetAdvanced(key, value, expireAtTicks, keepTtl, nx, xx, get, out var previous);
        if (get)
        {
            return previous is null ? RedisValue.NullBulkString : RedisValue.BulkString(previous);
        }

        return written ? RedisValue.Ok : RedisValue.NullBulkString;
    }

    /// <summary>
    /// 处理 SETEX 与 PSETEX 命令。
    /// </summary>
    protected virtual RedisValue SetEx(RedisDatabase database, RedisValue request, bool milliseconds)
    {
        var cmdName = milliseconds ? "psetex" : "setex";
        if (request.Items.Count != 4
            || !request.TryGetStringArgument(1, out var key)
            || !request.TryGetBytesArgument(3, out var value))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments(cmdName));
        }

        if (!request.TryGetInt64Argument(2, out var duration))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
        }

        if (duration <= 0)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisInvalidExpireTime(cmdName));
        }

        database.Set(key, value, milliseconds ? TimeSpan.FromMilliseconds(duration) : TimeSpan.FromSeconds(duration));
        return RedisValue.Ok;
    }

    /// <summary>
    /// 处理 SETNX 命令。
    /// </summary>
    protected virtual RedisValue SetNx(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 3 || !request.TryGetStringArgument(1, out var key) || !request.TryGetBytesArgument(2, out var value))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("setnx"));
        }

        var written = database.SetAdvanced(key, value, null, false, true, false, false, out _);
        return RedisValue.IntegerValue(written ? 1 : 0);
    }

    /// <summary>
    /// 处理 GETSET 命令。
    /// </summary>
    protected virtual RedisValue GetSet(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 3 || !request.TryGetStringArgument(1, out var key) || !request.TryGetBytesArgument(2, out var value))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("getset"));
        }

        database.SetAdvanced(key, value, null, false, false, false, true, out var previous);
        return previous is null ? RedisValue.NullBulkString : RedisValue.BulkString(previous);
    }

    /// <summary>
    /// 处理 GETDEL 命令。
    /// </summary>
    protected virtual RedisValue GetDel(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 2 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("getdel"));
        }

        return database.GetDelete(key, out var value) ? RedisValue.BulkString(value) : RedisValue.NullBulkString;
    }

    /// <summary>
    /// 处理 GETEX 命令。
    /// </summary>
    protected virtual RedisValue GetEx(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count < 2 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("getex"));
        }

        long? expireAtTicks = null;
        var persist = false;

        if (request.Items.Count == 3)
        {
            if (request.ArgumentEquals(2, "PERSIST"))
            {
                persist = true;
            }
            else
            {
                return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
            }
        }
        else if (request.Items.Count == 4)
        {
            if (!request.TryGetInt64Argument(3, out var amount))
            {
                return RedisValue.Error(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
            }

            if (amount <= 0)
            {
                return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisInvalidExpireTime("getex"));
            }

            if (request.ArgumentEquals(2, "EX"))
            {
                expireAtTicks = DateTime.UtcNow.AddSeconds(amount).Ticks;
            }
            else if (request.ArgumentEquals(2, "PX"))
            {
                expireAtTicks = DateTime.UtcNow.AddMilliseconds(amount).Ticks;
            }
            else if (request.ArgumentEquals(2, "EXAT"))
            {
                expireAtTicks = DateTimeOffset.FromUnixTimeSeconds(amount).UtcTicks;
            }
            else if (request.ArgumentEquals(2, "PXAT"))
            {
                expireAtTicks = DateTimeOffset.FromUnixTimeMilliseconds(amount).UtcTicks;
            }
            else
            {
                return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
            }
        }
        else if (request.Items.Count != 2)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
        }

        return database.GetWithExpiryUpdate(key, expireAtTicks, persist, out var value)
            ? RedisValue.BulkString(value)
            : RedisValue.NullBulkString;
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
        if (request.Items.Count != 3 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrWrongNumberOfArgumentsForIncrement);
        }

        if (!request.TryGetInt64Argument(2, out var delta))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
        }

        long signedDelta;
        try
        {
            signedDelta = checked(delta * sign);
        }
        catch (OverflowException)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
        }

        return RedisValue.IntegerValue(database.Increment(key, signedDelta));
    }

    /// <summary>
    /// 处理 INCRBYFLOAT 命令。
    /// </summary>
    protected virtual RedisValue IncrementByFloat(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 3 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("incrbyfloat"));
        }

        if (!request.TryGetDoubleArgument(2, out var delta) || double.IsInfinity(delta))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrNotValidFloat);
        }

        var next = database.IncrementByFloat(key, delta);
        return RedisValue.BulkString(RedisDatabase.FormatDouble(next));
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
    /// 处理 MSETNX 命令。
    /// </summary>
    protected virtual RedisValue MSetNx(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count < 3 || (request.Items.Count - 1) % 2 != 0)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("msetnx"));
        }

        var pairs = new List<KeyValuePair<string, byte[]>>((request.Items.Count - 1) / 2);
        for (var i = 1; i < request.Items.Count; i += 2)
        {
            if (!request.TryGetStringArgument(i, out var key) || !request.TryGetBytesArgument(i + 1, out var value))
            {
                return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
            }
            pairs.Add(new KeyValuePair<string, byte[]>(key, value));
        }

        return RedisValue.IntegerValue(database.MSetIfNotExists(pairs) ? 1 : 0);
    }

    /// <summary>
    /// 处理 APPEND 命令。
    /// </summary>
    protected virtual RedisValue Append(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 3 || !request.TryGetStringArgument(1, out var key) || !request.TryGetBytesArgument(2, out var value))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("append"));
        }

        return RedisValue.IntegerValue(database.Append(key, value));
    }

    /// <summary>
    /// 处理 STRLEN 命令。
    /// </summary>
    protected virtual RedisValue StrLen(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 2 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("strlen"));
        }

        return RedisValue.IntegerValue(database.StringLength(key));
    }

    /// <summary>
    /// 处理 GETRANGE 命令。
    /// </summary>
    protected virtual RedisValue GetRange(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 4 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("getrange"));
        }

        if (!request.TryGetInt64Argument(2, out var start) || !request.TryGetInt64Argument(3, out var end))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
        }

        return RedisValue.BulkString(database.GetRange(key, (int)start, (int)end));
    }

    /// <summary>
    /// 处理 SETRANGE 命令。
    /// </summary>
    protected virtual RedisValue SetRange(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 4 || !request.TryGetStringArgument(1, out var key) || !request.TryGetBytesArgument(3, out var value))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("setrange"));
        }

        if (!request.TryGetInt64Argument(2, out var offset) || offset < 0 || offset > int.MaxValue)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
        }

        return RedisValue.IntegerValue(database.SetRange(key, (int)offset, value));
    }

    #endregion

    #region List Commands

    /// <summary>
    /// 处理 LPUSH 和 RPUSH 命令。
    /// </summary>
    protected virtual RedisValue ListPush(RedisDatabase database, RedisValue request, bool left)
        => this.ListPushEx(database, request, left, false);

    private RedisValue ListPushEx(RedisDatabase database, RedisValue request, bool left, bool onlyIfExists)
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

        return RedisValue.IntegerValue(database.ListPush(key, values, left, onlyIfExists));
    }

    /// <summary>
    /// 处理 LPOP 与 RPOP 命令。
    /// </summary>
    protected virtual RedisValue ListPop(RedisDatabase database, RedisValue request, bool left)
    {
        var cmdName = left ? "lpop" : "rpop";
        if (request.Items.Count < 2 || request.Items.Count > 3 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments(cmdName));
        }

        if (request.Items.Count == 2)
        {
            var single = database.ListPop(key, left, 1, out _);
            return single.Length == 0 ? RedisValue.NullBulkString : RedisValue.BulkString(single[0]);
        }

        if (!request.TryGetInt64Argument(2, out var count) || count < 0 || count > int.MaxValue)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
        }

        var popped = database.ListPop(key, left, (int)count, out var keyExisted);
        if (!keyExisted)
        {
            return RedisValue.NullArray;
        }

        var items = new RedisValue[popped.Length];
        for (var i = 0; i < popped.Length; i++)
        {
            items[i] = RedisValue.BulkString(popped[i]);
        }

        return RedisValue.Array(items);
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
        if (request.Items.Count != 4 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("lrange"));
        }

        if (!request.TryGetInt64Argument(2, out var start) || !request.TryGetInt64Argument(3, out var stop))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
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
    /// 处理 LINDEX 命令。
    /// </summary>
    protected virtual RedisValue ListIndex(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 3 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("lindex"));
        }

        if (!request.TryGetInt64Argument(2, out var index))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
        }

        return database.ListIndex(key, (int)index, out var value) ? RedisValue.BulkString(value) : RedisValue.NullBulkString;
    }

    /// <summary>
    /// 处理 LSET 命令。
    /// </summary>
    protected virtual RedisValue ListSet(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 4 || !request.TryGetStringArgument(1, out var key) || !request.TryGetBytesArgument(3, out var value))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("lset"));
        }

        if (!request.TryGetInt64Argument(2, out var index))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
        }

        database.ListSet(key, (int)index, value);
        return RedisValue.Ok;
    }

    /// <summary>
    /// 处理 LREM 命令。
    /// </summary>
    protected virtual RedisValue ListRemove(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 4 || !request.TryGetStringArgument(1, out var key) || !request.TryGetBytesArgument(3, out var element))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("lrem"));
        }

        if (!request.TryGetInt64Argument(2, out var count))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
        }

        return RedisValue.IntegerValue(database.ListRemove(key, count, element));
    }

    /// <summary>
    /// 处理 LTRIM 命令。
    /// </summary>
    protected virtual RedisValue ListTrim(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 4 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("ltrim"));
        }

        if (!request.TryGetInt64Argument(2, out var start) || !request.TryGetInt64Argument(3, out var stop))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
        }

        database.ListTrim(key, (int)start, (int)stop);
        return RedisValue.Ok;
    }

    /// <summary>
    /// 处理 RPOPLPUSH 命令。
    /// </summary>
    protected virtual RedisValue RightPopLeftPush(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 3
            || !request.TryGetStringArgument(1, out var source)
            || !request.TryGetStringArgument(2, out var destination))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("rpoplpush"));
        }

        return database.ListMove(source, destination, false, true, out var moved)
            ? RedisValue.BulkString(moved)
            : RedisValue.NullBulkString;
    }

    /// <summary>
    /// 处理 LMOVE 命令。
    /// </summary>
    protected virtual RedisValue ListMove(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 5
            || !request.TryGetStringArgument(1, out var source)
            || !request.TryGetStringArgument(2, out var destination))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("lmove"));
        }

        bool sourceLeft;
        if (request.ArgumentEquals(3, "LEFT"))
        {
            sourceLeft = true;
        }
        else if (request.ArgumentEquals(3, "RIGHT"))
        {
            sourceLeft = false;
        }
        else
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
        }

        bool destLeft;
        if (request.ArgumentEquals(4, "LEFT"))
        {
            destLeft = true;
        }
        else if (request.ArgumentEquals(4, "RIGHT"))
        {
            destLeft = false;
        }
        else
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
        }

        return database.ListMove(source, destination, sourceLeft, destLeft, out var moved)
            ? RedisValue.BulkString(moved)
            : RedisValue.NullBulkString;
    }

    #endregion

    #region Hash Commands

    /// <summary>
    /// 处理 HSET 与 HMSET 命令。
    /// </summary>
    protected virtual RedisValue HashSet(RedisDatabase database, RedisValue request, bool returnOk)
    {
        var cmdName = returnOk ? "hmset" : "hset";
        if (request.Items.Count < 4 || (request.Items.Count - 2) % 2 != 0 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments(cmdName));
        }

        var entries = new List<KeyValuePair<string, byte[]>>((request.Items.Count - 2) / 2);
        for (var i = 2; i < request.Items.Count; i += 2)
        {
            if (!request.TryGetStringArgument(i, out var field) || !request.TryGetBytesArgument(i + 1, out var value))
            {
                return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
            }

            entries.Add(new KeyValuePair<string, byte[]>(field, value));
        }

        var added = database.HashSet(key, entries);
        return returnOk ? RedisValue.Ok : RedisValue.IntegerValue(added);
    }

    /// <summary>
    /// 处理 HSETNX 命令。
    /// </summary>
    protected virtual RedisValue HashSetNx(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 4
            || !request.TryGetStringArgument(1, out var key)
            || !request.TryGetStringArgument(2, out var field)
            || !request.TryGetBytesArgument(3, out var value))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("hsetnx"));
        }

        return RedisValue.IntegerValue(database.HashSetIfNotExists(key, field, value) ? 1 : 0);
    }

    /// <summary>
    /// 处理 HGET 命令。
    /// </summary>
    protected virtual RedisValue HashGet(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 3
            || !request.TryGetStringArgument(1, out var key)
            || !request.TryGetStringArgument(2, out var field))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("hget"));
        }

        return database.HashGet(key, field, out var value) ? RedisValue.BulkString(value) : RedisValue.NullBulkString;
    }

    /// <summary>
    /// 处理 HMGET 命令。
    /// </summary>
    protected virtual RedisValue HashMultiGet(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count < 3 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("hmget"));
        }

        var fields = new List<string>(request.Items.Count - 2);
        for (var i = 2; i < request.Items.Count; i++)
        {
            if (request.TryGetStringArgument(i, out var field))
            {
                fields.Add(field);
            }
        }

        var values = database.HashMultiGet(key, fields);
        var result = new RedisValue[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            result[i] = values[i] is null ? RedisValue.NullBulkString : RedisValue.BulkString(values[i]);
        }

        return RedisValue.Array(result);
    }

    /// <summary>
    /// 处理 HDEL 命令。
    /// </summary>
    protected virtual RedisValue HashDelete(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count < 3 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("hdel"));
        }

        var fields = new List<string>(request.Items.Count - 2);
        for (var i = 2; i < request.Items.Count; i++)
        {
            if (request.TryGetStringArgument(i, out var field))
            {
                fields.Add(field);
            }
        }

        return RedisValue.IntegerValue(database.HashDelete(key, fields));
    }

    /// <summary>
    /// 处理 HEXISTS 命令。
    /// </summary>
    protected virtual RedisValue HashExists(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 3
            || !request.TryGetStringArgument(1, out var key)
            || !request.TryGetStringArgument(2, out var field))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("hexists"));
        }

        return RedisValue.IntegerValue(database.HashExists(key, field) ? 1 : 0);
    }

    /// <summary>
    /// 处理 HLEN 命令。
    /// </summary>
    protected virtual RedisValue HashLength(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 2 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("hlen"));
        }

        return RedisValue.IntegerValue(database.HashLength(key));
    }

    /// <summary>
    /// 处理 HKEYS 命令。
    /// </summary>
    protected virtual RedisValue HashKeys(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 2 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("hkeys"));
        }

        var fields = database.HashKeys(key);
        var values = new RedisValue[fields.Length];
        for (var i = 0; i < fields.Length; i++)
        {
            values[i] = RedisValue.BulkString(fields[i]);
        }

        return RedisValue.Array(values);
    }

    /// <summary>
    /// 处理 HVALS 命令。
    /// </summary>
    protected virtual RedisValue HashValues(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 2 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("hvals"));
        }

        var rawValues = database.HashValues(key);
        var values = new RedisValue[rawValues.Length];
        for (var i = 0; i < rawValues.Length; i++)
        {
            values[i] = RedisValue.BulkString(rawValues[i]);
        }

        return RedisValue.Array(values);
    }

    /// <summary>
    /// 处理 HGETALL 命令。
    /// </summary>
    protected virtual RedisValue HashGetAll(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 2 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("hgetall"));
        }

        var pairs = database.HashGetAll(key);
        var values = new RedisValue[pairs.Length * 2];
        for (var i = 0; i < pairs.Length; i++)
        {
            values[i * 2] = RedisValue.BulkString(pairs[i].Key);
            values[(i * 2) + 1] = RedisValue.BulkString(pairs[i].Value);
        }

        return RedisValue.Array(values);
    }

    /// <summary>
    /// 处理 HINCRBY 命令。
    /// </summary>
    protected virtual RedisValue HashIncrementBy(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 4
            || !request.TryGetStringArgument(1, out var key)
            || !request.TryGetStringArgument(2, out var field))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("hincrby"));
        }

        if (!request.TryGetInt64Argument(3, out var delta))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
        }

        return RedisValue.IntegerValue(database.HashIncrementBy(key, field, delta));
    }

    /// <summary>
    /// 处理 HINCRBYFLOAT 命令。
    /// </summary>
    protected virtual RedisValue HashIncrementByFloat(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 4
            || !request.TryGetStringArgument(1, out var key)
            || !request.TryGetStringArgument(2, out var field))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("hincrbyfloat"));
        }

        if (!request.TryGetDoubleArgument(3, out var delta) || double.IsInfinity(delta))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrNotValidFloat);
        }

        return RedisValue.BulkString(RedisDatabase.FormatDouble(database.HashIncrementByFloat(key, field, delta)));
    }

    /// <summary>
    /// 处理 HSCAN 命令。
    /// </summary>
    protected virtual RedisValue HashScan(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count < 3 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("hscan"));
        }

        if (!request.TryGetInt64Argument(2, out var cursor) || cursor < 0)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrInvalidCursor);
        }

        if (!TryParseScanOptions(request, 3, false, out var pattern, out var count, out _))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
        }

        var pairs = database.HashScan(key, cursor, pattern, count, out var nextCursor);
        var values = new RedisValue[pairs.Length * 2];
        for (var i = 0; i < pairs.Length; i++)
        {
            values[i * 2] = RedisValue.BulkString(pairs[i].Key);
            values[(i * 2) + 1] = RedisValue.BulkString(pairs[i].Value);
        }

        return RedisValue.Array(
            RedisValue.BulkString(nextCursor.ToString(CultureInfo.InvariantCulture)),
            RedisValue.Array(values));
    }

    #endregion

    #region Set Commands

    /// <summary>
    /// 处理 SADD 命令。
    /// </summary>
    protected virtual RedisValue SetAdd(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count < 3 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("sadd"));
        }

        var members = new List<string>(request.Items.Count - 2);
        for (var i = 2; i < request.Items.Count; i++)
        {
            if (request.TryGetStringArgument(i, out var member))
            {
                members.Add(member);
            }
        }

        return RedisValue.IntegerValue(database.SetAdd(key, members));
    }

    /// <summary>
    /// 处理 SREM 命令。
    /// </summary>
    protected virtual RedisValue SetRemove(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count < 3 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("srem"));
        }

        var members = new List<string>(request.Items.Count - 2);
        for (var i = 2; i < request.Items.Count; i++)
        {
            if (request.TryGetStringArgument(i, out var member))
            {
                members.Add(member);
            }
        }

        return RedisValue.IntegerValue(database.SetRemove(key, members));
    }

    /// <summary>
    /// 处理 SMEMBERS 命令。
    /// </summary>
    protected virtual RedisValue SetMembers(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 2 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("smembers"));
        }

        return StringsToBulkArray(database.SetMembers(key));
    }

    /// <summary>
    /// 处理 SISMEMBER 命令。
    /// </summary>
    protected virtual RedisValue SetIsMember(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 3
            || !request.TryGetStringArgument(1, out var key)
            || !request.TryGetStringArgument(2, out var member))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("sismember"));
        }

        return RedisValue.IntegerValue(database.SetIsMember(key, member) ? 1 : 0);
    }

    /// <summary>
    /// 处理 SMISMEMBER 命令。
    /// </summary>
    protected virtual RedisValue SetMultiIsMember(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count < 3 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("smismember"));
        }

        var result = new RedisValue[request.Items.Count - 2];
        for (var i = 2; i < request.Items.Count; i++)
        {
            var isMember = request.TryGetStringArgument(i, out var member) && database.SetIsMember(key, member);
            result[i - 2] = RedisValue.IntegerValue(isMember ? 1 : 0);
        }

        return RedisValue.Array(result);
    }

    /// <summary>
    /// 处理 SCARD 命令。
    /// </summary>
    protected virtual RedisValue SetCard(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 2 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("scard"));
        }

        return RedisValue.IntegerValue(database.SetLength(key));
    }

    /// <summary>
    /// 处理 SPOP 命令。
    /// </summary>
    protected virtual RedisValue SetPop(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count < 2 || request.Items.Count > 3 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("spop"));
        }

        if (request.Items.Count == 2)
        {
            var single = database.SetPop(key, 1);
            return single.Length == 0 ? RedisValue.NullBulkString : RedisValue.BulkString(single[0]);
        }

        if (!request.TryGetInt64Argument(2, out var count) || count < 0 || count > int.MaxValue)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
        }

        return StringsToBulkArray(database.SetPop(key, (int)count));
    }

    /// <summary>
    /// 处理 SRANDMEMBER 命令。
    /// </summary>
    protected virtual RedisValue SetRandomMember(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count < 2 || request.Items.Count > 3 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("srandmember"));
        }

        if (request.Items.Count == 2)
        {
            var single = database.SetRandomMember(key, 1, false);
            return single.Length == 0 ? RedisValue.NullBulkString : RedisValue.BulkString(single[0]);
        }

        if (!request.TryGetInt64Argument(2, out var count) || count < int.MinValue + 1 || count > int.MaxValue)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
        }

        var allowDuplicates = count < 0;
        var absCount = (int)Math.Abs(count);
        return StringsToBulkArray(database.SetRandomMember(key, absCount, allowDuplicates));
    }

    /// <summary>
    /// 处理 SUNION / SINTER / SDIFF 命令。
    /// </summary>
    protected virtual RedisValue SetCombine(RedisDatabase database, RedisValue request, int mode)
    {
        var cmdName = mode == 0 ? "sunion" : (mode == 1 ? "sinter" : "sdiff");
        if (request.Items.Count < 2)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments(cmdName));
        }

        var keys = new List<string>(request.Items.Count - 1);
        for (var i = 1; i < request.Items.Count; i++)
        {
            if (request.TryGetStringArgument(i, out var key))
            {
                keys.Add(key);
            }
        }

        string[] members;
        switch (mode)
        {
            case 0: members = database.SetUnion(keys); break;
            case 1: members = database.SetIntersect(keys); break;
            default: members = database.SetDiff(keys); break;
        }

        return StringsToBulkArray(members);
    }

    /// <summary>
    /// 处理 SSCAN 命令。
    /// </summary>
    protected virtual RedisValue SetScan(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count < 3 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("sscan"));
        }

        if (!request.TryGetInt64Argument(2, out var cursor) || cursor < 0)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrInvalidCursor);
        }

        if (!TryParseScanOptions(request, 3, false, out var pattern, out var count, out _))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
        }

        var members = database.SetScan(key, cursor, pattern, count, out var nextCursor);
        return RedisValue.Array(
            RedisValue.BulkString(nextCursor.ToString(CultureInfo.InvariantCulture)),
            StringsToBulkArray(members));
    }

    #endregion

    #region SortedSet Commands

    /// <summary>
    /// 处理 ZADD 命令（支持 NX/XX/GT/LT/CH/INCR）。
    /// </summary>
    protected virtual RedisValue SortedSetAdd(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count < 4 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("zadd"));
        }

        var nx = false;
        var xx = false;
        var gt = false;
        var lt = false;
        var ch = false;
        var incr = false;

        var index = 2;
        while (index < request.Items.Count)
        {
            if (request.ArgumentEquals(index, "NX"))
            {
                nx = true;
                index++;
            }
            else if (request.ArgumentEquals(index, "XX"))
            {
                xx = true;
                index++;
            }
            else if (request.ArgumentEquals(index, "GT"))
            {
                gt = true;
                index++;
            }
            else if (request.ArgumentEquals(index, "LT"))
            {
                lt = true;
                index++;
            }
            else if (request.ArgumentEquals(index, "CH"))
            {
                ch = true;
                index++;
            }
            else if (request.ArgumentEquals(index, "INCR"))
            {
                incr = true;
                index++;
            }
            else
            {
                break;
            }
        }

        if ((nx && xx) || (gt && lt) || (nx && (gt || lt)))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
        }

        var remaining = request.Items.Count - index;
        if (remaining < 2 || remaining % 2 != 0)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
        }

        if (incr)
        {
            if (remaining != 2)
            {
                return RedisValue.Error("ERR INCR option supports a single increment-element pair");
            }

            if (!request.TryGetDoubleArgument(index, out var delta)
                || !request.TryGetStringArgument(index + 1, out var member))
            {
                return RedisValue.Error(TouchSocket.Core.Strings.RedisErrNotValidFloat);
            }

            var updated = database.SortedSetIncrementBy(key, member, delta, nx, xx, gt, lt);
            return updated.HasValue ? RedisValue.BulkString(RedisDatabase.FormatDouble(updated.Value)) : RedisValue.NullBulkString;
        }

        long count = 0;
        for (var i = index; i < request.Items.Count; i += 2)
        {
            if (!request.TryGetDoubleArgument(i, out var score)
                || !request.TryGetStringArgument(i + 1, out var member))
            {
                return RedisValue.Error(TouchSocket.Core.Strings.RedisErrNotValidFloat);
            }

            count += database.SortedSetAdd(key, member, score, nx, xx, gt, lt, ch);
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
    /// 处理 ZSCORE 命令。
    /// </summary>
    protected virtual RedisValue SortedSetScore(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 3
            || !request.TryGetStringArgument(1, out var key)
            || !request.TryGetStringArgument(2, out var member))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("zscore"));
        }

        return database.SortedSetScore(key, member, out var score)
            ? RedisValue.BulkString(RedisDatabase.FormatDouble(score))
            : RedisValue.NullBulkString;
    }

    /// <summary>
    /// 处理 ZRANK 与 ZREVRANK 命令。
    /// </summary>
    protected virtual RedisValue SortedSetRank(RedisDatabase database, RedisValue request, bool reverse)
    {
        var cmdName = reverse ? "zrevrank" : "zrank";
        if (request.Items.Count < 3 || request.Items.Count > 4
            || !request.TryGetStringArgument(1, out var key)
            || !request.TryGetStringArgument(2, out var member))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments(cmdName));
        }

        var withScore = false;
        if (request.Items.Count == 4)
        {
            if (request.ArgumentEquals(3, "WITHSCORE"))
            {
                withScore = true;
            }
            else
            {
                return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
            }
        }

        if (!database.SortedSetRank(key, member, reverse, out var rank))
        {
            return withScore ? RedisValue.NullArray : RedisValue.NullBulkString;
        }

        if (withScore && database.SortedSetScore(key, member, out var score))
        {
            return RedisValue.Array(RedisValue.IntegerValue(rank), RedisValue.BulkString(RedisDatabase.FormatDouble(score)));
        }

        return RedisValue.IntegerValue(rank);
    }

    /// <summary>
    /// 处理 ZRANGE 与 ZREVRANGE 命令。
    /// </summary>
    protected virtual RedisValue SortedSetRange(RedisDatabase database, RedisValue request, bool defaultReverse)
    {
        var cmdName = defaultReverse ? "zrevrange" : "zrange";
        if (request.Items.Count < 4 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments(cmdName));
        }

        var reverse = defaultReverse;
        var byScore = false;
        var withScores = false;
        var offset = 0;
        var count = -1;

        for (var i = 4; i < request.Items.Count;)
        {
            if (request.ArgumentEquals(i, "WITHSCORES"))
            {
                withScores = true;
                i++;
            }
            else if (!defaultReverse && request.ArgumentEquals(i, "REV"))
            {
                reverse = true;
                i++;
            }
            else if (!defaultReverse && request.ArgumentEquals(i, "BYSCORE"))
            {
                byScore = true;
                i++;
            }
            else if (!defaultReverse && request.ArgumentEquals(i, "LIMIT"))
            {
                if (i + 2 >= request.Items.Count
                    || !request.TryGetInt64Argument(i + 1, out var limOffset)
                    || !request.TryGetInt64Argument(i + 2, out var limCount))
                {
                    return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
                }
                offset = (int)limOffset;
                count = (int)limCount;
                i += 3;
            }
            else
            {
                return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
            }
        }

        KeyValuePair<string, double>[] items;
        if (byScore)
        {
            if (!request.TryGetStringArgument(2, out var firstBound) || !request.TryGetStringArgument(3, out var secondBound))
            {
                return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
            }

            var minText = reverse ? secondBound : firstBound;
            var maxText = reverse ? firstBound : secondBound;
            if (!TryParseScoreBound(minText, out var min, out var minExcl) || !TryParseScoreBound(maxText, out var max, out var maxExcl))
            {
                return RedisValue.Error(TouchSocket.Core.Strings.RedisErrNotValidFloat);
            }

            items = database.SortedSetRangeByScore(key, min, minExcl, max, maxExcl, reverse, offset, count);
        }
        else
        {
            if (!request.TryGetInt64Argument(2, out var start) || !request.TryGetInt64Argument(3, out var stop))
            {
                return RedisValue.Error(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
            }

            items = database.SortedSetRangeByRank(key, (int)start, (int)stop, reverse);
        }

        return SortedSetPairsToRedisArray(items, withScores);
    }

    /// <summary>
    /// 处理 ZRANGEBYSCORE 与 ZREVRANGEBYSCORE 命令。
    /// </summary>
    protected virtual RedisValue SortedSetRangeByScore(RedisDatabase database, RedisValue request, bool reverse)
    {
        var cmdName = reverse ? "zrevrangebyscore" : "zrangebyscore";
        if (request.Items.Count < 4
            || !request.TryGetStringArgument(1, out var key)
            || !request.TryGetStringArgument(2, out var bound1)
            || !request.TryGetStringArgument(3, out var bound2))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments(cmdName));
        }

        var minText = reverse ? bound2 : bound1;
        var maxText = reverse ? bound1 : bound2;
        if (!TryParseScoreBound(minText, out var min, out var minExcl) || !TryParseScoreBound(maxText, out var max, out var maxExcl))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrNotValidFloat);
        }

        var withScores = false;
        var offset = 0;
        var count = -1;
        for (var i = 4; i < request.Items.Count;)
        {
            if (request.ArgumentEquals(i, "WITHSCORES"))
            {
                withScores = true;
                i++;
            }
            else if (request.ArgumentEquals(i, "LIMIT"))
            {
                if (i + 2 >= request.Items.Count
                    || !request.TryGetInt64Argument(i + 1, out var limOffset)
                    || !request.TryGetInt64Argument(i + 2, out var limCount))
                {
                    return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
                }
                offset = (int)limOffset;
                count = (int)limCount;
                i += 3;
            }
            else
            {
                return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
            }
        }

        var items = database.SortedSetRangeByScore(key, min, minExcl, max, maxExcl, reverse, offset, count);
        return SortedSetPairsToRedisArray(items, withScores);
    }

    /// <summary>
    /// 处理 ZCOUNT 命令。
    /// </summary>
    protected virtual RedisValue SortedSetCount(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 4
            || !request.TryGetStringArgument(1, out var key)
            || !request.TryGetStringArgument(2, out var minText)
            || !request.TryGetStringArgument(3, out var maxText))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("zcount"));
        }

        if (!TryParseScoreBound(minText, out var min, out var minExcl) || !TryParseScoreBound(maxText, out var max, out var maxExcl))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrNotValidFloat);
        }

        return RedisValue.IntegerValue(database.SortedSetCount(key, min, minExcl, max, maxExcl));
    }

    /// <summary>
    /// 处理 ZINCRBY 命令。
    /// </summary>
    protected virtual RedisValue SortedSetIncrementBy(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count != 4
            || !request.TryGetStringArgument(1, out var key)
            || !request.TryGetStringArgument(3, out var member))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("zincrby"));
        }

        if (!request.TryGetDoubleArgument(2, out var delta))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrNotValidFloat);
        }

        var next = database.SortedSetIncrementBy(key, member, delta, false, false, false, false);
        return next.HasValue ? RedisValue.BulkString(RedisDatabase.FormatDouble(next.Value)) : RedisValue.NullBulkString;
    }

    /// <summary>
    /// 处理 ZPOPMIN 与 ZPOPMAX 命令。
    /// </summary>
    protected virtual RedisValue SortedSetPop(RedisDatabase database, RedisValue request, bool max)
    {
        var cmdName = max ? "zpopmax" : "zpopmin";
        if (request.Items.Count < 2 || request.Items.Count > 3 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments(cmdName));
        }

        var count = 1;
        if (request.Items.Count == 3)
        {
            if (!request.TryGetInt64Argument(2, out var parsed) || parsed < 0 || parsed > int.MaxValue)
            {
                return RedisValue.Error(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
            }
            count = (int)parsed;
        }

        var popped = database.SortedSetPop(key, max, count);
        return SortedSetPairsToRedisArray(popped, true);
    }

    /// <summary>
    /// 处理 ZSCAN 命令。
    /// </summary>
    protected virtual RedisValue SortedSetScan(RedisDatabase database, RedisValue request)
    {
        if (request.Items.Count < 3 || !request.TryGetStringArgument(1, out var key))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisWrongNumberOfArguments("zscan"));
        }

        if (!request.TryGetInt64Argument(2, out var cursor) || cursor < 0)
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrInvalidCursor);
        }

        if (!TryParseScanOptions(request, 3, false, out var pattern, out var count, out _))
        {
            return RedisValue.Error(TouchSocket.Core.Strings.RedisErrSyntaxError);
        }

        var pairs = database.SortedSetScan(key, cursor, pattern, count, out var nextCursor);
        return RedisValue.Array(
            RedisValue.BulkString(nextCursor.ToString(CultureInfo.InvariantCulture)),
            SortedSetPairsToRedisArray(pairs, true));
    }

    #endregion

    #region Helpers

    private static int GetDatabaseCount(RedisServerOption option)
    {
        var count = option?.DatabaseCount ?? RedisDatabase.DefaultDatabaseCount;
        return count > 0 ? count : RedisDatabase.DefaultDatabaseCount;
    }

    private static KeyValuePair<string, string>[] GetServerConfigs(RedisServerOption option)
    {
        return new KeyValuePair<string, string>[]
        {
            new KeyValuePair<string, string>("databases", GetDatabaseCount(option).ToString(CultureInfo.InvariantCulture)),
            new KeyValuePair<string, string>("cluster-enabled", "no"),
            new KeyValuePair<string, string>("appendonly", "no"),
            new KeyValuePair<string, string>("save", string.Empty),
            new KeyValuePair<string, string>("maxmemory", "0"),
            new KeyValuePair<string, string>("maxmemory-policy", "noeviction"),
            new KeyValuePair<string, string>("timeout", "0"),
            new KeyValuePair<string, string>("tcp-keepalive", "300"),
            new KeyValuePair<string, string>("notify-keyspace-events", string.Empty),
            new KeyValuePair<string, string>("slave-read-only", "yes"),
            new KeyValuePair<string, string>("replica-read-only", "yes"),
            new KeyValuePair<string, string>("requirepass", option?.Password ?? string.Empty),
            new KeyValuePair<string, string>("bind", "127.0.0.1"),
            new KeyValuePair<string, string>("port", "6379"),
            new KeyValuePair<string, string>("hz", "10"),
            new KeyValuePair<string, string>("loglevel", "notice")
        };
    }

    private static string FormatClientInfoLine(IRedisServerSession session)
    {
        var id = session?.ClientId ?? 1;
        var name = session?.ClientName ?? string.Empty;
        var db = session?.DatabaseIndex ?? 0;
        var libName = session?.ClientLibName ?? string.Empty;
        var libVer = session?.ClientLibVersion ?? string.Empty;
        return $"id={id} addr=127.0.0.1:0 laddr=127.0.0.1:6379 fd=0 name={name} db={db} sub=0 psub=0 ssub=0 multi=-1 lib-name={libName} lib-ver={libVer}\n";
    }

    private static void AppendSectionHeader(StringBuilder sb, string title)
    {
        if (sb.Length > 0)
        {
            sb.Append("\r\n");
        }
        sb.Append("# ").Append(title).Append("\r\n");
    }

    private static RedisValue BuildUnknownCommandError(string rawCommand, RedisValue request)
    {
        var sb = new StringBuilder();
        for (var i = 1; i < request.Items.Count; i++)
        {
            if (request.TryGetStringArgument(i, out var arg))
            {
                sb.Append('\'').Append(arg).Append("' ");
            }
        }

        return RedisValue.Error(TouchSocket.Core.Strings.FormatRedisUnknownCommand(rawCommand, sb.ToString()));
    }

    private static RedisValue FindCommandInfo(string name)
    {
        for (var i = 0; i < s_commands.Length; i++)
        {
            if (string.Equals(s_commands[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return s_commands[i].ToRedisValue();
            }
        }

        return null;
    }

    private static bool TryParseExpireCondition(RedisValue request, int index, out RedisExpireCondition condition)
    {
        condition = RedisExpireCondition.None;
        if (index >= request.Items.Count)
        {
            return true;
        }

        if (request.ArgumentEquals(index, "NX"))
        {
            condition = RedisExpireCondition.Nx;
            return true;
        }
        if (request.ArgumentEquals(index, "XX"))
        {
            condition = RedisExpireCondition.Xx;
            return true;
        }
        if (request.ArgumentEquals(index, "GT"))
        {
            condition = RedisExpireCondition.Gt;
            return true;
        }
        if (request.ArgumentEquals(index, "LT"))
        {
            condition = RedisExpireCondition.Lt;
            return true;
        }

        return false;
    }

    private static bool TryParseScanOptions(RedisValue request, int startIndex, bool allowType, out string pattern, out int count, out string typeFilter)
    {
        pattern = null;
        count = 10;
        typeFilter = null;

        for (var i = startIndex; i < request.Items.Count;)
        {
            if (request.ArgumentEquals(i, "MATCH"))
            {
                if (i + 1 >= request.Items.Count || !request.TryGetStringArgument(i + 1, out pattern))
                {
                    return false;
                }
                i += 2;
            }
            else if (request.ArgumentEquals(i, "COUNT"))
            {
                if (i + 1 >= request.Items.Count || !request.TryGetInt64Argument(i + 1, out var parsed) || parsed <= 0 || parsed > int.MaxValue)
                {
                    return false;
                }
                count = (int)parsed;
                i += 2;
            }
            else if (allowType && request.ArgumentEquals(i, "TYPE"))
            {
                if (i + 1 >= request.Items.Count || !request.TryGetStringArgument(i + 1, out typeFilter))
                {
                    return false;
                }
                i += 2;
            }
            else
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryParseScoreBound(string text, out double value, out bool exclusive)
    {
        value = 0;
        exclusive = false;
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        if (text[0] == '(')
        {
            exclusive = true;
            text = text.Substring(1);
        }

        if (string.Equals(text, "-inf", StringComparison.OrdinalIgnoreCase))
        {
            value = double.NegativeInfinity;
            return true;
        }

        if (string.Equals(text, "+inf", StringComparison.OrdinalIgnoreCase) || string.Equals(text, "inf", StringComparison.OrdinalIgnoreCase))
        {
            value = double.PositiveInfinity;
            return true;
        }

        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && !double.IsNaN(value);
    }

    private static RedisValue StringsToBulkArray(string[] items)
    {
        var values = new RedisValue[items.Length];
        for (var i = 0; i < items.Length; i++)
        {
            values[i] = RedisValue.BulkString(items[i]);
        }

        return RedisValue.Array(values);
    }

    private static RedisValue SortedSetPairsToRedisArray(KeyValuePair<string, double>[] pairs, bool withScores)
    {
        if (!withScores)
        {
            var members = new RedisValue[pairs.Length];
            for (var i = 0; i < pairs.Length; i++)
            {
                members[i] = RedisValue.BulkString(pairs[i].Key);
            }

            return RedisValue.Array(members);
        }

        var result = new RedisValue[pairs.Length * 2];
        for (var i = 0; i < pairs.Length; i++)
        {
            result[i * 2] = RedisValue.BulkString(pairs[i].Key);
            result[(i * 2) + 1] = RedisValue.BulkString(RedisDatabase.FormatDouble(pairs[i].Value));
        }

        return RedisValue.Array(result);
    }

    private readonly struct CommandMetadata
    {
        public CommandMetadata(string name, int arity, string[] flags, int firstKey, int lastKey, int step)
        {
            this.Name = name;
            this.Arity = arity;
            this.Flags = flags;
            this.FirstKey = firstKey;
            this.LastKey = lastKey;
            this.Step = step;
        }

        public string Name { get; }

        public int Arity { get; }

        public string[] Flags { get; }

        public int FirstKey { get; }

        public int LastKey { get; }

        public int Step { get; }

        public RedisValue ToRedisValue()
        {
            var flagValues = new RedisValue[this.Flags.Length];
            for (var i = 0; i < this.Flags.Length; i++)
            {
                flagValues[i] = RedisValue.SimpleString(this.Flags[i]);
            }

            return RedisValue.Array(
                RedisValue.BulkString(this.Name),
                RedisValue.IntegerValue(this.Arity),
                RedisValue.Array(flagValues),
                RedisValue.IntegerValue(this.FirstKey),
                RedisValue.IntegerValue(this.LastKey),
                RedisValue.IntegerValue(this.Step));
        }
    }

    #endregion
}
