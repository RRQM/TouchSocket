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
/// 过期设置条件。
/// </summary>
internal enum RedisExpireCondition
{
    None,
    Nx,
    Xx,
    Gt,
    Lt
}

/// <summary>
/// 基于内存的 Redis 数据库。
/// </summary>
public sealed class RedisDatabase
{
    /// <summary>
    /// 默认逻辑数据库数量。
    /// </summary>
    public const int DefaultDatabaseCount = 16;

    private readonly object m_syncRoot = new object();
    private readonly Dictionary<string, RedisEntry> m_items = new Dictionary<string, RedisEntry>(StringComparer.Ordinal);
    private readonly Random m_random = new Random();
    private readonly object m_databasesSync = new object();
    private Dictionary<int, RedisDatabase> m_databases;

    /// <summary>
    /// 初始化 <see cref="RedisDatabase"/> 类的新实例。
    /// </summary>
    public RedisDatabase()
    {
    }

    private RedisDatabase(bool isChild)
    {
        _ = isChild;
    }

    /// <summary>
    /// 获取未过期的键数量。
    /// </summary>
    public int Count
    {
        get
        {
            lock (this.m_syncRoot)
            {
                this.SweepExpiredNoLock();
                return this.m_items.Count;
            }
        }
    }

    /// <summary>
    /// 获取指定索引对应的逻辑数据库（0 为当前实例）。
    /// </summary>
    public RedisDatabase GetDatabase(int index)
    {
        if (index <= 0)
        {
            return this;
        }

        lock (this.m_databasesSync)
        {
            if (this.m_databases is null)
            {
                this.m_databases = new Dictionary<int, RedisDatabase>();
            }

            if (!this.m_databases.TryGetValue(index, out var db))
            {
                db = new RedisDatabase(true);
                this.m_databases[index] = db;
            }

            return db;
        }
    }

    /// <summary>
    /// 移除当前逻辑数据库的全部键。
    /// </summary>
    public void Clear()
    {
        lock (this.m_syncRoot)
        {
            this.m_items.Clear();
        }
    }

    /// <summary>
    /// 移除全部逻辑数据库的键。
    /// </summary>
    public void ClearAll()
    {
        this.Clear();
        lock (this.m_databasesSync)
        {
            if (this.m_databases is null)
            {
                return;
            }

            foreach (var pair in this.m_databases)
            {
                pair.Value.Clear();
            }
        }
    }

    internal List<KeyspaceStat> GetKeyspaceStats()
    {
        var result = new List<KeyspaceStat>();
        this.CollectKeyspaceStat(0, result);

        lock (this.m_databasesSync)
        {
            if (this.m_databases is not null && this.m_databases.Count > 0)
            {
                var indexes = this.m_databases.Keys.OrderBy(k => k).ToArray();
                for (var i = 0; i < indexes.Length; i++)
                {
                    var dbIndex = indexes[i];
                    this.m_databases[dbIndex].CollectKeyspaceStat(dbIndex, result);
                }
            }
        }

        return result;
    }

    private void CollectKeyspaceStat(int dbIndex, List<KeyspaceStat> result)
    {
        lock (this.m_syncRoot)
        {
            this.SweepExpiredNoLock();
            if (this.m_items.Count == 0)
            {
                return;
            }

            var expires = 0;
            foreach (var pair in this.m_items)
            {
                if (pair.Value.ExpireAtTicks > 0)
                {
                    expires++;
                }
            }

            result.Add(new KeyspaceStat(dbIndex, this.m_items.Count, expires));
        }
    }

    /// <summary>
    /// 删除键。
    /// </summary>
    public long Delete(IList<string> keys)
    {
        lock (this.m_syncRoot)
        {
            long count = 0;
            for (var i = 0; i < keys.Count; i++)
            {
                var key = keys[i];
                if (this.m_items.TryGetValue(key, out var entry))
                {
                    this.m_items.Remove(key);
                    if (!entry.IsExpired())
                    {
                        count++;
                    }
                }
            }

            return count;
        }
    }

    /// <summary>
    /// 获取指定键是否存在。
    /// </summary>
    public bool Exists(string key)
    {
        lock (this.m_syncRoot)
        {
            return this.TryGetAliveEntryNoLock(key, out _);
        }
    }

    /// <summary>
    /// 获取指定键的数据类型名称（none/string/list/set/zset/hash）。
    /// </summary>
    public string GetKeyType(string key)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetAliveEntryNoLock(key, out var entry))
            {
                return "none";
            }

            switch (entry.Kind)
            {
                case RedisEntryKind.String: return "string";
                case RedisEntryKind.List: return "list";
                case RedisEntryKind.SortedSet: return "zset";
                case RedisEntryKind.Hash: return "hash";
                case RedisEntryKind.Set: return "set";
                default: return "none";
            }
        }
    }

    internal string GetKeyEncoding(string key)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetAliveEntryNoLock(key, out var entry))
            {
                return null;
            }

            switch (entry.Kind)
            {
                case RedisEntryKind.String:
                    var bytes = (byte[])entry.Value;
                    return RedisValue.TryParseInt64(bytes, out _) ? "int" : (bytes.Length <= 44 ? "embstr" : "raw");
                case RedisEntryKind.List: return "quicklist";
                case RedisEntryKind.SortedSet: return "skiplist";
                case RedisEntryKind.Hash: return "hashtable";
                case RedisEntryKind.Set: return "hashtable";
                default: return null;
            }
        }
    }

    internal long? EstimateMemoryUsage(string key)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetAliveEntryNoLock(key, out var entry))
            {
                return null;
            }

            long size = 64 + Encoding.UTF8.GetByteCount(key);
            switch (entry.Kind)
            {
                case RedisEntryKind.String:
                    size += ((byte[])entry.Value).Length;
                    break;
                case RedisEntryKind.List:
                    var list = (List<byte[]>)entry.Value;
                    for (var i = 0; i < list.Count; i++)
                    {
                        size += 16 + list[i].Length;
                    }
                    break;
                case RedisEntryKind.SortedSet:
                    var zset = (Dictionary<string, double>)entry.Value;
                    foreach (var pair in zset)
                    {
                        size += 32 + Encoding.UTF8.GetByteCount(pair.Key);
                    }
                    break;
                case RedisEntryKind.Hash:
                    var hash = (Dictionary<string, byte[]>)entry.Value;
                    foreach (var pair in hash)
                    {
                        size += 32 + Encoding.UTF8.GetByteCount(pair.Key) + pair.Value.Length;
                    }
                    break;
                case RedisEntryKind.Set:
                    var set = (HashSet<string>)entry.Value;
                    foreach (var member in set)
                    {
                        size += 24 + Encoding.UTF8.GetByteCount(member);
                    }
                    break;
            }

            return size;
        }
    }

    /// <summary>
    /// 设置键值。
    /// </summary>
    public void Set(string key, byte[] value, TimeSpan? expiry = null)
    {
        var ticks = expiry.HasValue ? DateTime.UtcNow.Add(expiry.Value).Ticks : 0;
        lock (this.m_syncRoot)
        {
            if (expiry.HasValue && expiry.Value <= TimeSpan.Zero)
            {
                this.m_items.Remove(key);
                return;
            }

            this.m_items[key] = new RedisEntry(RedisEntryKind.String, value ?? Array.Empty<byte>(), ticks);
        }
    }

    internal bool SetAdvanced(string key, byte[] value, long? expireAtTicks, bool keepTtl, bool onlyIfNotExists, bool onlyIfExists, bool returnPrevious, out byte[] previousValue)
    {
        previousValue = null;
        lock (this.m_syncRoot)
        {
            var exists = this.TryGetAliveEntryNoLock(key, out var existing);
            if (returnPrevious && exists)
            {
                if (existing.Kind != RedisEntryKind.String)
                {
                    ThrowWrongType();
                }

                previousValue = (byte[])existing.Value;
            }

            if (onlyIfNotExists && exists)
            {
                return false;
            }

            if (onlyIfExists && !exists)
            {
                return false;
            }

            var ticks = 0L;
            if (keepTtl && exists)
            {
                ticks = existing.ExpireAtTicks;
            }
            else if (expireAtTicks.HasValue)
            {
                ticks = expireAtTicks.Value;
            }

            if (ticks > 0 && ticks <= DateTime.UtcNow.Ticks)
            {
                this.m_items.Remove(key);
                return true;
            }

            this.m_items[key] = new RedisEntry(RedisEntryKind.String, value ?? Array.Empty<byte>(), ticks);
            return true;
        }
    }

    /// <summary>
    /// 尝试获取值。
    /// </summary>
    public bool TryGet(string key, out byte[] value)
    {
        value = default;
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.String, out var entry))
            {
                return false;
            }

            value = (byte[])entry.Value;
            return true;
        }
    }

    internal bool GetDelete(string key, out byte[] value)
    {
        value = default;
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.String, out var entry))
            {
                return false;
            }

            value = (byte[])entry.Value;
            this.m_items.Remove(key);
            return true;
        }
    }

    internal bool GetWithExpiryUpdate(string key, long? newExpireAtTicks, bool persist, out byte[] value)
    {
        value = default;
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.String, out var entry))
            {
                return false;
            }

            value = (byte[])entry.Value;
            if (persist)
            {
                this.m_items[key] = new RedisEntry(entry.Kind, entry.Value, 0);
            }
            else if (newExpireAtTicks.HasValue)
            {
                if (newExpireAtTicks.Value <= DateTime.UtcNow.Ticks)
                {
                    this.m_items.Remove(key);
                }
                else
                {
                    this.m_items[key] = new RedisEntry(entry.Kind, entry.Value, newExpireAtTicks.Value);
                }
            }

            return true;
        }
    }

    internal bool MSetIfNotExists(IList<KeyValuePair<string, byte[]>> pairs)
    {
        lock (this.m_syncRoot)
        {
            for (var i = 0; i < pairs.Count; i++)
            {
                if (this.TryGetAliveEntryNoLock(pairs[i].Key, out _))
                {
                    return false;
                }
            }

            for (var i = 0; i < pairs.Count; i++)
            {
                this.m_items[pairs[i].Key] = new RedisEntry(RedisEntryKind.String, pairs[i].Value ?? Array.Empty<byte>(), 0);
            }

            return true;
        }
    }

    /// <summary>
    /// 增加键对应的整数值。
    /// </summary>
    public long Increment(string key, long delta)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.String, out var entry))
            {
                var createdBytes = Encoding.ASCII.GetBytes(delta.ToString(CultureInfo.InvariantCulture));
                this.m_items[key] = new RedisEntry(RedisEntryKind.String, createdBytes, 0);
                return delta;
            }

            var bytes = (byte[])entry.Value;
            if (!RedisValue.TryParseInt64(bytes, out var current))
            {
                ThrowHelper.ThrowException(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
            }

            long next;
            try
            {
                next = checked(current + delta);
            }
            catch (OverflowException)
            {
                ThrowHelper.ThrowException(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
                return 0;
            }

            var nextBytes = Encoding.ASCII.GetBytes(next.ToString(CultureInfo.InvariantCulture));
            this.m_items[key] = new RedisEntry(RedisEntryKind.String, nextBytes, entry.ExpireAtTicks);
            return next;
        }
    }

    internal double IncrementByFloat(string key, double delta)
    {
        lock (this.m_syncRoot)
        {
            double current = 0;
            long expireAtTicks = 0;
            if (this.TryGetEntryNoLock(key, RedisEntryKind.String, out var entry))
            {
                expireAtTicks = entry.ExpireAtTicks;
                var text = Encoding.UTF8.GetString((byte[])entry.Value);
                if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out current) || double.IsNaN(current) || double.IsInfinity(current))
                {
                    ThrowHelper.ThrowException(TouchSocket.Core.Strings.RedisErrNotValidFloat);
                }
            }

            var next = current + delta;
            if (double.IsNaN(next) || double.IsInfinity(next))
            {
                ThrowHelper.ThrowException(TouchSocket.Core.Strings.RedisErrNotValidFloat);
            }

            var formatted = FormatDouble(next);
            this.m_items[key] = new RedisEntry(RedisEntryKind.String, Encoding.ASCII.GetBytes(formatted), expireAtTicks);
            return next;
        }
    }

    internal long Append(string key, byte[] value)
    {
        value = value ?? Array.Empty<byte>();
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.String, out var entry))
            {
                this.m_items[key] = new RedisEntry(RedisEntryKind.String, value, 0);
                return value.Length;
            }

            var existing = (byte[])entry.Value;
            var combined = new byte[existing.Length + value.Length];
            Buffer.BlockCopy(existing, 0, combined, 0, existing.Length);
            Buffer.BlockCopy(value, 0, combined, existing.Length, value.Length);
            this.m_items[key] = new RedisEntry(RedisEntryKind.String, combined, entry.ExpireAtTicks);
            return combined.Length;
        }
    }

    internal long StringLength(string key)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.String, out var entry))
            {
                return 0;
            }

            return ((byte[])entry.Value).Length;
        }
    }

    internal byte[] GetRange(string key, int start, int end)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.String, out var entry))
            {
                return Array.Empty<byte>();
            }

            var bytes = (byte[])entry.Value;
            if (bytes.Length == 0)
            {
                return Array.Empty<byte>();
            }

            var normalizedStart = NormalizeIndex(start, bytes.Length);
            var normalizedEnd = NormalizeIndex(end, bytes.Length);
            if (normalizedStart < 0)
            {
                normalizedStart = 0;
            }
            if (normalizedEnd >= bytes.Length)
            {
                normalizedEnd = bytes.Length - 1;
            }
            if (normalizedStart > normalizedEnd || normalizedStart >= bytes.Length)
            {
                return Array.Empty<byte>();
            }

            var length = normalizedEnd - normalizedStart + 1;
            var result = new byte[length];
            Buffer.BlockCopy(bytes, normalizedStart, result, 0, length);
            return result;
        }
    }

    internal long SetRange(string key, int offset, byte[] value)
    {
        value = value ?? Array.Empty<byte>();
        lock (this.m_syncRoot)
        {
            byte[] existing;
            long expireAtTicks = 0;
            if (this.TryGetEntryNoLock(key, RedisEntryKind.String, out var entry))
            {
                existing = (byte[])entry.Value;
                expireAtTicks = entry.ExpireAtTicks;
            }
            else
            {
                if (value.Length == 0)
                {
                    return 0;
                }

                existing = Array.Empty<byte>();
            }

            if (value.Length == 0)
            {
                return existing.Length;
            }

            var newLength = Math.Max(existing.Length, offset + value.Length);
            var target = new byte[newLength];
            if (existing.Length > 0)
            {
                Buffer.BlockCopy(existing, 0, target, 0, existing.Length);
            }

            Buffer.BlockCopy(value, 0, target, offset, value.Length);
            this.m_items[key] = new RedisEntry(RedisEntryKind.String, target, expireAtTicks);
            return target.Length;
        }
    }

    /// <summary>
    /// 设置键的过期时间，单位为秒。
    /// </summary>
    public bool Expire(string key, long seconds)
    {
        return this.SetExpireAt(key, DateTime.UtcNow.AddSeconds(seconds).Ticks, RedisExpireCondition.None);
    }

    internal bool PExpire(string key, long milliseconds)
    {
        return this.SetExpireAt(key, DateTime.UtcNow.AddMilliseconds(milliseconds).Ticks, RedisExpireCondition.None);
    }

    internal bool SetExpireAt(string key, long expireAtTicks, RedisExpireCondition condition)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetAliveEntryNoLock(key, out var entry))
            {
                return false;
            }

            switch (condition)
            {
                case RedisExpireCondition.Nx:
                    if (entry.ExpireAtTicks > 0)
                    {
                        return false;
                    }
                    break;
                case RedisExpireCondition.Xx:
                    if (entry.ExpireAtTicks <= 0)
                    {
                        return false;
                    }
                    break;
                case RedisExpireCondition.Gt:
                    if (entry.ExpireAtTicks <= 0 || expireAtTicks <= entry.ExpireAtTicks)
                    {
                        return false;
                    }
                    break;
                case RedisExpireCondition.Lt:
                    if (entry.ExpireAtTicks > 0 && expireAtTicks >= entry.ExpireAtTicks)
                    {
                        return false;
                    }
                    break;
            }

            if (expireAtTicks <= DateTime.UtcNow.Ticks)
            {
                this.m_items.Remove(key);
                return true;
            }

            this.m_items[key] = new RedisEntry(entry.Kind, entry.Value, expireAtTicks);
            return true;
        }
    }

    internal bool Persist(string key)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetAliveEntryNoLock(key, out var entry) || entry.ExpireAtTicks <= 0)
            {
                return false;
            }

            this.m_items[key] = new RedisEntry(entry.Kind, entry.Value, 0);
            return true;
        }
    }

    /// <summary>
    /// 获取键的剩余生存时间，单位为秒。
    /// </summary>
    public long Ttl(string key)
    {
        var pttl = this.PTtl(key);
        if (pttl < 0)
        {
            return pttl;
        }

        return (long)Math.Ceiling(pttl / 1000.0);
    }

    internal long PTtl(string key)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetAliveEntryNoLock(key, out var entry))
            {
                return -2;
            }

            if (entry.ExpireAtTicks <= 0)
            {
                return -1;
            }

            var ticks = entry.ExpireAtTicks - DateTime.UtcNow.Ticks;
            if (ticks <= 0)
            {
                this.m_items.Remove(key);
                return -2;
            }

            return (long)Math.Ceiling(TimeSpan.FromTicks(ticks).TotalMilliseconds);
        }
    }

    internal bool Rename(string key, string newKey, bool onlyIfNotExists)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetAliveEntryNoLock(key, out var entry))
            {
                ThrowHelper.ThrowException(TouchSocket.Core.Strings.RedisErrNoSuchKey);
            }

            if (string.Equals(key, newKey, StringComparison.Ordinal))
            {
                return !onlyIfNotExists;
            }

            if (onlyIfNotExists && this.TryGetAliveEntryNoLock(newKey, out _))
            {
                return false;
            }

            this.m_items.Remove(key);
            this.m_items[newKey] = entry;
            return true;
        }
    }

    internal string RandomKey()
    {
        lock (this.m_syncRoot)
        {
            this.SweepExpiredNoLock();
            if (this.m_items.Count == 0)
            {
                return null;
            }

            var target = this.m_random.Next(this.m_items.Count);
            var index = 0;
            foreach (var key in this.m_items.Keys)
            {
                if (index == target)
                {
                    return key;
                }
                index++;
            }

            return null;
        }
    }

    /// <summary>
    /// 返回匹配 glob 表达式的键。
    /// </summary>
    public string[] Keys(string pattern)
    {
        lock (this.m_syncRoot)
        {
            this.SweepExpiredNoLock();
            if (string.IsNullOrEmpty(pattern) || pattern == "*")
            {
                return this.m_items.Keys.ToArray();
            }

            var matched = new List<string>();
            foreach (var key in this.m_items.Keys)
            {
                if (RedisGlob.IsMatch(key, pattern))
                {
                    matched.Add(key);
                }
            }

            return matched.ToArray();
        }
    }

    internal string[] Scan(long cursor, string pattern, int count, string typeFilter, out long nextCursor)
    {
        if (count <= 0)
        {
            count = 10;
        }

        lock (this.m_syncRoot)
        {
            this.SweepExpiredNoLock();
            var allKeys = this.m_items.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();
            var matched = new List<string>();
            for (var i = 0; i < allKeys.Length; i++)
            {
                var key = allKeys[i];
                if (!string.IsNullOrEmpty(pattern) && pattern != "*" && !RedisGlob.IsMatch(key, pattern))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(typeFilter))
                {
                    var entry = this.m_items[key];
                    if (!string.Equals(GetKindName(entry.Kind), typeFilter, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                }

                matched.Add(key);
            }

            return Paginate(matched, cursor, count, out nextCursor);
        }
    }

    #region List

    /// <summary>
    /// 向列表头部添加元素。
    /// </summary>
    public long ListLeftPush(string key, IList<byte[]> values)
    {
        return this.ListPush(key, values, true, false);
    }

    /// <summary>
    /// 向列表尾部添加元素。
    /// </summary>
    public long ListRightPush(string key, IList<byte[]> values)
    {
        return this.ListPush(key, values, false, false);
    }

    internal long ListPush(string key, IList<byte[]> values, bool left, bool onlyIfExists)
    {
        lock (this.m_syncRoot)
        {
            List<byte[]> list;
            if (onlyIfExists)
            {
                if (!this.TryGetEntryNoLock(key, RedisEntryKind.List, out var entry))
                {
                    return 0;
                }
                list = (List<byte[]>)entry.Value;
            }
            else
            {
                list = this.GetOrCreateListNoLock(key);
            }

            for (var i = 0; i < values.Count; i++)
            {
                var item = values[i] ?? Array.Empty<byte>();
                if (left)
                {
                    list.Insert(0, item);
                }
                else
                {
                    list.Add(item);
                }
            }

            return list.Count;
        }
    }

    internal byte[][] ListPop(string key, bool left, int count, out bool keyExisted)
    {
        keyExisted = false;
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.List, out var entry))
            {
                return Array.Empty<byte[]>();
            }

            var list = (List<byte[]>)entry.Value;
            if (list.Count == 0)
            {
                this.m_items.Remove(key);
                return Array.Empty<byte[]>();
            }

            keyExisted = true;
            if (count <= 0)
            {
                return Array.Empty<byte[]>();
            }

            var take = Math.Min(count, list.Count);
            var result = new byte[take][];
            if (left)
            {
                for (var i = 0; i < take; i++)
                {
                    result[i] = list[i];
                }
                list.RemoveRange(0, take);
            }
            else
            {
                for (var i = 0; i < take; i++)
                {
                    result[i] = list[list.Count - 1 - i];
                }
                list.RemoveRange(list.Count - take, take);
            }

            if (list.Count == 0)
            {
                this.m_items.Remove(key);
            }

            return result;
        }
    }

    /// <summary>
    /// 获取列表长度。
    /// </summary>
    public long ListLength(string key)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.List, out var entry))
            {
                return 0;
            }

            return ((List<byte[]>)entry.Value).Count;
        }
    }

    /// <summary>
    /// 获取列表范围。
    /// </summary>
    public byte[][] ListRange(string key, int start, int stop)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.List, out var entry))
            {
                return Array.Empty<byte[]>();
            }

            var list = (List<byte[]>)entry.Value;
            if (list.Count == 0)
            {
                return Array.Empty<byte[]>();
            }

            var normalizedStart = NormalizeIndex(start, list.Count);
            var normalizedStop = NormalizeIndex(stop, list.Count);
            if (normalizedStart < 0)
            {
                normalizedStart = 0;
            }
            if (normalizedStop >= list.Count)
            {
                normalizedStop = list.Count - 1;
            }
            if (normalizedStart > normalizedStop || normalizedStart >= list.Count)
            {
                return Array.Empty<byte[]>();
            }

            var length = normalizedStop - normalizedStart + 1;
            var values = new byte[length][];
            for (var i = 0; i < length; i++)
            {
                values[i] = list[normalizedStart + i];
            }

            return values;
        }
    }

    internal bool ListIndex(string key, int index, out byte[] value)
    {
        value = default;
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.List, out var entry))
            {
                return false;
            }

            var list = (List<byte[]>)entry.Value;
            var normalized = NormalizeIndex(index, list.Count);
            if (normalized < 0 || normalized >= list.Count)
            {
                return false;
            }

            value = list[normalized];
            return true;
        }
    }

    internal void ListSet(string key, int index, byte[] value)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.List, out var entry))
            {
                ThrowHelper.ThrowException(TouchSocket.Core.Strings.RedisErrNoSuchKey);
            }

            var list = (List<byte[]>)entry.Value;
            var normalized = NormalizeIndex(index, list.Count);
            if (normalized < 0 || normalized >= list.Count)
            {
                ThrowHelper.ThrowException(TouchSocket.Core.Strings.RedisErrIndexOutOfRange);
            }

            list[normalized] = value ?? Array.Empty<byte>();
        }
    }

    internal long ListRemove(string key, long count, byte[] element)
    {
        element = element ?? Array.Empty<byte>();
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.List, out var entry))
            {
                return 0;
            }

            var list = (List<byte[]>)entry.Value;
            long removed = 0;
            if (count == 0)
            {
                for (var i = list.Count - 1; i >= 0; i--)
                {
                    if (BytesEqual(list[i], element))
                    {
                        list.RemoveAt(i);
                        removed++;
                    }
                }
            }
            else if (count > 0)
            {
                for (var i = 0; i < list.Count && removed < count;)
                {
                    if (BytesEqual(list[i], element))
                    {
                        list.RemoveAt(i);
                        removed++;
                    }
                    else
                    {
                        i++;
                    }
                }
            }
            else
            {
                var limit = -count;
                for (var i = list.Count - 1; i >= 0 && removed < limit; i--)
                {
                    if (BytesEqual(list[i], element))
                    {
                        list.RemoveAt(i);
                        removed++;
                    }
                }
            }

            if (list.Count == 0)
            {
                this.m_items.Remove(key);
            }

            return removed;
        }
    }

    internal void ListTrim(string key, int start, int stop)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.List, out var entry))
            {
                return;
            }

            var list = (List<byte[]>)entry.Value;
            if (list.Count == 0)
            {
                this.m_items.Remove(key);
                return;
            }

            var normalizedStart = NormalizeIndex(start, list.Count);
            var normalizedStop = NormalizeIndex(stop, list.Count);
            if (normalizedStart < 0)
            {
                normalizedStart = 0;
            }
            if (normalizedStop >= list.Count)
            {
                normalizedStop = list.Count - 1;
            }

            if (normalizedStart > normalizedStop || normalizedStart >= list.Count)
            {
                list.Clear();
                this.m_items.Remove(key);
                return;
            }

            var kept = list.GetRange(normalizedStart, normalizedStop - normalizedStart + 1);
            list.Clear();
            list.AddRange(kept);
        }
    }

    internal bool ListMove(string sourceKey, string destKey, bool sourceLeft, bool destLeft, out byte[] moved)
    {
        moved = default;
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(sourceKey, RedisEntryKind.List, out var sourceEntry))
            {
                return false;
            }

            var sourceList = (List<byte[]>)sourceEntry.Value;
            if (sourceList.Count == 0)
            {
                this.m_items.Remove(sourceKey);
                return false;
            }

            // 先校验目标键类型，避免 pop 之后才抛 WRONGTYPE
            if (!string.Equals(sourceKey, destKey, StringComparison.Ordinal)
                && this.TryGetAliveEntryNoLock(destKey, out var destCheck)
                && destCheck.Kind != RedisEntryKind.List)
            {
                ThrowWrongType();
            }

            if (sourceLeft)
            {
                moved = sourceList[0];
                sourceList.RemoveAt(0);
            }
            else
            {
                moved = sourceList[sourceList.Count - 1];
                sourceList.RemoveAt(sourceList.Count - 1);
            }

            if (sourceList.Count == 0 && !string.Equals(sourceKey, destKey, StringComparison.Ordinal))
            {
                this.m_items.Remove(sourceKey);
            }

            var destList = this.GetOrCreateListNoLock(destKey);
            if (destLeft)
            {
                destList.Insert(0, moved);
            }
            else
            {
                destList.Add(moved);
            }

            return true;
        }
    }

    #endregion

    #region SortedSet

    /// <summary>
    /// 添加或更新有序集合成员。
    /// </summary>
    public long SortedSetAdd(string key, string member, double score)
    {
        return this.SortedSetAdd(key, member, score, false, false, false, false, false);
    }

    internal long SortedSetAdd(string key, string member, double score, bool nx, bool xx, bool gt, bool lt, bool ch)
    {
        lock (this.m_syncRoot)
        {
            Dictionary<string, double> sortedSet;
            if (xx)
            {
                if (!this.TryGetEntryNoLock(key, RedisEntryKind.SortedSet, out var entry))
                {
                    return 0;
                }
                sortedSet = (Dictionary<string, double>)entry.Value;
            }
            else
            {
                sortedSet = this.GetOrCreateSortedSetNoLock(key);
            }

            var exists = sortedSet.TryGetValue(member, out var currentScore);
            if (nx && exists)
            {
                return 0;
            }
            if (xx && !exists)
            {
                return 0;
            }

            if (exists)
            {
                if (gt && !(score > currentScore))
                {
                    return 0;
                }
                if (lt && !(score < currentScore))
                {
                    return 0;
                }

                sortedSet[member] = score;
                return ch && !currentScore.Equals(score) ? 1 : 0;
            }

            sortedSet[member] = score;
            return 1;
        }
    }

    internal double? SortedSetIncrementBy(string key, string member, double delta, bool nx, bool xx, bool gt, bool lt)
    {
        lock (this.m_syncRoot)
        {
            Dictionary<string, double> sortedSet;
            if (xx)
            {
                if (!this.TryGetEntryNoLock(key, RedisEntryKind.SortedSet, out var entry))
                {
                    return null;
                }
                sortedSet = (Dictionary<string, double>)entry.Value;
            }
            else
            {
                sortedSet = this.GetOrCreateSortedSetNoLock(key);
            }

            var exists = sortedSet.TryGetValue(member, out var currentScore);
            if (nx && exists)
            {
                return null;
            }
            if (xx && !exists)
            {
                return null;
            }

            var nextScore = (exists ? currentScore : 0) + delta;
            if (double.IsNaN(nextScore))
            {
                ThrowHelper.ThrowException(TouchSocket.Core.Strings.RedisErrNotValidFloat);
            }

            if (exists)
            {
                if (gt && !(nextScore > currentScore))
                {
                    return null;
                }
                if (lt && !(nextScore < currentScore))
                {
                    return null;
                }
            }

            sortedSet[member] = nextScore;
            return nextScore;
        }
    }

    /// <summary>
    /// 获取有序集合成员数量。
    /// </summary>
    public long SortedSetLength(string key)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.SortedSet, out var entry))
            {
                return 0;
            }

            return ((Dictionary<string, double>)entry.Value).Count;
        }
    }

    /// <summary>
    /// 删除有序集合成员。
    /// </summary>
    public long SortedSetRemove(string key, IList<string> members)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.SortedSet, out var entry))
            {
                return 0;
            }

            var sortedSet = (Dictionary<string, double>)entry.Value;
            long count = 0;
            for (var i = 0; i < members.Count; i++)
            {
                if (sortedSet.Remove(members[i]))
                {
                    count++;
                }
            }

            if (sortedSet.Count == 0)
            {
                this.m_items.Remove(key);
            }

            return count;
        }
    }

    internal bool SortedSetScore(string key, string member, out double score)
    {
        score = default;
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.SortedSet, out var entry))
            {
                return false;
            }

            return ((Dictionary<string, double>)entry.Value).TryGetValue(member, out score);
        }
    }

    internal bool SortedSetRank(string key, string member, bool reverse, out long rank)
    {
        rank = -1;
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.SortedSet, out var entry))
            {
                return false;
            }

            var sortedSet = (Dictionary<string, double>)entry.Value;
            if (!sortedSet.ContainsKey(member))
            {
                return false;
            }

            var ordered = GetOrderedSortedSet(sortedSet, reverse);
            for (var i = 0; i < ordered.Count; i++)
            {
                if (string.Equals(ordered[i].Key, member, StringComparison.Ordinal))
                {
                    rank = i;
                    return true;
                }
            }

            return false;
        }
    }

    internal KeyValuePair<string, double>[] SortedSetRangeByRank(string key, int start, int stop, bool reverse)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.SortedSet, out var entry))
            {
                return Array.Empty<KeyValuePair<string, double>>();
            }

            var ordered = GetOrderedSortedSet((Dictionary<string, double>)entry.Value, reverse);
            if (ordered.Count == 0)
            {
                return Array.Empty<KeyValuePair<string, double>>();
            }

            var normalizedStart = NormalizeIndex(start, ordered.Count);
            var normalizedStop = NormalizeIndex(stop, ordered.Count);
            if (normalizedStart < 0)
            {
                normalizedStart = 0;
            }
            if (normalizedStop >= ordered.Count)
            {
                normalizedStop = ordered.Count - 1;
            }
            if (normalizedStart > normalizedStop || normalizedStart >= ordered.Count)
            {
                return Array.Empty<KeyValuePair<string, double>>();
            }

            var length = normalizedStop - normalizedStart + 1;
            var result = new KeyValuePair<string, double>[length];
            for (var i = 0; i < length; i++)
            {
                result[i] = ordered[normalizedStart + i];
            }

            return result;
        }
    }

    internal KeyValuePair<string, double>[] SortedSetRangeByScore(string key, double min, bool minExclusive, double max, bool maxExclusive, bool reverse, int offset, int count)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.SortedSet, out var entry))
            {
                return Array.Empty<KeyValuePair<string, double>>();
            }

            var ordered = GetOrderedSortedSet((Dictionary<string, double>)entry.Value, reverse);
            var matched = new List<KeyValuePair<string, double>>();
            for (var i = 0; i < ordered.Count; i++)
            {
                var score = ordered[i].Value;
                if (ScoreInRange(score, min, minExclusive, max, maxExclusive))
                {
                    matched.Add(ordered[i]);
                }
            }

            if (offset < 0)
            {
                offset = 0;
            }

            if (offset >= matched.Count || count == 0)
            {
                return Array.Empty<KeyValuePair<string, double>>();
            }

            var take = count < 0 ? matched.Count - offset : Math.Min(count, matched.Count - offset);
            var result = new KeyValuePair<string, double>[take];
            for (var i = 0; i < take; i++)
            {
                result[i] = matched[offset + i];
            }

            return result;
        }
    }

    internal long SortedSetCount(string key, double min, bool minExclusive, double max, bool maxExclusive)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.SortedSet, out var entry))
            {
                return 0;
            }

            long count = 0;
            foreach (var pair in (Dictionary<string, double>)entry.Value)
            {
                if (ScoreInRange(pair.Value, min, minExclusive, max, maxExclusive))
                {
                    count++;
                }
            }

            return count;
        }
    }

    internal KeyValuePair<string, double>[] SortedSetPop(string key, bool max, int count)
    {
        if (count <= 0)
        {
            return Array.Empty<KeyValuePair<string, double>>();
        }

        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.SortedSet, out var entry))
            {
                return Array.Empty<KeyValuePair<string, double>>();
            }

            var sortedSet = (Dictionary<string, double>)entry.Value;
            if (sortedSet.Count == 0)
            {
                this.m_items.Remove(key);
                return Array.Empty<KeyValuePair<string, double>>();
            }

            var ordered = GetOrderedSortedSet(sortedSet, max);
            var take = Math.Min(count, ordered.Count);
            var result = new KeyValuePair<string, double>[take];
            for (var i = 0; i < take; i++)
            {
                result[i] = ordered[i];
                sortedSet.Remove(ordered[i].Key);
            }

            if (sortedSet.Count == 0)
            {
                this.m_items.Remove(key);
            }

            return result;
        }
    }

    internal KeyValuePair<string, double>[] SortedSetScan(string key, long cursor, string pattern, int count, out long nextCursor)
    {
        if (count <= 0)
        {
            count = 10;
        }

        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.SortedSet, out var entry))
            {
                nextCursor = 0;
                return Array.Empty<KeyValuePair<string, double>>();
            }

            var ordered = GetOrderedSortedSet((Dictionary<string, double>)entry.Value, false);
            var matched = new List<KeyValuePair<string, double>>();
            for (var i = 0; i < ordered.Count; i++)
            {
                if (string.IsNullOrEmpty(pattern) || pattern == "*" || RedisGlob.IsMatch(ordered[i].Key, pattern))
                {
                    matched.Add(ordered[i]);
                }
            }

            return Paginate(matched, cursor, count, out nextCursor);
        }
    }

    #endregion

    #region Hash

    /// <summary>
    /// 批量设置哈希字段，返回新增字段数量。
    /// </summary>
    public long HashSet(string key, IList<KeyValuePair<string, byte[]>> entries)
    {
        lock (this.m_syncRoot)
        {
            var hash = this.GetOrCreateHashNoLock(key);
            long added = 0;
            for (var i = 0; i < entries.Count; i++)
            {
                var field = entries[i].Key;
                if (!hash.ContainsKey(field))
                {
                    added++;
                }
                hash[field] = entries[i].Value ?? Array.Empty<byte>();
            }

            return added;
        }
    }

    /// <summary>
    /// 仅当哈希字段不存在时设置字段值。
    /// </summary>
    public bool HashSetIfNotExists(string key, string field, byte[] value)
    {
        lock (this.m_syncRoot)
        {
            var hash = this.GetOrCreateHashNoLock(key);
            if (hash.ContainsKey(field))
            {
                return false;
            }

            hash[field] = value ?? Array.Empty<byte>();
            return true;
        }
    }

    /// <summary>
    /// 获取哈希字段值。
    /// </summary>
    public bool HashGet(string key, string field, out byte[] value)
    {
        value = default;
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.Hash, out var entry))
            {
                return false;
            }

            return ((Dictionary<string, byte[]>)entry.Value).TryGetValue(field, out value);
        }
    }

    /// <summary>
    /// 批量获取哈希字段值。
    /// </summary>
    public byte[][] HashMultiGet(string key, IList<string> fields)
    {
        lock (this.m_syncRoot)
        {
            var result = new byte[fields.Count][];
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.Hash, out var entry))
            {
                return result;
            }

            var hash = (Dictionary<string, byte[]>)entry.Value;
            for (var i = 0; i < fields.Count; i++)
            {
                if (hash.TryGetValue(fields[i], out var value))
                {
                    result[i] = value;
                }
            }

            return result;
        }
    }

    /// <summary>
    /// 删除哈希字段。
    /// </summary>
    public long HashDelete(string key, IList<string> fields)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.Hash, out var entry))
            {
                return 0;
            }

            var hash = (Dictionary<string, byte[]>)entry.Value;
            long count = 0;
            for (var i = 0; i < fields.Count; i++)
            {
                if (hash.Remove(fields[i]))
                {
                    count++;
                }
            }

            if (hash.Count == 0)
            {
                this.m_items.Remove(key);
            }

            return count;
        }
    }

    /// <summary>
    /// 检查哈希字段是否存在。
    /// </summary>
    public bool HashExists(string key, string field)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.Hash, out var entry))
            {
                return false;
            }

            return ((Dictionary<string, byte[]>)entry.Value).ContainsKey(field);
        }
    }

    /// <summary>
    /// 获取哈希字段数量。
    /// </summary>
    public long HashLength(string key)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.Hash, out var entry))
            {
                return 0;
            }

            return ((Dictionary<string, byte[]>)entry.Value).Count;
        }
    }

    /// <summary>
    /// 获取哈希全部字段名。
    /// </summary>
    public string[] HashKeys(string key)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.Hash, out var entry))
            {
                return Array.Empty<string>();
            }

            return ((Dictionary<string, byte[]>)entry.Value).Keys.ToArray();
        }
    }

    /// <summary>
    /// 获取哈希全部字段值。
    /// </summary>
    public byte[][] HashValues(string key)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.Hash, out var entry))
            {
                return Array.Empty<byte[]>();
            }

            return ((Dictionary<string, byte[]>)entry.Value).Values.ToArray();
        }
    }

    /// <summary>
    /// 获取哈希全部字段与值。
    /// </summary>
    public KeyValuePair<string, byte[]>[] HashGetAll(string key)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.Hash, out var entry))
            {
                return Array.Empty<KeyValuePair<string, byte[]>>();
            }

            return ((Dictionary<string, byte[]>)entry.Value).ToArray();
        }
    }

    internal long HashIncrementBy(string key, string field, long delta)
    {
        lock (this.m_syncRoot)
        {
            var hash = this.GetOrCreateHashNoLock(key);
            long current = 0;
            if (hash.TryGetValue(field, out var existing))
            {
                if (!RedisValue.TryParseInt64(existing, out current))
                {
                    ThrowHelper.ThrowException(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
                }
            }

            long next;
            try
            {
                next = checked(current + delta);
            }
            catch (OverflowException)
            {
                ThrowHelper.ThrowException(TouchSocket.Core.Strings.RedisValueIsNotAnInteger);
                return 0;
            }

            hash[field] = Encoding.ASCII.GetBytes(next.ToString(CultureInfo.InvariantCulture));
            return next;
        }
    }

    internal double HashIncrementByFloat(string key, string field, double delta)
    {
        lock (this.m_syncRoot)
        {
            var hash = this.GetOrCreateHashNoLock(key);
            double current = 0;
            if (hash.TryGetValue(field, out var existing))
            {
                var text = Encoding.UTF8.GetString(existing);
                if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out current) || double.IsNaN(current) || double.IsInfinity(current))
                {
                    ThrowHelper.ThrowException(TouchSocket.Core.Strings.RedisErrNotValidFloat);
                }
            }

            var next = current + delta;
            if (double.IsNaN(next) || double.IsInfinity(next))
            {
                ThrowHelper.ThrowException(TouchSocket.Core.Strings.RedisErrNotValidFloat);
            }

            hash[field] = Encoding.ASCII.GetBytes(FormatDouble(next));
            return next;
        }
    }

    internal KeyValuePair<string, byte[]>[] HashScan(string key, long cursor, string pattern, int count, out long nextCursor)
    {
        if (count <= 0)
        {
            count = 10;
        }

        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.Hash, out var entry))
            {
                nextCursor = 0;
                return Array.Empty<KeyValuePair<string, byte[]>>();
            }

            var hash = (Dictionary<string, byte[]>)entry.Value;
            var ordered = hash.OrderBy(p => p.Key, StringComparer.Ordinal).ToArray();
            var matched = new List<KeyValuePair<string, byte[]>>();
            for (var i = 0; i < ordered.Length; i++)
            {
                if (string.IsNullOrEmpty(pattern) || pattern == "*" || RedisGlob.IsMatch(ordered[i].Key, pattern))
                {
                    matched.Add(ordered[i]);
                }
            }

            return Paginate(matched, cursor, count, out nextCursor);
        }
    }

    #endregion

    #region Set

    /// <summary>
    /// 向集合添加成员。
    /// </summary>
    public long SetAdd(string key, IList<string> members)
    {
        lock (this.m_syncRoot)
        {
            var set = this.GetOrCreateSetNoLock(key);
            long added = 0;
            for (var i = 0; i < members.Count; i++)
            {
                if (set.Add(members[i]))
                {
                    added++;
                }
            }

            return added;
        }
    }

    /// <summary>
    /// 从集合移除成员。
    /// </summary>
    public long SetRemove(string key, IList<string> members)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.Set, out var entry))
            {
                return 0;
            }

            var set = (HashSet<string>)entry.Value;
            long removed = 0;
            for (var i = 0; i < members.Count; i++)
            {
                if (set.Remove(members[i]))
                {
                    removed++;
                }
            }

            if (set.Count == 0)
            {
                this.m_items.Remove(key);
            }

            return removed;
        }
    }

    /// <summary>
    /// 获取集合全部成员。
    /// </summary>
    public string[] SetMembers(string key)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.Set, out var entry))
            {
                return Array.Empty<string>();
            }

            return ((HashSet<string>)entry.Value).ToArray();
        }
    }

    /// <summary>
    /// 检查成员是否存在于集合中。
    /// </summary>
    public bool SetIsMember(string key, string member)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.Set, out var entry))
            {
                return false;
            }

            return ((HashSet<string>)entry.Value).Contains(member);
        }
    }

    /// <summary>
    /// 获取集合成员数量。
    /// </summary>
    public long SetLength(string key)
    {
        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.Set, out var entry))
            {
                return 0;
            }

            return ((HashSet<string>)entry.Value).Count;
        }
    }

    internal string[] SetPop(string key, int count)
    {
        if (count <= 0)
        {
            return Array.Empty<string>();
        }

        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.Set, out var entry))
            {
                return Array.Empty<string>();
            }

            var set = (HashSet<string>)entry.Value;
            if (set.Count == 0)
            {
                this.m_items.Remove(key);
                return Array.Empty<string>();
            }

            var list = set.ToList();
            var take = Math.Min(count, list.Count);
            var result = new string[take];
            for (var i = 0; i < take; i++)
            {
                var idx = this.m_random.Next(list.Count);
                result[i] = list[idx];
                set.Remove(list[idx]);
                list.RemoveAt(idx);
            }

            if (set.Count == 0)
            {
                this.m_items.Remove(key);
            }

            return result;
        }
    }

    internal string[] SetRandomMember(string key, int count, bool allowDuplicates)
    {
        if (count <= 0)
        {
            return Array.Empty<string>();
        }

        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.Set, out var entry))
            {
                return Array.Empty<string>();
            }

            var list = ((HashSet<string>)entry.Value).ToList();
            if (list.Count == 0)
            {
                return Array.Empty<string>();
            }

            if (allowDuplicates)
            {
                var result = new string[count];
                for (var i = 0; i < count; i++)
                {
                    result[i] = list[this.m_random.Next(list.Count)];
                }
                return result;
            }
            else
            {
                var take = Math.Min(count, list.Count);
                var result = new string[take];
                for (var i = 0; i < take; i++)
                {
                    var idx = this.m_random.Next(list.Count);
                    result[i] = list[idx];
                    list.RemoveAt(idx);
                }
                return result;
            }
        }
    }

    internal string[] SetUnion(IList<string> keys)
    {
        lock (this.m_syncRoot)
        {
            var result = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < keys.Count; i++)
            {
                if (this.TryGetEntryNoLock(keys[i], RedisEntryKind.Set, out var entry))
                {
                    result.UnionWith((HashSet<string>)entry.Value);
                }
            }

            return result.ToArray();
        }
    }

    internal string[] SetIntersect(IList<string> keys)
    {
        lock (this.m_syncRoot)
        {
            if (keys.Count == 0)
            {
                return Array.Empty<string>();
            }

            HashSet<string> result = null;
            for (var i = 0; i < keys.Count; i++)
            {
                if (!this.TryGetEntryNoLock(keys[i], RedisEntryKind.Set, out var entry))
                {
                    // 继续检查剩余键的类型，保持与 Redis WRONGTYPE 行为一致
                    for (var j = i + 1; j < keys.Count; j++)
                    {
                        this.TryGetEntryNoLock(keys[j], RedisEntryKind.Set, out _);
                    }
                    return Array.Empty<string>();
                }

                var current = (HashSet<string>)entry.Value;
                if (result is null)
                {
                    result = new HashSet<string>(current, StringComparer.Ordinal);
                }
                else
                {
                    result.IntersectWith(current);
                }
            }

            return result is null ? Array.Empty<string>() : result.ToArray();
        }
    }

    internal string[] SetDiff(IList<string> keys)
    {
        lock (this.m_syncRoot)
        {
            if (keys.Count == 0)
            {
                return Array.Empty<string>();
            }

            if (!this.TryGetEntryNoLock(keys[0], RedisEntryKind.Set, out var firstEntry))
            {
                for (var j = 1; j < keys.Count; j++)
                {
                    this.TryGetEntryNoLock(keys[j], RedisEntryKind.Set, out _);
                }
                return Array.Empty<string>();
            }

            var result = new HashSet<string>((HashSet<string>)firstEntry.Value, StringComparer.Ordinal);
            for (var i = 1; i < keys.Count; i++)
            {
                if (this.TryGetEntryNoLock(keys[i], RedisEntryKind.Set, out var entry))
                {
                    result.ExceptWith((HashSet<string>)entry.Value);
                }
            }

            return result.ToArray();
        }
    }

    internal string[] SetScan(string key, long cursor, string pattern, int count, out long nextCursor)
    {
        if (count <= 0)
        {
            count = 10;
        }

        lock (this.m_syncRoot)
        {
            if (!this.TryGetEntryNoLock(key, RedisEntryKind.Set, out var entry))
            {
                nextCursor = 0;
                return Array.Empty<string>();
            }

            var ordered = ((HashSet<string>)entry.Value).OrderBy(m => m, StringComparer.Ordinal).ToArray();
            var matched = new List<string>();
            for (var i = 0; i < ordered.Length; i++)
            {
                if (string.IsNullOrEmpty(pattern) || pattern == "*" || RedisGlob.IsMatch(ordered[i], pattern))
                {
                    matched.Add(ordered[i]);
                }
            }

            return Paginate(matched, cursor, count, out nextCursor);
        }
    }

    #endregion

    internal static string FormatDouble(double value)
    {
        if (double.IsPositiveInfinity(value))
        {
            return "inf";
        }
        if (double.IsNegativeInfinity(value))
        {
            return "-inf";
        }
        if (value == 0)
        {
            return "0";
        }

        return value.ToString("G17", CultureInfo.InvariantCulture);
    }

    private void SweepExpiredNoLock()
    {
        List<string> expiredKeys = null;
        foreach (var pair in this.m_items)
        {
            if (pair.Value.IsExpired())
            {
                if (expiredKeys is null)
                {
                    expiredKeys = new List<string>();
                }
                expiredKeys.Add(pair.Key);
            }
        }

        if (expiredKeys is not null)
        {
            for (var i = 0; i < expiredKeys.Count; i++)
            {
                this.m_items.Remove(expiredKeys[i]);
            }
        }
    }

    private List<byte[]> GetOrCreateListNoLock(string key)
    {
        if (!this.TryGetAliveEntryNoLock(key, out var entry))
        {
            var list = new List<byte[]>();
            this.m_items[key] = new RedisEntry(RedisEntryKind.List, list, 0);
            return list;
        }

        if (entry.Kind != RedisEntryKind.List)
        {
            ThrowWrongType();
        }

        return (List<byte[]>)entry.Value;
    }

    private Dictionary<string, double> GetOrCreateSortedSetNoLock(string key)
    {
        if (!this.TryGetAliveEntryNoLock(key, out var entry))
        {
            var sortedSet = new Dictionary<string, double>(StringComparer.Ordinal);
            this.m_items[key] = new RedisEntry(RedisEntryKind.SortedSet, sortedSet, 0);
            return sortedSet;
        }

        if (entry.Kind != RedisEntryKind.SortedSet)
        {
            ThrowWrongType();
        }

        return (Dictionary<string, double>)entry.Value;
    }

    private Dictionary<string, byte[]> GetOrCreateHashNoLock(string key)
    {
        if (!this.TryGetAliveEntryNoLock(key, out var entry))
        {
            var hash = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            this.m_items[key] = new RedisEntry(RedisEntryKind.Hash, hash, 0);
            return hash;
        }

        if (entry.Kind != RedisEntryKind.Hash)
        {
            ThrowWrongType();
        }

        return (Dictionary<string, byte[]>)entry.Value;
    }

    private HashSet<string> GetOrCreateSetNoLock(string key)
    {
        if (!this.TryGetAliveEntryNoLock(key, out var entry))
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            this.m_items[key] = new RedisEntry(RedisEntryKind.Set, set, 0);
            return set;
        }

        if (entry.Kind != RedisEntryKind.Set)
        {
            ThrowWrongType();
        }

        return (HashSet<string>)entry.Value;
    }

    private bool TryGetAliveEntryNoLock(string key, out RedisEntry entry)
    {
        if (!this.m_items.TryGetValue(key, out entry))
        {
            return false;
        }

        if (entry.IsExpired())
        {
            this.m_items.Remove(key);
            entry = null;
            return false;
        }

        return true;
    }

    private bool TryGetEntryNoLock(string key, RedisEntryKind kind, out RedisEntry entry)
    {
        if (!this.TryGetAliveEntryNoLock(key, out entry))
        {
            return false;
        }

        if (entry.Kind != kind)
        {
            ThrowWrongType();
        }

        return true;
    }

    private static List<KeyValuePair<string, double>> GetOrderedSortedSet(Dictionary<string, double> sortedSet, bool reverse)
    {
        var list = new List<KeyValuePair<string, double>>(sortedSet);
        list.Sort((a, b) =>
        {
            var cmp = a.Value.CompareTo(b.Value);
            if (cmp == 0)
            {
                cmp = string.CompareOrdinal(a.Key, b.Key);
            }

            return reverse ? -cmp : cmp;
        });
        return list;
    }

    private static bool ScoreInRange(double score, double min, bool minExclusive, double max, bool maxExclusive)
    {
        if (minExclusive ? score <= min : score < min)
        {
            return false;
        }

        if (maxExclusive ? score >= max : score > max)
        {
            return false;
        }

        return true;
    }

    private static T[] Paginate<T>(IList<T> items, long cursor, int count, out long nextCursor)
    {
        if (cursor < 0 || cursor >= items.Count)
        {
            nextCursor = 0;
            return Array.Empty<T>();
        }

        var start = (int)cursor;
        var take = Math.Min(count, items.Count - start);
        var result = new T[take];
        for (var i = 0; i < take; i++)
        {
            result[i] = items[start + i];
        }

        nextCursor = start + take >= items.Count ? 0 : start + take;
        return result;
    }

    private static bool BytesEqual(byte[] left, byte[] right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }
        if (left is null || right is null || left.Length != right.Length)
        {
            return false;
        }

        for (var i = 0; i < left.Length; i++)
        {
            if (left[i] != right[i])
            {
                return false;
            }
        }

        return true;
    }

    private static int NormalizeIndex(int index, int count)
    {
        return index < 0 ? count + index : index;
    }

    private static string GetKindName(RedisEntryKind kind)
    {
        switch (kind)
        {
            case RedisEntryKind.String: return "string";
            case RedisEntryKind.List: return "list";
            case RedisEntryKind.SortedSet: return "zset";
            case RedisEntryKind.Hash: return "hash";
            case RedisEntryKind.Set: return "set";
            default: return "none";
        }
    }

    private static void ThrowWrongType()
    {
        ThrowHelper.ThrowException(TouchSocket.Core.Strings.RedisWrongTypeOperation);
    }

    internal readonly struct KeyspaceStat
    {
        public KeyspaceStat(int databaseIndex, int keys, int expires)
        {
            this.DatabaseIndex = databaseIndex;
            this.Keys = keys;
            this.Expires = expires;
        }

        public int DatabaseIndex { get; }

        public int Keys { get; }

        public int Expires { get; }
    }

    private enum RedisEntryKind
    {
        String,
        List,
        SortedSet,
        Hash,
        Set
    }

    private sealed class RedisEntry
    {
        public RedisEntry(RedisEntryKind kind, object value, long expireAtTicks)
        {
            this.Kind = kind;
            this.Value = value;
            this.ExpireAtTicks = expireAtTicks;
        }

        public RedisEntryKind Kind { get; }

        public object Value { get; }

        public long ExpireAtTicks { get; }

        public bool IsExpired()
        {
            return this.ExpireAtTicks > 0 && DateTime.UtcNow.Ticks >= this.ExpireAtTicks;
        }
    }
}
