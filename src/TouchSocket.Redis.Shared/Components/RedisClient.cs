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
/// Redis TCP 客户端。
/// </summary>
public class RedisClient : TcpClientBase, IRedisClient
{
    private volatile ResponseQueue m_responses = new ResponseQueue();

    /// <summary>
    /// 连接 Redis 服务端。
    /// </summary>
    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        await this.TcpConnectAsync(cancellationToken).ConfigureDefaultAwait();
        try
        {
            await this.AuthenticateIfNeededAsync(cancellationToken).ConfigureDefaultAwait();
        }
        catch
        {
            try
            {
                await this.CloseAsync(TouchSocket.Core.Strings.RedisAuthenticationFailed).ConfigureDefaultAwait();
            }
            catch
            {
                // 关闭失败不能覆盖 AUTH 的原始异常。
            }

            throw;
        }
    }

    /// <summary>
    /// 发送 Redis 值，并且不等待响应。对应的响应会触发 Redis 接收插件。
    /// </summary>
    public ValueTask SendRedisValueAsync(RedisValue value, CancellationToken cancellationToken = default)
    {
        return this.SendCommandAsync(value, null, cancellationToken);
    }

    /// <summary>
    /// 执行 Redis 命令。
    /// </summary>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder<>))]
#endif
    public async ValueTask<RedisValue> ExecuteAsync(RedisValue command, CancellationToken cancellationToken = default)
    {
        using var scope = RedisTelemetry.Default.StartCommand(command, TouchSocketDiagnostics.Roles.Client);
        var pending = new PendingRequest(cancellationToken);

        try
        {
            await this.SendCommandAsync(command, pending, cancellationToken).ConfigureDefaultAwait();
            var response = await pending.Task.ConfigureDefaultAwait();
            response.ThrowIfError();
            scope.Complete();
            return response;
        }
        catch (Exception ex)
        {
            pending.TryCancel();
            scope.Fail(ex);
            throw;
        }
    }

    /// <inheritdoc/>
    protected override async Task OnTcpClosed(ClosedEventArgs e)
    {
        this.m_responses.Close();
        await base.OnTcpClosed(e).ConfigureDefaultAwait();
    }

    /// <inheritdoc/>
    protected override async Task OnTcpConnecting(ConnectingEventArgs e)
    {
        await base.OnTcpConnecting(e).ConfigureDefaultAwait();
        this.m_responses = new ResponseQueue();
        this.SetAdapter(new RedisAdapter());
    }

    /// <inheritdoc/>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    protected override async ValueTask OnTcpReceived(ReceivedDataEventArgs e)
    {
        if (e.RequestInfo is RedisValue value)
        {
            if (!this.m_responses.TrySetNext(value))
            {
                await this.OnRedisReceived(new RedisReceivedEventArgs(value)).ConfigureDefaultAwait();
            }
        }

        await base.OnTcpReceived(e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 为未匹配请求的消息触发 Redis 接收插件。
    /// </summary>
    protected virtual async Task OnRedisReceived(RedisReceivedEventArgs e)
    {
        await this.PluginManager.RaiseIRedisReceivedPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    private ValueTask SendCommandAsync(RedisValue command, PendingRequest pending, CancellationToken cancellationToken)
    {
        return this.ProtectedSendAsync(new QueuedCommand(command, pending, this.m_responses), cancellationToken);
    }

    private async Task AuthenticateIfNeededAsync(CancellationToken cancellationToken)
    {
        var option = this.Config?.GetValue(RedisConfigExtension.RedisClientOptionProperty);
        if (option?.Password is null)
        {
            return;
        }

        var command = string.IsNullOrEmpty(option.UserName)
            ? RedisValue.Command("AUTH", option.Password)
            : RedisValue.Command("AUTH", option.UserName, option.Password);
        await this.ExecuteAsync(command, cancellationToken).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 在连接的写锁内登记响应槽位，使槽位顺序与命令写入顺序一致；未写入的命令不占用槽位。
    /// </summary>
    private readonly struct QueuedCommand : IBytesBuilder
    {
        private readonly RedisValue m_command;
        private readonly PendingRequest m_pending;
        private readonly ResponseQueue m_responses;

        public QueuedCommand(RedisValue command, PendingRequest pending, ResponseQueue responses)
        {
            this.m_command = command;
            this.m_pending = pending;
            this.m_responses = responses;
        }

        public int MaxLength => this.m_command.MaxLength;

        public void Build<TWriter>(ref TWriter writer) where TWriter : IBytesWriter
        {
            this.m_responses.Enqueue(this.m_pending);
            this.m_command.Build(ref writer);
        }
    }

    /// <summary>
    /// 单次连接的响应槽位，按命令写入顺序匹配响应，重连后不复用。
    /// </summary>
    private sealed class ResponseQueue
    {
        private readonly Queue<PendingRequest> m_slots = new Queue<PendingRequest>();
        private bool m_closed;

        /// <summary>登记一个槽位，只发送不等待的命令使用 <see langword="null"/>。</summary>
        public void Enqueue(PendingRequest pending)
        {
            lock (this.m_slots)
            {
                if (this.m_closed)
                {
                    ThrowHelper.ThrowClientNotConnectedException();
                }

                this.m_slots.Enqueue(pending);
            }
        }

        /// <summary>将响应交给最早的槽位，没有请求在等待时返回 <see langword="false"/>。</summary>
        public bool TrySetNext(RedisValue value)
        {
            PendingRequest pending;
            lock (this.m_slots)
            {
                if (this.m_slots.Count == 0)
                {
                    return false;
                }

                pending = this.m_slots.Dequeue();
            }

            if (pending is null)
            {
                return false;
            }

            // 已取消的请求仍要消费自己的响应，否则后续响应会整体错位。
            pending.TrySetResult(value);
            return true;
        }

        public void Close()
        {
            PendingRequest[] requests;
            lock (this.m_slots)
            {
                this.m_closed = true;
                requests = this.m_slots.ToArray();
                this.m_slots.Clear();
            }

            foreach (var request in requests)
            {
                request?.TryCancel();
            }
        }
    }

    private sealed class PendingRequest
    {
        private readonly TaskCompletionSource<RedisValue> m_source = new TaskCompletionSource<RedisValue>(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly CancellationTokenRegistration m_registration;

        public PendingRequest(CancellationToken cancellationToken)
        {
            if (cancellationToken.CanBeCanceled)
            {
                this.m_registration = cancellationToken.Register(state => ((PendingRequest)state).TryCancel(), this);
            }
        }

        public Task<RedisValue> Task => this.m_source.Task;

        public bool TrySetResult(RedisValue value)
        {
            this.m_registration.Dispose();
            return this.m_source.TrySetResult(value);
        }

        public bool TryCancel()
        {
            this.m_registration.Dispose();
            return this.m_source.TrySetCanceled();
        }
    }
}
