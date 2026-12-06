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

using Microsoft.Extensions.DependencyInjection;
using TouchSocket.Sockets;

namespace TouchSocket.Dmtp;

/// <summary>
/// 抽象类TcpDmtpSessionClient定义了基于TCP的Dmtp会话客户端的基本行为。
/// 它扩展了TcpSessionClientBase类，并实现了ITcpDmtpSessionClient接口。
/// </summary>
public abstract class TcpDmtpSessionClient : TcpSessionClientBase, ITcpDmtpSessionClient
{
    private readonly DmtpAdapter m_dmtpAdapter = new();
    private SealedDmtpActor m_dmtpActor;
    /// <summary>
    /// 构造函数：初始化TcpDmtpSessionClient实例
    /// </summary>
    /// <remarks>
    /// 设置协议属性为DmtpProtocol，这是应用程序通信使用的协议
    /// </remarks>
    protected TcpDmtpSessionClient()
    {
        this.Protocol = DmtpUtility.DmtpProtocol;
    }

    /// <inheritdoc/>
    public IDmtpActor DmtpActor => this.m_dmtpActor;

    /// <inheritdoc cref="IOnlineClient.Online"/>
    public override bool Online => base.Online && this.m_dmtpActor?.Online == true;

    /// <summary>
    /// 验证超时时间,默认为3000ms
    /// </summary>
    public TimeSpan VerifyTimeout => this.Config.GetValue(DmtpConfigExtension.DmtpOptionProperty).VerifyTimeout;

    /// <summary>
    /// 连接令箭
    /// </summary>
    public string VerifyToken => this.Config.GetValue(DmtpConfigExtension.DmtpOptionProperty).VerifyToken;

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
        return this.OnDmtpCreatedChannel(e);
    }

    private Task OnDmtpActorConnected(DmtpActor actor, DmtpVerifyEventArgs e)
    {
        return this.OnDmtpConnected(e);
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

        await this.OnDmtpConnecting(e).ConfigureDefaultAwait();
    }

    private Task OnDmtpActorRouting(DmtpActor actor, PackageRouterEventArgs e)
    {
        return this.OnDmtpRouting(e);
    }

    #endregion 内部委托绑定

    #region 事件

    /// <summary>
    /// 当创建通道时触发的事件处理方法
    /// 此方法主要用于在创建通道时，触发相关插件的调用
    /// </summary>
    /// <param name="e">包含通道创建信息的事件参数</param>
    protected virtual async Task OnCreateChannel(CreateChannelEventArgs e)
    {
        // 如果事件已经被处理，则直接返回
        if (e.Handled)
        {
            return;
        }

        // 异步调用所有IDmtpCreatedChannelPlugin类型的插件，并传递当前实例和事件参数
        await this.PluginManager.RaiseIDmtpCreatedChannelPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 当Dmtp关闭以后。
    /// </summary>
    /// <param name="e">事件参数</param>
    protected virtual async Task OnDmtpClosed(ClosedEventArgs e)
    {
        // 如果事件已经被处理，则直接返回
        if (e.Handled)
        {
            return;
        }
        // 通知插件管理器，Dmtp已经关闭
        await this.PluginManager.RaiseIDmtpClosedPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 当Dmtp即将被关闭时触发。
    /// <para>
    /// 仅在终端主动调用<see cref="IClosableClient.CloseAsync(string, System.Threading.CancellationToken)"/>时触发。
    /// </para>
    /// </summary>
    /// <param name="e">关闭事件参数，包含关闭的原因等信息。</param>
    /// <returns>返回一个异步任务，表示事件处理的完成。</returns>
    protected virtual async Task OnDmtpClosing(ClosingEventArgs e)
    {
        // 如果事件已经被处理，则直接返回
        if (e.Handled)
        {
            return;
        }
        // 通知插件管理器，Dmtp即将被关闭
        await this.PluginManager.RaiseIDmtpClosingPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 在完成握手连接时
    /// </summary>
    /// <param name="e">包含握手信息的事件参数</param>
    protected virtual async Task OnConnected(DmtpVerifyEventArgs e)
    {
        // 如果握手已经被处理，则不再继续执行
        if (e.Handled)
        {
            return;
        }
        // 触发插件管理器中的握手完成插件事件
        await this.PluginManager.RaiseIDmtpConnectedPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 在验证Token时
    /// </summary>
    /// <param name="e">参数</param>
    protected virtual async Task OnConnecting(DmtpVerifyEventArgs e)
    {
        // 如果事件已经被处理，则直接返回
        if (e.Handled)
        {
            return;
        }
        // 异步调用插件管理器，执行握手验证插件
        await this.PluginManager.RaiseIDmtpConnectingPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 在需要转发路由包时。
    /// </summary>
    /// <param name="e">路由事件参数</param>
    protected virtual async Task OnRouting(PackageRouterEventArgs e)
    {
        // 如果事件已经被处理，则直接返回
        if (e.Handled)
        {
            return;
        }
        // 异步调用插件管理器，执行路由转发插件
        await this.PluginManager.RaiseIDmtpRoutingPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    #endregion 事件

    #region 断开

    /// <summary>
    /// 发送<see cref="IDmtpActor"/>关闭消息。
    /// </summary>
    /// <param name="msg">关闭消息的内容</param>
    /// <param name="cancellationToken">可取消令箭</param>
    /// <returns>异步任务</returns>
    public override Task<Result> CloseAsync(string msg, CancellationToken cancellationToken = default)
    {
        return this.m_dmtpActor?.CloseAsync(msg, cancellationToken) ?? base.CloseAsync(msg, cancellationToken);
    }

    private Task<Result> CloseTransportAsync(string msg, bool manual, CancellationToken cancellationToken)
    {
        if (manual)
        {
            return base.CloseAsync(msg, cancellationToken);
        }
        return this.Transport?.CloseAsync(msg, cancellationToken) ?? Task.FromResult(Result.Success);
    }

    /// <inheritdoc/>
    protected override void SafetyDispose(bool disposing)
    {
        if (disposing && !base.Online)
        {
            this.m_dmtpActor?.SafeDispose();
        }
        base.SafetyDispose(disposing);
    }

    #endregion 断开

    #region ResetId

    ///<inheritdoc/>
    public override Task ResetIdAsync(string newId, CancellationToken cancellationToken = default)
    {
        return this.m_dmtpActor.ResetIdAsync(newId, cancellationToken);
    }

    #endregion ResetId

    private void InitDmtpActor(string id)
    {
        var allowRoute = false;
        Func<string, Task<IDmtpActor>> findDmtpActor = default;
        var dmtpRouteService = this.ServiceProvider.GetService<IDmtpRouteService>();
        if (dmtpRouteService != null)
        {
            allowRoute = true;
            findDmtpActor = dmtpRouteService.FindDmtpActor;
        }

        async Task<IDmtpActor> FindDmtpActor(string id)
        {
            if (allowRoute)
            {
                if (findDmtpActor != null)
                {
                    return await findDmtpActor.Invoke(id).ConfigureDefaultAwait();
                }
                if (this.ProtectedTryGetClient(id, out var client) && client is IDmtpActorObject dmtpActorObject)
                {
                    return dmtpActorObject.DmtpActor;
                }
                return null;
            }
            else
            {
                return null;
            }
        }

        var actor = new SealedDmtpActor(allowRoute, true)
        {
            Id = id,
            FindDmtpActor = FindDmtpActor,
            IdChanged = this.ThisOnResetId,
            MaxPackageSize = this.Config.AdapterOption?.MaxPackageSize ?? 0,
            OutputSendAsync = this.ThisDmtpActorOutputSendAsync,
            Client = this,
            Closing = this.OnDmtpActorClose,
            Closed = this.OnDmtpActorClosed,
            TransportClosing = this.CloseTransportAsync,
            Routing = this.OnDmtpActorRouting,
            Connected = this.OnDmtpActorConnected,
            Connecting = this.OnDmtpActorConnecting,
            CreatedChannel = this.OnDmtpActorCreateChannel,
            Logger = this.Logger
        };

        this.m_dmtpActor = actor;
        this.m_dmtpAdapter.Config(this.Config);
        this.m_dmtpActor.MaxPackageSize = this.m_dmtpAdapter.MaxPackageSize;
    }

    private ValueTask ThisDmtpActorOutputSendAsync(DmtpActor actor, ReadOnlyMemory<byte> memory, CancellationToken cancellationToken)
    {
        if (memory.Length > this.m_dmtpAdapter.MaxPackageSize)
        {
            ThrowHelper.ThrowArgumentOutOfRangeException_MoreThan(nameof(memory.Length), memory.Length, this.m_dmtpAdapter.MaxPackageSize);
        }

        return base.ProtectedSendAsync(memory, cancellationToken);
    }

    private async Task ThisOnResetId(DmtpActor rpcActor, IdChangedEventArgs e)
    {
        await this.OnDmtpIdChanging(e.NewId).ConfigureDefaultAwait();
        await this.ProtectedResetIdAsync(e.NewId).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 在 DMTP 握手或远程请求修改会话 ID 前执行。抛出异常可拒绝修改。
    /// </summary>
    /// <param name="newId">拟使用的新会话 ID。</param>
    protected virtual Task OnDmtpIdChanging(string newId)
    {
        return Task.CompletedTask;
    }

    #region Override

    /// <inheritdoc/>
    protected override async Task OnTcpClosed(ClosedEventArgs e)
    {
        var actor = this.m_dmtpActor;
        try
        {
            if (actor != null)
            {
                if (actor.ClosedMessage.HasValue())
                {
                    e.Message = actor.ClosedMessage;
                }
                await actor.FinalizeAsync(e.Message, e.Exception).ConfigureDefaultAwait();
            }
            await base.OnTcpClosed(e).ConfigureDefaultAwait();
        }
        finally
        {
            actor.SafeDispose();
        }
    }

    /// <inheritdoc/>
    protected override async Task OnTcpClosing(ClosingEventArgs e)
    {
        await base.OnTcpClosing(e).ConfigureDefaultAwait();
    }

    /// <inheritdoc/>
    protected override async Task OnTcpConnected(ConnectedEventArgs e)
    {
        this.m_dmtpActor.TransportWriter = this.Transport;
        var transport = this.Transport;
        var actor = this.m_dmtpActor;

        _ = EasyTask.SafeRun(async () =>
        {
            try
            {
                await Task.Delay(this.VerifyTimeout, transport.ClosedToken).ConfigureDefaultAwait();
                if (!actor.Online)
                {
                    await transport.CloseAsync(TouchSocket.Core.Strings.HandshakeVerificationTimedOut).ConfigureDefaultAwait();
                }
            }
            catch (OperationCanceledException)
            {
            }
        });

        await base.OnTcpConnected(e).ConfigureDefaultAwait();
    }

    /// <inheritdoc/>
    protected override async Task OnTcpConnecting(ConnectingEventArgs e)
    {
        await base.OnTcpConnecting(e).ConfigureDefaultAwait();
        this.InitDmtpActor(e.Id);
    }

    ///// <inheritdoc/>
    //protected override async Task OnTcpReceived(ReceivedDataEventArgs e)
    //{
    //    var message = (DmtpMessage)e.RequestInfo;
    //    if (!await this.m_dmtpActor.InputReceivedData(message).ConfigureDefaultAwait())
    //    {
    //        await this.PluginManager.RaiseAsync(typeof(IDmtpReceivedPlugin), this.ServiceProvider, this, new DmtpMessageEventArgs(message)).ConfigureDefaultAwait();
    //    }
    //}

    /// <inheritdoc/>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder<>))]
#endif
    protected override async ValueTask<bool> OnTcpReceiving(IBytesReader reader)
    {
        if (await base.OnTcpReceiving(reader).ConfigureDefaultAwait())
        {
            return true;
        }
        while (reader.BytesRemaining > 0)
        {
            if (this.m_dmtpAdapter.TryParseRequest(ref reader, out var message))
            {
                if (!await this.m_dmtpActor.InputReceivedData(message).ConfigureDefaultAwait())
                {
                    await this.PluginManager.RaiseIDmtpReceivedPluginAsync(this.ServiceProvider, this, new DmtpMessageEventArgs(message)).ConfigureDefaultAwait();
                }
            }
            else
            {
                break;
            }
        }
        return true;
    }

    #endregion Override

    /// <summary>触发Dmtp协议事件。</summary>
    /// <param name="e">事件参数。</param>
    protected virtual Task OnDmtpConnecting(DmtpVerifyEventArgs e) => this.OnConnecting(e);

    /// <summary>触发Dmtp协议事件。</summary>
    /// <param name="e">事件参数。</param>
    protected virtual Task OnDmtpConnected(DmtpVerifyEventArgs e) => this.OnConnected(e);

    /// <summary>触发Dmtp协议事件。</summary>
    /// <param name="e">事件参数。</param>
    protected virtual Task OnDmtpRouting(PackageRouterEventArgs e) => this.OnRouting(e);

    /// <summary>触发Dmtp协议事件。</summary>
    /// <param name="e">事件参数。</param>
    protected virtual Task OnDmtpCreatedChannel(CreateChannelEventArgs e) => this.OnCreateChannel(e);
}
