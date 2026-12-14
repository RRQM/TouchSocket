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

using System.Runtime.ExceptionServices;

namespace TouchSocket.Mqtt;

public abstract partial class MqttActor
{
    // 连接只保存 MQTT 状态；登记、阶段重置、取消与回收全部由 Core 等待池承担。
    internal sealed class ProtocolState : IDisposable
    {
        private readonly object m_sync = new();
        private readonly MqttActor m_actor;
        private readonly WaitHandlePool<MqttIdentifierMessage> m_waitPool;
        private readonly SemaphoreSlim m_pingGate = new(1, 1);
        private AsyncWaitData<MqttIdentifierMessage> m_ping;
        /// <summary>按首个重放请求创建的队列只属于当前物理连接。</summary>
        private MqttRetainedReplayQueue m_retainedReplay;
        private volatile bool m_closed;
        private static readonly Func<MqttIdentifierMessage, MqttMessageType, bool> s_match = MatchesAcknowledgement;

        internal ProtocolState(MqttActor actor)
        {
            this.m_actor = actor;
            this.m_waitPool = actor.WaitHandlePool;
            this.Version = actor.Version;
            this.ClosedToken = actor.ConnectionClosedToken.CanBeCanceled ? actor.ConnectionClosedToken : actor.TokenSource.Token;
        }
        internal MqttProtocolVersion Version { get; }
        internal CancellationToken ClosedToken { get; }
        /// <summary>供订阅接收路径按需取得当前物理连接的重放队列。</summary>
        internal MqttRetainedReplayQueue GetRetainedReplayQueue(MqttSessionActor session)
        {
            lock (this.m_sync)
            {
                if (this.m_closed)
                {
                    throw new OperationCanceledException(this.ClosedToken);
                }
                return this.m_retainedReplay ??= new MqttRetainedReplayQueue(this, session);
            }
        }

        internal ValueTask SendMessageAsync(MqttMessage message, CancellationToken token)
        {
            Func<MqttActor, MqttMessage, CancellationToken, ValueTask> output;
            Func<MqttMessage, CancellationToken, ValueTask> valueOutput;
            lock (this.m_actor.m_protocolSync)
            {
                if (this.m_closed || !ReferenceEquals(this.m_actor.m_protocol, this))
                {
                    throw new OperationCanceledException(this.ClosedToken);
                }

                output = this.m_actor.m_outputSend;
                valueOutput = this.m_actor.m_outputSendValue;
            }
            token.ThrowIfCancellationRequested();
            message.InternalSetVersion(this.Version);
            if (valueOutput != null)
            {
                return valueOutput(message, token);
            }

            return output != null ? output(this.m_actor, message, token)
                : new ValueTask(Task.FromException(new IOException(TouchSocket.Core.Strings.MqttConnectionClosed)));
        }

        internal ValueTask DisconnectAsync(CancellationToken token) => this.SendControlAsync(MqttMessageType.Disconnect, 0, token);
        internal ValueTask PublishAsync(MqttPublishMessage message, CancellationToken token) => this.PublishCoreAsync(message, token);
#if NET6_0_OR_GREATER
        [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
        private async ValueTask PublishCoreAsync(MqttPublishMessage message, CancellationToken token)
        {
            var pending = message.QosLevel == QosLevel.AtMostOnce ? null : this.Rent(message, token);
            try
            {
                await this.SendMessageAsync(message, token).ConfigureDefaultAwait();
                if (pending is null)
                {
                    return;
                }

                (await pending.WaitAsync(this.WaitToken(token)).ConfigureDefaultAwait()).ThrowIfNotRunning();
                ThrowIfRejected(pending.CompletedData);
                if (message.QosLevel == QosLevel.ExactlyOnce)
                {
                    var release = message.GetReleaseMessage();
                    this.Rearm(pending, release, token);
                    await this.SendMessageAsync(release, token).ConfigureDefaultAwait();
                    (await pending.WaitAsync(this.WaitToken(token)).ConfigureDefaultAwait()).ThrowIfNotRunning();
                    ThrowIfRejected(pending.CompletedData);
                }
            }
            finally { pending?.Dispose(); }
        }

        internal ValueTask<MqttSubAckMessage> SubscribeAsync(MqttSubscribeMessage message, CancellationToken token)
            => this.RequestAsync<MqttSubAckMessage>(message, token);
        internal ValueTask<MqttUnsubAckMessage> UnsubscribeAsync(MqttUnsubscribeMessage message, CancellationToken token)
            => this.RequestAsync<MqttUnsubAckMessage>(message, token);
#if NET6_0_OR_GREATER
        [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder<>))]
#endif
        private async ValueTask<TResponse> RequestAsync<TResponse>(MqttIdentifierMessage message, CancellationToken token)
            where TResponse : MqttIdentifierMessage
        {
            using var pending = this.Rent(message, token);
            await this.SendMessageAsync(message, token).ConfigureDefaultAwait();
            (await pending.WaitAsync(this.WaitToken(token)).ConfigureDefaultAwait()).ThrowIfNotRunning();
            return (TResponse)pending.CompletedData;
        }

        internal CancellationToken WaitToken(CancellationToken token) => token == this.ClosedToken ? default : token;

#if NET6_0_OR_GREATER
        [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder<>))]
#endif
        internal async ValueTask<Result> PingAsync(CancellationToken token)
        {
            await this.m_pingGate.WaitAsync(token).ConfigureDefaultAwait();
            try
            {
                AsyncWaitData<MqttIdentifierMessage> pending;
                lock (this.m_sync)
                {
                    if (this.m_closed)
                    {
                        throw new OperationCanceledException(this.ClosedToken);
                    }

                    pending = this.m_ping ??= new AsyncWaitData<MqttIdentifierMessage>();
                    pending.Reset();
                }
                await this.SendControlAsync(MqttMessageType.PingReq, 0, token).ConfigureDefaultAwait();
                return await pending.WaitAsync(this.WaitToken(token)).ConfigureDefaultAwait() == WaitDataStatus.Success ? Result.Success : Result.Canceled;
            }
            catch (OperationCanceledException) { return Result.Canceled; }
            finally { this.m_pingGate.Release(); }
        }

        private MqttPubAckMessage m_pubAck;
        private MqttPubRecMessage m_pubRec;
        private MqttPubCompMessage m_pubComp;
        private MqttPingReqMessage m_pingReq;
        private MqttPingRespMessage m_pingResp;
        private MqttDisconnectMessage m_disconnect;

        // 接收循环串行发送响应；PUBREL 属于各自等待槽，避免并发发布共用可变报文。
        internal ValueTask SendControlAsync(MqttMessageType type, ushort id, CancellationToken token)
        {
            MqttMessage message = type switch
            {
                MqttMessageType.PubAck => this.m_pubAck ??= new MqttPubAckMessage(),
                MqttMessageType.PubRec => this.m_pubRec ??= new MqttPubRecMessage(),
                MqttMessageType.PubComp => this.m_pubComp ??= new MqttPubCompMessage(),
                MqttMessageType.PingReq => this.m_pingReq ??= new MqttPingReqMessage(),
                MqttMessageType.PingResp => this.m_pingResp ??= new MqttPingRespMessage(),
                MqttMessageType.Disconnect => this.m_disconnect ??= new MqttDisconnectMessage(),
                _ => throw new ArgumentOutOfRangeException(nameof(type))
            };
            if (message is MqttUserPropertiesMessage properties)
            {
                properties.ClearUserProperties();
            }

            switch (message)
            {
                case MqttPubAckMessage ack: ack.ReasonCode = MqttReasonCode.Success; ack.ReasonString = null; break;
                case MqttPubRecMessage ack: ack.ReasonCode = MqttReasonCode.Success; ack.ReasonString = null; break;
                case MqttPubCompMessage ack: ack.ReasonCode = MqttReasonCode.Success; ack.ReasonString = null; break;
                case MqttDisconnectMessage disconnect:
                    disconnect.ReasonCode = MqttReasonCode.Success;
                    disconnect.ReasonString = null;
                    disconnect.ServerReference = null;
                    disconnect.SessionExpiryInterval = 0;
                    break;
            }
            if (message is MqttIdentifierMessage identified)
            {
                identified.MessageId = id;
            }

            return this.SendMessageAsync(message, token);
        }


        internal bool TryAcknowledge(MqttMessageType type, ushort id, MqttMessage packet = null)
        {
            if (type is not (MqttMessageType.PubAck or MqttMessageType.PubRec or MqttMessageType.PubComp or MqttMessageType.SubAck or MqttMessageType.UnsubAck))
            {
                return false;
            }

            this.m_waitPool.Set(id, packet as MqttIdentifierMessage, type, s_match);
            return true;
        }
        internal bool TryAcknowledge(MqttMessage message)
            => message is MqttIdentifierMessage identified && this.TryAcknowledge(message.MessageType, identified.MessageId, message);
        private static bool MatchesAcknowledgement(MqttIdentifierMessage request, MqttMessageType type)
            => request switch
            {
                MqttPublishMessage publish => type == (publish.QosLevel == QosLevel.ExactlyOnce ? MqttMessageType.PubRec : MqttMessageType.PubAck),
                MqttPubRelMessage => type == MqttMessageType.PubComp,
                MqttSubscribeMessage => type == MqttMessageType.SubAck,
                MqttUnsubscribeMessage => type == MqttMessageType.UnsubAck,
                _ => request is null || request.MessageType == type
            };

#if NET6_0_OR_GREATER
        [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
        internal async ValueTask InputAsync(MqttMessage message)
        {
            if (this.TryAcknowledge(message))
            {
                return;
            }

            switch (message)
            {
                case MqttPingReqMessage:
                    await this.SendControlAsync(MqttMessageType.PingResp, 0, this.ClosedToken).ConfigureDefaultAwait();
                    break;
                case MqttPingRespMessage:
                    lock (this.m_sync)
                    {
                        if (this.m_ping is { } ping)
                        {
                            ping.Set(null);
                        }
                    }
                    break;
                case MqttPublishMessage publish:
                    if (publish.QosLevel == QosLevel.ExactlyOnce)
                    {
                        this.m_actor.m_incoming.Store(publish);
                        await this.SendControlAsync(MqttMessageType.PubRec, publish.MessageId, this.ClosedToken).ConfigureDefaultAwait();
                    }
                    else
                    {
                        if (this.m_actor.ShouldDeliverMessages)
                        {
                            await this.m_actor.DeliverAsync(new MqttArrivedMessage(publish.TopicName, publish.QosLevel, publish.Retain, publish.Payload)).ConfigureDefaultAwait();
                        }

                        if (publish.QosLevel == QosLevel.AtLeastOnce)
                        {
                            await this.SendControlAsync(MqttMessageType.PubAck, publish.MessageId, this.ClosedToken).ConfigureDefaultAwait();
                        }
                    }
                    break;
                case MqttPubRelMessage release:
                    if (this.m_actor.m_incoming.Take(release.MessageId, out var arrived))
                    {
                        var restored = false;
                        try
                        {
                            await this.m_actor.DeliverAsync(arrived).ConfigureDefaultAwait();
                        }
                        catch (MqttRetainedWriteException ex)
                        {
                            restored = this.m_actor.m_incoming.TryRestore(release.MessageId, arrived);
                            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
                            throw;
                        }
                        finally
                        {
                            if (!restored)
                            {
                                arrived.Dispose();
                            }
                        }
                    }
                    await this.SendControlAsync(MqttMessageType.PubComp, release.MessageId, this.ClosedToken).ConfigureDefaultAwait();
                    break;
            }
        }


        internal AsyncWaitData<MqttIdentifierMessage> Rent(MqttIdentifierMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            lock (this.m_sync)
            {
                if (this.m_closed)
                {
                    throw new OperationCanceledException(this.ClosedToken);
                }

                return this.m_waitPool.GetWaitDataAsync(request);
            }
        }
        internal void Rearm(AsyncWaitData<MqttIdentifierMessage> wait, MqttPubRelMessage release, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            lock (this.m_sync)
            {
                if (this.m_closed)
                {
                    throw new OperationCanceledException(this.ClosedToken);
                }

                this.m_waitPool.Rearm(wait, release);
            }
        }
        internal void CancelPendingOperations()
        {
            MqttRetainedReplayQueue retainedReplay;
            lock (this.m_sync)
            {
                this.m_closed = true;
                this.m_waitPool.CancelAll();
                this.m_ping?.Cancel();
                retainedReplay = this.m_retainedReplay;
                this.m_retainedReplay = null;
            }
            retainedReplay?.Dispose();
        }
        public void Dispose() => this.CancelPendingOperations();
        internal static void ThrowIfRejected(MqttIdentifierMessage packet)
        {
            var reason = packet switch
            {
                MqttPubAckMessage ack => ack.ReasonCode,
                MqttPubRecMessage ack => ack.ReasonCode,
                MqttPubCompMessage ack => ack.ReasonCode,
                _ => MqttReasonCode.Success
            };
            if ((int)reason >= 0x80)
            {
                throw new IOException(TouchSocket.Core.Strings.FormatMqttPublishRejected(reason));
            }
        }
    }
}
