//------------------------------------------------------------------------------
//  此代码版权（除特别声明或在XREF结尾的命名空间的代码）归作者本人若汝棋茗所有
//  源代码使用协议遵循本仓库的开源协议及附加协议，若本仓库没有设置，则按MIT开源协议授权
//  CSDN博客：https://blog.csdn.net/qq_40374647
//  哔哩哔哩视频：https://space.bilibili.com/94253567
//  Gitee源代码仓库：https://gitee.com/RRQM_Home
//  Github源代码仓库：https://github.com/RRQM
//  API首页：https://touchsocket.net/
//  交流QQ群：234762506
//  感谢您的下载和使用
//------------------------------------------------------------------------------
using TouchSocket.Sockets;

namespace TouchSocket.Mqtt;

/// <summary>MQTT 共享消息代理、订阅快照路由和持久会话管理。</summary>
public class MqttBroker : DisposableObject
{
    private readonly object m_sync = new();
    private readonly Dictionary<string, MqttSessionActor> m_sessions = new(StringComparer.Ordinal);
    private Dictionary<string, DistributeMessage> m_retained = new(StringComparer.Ordinal);
    /// <summary>由宿主提供正文存储，空值表示使用内存。</summary>
    private IMqttRetainedStore m_retainedStore;
    /// <summary>每连接重放队列的待处理订阅批次上限。</summary>
    private int m_retainedReplayCapacity;
    /// <summary>只为正在写入外部存储的主题记录提交次序。</summary>
    private Dictionary<string, RetainedWrite> m_retainedWrites;
    /// <summary>代理关停时取消现有外部正文写入，并阻止后续写入。</summary>
    private readonly CancellationTokenSource m_retainedWriteShutdown = new();
    private readonly Dictionary<string, List<Route>> m_routes = new(StringComparer.Ordinal);
    private long m_routeVersion = -1;
    private Timer m_expiry;
    private bool m_disposed;
    private readonly List<Task> m_workers = new();

    private readonly ThreadSafeTopicSubscriptions m_topicToActors = new();
    private long m_subscriptionVersion;
    private TimeSpan m_sessionExpiry;
    internal long SubscriptionVersion => Interlocked.Read(ref this.m_subscriptionVersion);
    /// <summary>
    /// 获取或设置消息队列的最大容量。
    /// </summary>
    public int MessageCapacity { get; set; }

    /// <summary>
    /// 获取或设置当消息队列溢出时的处理策略。
    /// </summary>
    public QueueOverflowPolicy QueueOverflowPolicy { get; set; }

    /// <summary>
    /// 获取或设置消息并发发布的最大并发数。
    /// </summary>
    public int PublishConcurrency { get; set; }

    /// <summary>
    /// 获取或设置消息的过期时长。
    /// </summary>
    public TimeSpan MessageExpiry { get; set; }

    /// <summary>
    /// 获取或设置离线会话的过期时长。超过该时长的离线会话将自动从代理中移除。
    /// 设置为 <see cref="TimeSpan.Zero"/> 时禁用自动清除。
    /// </summary>
    public TimeSpan SessionExpiry
    {
        get => this.m_sessionExpiry;
        set
        {
            this.m_sessionExpiry = value;
            this.ResetExpiry();
        }
    }

    /// <summary>
    /// 将订阅者添加到指定主题。
    /// </summary>
    /// <param name="topic">主题名称。</param>
    /// <param name="subscriber">订阅者实例。</param>
    public void AddSubscriber(string topic, Subscription subscriber)
    {
        this.m_topicToActors.AddSubscriber(topic, subscriber);
        Interlocked.Increment(ref this.m_subscriptionVersion);
    }

    /// <summary>
    /// 清空所有主题、订阅者和保留消息。
    /// </summary>
    public void Clear()
    {
        Dictionary<string, DistributeMessage> retained;
        lock (this.m_sync)
        {
            this.m_topicToActors.Clear();
            Interlocked.Increment(ref this.m_subscriptionVersion);
            this.m_routes.Clear();
            retained = this.DetachRetained();
        }

        DisposeRetained(retained);
    }

    /// <summary>
    /// 移除指定主题的所有订阅者（保留空主题）。
    /// </summary>
    /// <param name="topic">主题名称。</param>
    public bool ClearTopic(string topic)
    {
        var changed = this.m_topicToActors.ClearTopic(topic);
        Interlocked.Increment(ref this.m_subscriptionVersion);
        return changed;
    }

    /// <summary>
    /// 检查指定主题是否包含特定订阅者。
    /// </summary>
    /// <param name="topic">主题名称。</param>
    /// <param name="subscriber">订阅者实例。</param>
    public bool ContainsSubscriber(string topic, Subscription subscriber)
    {
        return this.m_topicToActors.ContainsSubscriber(topic, subscriber);
    }

    /// <summary>获取全部主题快照。</summary>
    public IReadOnlyList<string> GetAllTopics() => this.m_topicToActors.GetAllTopics();
    /// <summary>移除会话并清除其订阅。</summary>
    public bool RemoveMqttSessionActor(string clientId) => this.Remove(clientId);

    /// <summary>只清理当前断开的会话实例，保留同一 ID 后续建立的会话。</summary>
    internal void RemoveMqttSessionActor(MqttSessionActor session) => this.Remove(session.Id, session);

    /// <summary>
    /// 获取与指定主题匹配的订阅者（支持通配符匹配）。
    /// </summary>
    public IReadOnlyList<Subscription> GetSubscribers(string topic)
    {
        return this.m_topicToActors.GetSubscribers(topic);
    }

    /// <summary>
    /// 加载配置选项。
    /// </summary>
    /// <param name="option">配置选项。</param>
    public void LoadConfig(MqttBrokerOption option)
    {
        this.SessionExpiry = option.SessionExpiry;
        this.MessageCapacity = option.MessageCapacity;
        this.QueueOverflowPolicy = option.QueueOverflowPolicy;
        this.MessageExpiry = option.MessageExpiry;
        this.PublishConcurrency = option.PublishConcurrency;
        this.m_retainedReplayCapacity = option.RetainedReplayCapacity;

        Dictionary<string, DistributeMessage> retained;
        lock (this.m_sync)
        {
            if (this.m_disposed || ReferenceEquals(this.m_retainedStore, option.RetainedStore))
            {
                return;
            }

            this.m_retainedStore = option.RetainedStore;
            retained = this.DetachRetained();
        }

        DisposeRetained(retained);
    }

    /// <summary>
    /// 注册参与者。
    /// </summary>
    /// <param name="clientId">客户端ID。</param>
    /// <param name="topic">主题。</param>
    /// <param name="qosLevel">服务质量等级。</param>
    public void RegisterActor(string clientId, string topic, QosLevel qosLevel)
        => this.AddSubscriber(topic, new Subscription(clientId, qosLevel));

    /// <summary>
    /// 从指定主题移除订阅者。
    /// </summary>
    /// <param name="topic">主题名称。</param>
    /// <param name="subscriber">订阅者实例。</param>
    public bool RemoveSubscriber(string topic, Subscription subscriber)
    {
        var changed = this.m_topicToActors.RemoveSubscriber(topic, subscriber);
        Interlocked.Increment(ref this.m_subscriptionVersion);
        return changed;
    }

    /// <summary>
    /// 注销参与者。
    /// </summary>
    /// <param name="clientId">客户端ID。</param>
    /// <param name="topic">主题。</param>
    /// <returns>是否成功注销。</returns>
    public bool UnregisterActor(string clientId, string topic)
    {
        var changed = this.m_topicToActors.RemoveSubscriber(topic, new Subscription(clientId));
        Interlocked.Increment(ref this.m_subscriptionVersion);
        return changed;
    }


    internal bool IsInCallback => ReferenceEquals(MqttSessionActor.CurrentBroker, this);

    /// <summary>获取或创建共享持久会话 Actor，并为连接握手保留会话。</summary>
    public MqttSessionActor GetOrCreateMqttSessionActor(string id)
    {
        lock (this.m_sync)
        {
            if (this.m_disposed)
            {
                throw new ObjectDisposedException(nameof(MqttBroker));
            }

            var present = this.m_sessions.TryGetValue(id, out var session);
            if (!present)
            {
                session = new MqttSessionActor(this, this.PublishConcurrency)
                { MessageCapacity = this.MessageCapacity, MessageExpiry = this.MessageExpiry, QueueOverflowPolicy = this.QueueOverflowPolicy };
                this.m_workers.RemoveAll(static task => task.IsCompleted);
                this.m_workers.Add(session.Completion);
                this.m_sessions.Add(id, session);
                this.m_routes.Clear();
            }
            if (present)
            {
                session.MakeSessionPresent();
            }

            session.Reserve(id);
            return session;
        }
    }

    private bool Remove(string id, MqttSessionActor expected = null)
    {
        MqttSessionActor session;
        lock (this.m_sync)
        {
            if (!this.m_sessions.TryGetValue(id, out session) || (expected != null && !ReferenceEquals(session, expected)))
            {
                return false;
            }

            this.DetachSession(id);
        }
        session.Dispose();
        return true;
    }

    /// <summary>持有代理锁时移除会话及其路由，调用方在锁外释放发送队列。</summary>
    private void DetachSession(string id)
    {
        this.m_sessions.Remove(id);
        foreach (var topic in this.GetAllTopics())
        {
            this.UnregisterActor(id, topic);
        }
    }

    /// <summary>向匹配主题的所有会话转发消息。</summary>
    public ValueTask<int> ForwardMessageAsync(MqttArrivedMessage message)
        => this.ForwardMessageAsync(message, null);

    /// <summary>在调用方请求仍有效时转发消息，并将取消传递给外部保留正文写入。</summary>
    public ValueTask<int> ForwardMessageAsync(MqttArrivedMessage message, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return this.ForwardMessageAsync(message, null, cancellationToken: cancellationToken);
    }

    /// <summary>普通发布在没有匹配路由时同步返回，保留发布进入正文存储流程。</summary>
    internal ValueTask<int> ForwardMessageAsync(MqttArrivedMessage message, IClosableClient publisher,
        bool retryOnStorageFailure = false, CancellationToken cancellationToken = default)
    {
        if (message.Retain)
        {
            return this.ForwardRetainedMessageAsync(message, publisher, retryOnStorageFailure, cancellationToken);
        }

        List<Route> routes;
        lock (this.m_sync)
        {
            if (this.m_disposed)
            {
                return default;
            }

            routes = this.GetRoutes(message.TopicName);
        }

        return routes.Count == 0 ? default : ForwardToRoutesAsync(message, routes);
    }

    /// <summary>更新内存索引，或登记一次受发布连接生命周期约束的外部写入。</summary>
    private ValueTask<int> ForwardRetainedMessageAsync(MqttArrivedMessage message, IClosableClient publisher,
        bool retryOnStorageFailure, CancellationToken cancellationToken)
    {
        List<Route> routes;
        IMqttRetainedStore store = null;
        RetainedWrite write = null;
        long writeId = 0;
        CancellationToken shutdown = default;
        DistributeMessage previous = null;
        SharedPayload payload = null;
        lock (this.m_sync)
        {
            if (this.m_disposed)
            {
                return default;
            }

            if (!message.Payload.IsEmpty && (store = this.m_retainedStore) != null)
            {
                this.m_retainedWrites ??= new(StringComparer.Ordinal);
                if (!this.m_retainedWrites.TryGetValue(message.TopicName, out write))
                {
                    write = new RetainedWrite();
                    this.m_retainedWrites.Add(message.TopicName, write);
                }

                write.Pending++;
                writeId = ++write.Requested;
                shutdown = this.m_retainedWriteShutdown.Token;
                routes = null;
            }
            else
            {
                if (message.Payload.IsEmpty && this.m_retainedWrites != null &&
                    this.m_retainedWrites.TryGetValue(message.TopicName, out var pending))
                {
                    pending.Committed = ++pending.Requested;
                }

                routes = this.GetRoutes(message.TopicName);
                DistributeMessage retained = null;
                if (!message.Payload.IsEmpty)
                {
                    payload = new SharedPayload(message.Payload, routes.Count + 1);
                    retained = new DistributeMessage(message.TopicName, true, message.QosLevel, payload);
                }
                previous = this.ReplaceRetained(message.TopicName, retained);
            }
        }

        if (store != null)
        {
            return this.StoreAndForwardAsync(message, store, write, writeId, shutdown, publisher,
                retryOnStorageFailure, cancellationToken);
        }

        previous?.Dispose();
        return routes.Count == 0 ? default : ForwardToRoutesAsync(message, routes, payload);
    }

    /// <summary>为命中的会话共享一次实时发布的正文，并转交发送队列。</summary>
    /// <param name="message">向既有订阅实时转发的发布。</param>
    /// <param name="routes">发布时已匹配的会话快照。</param>
    /// <param name="payload">内存保留索引已为每条路由预留的正文引用。</param>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder<>))]
#endif
    private static async ValueTask<int> ForwardToRoutesAsync(MqttArrivedMessage message, List<Route> routes,
        SharedPayload payload = null)
    {
        payload ??= new SharedPayload(message.Payload, routes.Count);
        var delivered = 0;
        var remaining = routes.Count;
        try
        {
            foreach (var route in routes)
            {
                var retain = message.Retain && route.Subscription.RetainAsPublished;
                var envelope = new DistributeMessage(message.TopicName, retain, MqttExtension.MinQosLevel(route.Subscription.QosLevel, message.QosLevel), payload);
                remaining--; // PostAsync 始终接管此引用，包括丢弃回调抛出异常的情况。
                await route.Session.PostAsync(envelope).ConfigureDefaultAwait();
                delivered++;
            }
            return delivered;
        }
        finally
        {
            while (remaining-- > 0)
            {
                payload.Dispose();
            }
        }
    }

    /// <summary>提交外部正文版本，取得同一时点的路由快照后向会话转发。</summary>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder<>))]
#endif
    private async ValueTask<int> StoreAndForwardAsync(MqttArrivedMessage message,
        IMqttRetainedStore store, RetainedWrite write, long writeId, CancellationToken shutdown, IClosableClient publisher,
        bool retryOnStorageFailure, CancellationToken cancellationToken)
    {
        var topic = message.TopicName;
        StoredRetainedPayload stored = null;
        DistributeMessage previous = null;
        List<Route> routes;
        try
        {
            try
            {
                shutdown.ThrowIfCancellationRequested();
                var receiveClosed = (publisher as IReceiveClosedClient)?.ReceiveClosedToken ?? default;
                var publishToken = receiveClosed.CanBeCanceled ? receiveClosed : publisher?.ClosedToken ?? cancellationToken;
                using var linked = publishToken.CanBeCanceled
                    ? CancellationTokenSource.CreateLinkedTokenSource(shutdown, publishToken)
                    : null;
                var token = linked?.Token ?? shutdown;
                token.ThrowIfCancellationRequested();
                var length = checked((int)message.Payload.Length);
                var handle = await store.StoreAsync(topic, message.QosLevel, message.Payload, token).ConfigureDefaultAwait();
                stored = new StoredRetainedPayload(handle, length);
                token.ThrowIfCancellationRequested();
            }
            catch (Exception ex) when (retryOnStorageFailure)
            {
                throw new MqttRetainedWriteException(ex);
            }

            lock (this.m_sync)
            {
                if (this.m_disposed)
                {
                    return 0;
                }

                if (writeId > write.Committed && this.m_retainedWrites.TryGetValue(topic, out var current) &&
                    ReferenceEquals(write, current))
                {
                    previous = this.ReplaceRetained(topic, new DistributeMessage(topic, true, message.QosLevel, stored));
                    stored = null;
                    write.Committed = writeId;
                }

                routes = this.GetRoutes(topic);
            }
        }
        finally
        {
            lock (this.m_sync)
            {
                if (--write.Pending == 0 && this.m_retainedWrites.TryGetValue(topic, out var current) &&
                    ReferenceEquals(write, current))
                {
                    this.m_retainedWrites.Remove(topic);
                }
            }

            previous?.Dispose();
            stored?.Dispose();
        }

        return routes.Count == 0 ? 0 : await ForwardToRoutesAsync(message, routes).ConfigureDefaultAwait();
    }

    /// <summary>持有代理锁时替换或移除主题索引，并转交旧版本的引用。</summary>
    private DistributeMessage ReplaceRetained(string topic, DistributeMessage retained)
    {
        this.m_retained.TryGetValue(topic, out var previous);
        if (retained != null)
        {
            this.m_retained[topic] = retained;
        }
        else
        {
            this.m_retained.Remove(topic);
        }

        return previous;
    }

    /// <summary>持有代理锁时重用当前订阅版本的实时路由快照。</summary>
    private List<Route> GetRoutes(string topic)
    {
        var version = this.SubscriptionVersion;
        return this.m_routeVersion == version && this.m_routes.TryGetValue(topic, out var routes)
            ? routes
            : this.CreateRoutes(topic, version);
    }

    /// <summary>订阅版本变动或主题未命中缓存时构建稳定的会话快照。</summary>
    private List<Route> CreateRoutes(string topic, long version)
    {
        if (this.m_routeVersion != version)
        {
            this.m_routes.Clear();
            this.m_routeVersion = version;
        }

        if (this.m_routes.Count >= 1024)
        {
            this.m_routes.Clear();
        }

        var snapshot = new List<Route>();
        foreach (var subscription in this.GetSubscribers(topic))
        {
            if (this.m_sessions.TryGetValue(subscription.ClientId, out var target))
            {
                snapshot.Add(new Route(subscription, target));
            }
        }

        this.m_routes.Add(topic, snapshot);
        return snapshot;
    }

#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    internal async ValueTask SubscribeAsync(MqttSessionActor session, MqttSubscribeMessage message, CancellationToken token)
    {
        List<DistributeMessage> retained = null;
        MqttRetainedReplayQueue replayQueue = null;
        var ack = new MqttSubAckMessage { MessageId = message.MessageId };
        try
        {
            lock (this.m_sync)
            {
                if (this.m_disposed)
                {
                    return;
                }

                var requests = message.SubscribeRequests;
                var version5 = session.Version == MqttProtocolVersion.V500;
                var matches = this.FindRetainedMatches(session, requests, version5);
                var replayCapacity = this.m_retainedReplayCapacity;
                if (matches != null && replayCapacity > 0)
                {
                    replayQueue = session.CurrentProtocol.GetRetainedReplayQueue(session);
                    if (replayQueue.IsFull(replayCapacity))
                    {
                        throw new IOException("The MQTT retained-message replay queue is full.");
                    }
                }

                foreach (var request in requests)
                {
                    this.AddSubscriber(request.Topic, new Subscription(session.Id, request.QosLevel,
                        version5 && request.RetainAsPublished));
                    ack.AddReturnCode(request.QosLevel);
                }

                if (matches != null)
                {
                    retained = new List<DistributeMessage>(matches.Count);
                    foreach (var match in matches)
                    {
                        var stored = match.Key;
                        var payload = stored.SharedPayload;
                        retained.Add(new DistributeMessage(stored.TopicName, true, match.Value, payload));
                        payload.AddReference();
                    }
                }
            }

            await session.SendMessageAsync(ack, token).ConfigureDefaultAwait();
            if (retained == null)
            {
                return;
            }

            if (replayQueue != null)
            {
                if (replayQueue.TryEnqueue(retained))
                {
                    retained = null;
                }
                return;
            }

            while (retained.Count != 0)
            {
                var last = retained.Count - 1;
                var item = retained[last];
                retained.RemoveAt(last);
                await session.PostAsync(item).ConfigureDefaultAwait();
            }
        }
        finally
        {
            if (retained != null)
            {
                foreach (var item in retained)
                {
                    item.Dispose();
                }
            }
        }
    }

    /// <summary>在登记订阅前确定要重放的保留消息，同一报文中较早的过滤器视为已订阅。</summary>
    private Dictionary<DistributeMessage, QosLevel> FindRetainedMatches(MqttSessionActor session,
        IReadOnlyList<SubscribeRequest> requests, bool version5)
    {
        if (this.m_retained.Count == 0)
        {
            return null;
        }

        var seen = version5 && requests.Count > 1 ? new HashSet<string>(StringComparer.Ordinal) : null;
        Dictionary<DistributeMessage, QosLevel> matches = null;
        foreach (var request in requests)
        {
            var topic = request.Topic;
            var firstInPacket = seen == null || seen.Add(topic);
            if (version5 && request.RetainHandling != MqttRetainHandling.SendAtSubscribe
                && (request.RetainHandling != MqttRetainHandling.SendAtSubscribeIfNewSubscriptionOnly
                    || !firstInPacket || this.ContainsSubscriber(topic, new Subscription(session.Id))))
            {
                continue;
            }

            if (topic.AsSpan().IndexOfAny('+', '#') < 0)
            {
                if (this.m_retained.TryGetValue(topic, out var stored))
                {
                    AddRetainedMatch(ref matches, stored, request.QosLevel);
                }
                continue;
            }

            foreach (var stored in this.m_retained.Values)
            {
                if (MqttExtension.IsTopicMatch(stored.TopicName, topic))
                {
                    AddRetainedMatch(ref matches, stored, request.QosLevel);
                }
            }
        }
        return matches;
    }

    /// <summary>同一订阅批次中匹配同一正文的过滤器合并，使用匹配项中最高的有效发布 QoS。</summary>
    private static void AddRetainedMatch(ref Dictionary<DistributeMessage, QosLevel> matches, DistributeMessage stored, QosLevel subscribeQos)
    {
        matches ??= new Dictionary<DistributeMessage, QosLevel>();
        var qos = MqttExtension.MinQosLevel(subscribeQos, stored.QosLevel);
        if (!matches.TryGetValue(stored, out var previous) || qos > previous)
        {
            matches[stored] = qos;
        }
    }

    internal ValueTask UnsubscribeAsync(MqttSessionActor session, MqttUnsubscribeMessage message, CancellationToken token)
    {
        foreach (var topic in message.TopicFilters)
        {
            this.UnregisterActor(session.Id, topic);
        }

        return session.SendMessageAsync(new MqttUnsubAckMessage { MessageId = message.MessageId }, token);
    }

    private readonly struct Route
    {
        internal Route(Subscription subscription, MqttSessionActor session) { this.Subscription = subscription; this.Session = session; }
        internal Subscription Subscription { get; }
        internal MqttSessionActor Session { get; }
    }

    /// <summary>记录同主题写入的进入次序，使主题索引保留最新的成功提交。</summary>
    private sealed class RetainedWrite
    {
        /// <summary>该主题最后登记的操作编号。</summary>
        internal long Requested;

        /// <summary>该主题最后生效的写入或删除编号。</summary>
        internal long Committed;

        /// <summary>尚待收尾的外部写入数量。</summary>
        internal int Pending;
    }

    /// <summary>持有代理锁时摘除索引和在途写入登记，使迟到的写入无法重新加入索引。</summary>
    private Dictionary<string, DistributeMessage> DetachRetained()
    {
        this.m_retainedWrites?.Clear();
        if (this.m_retained.Count == 0)
        {
            return null;
        }

        var retained = this.m_retained;
        this.m_retained = new(StringComparer.Ordinal);
        return retained;
    }

    /// <summary>在代理锁外释放索引对正文版本的引用。</summary>
    private static void DisposeRetained(Dictionary<string, DistributeMessage> retained)
    {
        if (retained != null)
        {
            foreach (var message in retained.Values)
            {
                message.Dispose();
            }
        }
    }

    private void ResetExpiry()
    {
        lock (this.m_sync)
        {
            this.m_expiry?.Dispose();
            this.m_expiry = null;
            if (!this.m_disposed && this.SessionExpiry > TimeSpan.Zero)
            {
                var interval = Math.Max(1, (int)Math.Min(30000, this.SessionExpiry.TotalMilliseconds));
                this.m_expiry = new Timer(this.Cleanup, null, interval, interval);
            }
        }
    }

    private void Cleanup(object state)
    {
        List<MqttSessionActor> expired = null;
        lock (this.m_sync)
        {
            if (this.m_disposed || this.SessionExpiry <= TimeSpan.Zero)
            {
                return;
            }

            foreach (var session in this.m_sessions.Values)
            {
                if (session.OfflineSince is { } since && DateTimeOffset.UtcNow - since >= this.SessionExpiry)
                {
                    (expired ??= new()).Add(session);
                }
            }

            if (expired == null)
            {
                return;
            }

            foreach (var session in expired)
            {
                this.DetachSession(session.Id);
            }
        }

        foreach (var session in expired)
        {
            session.Dispose();
        }
    }

    internal async ValueTask DisposeAsync()
    {
        this.Dispose();
        Task[] workers;
        lock (this.m_sync)
        {
            workers = this.m_workers.ToArray();
        }

        await Task.WhenAll(workers).ConfigureDefaultAwait();
    }

    /// <summary>在宿主等待会话退出之前发出外部存储的关停信号。</summary>
    internal void CancelRetainedWrites() => this.m_retainedWriteShutdown.SafeCancel();

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (!disposing) { base.Dispose(disposing); return; }
        Dictionary<string, DistributeMessage> retained;
        MqttSessionActor[] sessions;
        lock (this.m_sync)
        {
            this.m_disposed = true;
            this.m_expiry?.Dispose();
            sessions = this.m_sessions.Values.ToArray();
            this.m_sessions.Clear();
            this.m_retainedStore = null;
            retained = this.DetachRetained();
            this.m_routes.Clear();
        }

        this.CancelRetainedWrites();
        this.m_retainedWriteShutdown.SafeDispose();
        foreach (var session in sessions)
        {
            session.Dispose();
        }

        DisposeRetained(retained);
        base.Dispose(disposing);
    }
}
