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

using Microsoft.AspNetCore.Http;
using System.Buffers;
using System.Net.WebSockets;
using TouchSocket.Http.WebSockets;
using TouchSocket.Sockets;

namespace TouchSocket.Dmtp.AspNetCore;

/// <summary>
/// WebSocket Dmtp会话客户端。
/// </summary>
public class WebSocketDmtpSessionClient : ServiceProviderConfigObject, IWebSocketDmtpSessionClient
{
    /// <summary>
    /// 初始化WebSocket Dmtp会话客户端。
    /// </summary>
    public WebSocketDmtpSessionClient()
    {
        this.m_receiveCounter = new ValueCounter(TimeSpan.FromSeconds(1), this.OnReceivePeriod);
        this.m_sentCounter = new ValueCounter(TimeSpan.FromSeconds(1), this.OnSendPeriod);
    }

    #region 字段
    private static readonly AsyncLocal<WebSocketDmtpSessionClient> s_sessionOwner = new();
    private readonly TaskCompletionSource<bool> m_closedCompletion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private WebSocket m_client;
    private ClosedEventArgs m_closedEventArgs;
    private TouchSocketConfig m_config;
    private SealedDmtpActor m_dmtpActor;
    private DmtpAdapter m_dmtpAdapter;
    private HttpContext m_httpContext;
    private string m_id;
    private IPluginManager m_pluginManager;
    private ValueCounter m_receiveCounter;
    private IServiceProvider m_resolver;
    private ValueCounter m_sentCounter;
    private WebSocketDmtpService m_service;

    #endregion 字段

    /// <inheritdoc/>
    public CancellationToken ClosedToken => this.m_httpContext?.RequestAborted ?? new CancellationToken(true);

    /// <inheritdoc/>
    public override TouchSocketConfig Config => this.m_config;

    /// <inheritdoc/>
    public IDmtpActor DmtpActor => this.m_dmtpActor;

    /// <inheritdoc/>
    public HttpContext HttpContext => this.m_httpContext;

    /// <inheritdoc/>
    public string Id => this.m_id;

    /// <inheritdoc/>
    public bool IsClient => false;

    /// <inheritdoc/>
    public DateTimeOffset LastReceivedTime => this.m_receiveCounter.LastIncrement;

    /// <inheritdoc/>
    public DateTimeOffset LastSentTime => this.m_sentCounter.LastIncrement;

    /// <inheritdoc/>
    public bool Online => this.DmtpActor.Online;

    /// <inheritdoc/>
    public override IPluginManager PluginManager => this.m_pluginManager;

    /// <inheritdoc/>
    public Protocol Protocol { get; protected set; } = DmtpUtility.DmtpProtocol;

    /// <inheritdoc/>
    public override IServiceProvider ServiceProvider => this.m_resolver;

    /// <inheritdoc/>
    public IWebSocketDmtpService Service => this.m_service;

    /// <inheritdoc/>
    public TimeSpan VerifyTimeout => this.Config.GetValue(DmtpConfigExtension.DmtpOptionProperty).VerifyTimeout;

    /// <inheritdoc/>
    public string VerifyToken => this.Config.GetValue(DmtpConfigExtension.DmtpOptionProperty).VerifyToken;

    /// <inheritdoc/>
    public Task<Result> CloseAsync(string msg, CancellationToken cancellationToken = default)
    {
        return this.m_dmtpActor?.CloseAsync(msg, cancellationToken) ?? this.CloseTransportAsync(msg, true, cancellationToken);
    }

    private async Task<Result> CloseTransportAsync(string msg, bool manual, CancellationToken cancellationToken)
    {
        this.m_closedEventArgs ??= new ClosedEventArgs(msg);
        var result = await this.m_client.SafeCloseClientAsync(msg, cancellationToken).ConfigureDefaultAwait();
        if (manual && !ReferenceEquals(s_sessionOwner.Value, this))
        {
            await this.m_closedCompletion.Task.WithCancellation(cancellationToken).ConfigureDefaultAwait();
        }
        return result;
    }

    /// <inheritdoc/>
    public async Task ResetIdAsync(string newId, CancellationToken cancellationToken = default)
    {
        ThrowHelper.ThrowArgumentNullExceptionIfStringIsNullOrEmpty(newId, nameof(newId));
        if (this.m_id == newId)
        {
            return;
        }

        await this.DmtpActor.ResetIdAsync(newId, cancellationToken).ConfigureDefaultAwait();
        await this.ProtectedResetIdAsync(newId).ConfigureDefaultAwait();
    }

    internal void InternalSetConfig(TouchSocketConfig config)
    {
        this.m_config = config;
        this.m_dmtpAdapter = new DmtpAdapter()
        {
            ReceivedAsyncCallBack = this.PrivateHandleReceivedData
        };

        this.m_dmtpAdapter.Config(config);
    }

    internal void InternalSetServiceProvider(IServiceProvider resolver)
    {
        this.m_resolver = resolver;
        this.Logger ??= resolver.GetLogger(this.GetType());
    }

    internal void InternalSetId(string id)
    {
        this.m_id = id;
    }

    internal void InternalSetPluginManager(IPluginManager pluginManager)
    {
        this.m_pluginManager = pluginManager;
    }

    internal void InternalSetService(WebSocketDmtpService service)
    {
        this.m_service = service;
    }

    internal void InitDmtpActor(bool allowRoute, Func<string, Task<IDmtpActor>> onServiceFindDmtpActor)
    {
        var actor = new SealedDmtpActor(allowRoute, true)
        {
            Id = this.m_id,
            FindDmtpActor = onServiceFindDmtpActor,
            IdChanged = this.ThisOnResetId,
            OutputSendAsync = this.OnDmtpActorSendAsync,
            Client = this,
            Closing = this.OnDmtpActorClose,
            Closed = this.OnDmtpActorClosed,
            TransportClosing = this.CloseTransportAsync,
            MaxPackageSize = this.m_dmtpAdapter.MaxPackageSize,
            Routing = this.OnDmtpActorRouting,
            Connected = this.OnDmtpActorConnected,
            Connecting = this.OnDmtpActorConnecting,
            CreatedChannel = this.OnDmtpActorCreateChannel,
            Logger = this.Logger
        };

        this.m_dmtpActor = actor;
    }

    internal async Task Start(WebSocket client, HttpContext context)
    {
        s_sessionOwner.Value = this;
        var cancellationToken = context.RequestAborted;
        this.m_client = client;
        this.m_httpContext = context;
        await this.ReceiveLoopAsync(client, cancellationToken).ConfigureDefaultAwait();

        var closedArgs = this.m_closedEventArgs ?? new ClosedEventArgs(TouchSocket.Core.Strings.RemoteEndpointDisconnected);
        var actor = this.m_dmtpActor;
        try
        {
            await actor.FinalizeAsync(actor.ClosedMessage ?? closedArgs.Message, closedArgs.Exception).ConfigureDefaultAwait();
        }
        finally
        {
            actor.SafeDispose();
            this.m_service.TryRemove(this.m_id, out _);
            this.m_closedCompletion.TrySetResult(true);
        }
    }

    /// <summary>
    /// 直接重置Id。
    /// </summary>
    /// <param name="targetId">目标Id</param>
    /// <exception cref="Exception">Id重复时抛出异常</exception>
    /// <exception cref="ClientNotFindException">找不到客户端时抛出异常</exception>
    protected async Task ProtectedResetIdAsync(string targetId)
    {
        var sourceId = this.m_id;
        if (this.m_service.TryRemove(this.m_id, out var sessionClient))
        {
            sessionClient.m_id = targetId;
            if (this.m_service.TryAdd(sessionClient))
            {
                if (this.PluginManager.Enable)
                {
                    var e = new IdChangedEventArgs(sourceId, targetId);
                    await this.PluginManager.RaiseIIdChangedPluginAsync(this.ServiceProvider, sessionClient, e).ConfigureDefaultAwait();
                }
                return;
            }
            else
            {
                sessionClient.m_id = sourceId;
                if (this.m_service.TryAdd(sessionClient))
                {
                    throw new Exception(TouchSocket.Core.Strings.DuplicateId);
                }
                else
                {
                    await sessionClient.CloseAsync(TouchSocket.Core.Strings.ResetIdAndRollbackFailed).ConfigureDefaultAwait();
                }
            }
        }
        else
        {
            throw new ClientNotFindException(TouchSocket.Core.Strings.ClientIsNotFound(sourceId));
        }
    }

    /// <inheritdoc/>
    protected override void SafetyDispose(bool disposing)
    {
        if (disposing)
        {
            _ = EasyTask.SafeRun(async () => await this.CloseAsync(TouchSocket.Core.Strings.DisposeActivelyDisconnects).ConfigureDefaultAwait());
        }
    }

    private void OnReceivePeriod(long value)
    {
        //this.m_receiveBufferSize = TouchSocketCoreUtility.HitBufferLength(value);
    }

    private void OnSendPeriod(long value)
    {
        //this.m_sendBufferSize = TouchSocketCoreUtility.HitBufferLength(value);
    }

#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    private async ValueTask OnWebSocketReceived(System.Net.WebSockets.WebSocketReceiveResult result, ReadOnlySequence<byte> sequence)
    {
        try
        {
            using (var buffer = new ContiguousMemoryBuffer(sequence))
            {
                if (buffer.Memory.Length > this.m_dmtpAdapter.MaxPackageSize)
                {
                    throw new ArgumentOutOfRangeException(nameof(sequence));
                }
                var message = DmtpMessage.CreateFrom(buffer.Memory);
                if (!await this.m_dmtpActor.InputReceivedData(message).ConfigureDefaultAwait())
                {
                    await this.PluginManager.RaiseIDmtpReceivedPluginAsync(this.ServiceProvider, this, new DmtpMessageEventArgs(message)).ConfigureDefaultAwait();
                }
            }
        }
        catch (Exception ex)
        {
            this.Logger?.LogDebug(ex, ex.Message);
            await this.CloseTransportAsync(ex.Message, false, CancellationToken.None).ConfigureDefaultAwait();
        }
    }

#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    private async ValueTask PrivateHandleReceivedData(ReadOnlyMemory<byte> memory, IRequestInfo requestInfo)
    {
        var message = (DmtpMessage)requestInfo;
        if (!await this.m_dmtpActor.InputReceivedData(message).ConfigureDefaultAwait())
        {
            await this.PluginManager.RaiseIDmtpReceivedPluginAsync(this.ServiceProvider, this, new DmtpMessageEventArgs(message)).ConfigureDefaultAwait();
        }
    }

    private async Task ReceiveLoopAsync(WebSocket client, CancellationToken cancellationToken)
    {
        try
        {
            SegmentedBytesWriter writer = default;
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    if (client == null || client.State != WebSocketState.Open)
                    {
                        break;
                    }
                    writer ??= new SegmentedBytesWriter(1024 * 64);
                    var segment = writer.GetMemory(1024 * 64).GetArray();
                    var result = await client.ReceiveAsync(segment, cancellationToken).ConfigureDefaultAwait();

                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        try
                        {
                            if (!cancellationToken.IsCancellationRequested)
                            {
                                await client.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, string.Empty, cancellationToken).ConfigureDefaultAwait();
                            }
                        }
                        catch
                        {
                        }
                        break;
                    }

                    if (result.Count == 0)
                    {
                        break;
                    }
                    this.m_receiveCounter.Increment(result.Count);
                    writer.Advance(result.Count);
                    if (result.EndOfMessage)
                    {
                        //处理数据
                        await this.OnWebSocketReceived(result, writer.Sequence).ConfigureDefaultAwait();
                        writer.Dispose();
                        writer = null;
                    }
                }
                catch (Exception ex)
                {
                    this.Logger?.LogDebug(ex, ex.Message);
                    break;
                }
            }
            this.m_closedEventArgs ??= new ClosedEventArgs(TouchSocket.Core.Strings.RemoteEndpointDisconnected);
        }
        catch (Exception ex)
        {
            this.m_closedEventArgs = new ClosedEventArgs(ex.Message, ex);
            this.Logger?.LogDebug(ex, ex.Message);
        }
    }

    #region 内部委托绑定

    private Task OnDmtpActorClose(DmtpActor actor, string msg)
    {
        return this.OnDmtpClosing(new ClosingEventArgs(msg));
    }

    private Task OnDmtpActorClosed(DmtpActor actor, ClosedEventArgs e)
    {
        return this.OnDmtpClosed(e);
    }

    private Task OnDmtpActorCreateChannel(DmtpActor actor, CreateChannelEventArgs e)
    {
        return this.OnCreateChannel(e);
    }

    private Task OnDmtpActorConnected(DmtpActor actor, DmtpVerifyEventArgs e)
    {
        return this.OnConnected(e);
    }

    private async Task OnDmtpActorConnecting(DmtpActor actor, DmtpVerifyEventArgs e)
    {
        if (e.Token == this.VerifyToken)
        {
            e.IsPermitOperation = true;
        }
        else
        {
            e.Message = TouchSocket.Core.Strings.TokenNotAccepted;
        }
        await this.OnConnecting(e).ConfigureDefaultAwait();
    }

    private Task OnDmtpActorRouting(DmtpActor actor, PackageRouterEventArgs e)
    {
        return this.OnRouting(e);
    }

#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    private async ValueTask OnDmtpActorSendAsync(DmtpActor actor, ReadOnlyMemory<byte> memory, CancellationToken cancellationToken)
    {
        await this.m_client.SendAsync(memory.GetArray(), WebSocketMessageType.Binary, true, cancellationToken).ConfigureDefaultAwait();
        this.m_sentCounter.Increment(memory.Length);
    }

    #endregion 内部委托绑定

    #region 事件

    /// <summary>
    /// 当创建通道
    /// </summary>
    /// <param name="e">通道事件参数</param>
    protected virtual async Task OnCreateChannel(CreateChannelEventArgs e)
    {
        if (e.Handled)
        {
            return;
        }

        await this.PluginManager.RaiseIDmtpCreatedChannelPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 在完成握手连接时
    /// </summary>
    /// <param name="e">验证事件参数</param>
    protected virtual async Task OnConnected(DmtpVerifyEventArgs e)
    {
        if (e.Handled)
        {
            return;
        }
        await this.PluginManager.RaiseIDmtpConnectedPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 在验证Token时
    /// </summary>
    /// <param name="e">验证事件参数</param>
    protected virtual async Task OnConnecting(DmtpVerifyEventArgs e)
    {
        if (e.Handled)
        {
            return;
        }
        await this.PluginManager.RaiseIDmtpConnectingPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 在需要转发路由包时。
    /// </summary>
    /// <param name="e">路由事件参数</param>
    protected virtual async Task OnRouting(PackageRouterEventArgs e)
    {
        if (e.Handled)
        {
            return;
        }
        await this.PluginManager.RaiseIDmtpRoutingPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 当Dmtp即将被关闭时触发。
    /// <para>
    /// 该触发条件有2种：
    /// <list type="number">
    /// <item>终端主动调用<see cref="IClosableClient.CloseAsync(string, System.Threading.CancellationToken)"/>。</item>
    /// <item>终端收到<see cref="DmtpActor.P0_Close"/>的请求。</item>
    /// </list>
    /// </para>
    /// </summary>
    /// <param name="e">关闭事件参数</param>
    /// <returns>异步操作任务</returns>
    protected virtual async Task OnDmtpClosing(ClosingEventArgs e)
    {
        // 如果关闭事件已经被处理，则直接返回，不再执行后续操作。
        if (e.Handled)
        {
            return;
        }
        // 通知插件管理器，触发IDmtpClosingPlugin接口的事件处理程序，并传递相关参数。
        await this.PluginManager.RaiseIDmtpClosingPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 已断开连接。
    /// </summary>
    /// <param name="e">断开事件参数</param>
    protected virtual async Task OnDmtpClosed(ClosedEventArgs e)
    {
        // 如果事件已经被处理，则直接返回
        if (e.Handled)
        {
            return;
        }
        // 异步触发插件管理器中的 IDmtpClosedPlugin 接口的事件，并传递相关参数
        await this.PluginManager.RaiseIDmtpClosedPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }
    #endregion 事件

    private async Task ThisOnResetId(DmtpActor actor, IdChangedEventArgs e)
    {
        await this.ProtectedResetIdAsync(e.NewId).ConfigureDefaultAwait();
    }
}
