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
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace TouchSocket.Sockets;

/// <summary>
/// 具有调试显示属性的抽象基类，用于TCP会话客户端。
/// </summary>
/// <remarks>
/// 此类提供了基础结构，用于支持TCP会话的客户端，包括ID、IP和端口信息。
/// 它实现了与TCP会话、客户端标识和解析器配置相关的接口。
/// </remarks>
/// <seealso cref="ServiceProviderConfigObject"/>
/// <seealso cref="ITcpSession"/>
/// <seealso cref="ITcpListenableClient"/>
/// <seealso cref="IClient"/>
/// <seealso cref="IIdClient"/>
[DebuggerDisplay("Id={Id},IP={IP},Port={Port}")]
public abstract partial class TcpSessionClientBase : ServiceProviderConfigObject, ITcpSession, ITcpListenableClient, IIdClient, IReceiveClosed
{
    /// <summary>
    /// TcpSessionClientBase 类的构造函数。
    /// </summary>
    /// <remarks>
    /// 初始化 TcpSessionClientBase 类的新实例，并设置协议为 TCP。
    /// </remarks>
    protected TcpSessionClientBase()
    {
        // 设置当前会话的协议类型为 TCP，这是初始化会话时的基本配置。
        this.Protocol = Protocol.Tcp;
    }

    #region 变量

    private int m_closeFlag;
    private volatile SingleStreamDataHandlingAdapter m_dataHandlingAdapter;
    private string m_id;
    private TcpListenOption m_listenOption;
    private EndPoint m_localEndPoint;
    private volatile bool m_online;
    private IPluginManager m_pluginManager;
    private EndPoint m_remoteEndPoint;
    private Task m_runTask;
    private IServiceScope m_serviceScope;
    private ITcpServiceBase m_service;
    private ITcpServiceInternal m_serviceInternal;
    private InternalTcpTransport m_transport;

    #endregion 变量

    #region 属性

    /// <inheritdoc/>
    public CancellationToken ReceiveClosedToken => (this.m_transport as IReceiveClosed)?.ReceiveClosedToken ?? default;

    /// <inheritdoc/>
    public CancellationToken ClosedToken => this.m_transport == null ? new CancellationToken(true) : this.m_transport.ClosedToken;

    /// <inheritdoc/>
    public override sealed TouchSocketConfig Config => this.Service?.Config;

    /// <inheritdoc/>
    public SingleStreamDataHandlingAdapter DataHandlingAdapter => this.m_dataHandlingAdapter;

    /// <inheritdoc/>
    public string Id => this.m_id;

    /// <inheritdoc/>
    public string IP => this.RemoteEndPoint.GetIP();

    /// <inheritdoc/>
    public bool IsClient => false;

    /// <inheritdoc/>
    public DateTimeOffset LastReceivedTime => this.m_transport == null ? default : this.m_transport.LastReceivedTime;

    /// <inheritdoc/>
    public DateTimeOffset LastSentTime => this.m_transport == null ? default : this.m_transport.LastSentTime;

    /// <inheritdoc/>
    public TcpListenOption ListenOption => this.m_listenOption;

    /// <inheritdoc/>
    public EndPoint LocalEndPoint => this.m_localEndPoint;

    /// <inheritdoc/>
    public virtual bool Online => this.m_online;

    /// <inheritdoc/>
    public override IPluginManager PluginManager => this.m_pluginManager;

    /// <inheritdoc/>
    public int Port => this.RemoteEndPoint.GetPort();

    /// <inheritdoc/>
    public Protocol Protocol { get; protected set; }

    /// <inheritdoc/>
    public EndPoint RemoteEndPoint => this.m_remoteEndPoint;

    /// <inheritdoc/>
    public override IServiceProvider ServiceProvider => this.m_serviceScope?.ServiceProvider;

    /// <inheritdoc/>
    public ITcpServiceBase Service => this.m_service;

    /// <inheritdoc/>
    public string ServiceIP => this.LocalEndPoint.GetIP();

    /// <inheritdoc/>
    public int ServicePort => this.LocalEndPoint.GetPort();

    /// <inheritdoc/>
    public bool UseSsl => this.m_transport != null && this.m_transport.UseSsl;

    /// <summary>当前连接通过 ALPN 协商的应用协议，未协商时返回 null。</summary>
    public string NegotiatedApplicationProtocol => this.m_transport?.NegotiatedApplicationProtocol;

    /// <summary>当前连接的自定义 TLS 引擎是否确认恢复了会话。</summary>
    public bool IsSessionResumed => this.m_transport?.IsSessionResumed == true;

    /// <summary>当前连接的 TLS 1.3 早期数据协商结果。</summary>
    public TlsEarlyDataStatus EarlyDataStatus => this.m_transport?.EarlyDataStatus ?? TlsEarlyDataStatus.NotSent;

    /// <summary>
    /// 获取底层传输对象
    /// </summary>
    protected ITransport Transport => this.m_transport;

    #endregion 属性

    #region Internal

    internal async Task InternalConnected(InternalTcpTransport transport)
    {
        this.m_online = true;
        Interlocked.Exchange(ref this.m_closeFlag, 0);
        this.m_transport = transport;
        this.m_runTask = this.RunSessionAsync(transport);
        await this.m_runTask.ConfigureDefaultAwait();
    }

    internal async Task InternalConnecting(ConnectingEventArgs e)
    {
        await this.OnTcpConnecting(e).ConfigureDefaultAwait();
        if (this.m_dataHandlingAdapter == null)
        {
            var adapter = this.m_listenOption.Adapter?.Invoke();
            if (adapter != null)
            {
                this.SetAdapter(adapter);
            }
        }
    }

    internal async Task InternalInitialized(
        ITcpServiceBase serviceBase,
        IServiceProvider resolver,
        TcpListenOption option,
        Socket socket,
        IPluginManager pluginManager)
    {
        this.m_service = serviceBase;
        this.m_serviceInternal = (ITcpServiceInternal)serviceBase;

        var serviceScope = resolver.CreateScope();
        this.m_serviceScope = serviceScope;
        this.Logger ??= serviceScope.ServiceProvider.GetLogger(this.GetType());

        this.m_listenOption = option;

        this.m_localEndPoint = socket.LocalEndPoint;
        this.m_remoteEndPoint = socket.RemoteEndPoint;
        this.m_pluginManager = pluginManager;
        await this.OnInitialized().ConfigureDefaultAwait();
    }

    internal void InternalSetId(string id)
    {
        ThrowHelper.ThrowArgumentNullExceptionIfStringIsNullOrEmpty(id, nameof(id));
        this.m_id = id;
    }

    private async Task RunSessionAsync(InternalTcpTransport transport)
    {
        // 标记当前异步流程属于本会话，回调中调用关闭或重连时不再等待会话任务自身，避免死锁。
        SessionRunContext.Enter(this);

        try
        {
            await this.OnTcpConnected(new ConnectedEventArgs()).SafeWaitAsync().ConfigureDefaultAwait();
            await this.ReceiveLoopAsync(transport).ConfigureDefaultAwait();
        }
        catch (Exception ex)
        {
            this.Logger?.LogDebug(ex, ex.Message);
        }
        finally
        {

            // 等待底层收发退出，避免连接关闭后 TcpCore 被连接池提前复用。
            await transport.CloseAsync(transport.ClosedEventArgs.Message).ConfigureDefaultAwait();
            transport.SafeDispose();

            this.m_online = false;
            var adapter = this.m_dataHandlingAdapter;
            this.m_dataHandlingAdapter = default;
            adapter.SafeDispose();

            await this.OnTcpClosed(transport.ClosedEventArgs).SafeWaitAsync().ConfigureDefaultAwait();
            this.m_serviceInternal.TryRemove(this.m_id, out _);
            Interlocked.Exchange(ref this.m_serviceScope, null)?.Dispose();
        }
    }

    #endregion Internal

    #region 事件&委托

    /// <summary>
    /// 当初始化完成时，执行在<see cref="OnTcpConnecting(ConnectingEventArgs)"/>之前。
    /// </summary>
    protected virtual Task OnInitialized()
    {
        // 初始化完成后，无需执行任何操作，直接返回一个已完成的任务
        return EasyTask.CompletedTask;
    }

    /// <summary>
    /// 客户端已断开连接。
    /// <para>
    /// 覆盖父类方法，将不会触发<see cref="ITcpClosedPlugin"/>插件。
    /// </para>
    /// </summary>
    /// <param name="e">包含断开连接相关信息的事件参数</param>
    protected virtual async Task OnTcpClosed(ClosedEventArgs e)
    {
        // 调用插件管理器，通知所有实现ITcpClosedPlugin接口的插件客户端已断开连接
        await this.PluginManager.RaiseITcpClosedPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 即将断开连接(仅主动断开时有效)。
    /// <para>
    /// 覆盖父类方法，将不会触发<see cref="ITcpClosingPlugin"/>插件。
    /// </para>
    /// </summary>
    /// <param name="e">包含断开连接相关信息的事件参数</param>
    protected virtual async Task OnTcpClosing(ClosingEventArgs e)
    {
        // 调用插件管理器，触发所有ITcpClosingPlugin类型的插件事件
        await this.PluginManager.RaiseITcpClosingPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 当客户端完整建立Tcp连接时触发。
    /// <para>
    /// 覆盖父类方法，将不会触发<see cref="ITcpConnectedPlugin"/>插件。
    /// </para>
    /// </summary>
    /// <param name="e">包含连接信息的事件参数</param>
    protected virtual async Task OnTcpConnected(ConnectedEventArgs e)
    {
        // 调用插件管理器，异步触发所有实现ITcpConnectedPlugin接口的插件
        await this.PluginManager.RaiseITcpConnectedPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 客户端正在连接。
    /// <para>
    /// 覆盖父类方法，将不会触发<see cref="ITcpConnectingPlugin"/>插件。
    /// </para>
    /// </summary>
    protected virtual async Task OnTcpConnecting(ConnectingEventArgs e)
    {
        // 调用插件管理器，异步触发所有ITcpConnectingPlugin插件的对应事件
        await this.PluginManager.RaiseITcpConnectingPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    private Task PrivateOnTcpClosing(ClosingEventArgs e)
    {
        return this.OnTcpClosing(e);
    }

    #endregion 事件&委托

    private readonly BytesReaderEventArgs m_bytesReaderEventArgs = new BytesReaderEventArgs();

    private readonly ReceivedDataEventArgs m_receivedDataEventArgs = new ReceivedDataEventArgs();

    private readonly SendingEventArgs m_sendingEventArgs = new SendingEventArgs();

    /// <inheritdoc/>
    public virtual async Task<Result> CloseAsync(string msg, CancellationToken cancellationToken = default)
    {
        if (!this.m_online)
        {
            var closing = this.m_runTask;
            if (closing != null && !SessionRunContext.IsInSession(this))
            {
                await closing.WithCancellation(cancellationToken).ConfigureDefaultAwait();
            }
            return Result.Success;
        }

        try
        {
            if (Interlocked.CompareExchange(ref this.m_closeFlag, 1, 0) != 0)
            {
                // 已有其他调用方正在关闭，等待会话彻底结束后返回
                var waitTask = this.m_runTask;
                if (waitTask != null && !SessionRunContext.IsInSession(this))
                {
                    await waitTask.WithCancellation(cancellationToken).ConfigureDefaultAwait();
                }
                return Result.Success;
            }

            var transport = this.m_transport;

            // 先占用关闭原因：若远端断开等已先记录了原因，本次关闭不再视为主动关闭，不触发 Closing，保证 Closing 与 Closed 的原因一致。
            if (transport == null || transport.TrySetClosedEventArgs(new ClosedEventArgs(msg)))
            {
                await this.PrivateOnTcpClosing(new ClosingEventArgs(msg)).ConfigureDefaultAwait();
            }

            if (transport != null)
            {
                await transport.CloseAsync(msg, cancellationToken).ConfigureDefaultAwait();
            }
            var runTask = this.m_runTask;
            if (runTask != null && !SessionRunContext.IsInSession(this))
            {
                await runTask.WithCancellation(cancellationToken).ConfigureDefaultAwait();
            }
            return Result.Success;
        }
        catch (Exception ex)
        {
            return Result.FromException(ex);
        }
    }

    /// <inheritdoc/>
    public virtual Task ResetIdAsync(string newId, CancellationToken cancellationToken = default)
    {
        return this.ProtectedResetIdAsync(newId);
    }

    /// <summary>
    /// 当Id更新的时候触发
    /// </summary>
    /// <param name="sourceId">原始Id</param>
    /// <param name="targetId">目标Id</param>
    /// <returns>异步任务</returns>
    protected virtual async Task IdChanged(string sourceId, string targetId)
    {
        await this.PluginManager.RaiseIIdChangedPluginAsync(this.ServiceProvider, this, new IdChangedEventArgs(sourceId, targetId)).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 当收到适配器处理的数据时。
    /// </summary>
    /// <param name="e">包含收到的数据事件的相关信息。</param>
    /// <returns>一个等待任务，表示异步操作完成时的信号。</returns>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    protected virtual async ValueTask OnTcpReceived(ReceivedDataEventArgs e)
    {
        // 提供适配器处理的数据给所有相关的插件处理
        await this.PluginManager.RaiseITcpReceivedPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 当收到原始数据
    /// </summary>
    /// <param name="reader">包含收到的原始数据。</param>
    /// <returns>如果返回<see langword="true"/>则表示数据已被处理，且不会再向下传递。</returns>
    protected virtual ValueTask<bool> OnTcpReceiving(IBytesReader reader)
    {
        // 将原始数据传递给所有相关的预处理插件，以进行初步的数据处理
        return this.PluginManager.RaiseITcpReceivingPluginAsync(this.ServiceProvider, this, this.m_bytesReaderEventArgs.Reset(reader));
    }

    /// <summary>
    /// 在数据即将通过TCP发送时触发，此方法用于通过插件机制拦截发送行为。
    /// 如果子类覆盖了此方法，则不会触发插件。
    /// </summary>
    /// <param name="memory">待发送的数据，以只读内存区形式提供。</param>
    /// <returns>返回值表示是否允许发送，true为允许，false为阻止。</returns>
    protected virtual ValueTask<bool> OnTcpSending(ReadOnlyMemory<byte> memory)
    {
        // 通过PluginManager委托调用ITcpSendingPlugin接口，传递当前实例和待发送的数据事件。
        // 这里使用RaiseAsync方法异步触发相关插件，以实现对发送行为的扩展或拦截。
        return this.PluginManager.RaiseITcpSendingPluginAsync(this.ServiceProvider, this, this.m_sendingEventArgs.Reset(memory));
    }

    /// <summary>
    /// 直接重置内部Id。
    /// </summary>
    /// <param name="targetId">目标Id，用于重置内部Id。</param>
    protected async Task ProtectedResetIdAsync(string targetId)
    {
        // 检查当前对象是否已被回收，如果是，则抛出异常。
        this.ThrowIfDisposed();
        // 如果目标Id为空或仅含空格，则抛出参数为空异常。
        ThrowHelper.ThrowArgumentNullExceptionIfStringIsNullOrEmpty(targetId, nameof(targetId));

        // 保存当前对象的旧Id。
        var oldId = this.m_id;

        // 如果当前对象的Id与目标Id相同，则无需进行任何操作。
        if (oldId == targetId)
        {
            return;
        }

        // 尝试从内部存储中移除当前对象的Id，并获取关联的socket客户端。
        if (this.m_serviceInternal.TryRemove(oldId, out var sessionClient))
        {
            if (!ReferenceEquals(sessionClient, this))
            {
                ThrowHelper.ThrowInvalidOperationException(TouchSocket.Core.Strings.OriginalClientIdDoesNotMatch);
            }
            // 将获取到的socket客户端的Id更新为目标Id。
            sessionClient.m_id = targetId;
            // 尝试将更新了Id的socket客户端重新添加到内部存储中。
            if (this.m_serviceInternal.TryAdd(sessionClient))
            {
                // 如果添加成功，触发Id更改事件，并等待所有更改完成。
                await this.IdChanged(oldId, targetId).ConfigureDefaultAwait();
            }
            else
            {
                // 如果添加失败，抛出异常，提示该Id已经存在。
                ThrowHelper.ThrowException(TouchSocket.Core.Strings.IdIsAlreadyUsed(targetId));
            }
        }
        else
        {
            // 如果在内部存储中未找到对应的socket客户端，抛出未找到客户端异常。
            ThrowHelper.ThrowClientNotFindException(this.m_id);
        }
    }

    /// <summary>
    /// 尝试通过Id获得对应的客户端
    /// </summary>
    /// <param name="id">客户端的唯一标识符</param>
    /// <param name="sessionClient">输出参数，用于返回找到的客户端实例</param>
    /// <returns>如果找到对应的客户端，则返回<see langword="true"/>；否则返回<see langword="false"/></returns>
    protected bool ProtectedTryGetClient(string id, out TcpSessionClientBase sessionClient)
    {
        return this.m_serviceInternal.TryGet(id, out sessionClient);
    }

    /// <inheritdoc/>
    protected override void SafetyDispose(bool disposing)
    {
        if (disposing)
        {
            _ = EasyTask.SafeRun(() => this.CloseAsync(TouchSocket.Core.Strings.DisposeActivelyDisconnects));
            if (this.m_runTask == null || this.m_runTask.IsCompleted)
            {
                Interlocked.Exchange(ref this.m_serviceScope, null)?.Dispose();
            }
        }
        base.SafetyDispose(disposing);
    }

    /// <summary>
    /// 设置数据处理适配器。
    /// </summary>
    /// <param name="adapter">要设置的适配器实例。</param>
    /// <exception cref="ArgumentNullException">如果提供的适配器为<see langword="null"/>，则抛出此异常。</exception>
    protected void SetAdapter(SingleStreamDataHandlingAdapter adapter)
    {
        this.ThrowIfDisposed();

        if (adapter is null)
        {
            this.m_dataHandlingAdapter = null;//允许Null赋值
            return;
        }

        // 如果当前实例的配置不为空，则将配置应用到适配器
        if (this.Config != null)
        {
            adapter.Config(this.Config);
        }

        adapter.OnLoaded(this);

        // 将接收到数据时的异步回调和发送数据时的异步回调设置到适配器中
        adapter.ReceivedAsyncCallBack = this.PrivateHandleReceivedData;
        this.m_dataHandlingAdapter = adapter;
    }

#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    private async ValueTask PrivateHandleReceivedData(ReadOnlyMemory<byte> memory, IRequestInfo requestInfo)
    {
        await this.OnTcpReceived(this.m_receivedDataEventArgs.Reset(memory, requestInfo)).ConfigureDefaultAwait();
    }

    #region ReceiveLoopAsync

    /// <summary>
    /// 数据接收主循环，负责从传输层读取数据并分发给适配器或插件。
    /// </summary>
    /// <param name="transport">传输层对象</param>
    protected virtual async Task ReceiveLoopAsync(ITransport transport)
    {
        using var reader = new PooledBytesReader();
        var cancellationToken = transport.ClosedToken;
        if (!await transport.ReadLocker.WaitAsync(0).ConfigureDefaultAwait())
        {
            return;
        }

        try
        {
            var loopCount = 0;
            while (true)
            {
                loopCount++;

                //不使用取消令箭进行读取，安全退出

                var readTask = transport.Reader.ReadAsync(CancellationToken.None);

                System.IO.Pipelines.ReadResult result;

                // 快速路径：如果读取同步完成
                if (readTask.IsCompleted)
                {
                    result = readTask.Result;
                }
                else
                {
                    // 慢速路径：
                    result = await readTask.ConfigureDefaultAwait();
                }

                // 关闭路径只依赖底层管道的终止信号，避免连接已关闭但循环仍然等待下一次读取。
                if (result.IsCanceled)
                {
                    break;
                }

                if (result.IsCompleted && result.Buffer.Length == 0)
                {
                    break;
                }

                try
                {
                    reader.Reset(result.Buffer);
                    if (!await this.OnTcpReceiving(reader).ConfigureDefaultAwait())
                    {
                        if (this.m_dataHandlingAdapter == null)
                        {
                            foreach (var item in reader.Sequence)
                            {
                                await this.PrivateHandleReceivedData(item, default).ConfigureDefaultAwait();
                                reader.Advance(item.Length);
                            }
                        }
                        else
                        {
                            await this.m_dataHandlingAdapter.ReceivedInputAsync(reader).ConfigureDefaultAwait();
                        }
                    }

                    try
                    {
                        var position = result.Buffer.GetPosition(reader.BytesRead);
                        transport.Reader.AdvanceTo(position, result.Buffer.End);

                        if (result.IsCompleted || result.IsCanceled)
                        {
                            return;
                        }
                    }
                    catch
                    {
                        //此处捕获由于管道完成，或关闭后，继续操作位置等，错误引发的异常
                        //直接退出循环，进入 finally 释放 ReadLocker。
                        return;
                    }

                    reader.Clear();
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested || this.ReceiveClosedToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    this.Logger?.LogError(ex, ex.Message);
                    // 处理数据出现异常时，关闭连接并退出循环
                    await transport.CloseAsync(ex.Message).ConfigureDefaultAwait();
                    break; // 关闭连接后退出循环
                }

                //为应对短链接场景，把取消令箭的检查放在最后，确保即使在取消请求发出后，当前正在处理的数据也能被正确处理完毕。
                //issue：https://github.com/RRQM/TouchSocket/issues/119
                if (this.DisposedValue || cancellationToken.IsCancellationRequested)
                {
                    return;
                }
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException || ex is ObjectDisposedException)
        {
        }
        catch (Exception ex)
        {
            this.Logger?.LogDebug(ex, ex.Message);
        }
        finally
        {
            transport.ReadLocker.Release();
        }
    }

    #endregion ReceiveLoopAsync

    #region 内置常规数据发送

    #region Throw

    /// <summary>
    ///  如果TCP客户端未连接，则抛出异常。
    /// </summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    protected void ThrowIfClientNotConnected()
    {
        if (this.m_online)
        {
            return;
        }

        ThrowHelper.ThrowClientNotConnectedException();
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void ThrowIfCannotSendRequestInfo()
    {
        if (this.m_dataHandlingAdapter == null || !this.m_dataHandlingAdapter.CanSendRequestInfo)
        {
            ThrowHelper.ThrowNotSupportedException(TouchSocket.Core.Strings.CannotSendRequestInfo);
        }
    }

    #endregion Throw

    /// <summary>
    /// 异步发送数据，通过适配器模式灵活处理数据发送。
    /// </summary>
    /// <param name="memory">待发送的只读字节内存块。</param>
    /// <param name="cancellationToken">可取消令箭</param>
    /// <returns>一个异步任务，表示发送操作。</returns>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    protected async ValueTask ProtectedSendAsync(ReadOnlyMemory<byte> memory, CancellationToken cancellationToken)
    {
        this.ThrowIfDisposed();
        this.ThrowIfClientNotConnected();

        var transport = this.Transport;
        var adapter = this.m_dataHandlingAdapter;
        var locker = transport.WriteLocker;

        await locker.WaitAsync(cancellationToken).ConfigureDefaultAwait();
        try
        {
            await this.OnTcpSending(memory).ConfigureDefaultAwait();

            // 如果数据处理适配器未设置，则使用默认发送方式。
            if (adapter == null)
            {
                await transport.Writer.WriteAsync(memory, cancellationToken).ConfigureDefaultAwait();
            }
            else
            {
                var sequence = new System.Buffers.ReadOnlySequence<byte>(memory);
                var writer = new PipeBytesWriter(transport.Writer);
                adapter.SendInput(ref writer, in sequence);
                await writer.FlushAsync(cancellationToken).ConfigureDefaultAwait();
            }
        }
        finally
        {
            locker.Release();
        }
    }

    /// <summary>
    /// 异步发送分段数据，通过适配器模式灵活处理数据发送。
    /// </summary>
    /// <param name="sequence">待发送的只读分段字节序列。</param>
    /// <param name="cancellationToken">可取消令箭</param>
    /// <returns>一个异步任务，表示发送操作。</returns>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    protected async ValueTask ProtectedSendAsync(System.Buffers.ReadOnlySequence<byte> sequence, CancellationToken cancellationToken)
    {
        this.ThrowIfDisposed();
        this.ThrowIfClientNotConnected();

        var transport = this.Transport;
        var adapter = this.m_dataHandlingAdapter;
        var locker = transport.WriteLocker;

        await locker.WaitAsync(cancellationToken).ConfigureDefaultAwait();
        try
        {
            if (adapter == null)
            {
                var writer = new PipeBytesWriter(transport.Writer);
                foreach (var memory in sequence)
                {
                    await this.OnTcpSending(memory).ConfigureDefaultAwait();
                    writer.Write(memory.Span);
                }

                await writer.FlushAsync(cancellationToken).ConfigureDefaultAwait();
            }
            else
            {
                foreach (var memory in sequence)
                {
                    await this.OnTcpSending(memory).ConfigureDefaultAwait();
                }

                var writer = new PipeBytesWriter(transport.Writer);
                adapter.SendInput(ref writer, in sequence);
                await writer.FlushAsync(cancellationToken).ConfigureDefaultAwait();
            }
        }
        finally
        {
            locker.Release();
        }
    }

    /// <summary>
    /// 异步发送请求信息的受保护方法。
    ///
    /// 此方法首先检查当前对象是否能够发送请求信息，如果不能，则抛出异常。
    /// 如果可以发送，它将使用数据处理适配器来异步发送输入请求。
    /// </summary>
    /// <param name="requestInfo">要发送的请求信息。</param>
    /// <param name="cancellationToken">可取消令箭</param>
    /// <returns>返回一个任务，该任务代表异步操作的结果。</returns>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    protected async ValueTask ProtectedSendAsync(IRequestInfo requestInfo, CancellationToken cancellationToken)
    {
        // 检查是否具备发送请求的条件，如果不具备则抛出异常
        this.ThrowIfCannotSendRequestInfo();

        this.ThrowIfDisposed();
        this.ThrowIfClientNotConnected();

        var transport = this.Transport;
        var adapter = this.m_dataHandlingAdapter;
        var locker = transport.WriteLocker;

        await locker.WaitAsync(cancellationToken).ConfigureDefaultAwait();
        try
        {
            var writer = new PipeBytesWriter(transport.Writer);
            adapter.SendInput(ref writer, requestInfo);
            await writer.FlushAsync(cancellationToken).ConfigureDefaultAwait();
        }
        finally
        {
            locker.Release();
        }
    }

    /// <summary>
    /// 异步发送请求信息构建器的受保护方法。
    /// </summary>
    /// <typeparam name="TRequestInfoBuilder">请求信息构建器的类型，必须实现<see cref="IBytesBuilder"/>接口。</typeparam>
    /// <param name="requestInfoBuilder">请求信息构建器实例。</param>
    /// <param name="cancellationToken">可取消令箭</param>
    /// <returns>返回一个任务，该任务代表异步操作的结果。</returns>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    protected async ValueTask ProtectedSendAsync<TRequestInfoBuilder>(TRequestInfoBuilder requestInfoBuilder, CancellationToken cancellationToken)
        where TRequestInfoBuilder : IBytesBuilder
    {
        this.ThrowIfDisposed();
        this.ThrowIfClientNotConnected();

        var transport = this.Transport;
        var locker = transport.WriteLocker;

        await locker.WaitAsync(cancellationToken).ConfigureDefaultAwait();
        try
        {
            var writer = new PipeBytesWriter(transport.Writer);
            requestInfoBuilder.Build(ref writer);
            await writer.FlushAsync(cancellationToken).ConfigureDefaultAwait();
        }
        finally
        {
            locker.Release();
        }
    }
    #endregion 发送
}
