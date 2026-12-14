using System.IO;

namespace TouchSocket.Mqtt;

public partial class MqttBroker
{
    private readonly Dictionary<string, Retained> m_retained = new(StringComparer.Ordinal);
    private readonly SortedSet<Retained> m_order = new(Comparer<Retained>.Create(static (x, y) => x.Sequence.CompareTo(y.Sequence)));
    // 外部存储调用必须在 m_sync 之外；同时取锁时先取存储门，再取路由锁。
    private readonly SemaphoreSlim m_storeGate = new(1, 1);
    private readonly CancellationTokenSource m_shutdown = new();
    private IMqttRetainedStore m_store;
    private TimeSpan m_storeTimeout = TimeSpan.FromSeconds(30);
    private long m_sequence;

    private sealed class Retained(long sequence, MqttRetainedInfo info = default, SharedPayload payload = null)
    {
        internal readonly long Sequence = sequence;
        internal readonly MqttRetainedInfo Info = info;
        internal readonly SharedPayload Payload = payload;
    }

    // 只保存过滤器和订阅时的版本上界，不为每个订阅者复制整个主题表。
    internal sealed class Replay(long last, List<SubscribeRequest> filters, MqttActor.ProtocolState protocol)
    {
        internal readonly long Last = last;
        internal readonly List<SubscribeRequest> Filters = filters;
        internal readonly MqttActor.ProtocolState Protocol = protocol;
        internal long Position;
        internal bool Busy;
        internal MqttRetainedInfo Reading;
        internal readonly string ExactTopic = filters.Count == 1 && filters[0].Topic.AsSpan().IndexOfAny('+', '#') < 0
            ? filters[0].Topic : null;
    }

    private void ConfigureRetainedStore(MqttBrokerOption option)
    {
        if (option.RetainedStoreTimeout <= TimeSpan.Zero || option.RetainedStoreTimeout.TotalMilliseconds > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(option.RetainedStoreTimeout));
        }

        this.m_storeGate.Wait();
        try
        {
            if (ReferenceEquals(this.m_store, option.RetainedStore))
            {
                this.m_storeTimeout = option.RetainedStoreTimeout;
                return;
            }
            var index = option.RetainedStore?.LoadIndex().ToDictionary(static item => item.Topic, StringComparer.Ordinal);
            if (index != null && index.Values.Any(static item => string.IsNullOrEmpty(item.Topic) || (byte)item.QosLevel > 2))
            {
                throw new InvalidDataException();
            }
            lock (this.m_sync)
            {
                if (this.m_disposed || this.m_sessions.Count != 0 || this.m_retained.Count != 0)
                {
                    throw new InvalidOperationException("Configure the retained store before accepting clients or messages.");
                }

                this.m_store = option.RetainedStore;
                this.m_storeTimeout = option.RetainedStoreTimeout;
                if (index != null)
                {
                    foreach (var info in index.Values)
                    {
                        this.AddRetained(info, null);
                    }
                }
            }
        }
        finally
        {
            this.m_storeGate.Release();
        }
    }

    private void AddRetained(MqttRetainedInfo info, SharedPayload payload)
    {
        var entry = new Retained(++this.m_sequence, info, payload);
        this.m_retained.Add(info.Topic, entry);
        this.m_order.Add(entry);
    }

    private CancellationTokenSource CreateStoreTimeout(CancellationToken token)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(token, this.m_shutdown.Token);
        source.CancelAfter(this.m_storeTimeout);
        return source;
    }

    private async ValueTask<(IReadOnlyList<Route>, SharedPayload)> RetainAsync(MqttArrivedMessage message, string publisherId, CancellationToken token)
    {
        var info = new MqttRetainedInfo(message.TopicName, message.QosLevel, publisherId);
        var store = this.m_store;
        if (store == null)
        {
            lock (this.m_sync)
            {
                return this.CommitRetained(info, message);
            }
        }

        // 外部写入与索引提交顺序一致。成功提交后不再因取消丢弃实时转发。
        using var timeout = this.CreateStoreTimeout(token);
        await this.m_storeGate.WaitAsync(timeout.Token).ConfigureDefaultAwait();
        try
        {
            timeout.Token.ThrowIfCancellationRequested();
            await store.WriteAsync(info, message.Payload, timeout.Token).ConfigureDefaultAwait();
            lock (this.m_sync)
            {
                return this.CommitRetained(info, message);
            }
        }
        finally
        {
            this.m_storeGate.Release();
        }
    }

    private (IReadOnlyList<Route>, SharedPayload) CommitRetained(MqttRetainedInfo info, MqttArrivedMessage message)
    {
        if (this.m_disposed)
        {
            return default;
        }
        var routes = this.GetRoutes(info.Topic);
        if (this.m_retained.TryGetValue(info.Topic, out var previous))
        {
            this.m_retained.Remove(info.Topic);
            this.m_order.Remove(previous);
            previous.Payload?.Dispose();
        }
        SharedPayload payload = null;
        if (!message.Payload.IsEmpty)
        {
            if (this.m_store == null)
            {
                payload = new SharedPayload(message.Payload, routes.Count + 1);
            }
            this.AddRetained(info, payload);
        }
        return (routes, payload);
    }

    internal async ValueTask SubscribeAsync(MqttSessionActor session, MqttSubscribeMessage message, CancellationToken token)
    {
        var protocol = session.CurrentProtocol;
        var v5 = session.Version == MqttProtocolVersion.V500;
        var ack = new MqttSubAckMessage { MessageId = message.MessageId };
        Replay replay = null;
        lock (this.m_sync)
        {
            if (this.m_disposed)
            {
                return;
            }
            List<SubscribeRequest> filters = null;
            foreach (var request in message.SubscribeRequests)
            {
                var subscription = new Subscription(session.Id, request, v5);
                var send = this.m_retained.Count != 0 && (!v5 ||
                    request.RetainHandling == MqttRetainHandling.SendAtSubscribe ||
                    (request.RetainHandling == MqttRetainHandling.SendAtSubscribeIfNewSubscriptionOnly &&
                    !this.ContainsSubscriber(request.Topic, subscription)));
                if (send && !session.HasReplayCapacity)
                {
                    // 不能在接收回调中等待队列腾空，QoS 确认也依赖同一个接收循环。
                    ack.AddReturnCode(v5 ? MqttReasonCode.QuotaExceeded : MqttReasonCode.UnspecifiedError);
                    continue;
                }
                this.AddSubscriber(request.Topic, subscription);
                ack.AddReturnCode(request.QosLevel);
                if (send)
                {
                    (filters ??= new()).Add(request);
                }
            }
            if (filters != null)
            {
                replay = new Replay(this.m_sequence, filters, protocol);
            }
        }
        await protocol.SendMessageAsync(ack, token).ConfigureDefaultAwait();
        if (replay != null)
        {
            session.EnqueueReplay(replay);
        }
    }

    // 旧版本被覆盖或删除时跳过。订阅后的新版本由实时路由投递。
    internal async ValueTask<DistributeMessage> NextReplayAsync(Replay replay, string clientId)
    {
        while (replay.Position < replay.Last)
        {
            replay.Protocol.ClosedToken.ThrowIfCancellationRequested();
            Retained entry;
            QosLevel qos = default;
            lock (this.m_sync)
            {
                if (replay.ExactTopic != null)
                {
                    if (!this.m_retained.TryGetValue(replay.ExactTopic, out entry) || entry.Sequence > replay.Last)
                    {
                        return null;
                    }
                }
                else
                {
                    entry = this.m_order.GetViewBetween(new Retained(replay.Position + 1), new Retained(replay.Last)).Min;
                }
                if (entry == null)
                {
                    return null;
                }
                replay.Position = replay.ExactTopic == null ? entry.Sequence : replay.Last;
                var matched = false;
                foreach (var request in replay.Filters)
                {
                    if ((request.NoLocal && entry.Info.PublisherId == clientId) ||
                        !MqttExtension.IsTopicMatch(entry.Info.Topic, request.Topic))
                    {
                        continue;
                    }
                    matched = true;
                    qos = MqttExtension.MaxQosLevel(qos, request.QosLevel);
                }
                if (!matched)
                {
                    continue;
                }
                qos = MqttExtension.MinQosLevel(qos, entry.Info.QosLevel);
                if (entry.Payload != null)
                {
                    entry.Payload.AddReference();
                    return new DistributeMessage(entry.Info.Topic, true, qos, entry.Payload);
                }
            }
            replay.Reading = entry.Info;
            using var timeout = this.CreateStoreTimeout(replay.Protocol.ClosedToken);
            await this.m_storeGate.WaitAsync(timeout.Token).ConfigureDefaultAwait();
            try
            {
                lock (this.m_sync)
                {
                    if (!this.m_retained.TryGetValue(entry.Info.Topic, out var current) || current != entry)
                    {
                        continue;
                    }
                }
                var memory = await this.m_store.ReadAsync(entry.Info.Topic, timeout.Token).ConfigureDefaultAwait();
                if (memory.IsEmpty)
                {
                    throw new InvalidDataException();
                }
                return new DistributeMessage(entry.Info.Topic, true, qos, new SharedPayload(memory));
            }
            finally
            {
                this.m_storeGate.Release();
            }
        }
        return null;
    }
}

internal sealed class MqttRetainedWriteException(Exception inner) : IOException(inner.Message, inner)
{
}
