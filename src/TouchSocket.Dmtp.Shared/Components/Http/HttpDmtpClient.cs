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
using TouchSocket.Http;
using TouchSocket.Sockets;

namespace TouchSocket.Dmtp;

/// <summary>
/// 定义了一个部分类HttpDmtpClient，它继承自HttpClientBase，并实现IHttpDmtpClient接口。
/// 这个类的目的是通过HTTP协议提供DMTP客户端功能，
/// 允许应用程序以一种标准化的方式发送和接收直接邮件。
/// </summary>
public partial class HttpDmtpClient : HttpClientBase, IHttpDmtpClient
{
    #region 字段

    private readonly SemaphoreSlim m_semaphoreForConnect = new SemaphoreSlim(1, 1);
    private bool m_allowRoute;
    private DmtpAdapter m_adapter;
    private SealedDmtpActor m_dmtpActor;
    private Func<string, Task<IDmtpActor>> m_findDmtpActor;

    #endregion 字段

    /// <inheritdoc/>
    public IDmtpActor DmtpActor => this.m_dmtpActor;

    /// <inheritdoc cref="IIdClient.Id"/>
    public string Id => this.m_dmtpActor?.Id;

    /// <inheritdoc cref="IOnlineClient.Online"/>
    public override bool Online => base.Online && this.m_dmtpActor?.Online == true;

    #region 连接

    /// <summary>
    /// 异步使用基于Http升级的协议，连接Dmtp服务器
    /// </summary>
    /// <param name="cancellationToken">用于取消异步操作的取消令牌</param>
    /// <returns>异步操作任务</returns>
    /// <exception cref="Exception">在连接过程中遇到错误时抛出异常</exception>
    public async Task ConnectAsync(CancellationToken cancellationToken)
    {
        // 等待信号量，以确保同时只有一个连接操作
        await this.m_semaphoreForConnect.WaitAsync(cancellationToken).ConfigureDefaultAwait();

        try
        {
            // 如果已经在线，则无需进一步操作
            if (this.Online)
            {
                return;
            }

            // 如果基础连接不在状态，则尝试建立TCP连接
            if (!base.Online)
            {
                this.InitDmtpActor();
                await base.HttpConnectAsync(cancellationToken).ConfigureDefaultAwait();
            }

            // 创建并配置HttpRequest，为升级到Dmtp协议做准备
            var request = new HttpRequest();
            request.Headers.Add(HttpHeaders.Connection, "upgrade");
            request.Headers.Add(HttpHeaders.Upgrade, DmtpUtility.Dmtp.ToLower());
            request.AsMethod(DmtpUtility.Dmtp);

            // 发送请求并处理响应
            using (var responseResult = await this.ProtectedRequestAsync(request, cancellationToken).ConfigureDefaultAwait())
            {
                var response = responseResult.Response;
                await response.GetContentAsync(cancellationToken).ConfigureDefaultAwait();
                // 如果状态码为101，则切换协议为Dmtp
                if (response.StatusCode == 101)
                {
                    this.SwitchProtocolToDmtp();
                }
                else
                {
                    // 其他状态码视为错误，抛出异常
                    ThrowHelper.ThrowException(TouchSocket.Core.Strings.DmtpUpgradeIsFailed(response.StatusCode, response.StatusMessage));
                }
            }

            var dmtpOption = this.Config.GetValue(DmtpConfigExtension.DmtpOptionProperty);
            ThrowHelper.ThrowIfNull(dmtpOption, nameof(dmtpOption));

            // 与Dmtp服务器进行握手操作，完成连接
            await this.m_dmtpActor.ConnectAsync(dmtpOption, cancellationToken).ConfigureDefaultAwait();
        }
        catch (Exception ex)
        {
            var transport = this.Transport;
            if (transport != null)
            {
                await transport.CloseAsync(ex.Message, CancellationToken.None).ConfigureDefaultAwait();
            }
            throw;
        }
        finally
        {
            // 释放信号量，允许其他连接操作
            this.m_semaphoreForConnect.Release();
        }
    }

    #endregion 连接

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

    #endregion 断开

    #region Override

    /// <inheritdoc/>
    protected override void SafetyDispose(bool disposing)
    {
        if (disposing && !base.Online)
        {
            this.m_dmtpActor?.SafeDispose();
        }
        base.SafetyDispose(disposing);
    }

    /// <inheritdoc/>
    protected override void LoadConfig(TouchSocketConfig config)
    {
        base.LoadConfig(config);
        var dmtpRouteService = this.ServiceProvider.GetService<IDmtpRouteService>();
        if (dmtpRouteService != null)
        {
            this.m_allowRoute = true;
            this.m_findDmtpActor = dmtpRouteService.FindDmtpActor;
        }

        this.InitDmtpActor();
    }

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
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    protected override async ValueTask OnTcpReceived(ReceivedDataEventArgs e)
    {
        if (this.Protocol == DmtpUtility.DmtpProtocol && e.RequestInfo is DmtpMessage message)
        {
            if (!await this.m_dmtpActor.InputReceivedData(message).ConfigureDefaultAwait())
            {
                if (this.PluginManager.Enable)
                {
                    await this.PluginManager.RaiseIDmtpReceivedPluginAsync(this.ServiceProvider, this, new DmtpMessageEventArgs(message)).ConfigureDefaultAwait();
                }
            }
            return;
        }
        await base.OnTcpReceived(e).ConfigureDefaultAwait();
    }

    #endregion Override

    #region ResetId

    ///<inheritdoc/>
    public Task ResetIdAsync(string newId, CancellationToken cancellationToken = default)
    {
        return this.m_dmtpActor.ResetIdAsync(newId, cancellationToken);
    }

    #endregion ResetId

    private void SwitchProtocolToDmtp()
    {
        this.Protocol = DmtpUtility.DmtpProtocol;
        var adapter = new DmtpAdapter();
        this.SetAdapter(adapter);
        this.m_adapter = adapter;
        this.m_dmtpActor.TransportWriter = base.Transport;
        this.m_dmtpActor.MaxPackageSize = adapter.MaxPackageSize;
        this.m_dmtpActor.Logger = this.Logger;
        this.m_dmtpActor.Client = this;

        var transport = base.Transport;
        _ = EasyTask.SafeRun(this.DmtpReceiveLoopAsync, transport);
    }

    private async Task DmtpReceiveLoopAsync(ITransport transport)
    {
        var cancellationToken = transport.ClosedToken;
        using var reader = new PooledBytesReader();
        await transport.ReadLocker.WaitAsync(cancellationToken).ConfigureDefaultAwait();
        try
        {
            while (true)
            {
                if (this.DisposedValue || cancellationToken.IsCancellationRequested)
                {
                    return;
                }
                var result = await transport.Reader.ReadAsync(cancellationToken).ConfigureDefaultAwait();
                if (result.Buffer.Length == 0)
                {
                    break;
                }

                try
                {
                    reader.Reset(result.Buffer);
                    if (!await this.OnTcpReceiving(reader).ConfigureDefaultAwait())
                    {
                        await this.m_adapter.ReceivedInputAsync(reader).ConfigureDefaultAwait();
                    }
                    var position = result.Buffer.GetPosition(reader.BytesRead);
                    transport.Reader.AdvanceTo(position, result.Buffer.End);

                    if (result.IsCompleted || result.IsCanceled)
                    {
                        return;
                    }
                    reader.Clear();

                }
                catch (Exception ex)
                {
                    this.Logger?.LogError(ex, ex.Message);
                    await transport.CloseAsync(ex.Message).ConfigureDefaultAwait();
                }
            }
        }
        catch (Exception ex)
        {
            // 如果发生异常，记录日志并退出接收循环
            this.Logger?.LogDebug(ex, ex.Message);
        }
        finally
        {
            transport.ReadLocker.Release();
        }
    }

    private void InitDmtpActor()
    {
        this.m_dmtpActor = new SealedDmtpActor(this.m_allowRoute)
        {
            MaxPackageSize = this.Config.AdapterOption?.MaxPackageSize ?? new DmtpAdapter().MaxPackageSize,
            OutputSendAsync = this.DmtpActorSendAsync,
            Routing = this.OnDmtpActorRouting,
            Connecting = this.OnDmtpActorConnecting,
            Connected = this.OnDmtpActorConnected,
            Closing = this.OnDmtpActorClose,
            Closed = this.OnDmtpActorClosed,
            TransportClosing = this.CloseTransportAsync,
            CreatedChannel = this.OnDmtpActorCreateChannel,
            Logger = this.Logger,
            Client = this,
            FindDmtpActor = this.m_findDmtpActor
        };
    }

    #region 内部委托绑定

    private ValueTask DmtpActorSendAsync(DmtpActor actor, ReadOnlyMemory<byte> memory, CancellationToken cancellationToken)
    {
        return base.ProtectedSendAsync(memory, cancellationToken);
    }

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

    private Task OnDmtpActorConnecting(DmtpActor actor, DmtpVerifyEventArgs e)
    {
        return this.OnDmtpConnecting(e);
    }

    private Task OnDmtpActorRouting(DmtpActor actor, PackageRouterEventArgs e)
    {
        return this.OnDmtpRouting(e);
    }

    #endregion 内部委托绑定

    #region 事件触发

    /// <summary>
    /// 当创建通道时触发的事件处理程序
    /// 此方法用于在创建通道时执行插件或其他逻辑
    /// </summary>
    /// <param name="e">包含创建通道相关事件数据的参数对象</param>
    protected virtual async Task OnCreateChannel(CreateChannelEventArgs e)
    {
        // 如果事件已经被处理，则直接返回
        if (e.Handled)
        {
            return;
        }

        // 异步调用插件管理器，通知所有实现了IDmtpCreatedChannelPlugin接口的插件处理创建通道事件
        await this.PluginManager.RaiseIDmtpCreatedChannelPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 当Dmtp关闭以后。
    /// </summary>
    /// <param name="e">事件参数</param>
    protected virtual async Task OnDmtpClosed(ClosedEventArgs e)
    {
        //如果事件已经被处理，则直接返回
        if (e.Handled)
        {
            return;
        }
        //通知插件管理器，Dmtp已经关闭
        await this.PluginManager.RaiseIDmtpClosedPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 当Dmtp即将被关闭时触发。
    /// <para>
    /// 仅在终端主动调用<see cref="IClosableClient.CloseAsync(string, System.Threading.CancellationToken)"/>时触发。
    /// </para>
    /// </summary>
    /// <param name="e">提供了关闭事件的相关信息。</param>
    /// <returns>返回一个Task对象，表示异步操作的完成。</returns>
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
    /// 在完成握手连接时
    /// </summary>
    /// <param name="e">包含握手信息的事件参数</param>
    protected virtual async Task OnConnected(DmtpVerifyEventArgs e)
    {
        // 如果握手已经被处理，则不再执行后续操作
        if (e.Handled)
        {
            return;
        }
        // 触发插件管理器中的握手完成插件事件
        await this.PluginManager.RaiseIDmtpConnectedPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 即将握手连接时
    /// </summary>
    /// <param name="e">参数</param>
    protected virtual async Task OnConnecting(DmtpVerifyEventArgs e)
    {
        // 如果握手已经被处理，则直接返回
        if (e.Handled)
        {
            return;
        }
        // 触发握手过程的插件事件
        await this.PluginManager.RaiseIDmtpConnectingPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 当需要转发路由包时
    /// </summary>
    /// <param name="e">包含路由包相关信息的事件参数</param>
    protected virtual async Task OnRouting(PackageRouterEventArgs e)
    {
        // 如果事件已经被处理，则直接返回
        if (e.Handled)
        {
            return;
        }
        // 异步调用插件管理器，通知所有实现了IDmtpRoutingPlugin接口的插件处理路由包
        await this.PluginManager.RaiseIDmtpRoutingPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    #endregion 事件触发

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
