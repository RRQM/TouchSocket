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



namespace TouchSocket.Mqtt;

/// <summary>MQTT 共享消息代理、订阅快照路由和持久会话管理。</summary>
public class MqttBroker : DisposableObject
{
    private readonly object m_sync = new();
    private readonly Dictionary<string, MqttSessionActor> m_sessions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DistributeMessage> m_retained = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<Route>> m_routes = new(StringComparer.Ordinal);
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
    /// 清空所有主题和订阅者。
    /// </summary>
    public void Clear()
    {
        this.m_topicToActors.Clear();
        Interlocked.Increment(ref this.m_subscriptionVersion);
        this.ClearRetained();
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
    }

    /// <summary>
    /// 注册参与者。
    /// </summary>
    /// <param name="clientId">客户端ID。</param>
    /// <param name="topic">主题。</param>
    /// <param name="qosLevel">服务质量等级。</param>
    public void RegisterActor(string clientId, string topic, QosLevel qosLevel)
    {
        var subscription = new Subscription(clientId, qosLevel);

        this.m_topicToActors.AddSubscriber(topic, subscription);
        Interlocked.Increment(ref this.m_subscriptionVersion);
    }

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

    private bool Remove(string id)
    {
        MqttSessionActor session;
        lock (this.m_sync)
        {
            if (!this.m_sessions.TryGetValue(id, out session))
            {
                return false;
            }

            this.m_sessions.Remove(id);
            foreach (var topic in this.GetAllTopics())
            {
                this.UnregisterActor(id, topic);
            }
        }
        session.Dispose();
        return true;
    }

    /// <summary>向匹配主题的所有会话转发消息。</summary>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder<>))]
#endif
    public async ValueTask<int> ForwardMessageAsync(MqttArrivedMessage message)
    {
        IReadOnlyList<Route> routes;
        lock (this.m_sync)
        {
            if (this.m_disposed)
            {
                return 0;
            }

            if (message.Retain)
            {
                if (this.m_retained.TryGetValue(message.TopicName, out var old))
                {
                    old.Dispose();
                }

                this.m_retained.Remove(message.TopicName);
                if (!message.Payload.IsEmpty)
                {
                    this.m_retained.Add(message.TopicName, DistributeMessage.CopyFrom(message.TopicName, message.QosLevel, true, message.Payload));
                }
            }
            var version = this.SubscriptionVersion;
            if (this.m_routeVersion != version)
            {
                this.m_routes.Clear();
                this.m_routeVersion = version;
            }
            if (!this.m_routes.TryGetValue(message.TopicName, out routes))
            {
                // 限制动态主题缓存；每次订阅变更都使旧快照失效。
                if (this.m_routes.Count >= 1024)
                {
                    this.m_routes.Clear();
                }

                var snapshot = new List<Route>();
                foreach (var subscription in this.GetSubscribers(message.TopicName))
                {
                    if (this.m_sessions.TryGetValue(subscription.ClientId, out var target))
                    {
                        snapshot.Add(new Route(subscription, target));
                    }
                }

                routes = snapshot;
                this.m_routes.Add(message.TopicName, routes);
            }
        }
        if (routes.Count == 0)
        {
            return 0;
        }

        var payload = new SharedPayload(message.Payload, routes.Count);
        var delivered = 0;
        var remaining = routes.Count;
        try
        {
            foreach (var route in routes)
            {
                var envelope = new DistributeMessage(message.TopicName, message.Retain, MqttExtension.MinQosLevel(route.Subscription.QosLevel, message.QosLevel), payload);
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

#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    internal async ValueTask SubscribeAsync(MqttSessionActor session, MqttSubscribeMessage message, CancellationToken token)
    {
        var retained = new List<DistributeMessage>();
        var ack = new MqttSubAckMessage { MessageId = message.MessageId };
        lock (this.m_sync)
        {
            foreach (var request in message.SubscribeRequests)
            {
                var existed = this.ContainsSubscriber(request.Topic, new Subscription(session.Id));
                this.RegisterActor(session.Id, request.Topic, request.QosLevel);
                ack.AddReturnCode(request.QosLevel);
                if (session.Version == MqttProtocolVersion.V500 &&
                    request.RetainHandling != MqttRetainHandling.SendAtSubscribe &&
                    (request.RetainHandling != MqttRetainHandling.SendAtSubscribeIfNewSubscriptionOnly || existed))
                {
                    continue;
                }

                foreach (var stored in this.m_retained.Values)
                {
                    if (!MqttExtension.IsTopicMatch(stored.TopicName, request.Topic))
                    {
                        continue;
                    }

                    retained.Add(new DistributeMessage(stored.TopicName, true, MqttExtension.MinQosLevel(request.QosLevel, stored.QosLevel), new SharedPayload(stored.Payload, 1)));
                }
            }
        }
        try
        {
            await session.SendMessageAsync(ack, token).ConfigureDefaultAwait();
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
            foreach (var item in retained)
            {
                item.Dispose();
            }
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

    private void ClearRetained()
    {
        lock (this.m_sync)
        {
            foreach (var message in this.m_retained.Values)
            {
                message.Dispose();
            }

            this.m_retained.Clear();
            this.m_routes.Clear();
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
        lock (this.m_sync)
        {
            if (this.m_disposed || this.SessionExpiry <= TimeSpan.Zero)
            {
                return;
            }

            var expired = new List<string>();
            foreach (var session in this.m_sessions.Values)
            {
                if (session.OfflineSince is { } since && DateTimeOffset.UtcNow - since >= this.SessionExpiry)
                {
                    expired.Add(session.Id);
                }
            }

            foreach (var id in expired)
            {
                this.Remove(id);
            }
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

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (!disposing) { base.Dispose(disposing); return; }
        lock (this.m_sync)
        {
            this.m_disposed = true;
            this.m_expiry?.Dispose();
            foreach (var session in this.m_sessions.Values)
            {
                session.Dispose();
            }

            this.m_sessions.Clear();
            this.ClearRetained();
        }
        base.Dispose(disposing);
    }
}
