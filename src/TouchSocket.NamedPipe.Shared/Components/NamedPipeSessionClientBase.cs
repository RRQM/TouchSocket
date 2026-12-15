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

using TouchSocket.Sockets;

namespace TouchSocket.NamedPipe;

/// <summary>
/// 命名管道服务器辅助客户端类
/// </summary>
[DebuggerDisplay("Id={Id},IP={IP},Port={Port}")]
public abstract partial class NamedPipeSessionClientBase : ServiceProviderConfigObject, INamedPipeSession, INamedPipeListenableClient, IIdClient, IReceiveClosed
{
    #region 字段

    private TouchSocketConfig m_config;
    private volatile SingleStreamDataHandlingAdapter m_dataHandlingAdapter;
    private string m_id;
    private NamedPipeListenOption m_listenOption;
    private volatile bool m_online;
    private IPluginManager m_pluginManager;
    private Task m_runTask;
    private IServiceScope m_serviceScope;
    private INamedPipeServiceBase m_service;
    private NamedPipeTransport m_transport;
    private Func<NamedPipeSessionClientBase, bool> m_tryAddAction;
    private TryOutEventHandler<NamedPipeSessionClientBase> m_tryGet;
    private TryOutEventHandler<NamedPipeSessionClientBase> m_tryRemoveAction;
    private int m_closeFlag;

    #endregion 字段

    /// <summary>
    /// 命名管道服务器辅助客户端类
    /// </summary>
    protected NamedPipeSessionClientBase()
    {
        this.Protocol = Protocol.NamedPipe;
    }

    /// <inheritdoc/>
    public CancellationToken ClosedToken => this.m_transport == null ? new CancellationToken(true) : this.m_transport.ClosedToken;

    /// <inheritdoc/>
    public CancellationToken ReceiveClosedToken => this.m_transport?.ReceiveClosedToken ?? default;

    /// <inheritdoc/>
    public override TouchSocketConfig Config => this.Service?.Config ?? this.m_config;

    /// <inheritdoc/>
    public SingleStreamDataHandlingAdapter DataHandlingAdapter => this.m_dataHandlingAdapter;

    /// <inheritdoc/>
    public string Id => this.m_id;

    /// <inheritdoc/>
    public bool IsClient => false;

    /// <inheritdoc/>
    public DateTimeOffset LastReceivedTime => this.m_transport?.ReceiveCounter.LastIncrement ?? default;

    /// <inheritdoc/>
    public DateTimeOffset LastSentTime => this.m_transport?.SendCounter.LastIncrement ?? default;

    /// <inheritdoc/>
    public NamedPipeListenOption ListenOption => this.m_listenOption;

    /// <inheritdoc/>
    public virtual bool Online => this.m_online;

    /// <inheritdoc/>
    public override IPluginManager PluginManager => this.m_pluginManager;

    /// <inheritdoc/>
    public Protocol Protocol { get; protected set; }

    /// <inheritdoc/>
    public override IServiceProvider ServiceProvider => this.m_serviceScope.ServiceProvider;

    /// <inheritdoc/>
    public INamedPipeServiceBase Service => this.m_service;

    /// <summary>
    /// 获取命名管道的底层传输层对象。
    /// </summary>
    protected ITransport Transport => this.m_transport;

    #region Internal

    internal async Task InternalConnected(NamedPipeTransport transport)
    {
        this.m_online = true;
        Interlocked.Exchange(ref this.m_closeFlag, 0);
        this.m_transport = transport;
        this.m_runTask = this.RunSessionAsync(transport);
        await this.m_runTask.ConfigureDefaultAwait();
    }

    internal async Task InternalConnecting(ConnectingEventArgs e)
    {
        await this.OnNamedPipeConnecting(e).ConfigureDefaultAwait();
        if (this.m_dataHandlingAdapter == null)
        {
            var adapter = this.m_listenOption.Adapter?.Invoke();
            if (adapter != null)
            {
                this.SetAdapter(adapter);
            }
        }
    }

    internal async Task InternalInitialized(TouchSocketConfig config, NamedPipeListenOption option, IServiceProvider resolver, IPluginManager pluginManager, INamedPipeServiceBase serviceBase, Func<NamedPipeSessionClientBase, bool> tryAddAction, TryOutEventHandler<NamedPipeSessionClientBase> tryRemoveAction, TryOutEventHandler<NamedPipeSessionClientBase> tryGet)
    {
        this.m_config = config;
        this.m_pluginManager = pluginManager;

        this.m_listenOption = option;

        this.m_serviceScope = resolver.CreateScope();
        this.Logger ??= this.m_serviceScope.ServiceProvider.GetLogger(this.GetType());

        this.m_service = serviceBase;

        this.m_tryAddAction = tryAddAction;
        this.m_tryRemoveAction = tryRemoveAction;
        this.m_tryGet = tryGet;
        await this.OnInitialized().ConfigureDefaultAwait();
    }

    internal Task InternalNamedPipeConnected(NamedPipeTransport transport)
    {
        return this.InternalConnected(transport);
    }

    internal Task InternalNamedPipeConnecting(ConnectingEventArgs e)
    {
        return this.InternalConnecting(e);
    }

    internal void InternalSetId(string id)
    {
        ThrowHelper.ThrowArgumentNullExceptionIfStringIsNullOrEmpty(id, nameof(id));
        this.m_id = id;
    }

    private async Task RunSessionAsync(NamedPipeTransport transport)
    {
        // 标记当前异步流程属于本会话，回调中调用关闭或重连时不再等待会话任务自身，避免死锁。
        SessionRunContext.Enter(this);

        try
        {
            await this.OnNamedPipeConnected(new ConnectedEventArgs()).SafeWaitAsync().ConfigureDefaultAwait();
            await this.ReceiveLoopAsync(transport).ConfigureDefaultAwait();
        }
        catch (Exception ex)
        {
            this.Logger?.LogDebug(ex, ex.Message);
        }
        finally
        {
            transport.SafeDispose();

            this.m_online = false;
            var adapter = this.m_dataHandlingAdapter;
            this.m_dataHandlingAdapter = default;
            adapter.SafeDispose();

            await this.OnNamedPipeClosed(transport.ClosedEventArgs).SafeWaitAsync().ConfigureDefaultAwait();
            this.m_tryRemoveAction.Invoke(this.m_id, out _);
        }
    }

    #endregion Internal

    /// <inheritdoc/>
    public virtual async Task<Result> CloseAsync(string msg, CancellationToken cancellationToken = default)
    {
        if (!this.m_online)
        {
            return Result.Success;
        }

        try
        {
            if (Interlocked.CompareExchange(ref this.m_closeFlag, 1, 0) != 0)
            {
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
                await this.PrivateOnNamedPipeClosing(new ClosingEventArgs(msg)).ConfigureDefaultAwait();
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
    /// 当 Id 发生更改时触发。
    /// </summary>
    /// <param name="sourceId">原始 Id。</param>
    /// <param name="targetId">目标 Id。</param>
    /// <returns>表示异步操作的任务。</returns>
    protected virtual async Task IdChanged(string sourceId, string targetId)
    {
        await this.PluginManager.RaiseIIdChangedPluginAsync(this.ServiceProvider, this, new IdChangedEventArgs(sourceId, targetId)).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 处理已接收到的数据。
    /// <para>根据不同的数据处理适配器，会传递不同的数据</para>
    /// </summary>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    protected virtual async ValueTask OnNamedPipeReceived(ReceivedDataEventArgs e)
    {
        await this.PluginManager.RaiseINamedPipeReceivedPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 当收到原始数据
    /// </summary>
    /// <returns>如果返回<see langword="true"/>则表示数据已被处理，且不会再向下传递。</returns>
    protected virtual ValueTask<bool> OnNamedPipeReceiving(IBytesReader reader)
    {
        // 将原始数据传递给所有相关的预处理插件，以进行初步的数据处理
        return this.PluginManager.RaiseINamedPipeReceivingPluginAsync(this.ServiceProvider, this, this.m_bytesReaderEventArgs.Reset(reader));
    }

    /// <summary>
    /// 触发命名管道发送事件的异步方法。
    /// </summary>
    /// <param name="memory">待发送的字节内存。</param>
    /// <returns>一个等待任务，结果指示发送操作是否成功。</returns>
    protected virtual ValueTask<bool> OnNamedPipeSending(ReadOnlyMemory<byte> memory)
    {
        // 将发送事件委托给插件管理器处理，异步调用相关插件的发送逻辑
        return this.PluginManager.RaiseINamedPipeSendingPluginAsync(this.ServiceProvider, this, this.m_sendingEventArgs.Reset(memory));
    }

    /// <summary>
    /// 直接重置内部Id。
    /// </summary>
    /// <param name="newId">新的Id值。</param>
    protected async Task ProtectedResetIdAsync(string newId)
    {
        this.ThrowIfDisposed();

        // 检查新Id是否为空或null
        if (string.IsNullOrEmpty(newId))
        {
            throw new ArgumentException(TouchSocket.Core.Strings.ArgumentCannotBeNullOrEmptyMessage(nameof(newId)), nameof(newId));
        }

        // 如果新旧Id相同，则无需进行更改
        if (this.Id == newId)
        {
            return;
        }

        // 保存当前Id
        var sourceId = this.Id;

        // 尝试从内部集合中移除当前Id
        if (this.m_tryRemoveAction(this.Id, out var sessionClient))
        {
            // 更新Socket客户端的Id
            sessionClient.m_id = newId;

            // 尝试将更新后的Socket客户端添加回集合
            if (this.m_tryAddAction(sessionClient))
            {
                // 如果插件管理器已启用，通知相关插件Id已更改
                await this.IdChanged(sourceId, newId).ConfigureDefaultAwait();
                return;
            }
            else
            {
                // 如果添加失败，恢复原来的Id
                sessionClient.m_id = sourceId;

                // 再次尝试添加，如果失败，则抛出异常
                if (this.m_tryAddAction(sessionClient))
                {
                    ThrowHelper.ThrowException(TouchSocket.Core.Strings.IdIsAlreadyUsed(newId));
                }
                else
                {
                    // 如果恢复旧Id也失败，则关闭Socket客户端
                    await sessionClient.CloseAsync(TouchSocket.Core.Strings.ResetIdAndRollbackFailed).ConfigureDefaultAwait();
                }
            }
        }
        else
        {
            // 如果无法找到对应的Socket客户端，则抛出异常
            ThrowHelper.ThrowClientNotFindException(sourceId);
        }
    }

    /// <summary>
    /// 尝试通过Id获得对应的客户端
    /// </summary>
    /// <param name="id">客户端的唯一标识符</param>
    /// <param name="sessionClient">输出参数，用于返回找到的客户端实例</param>
    /// <returns>如果找到对应的客户端，则返回<see langword="true"/>；否则返回<see langword="false"/></returns>
    protected bool ProtectedTryGetClient(string id, out NamedPipeSessionClientBase sessionClient)
    {
        // 调用内部方法尝试获取客户端
        return this.m_tryGet(id, out sessionClient);
    }

    /// <inheritdoc/>
    protected override void SafetyDispose(bool disposing)
    {
        if (disposing)
        {
            _ = EasyTask.SafeRun(async () => await this.CloseAsync(TouchSocket.Core.Strings.DisposeActivelyDisconnects).ConfigureDefaultAwait());
        }
        base.SafetyDispose(disposing);
    }

    /// <summary>
    /// 设置适配器
    /// </summary>
    /// <param name="adapter">要设置的适配器实例</param>
    protected void SetAdapter(SingleStreamDataHandlingAdapter adapter)
    {
        this.ThrowIfDisposed();

        if (adapter is null)
        {
            this.m_dataHandlingAdapter = null;//允许Null赋值
            return;
        }

        // 检查当前实例是否已有配置
        if (this.Config != null)
        {
            // 如果有配置，则将其应用到适配器上
            adapter.Config(this.Config);
        }

        adapter.OnLoaded(this);

        adapter.ReceivedAsyncCallBack = this.PrivateHandleReceivedData;
        this.m_dataHandlingAdapter = adapter;
    }

#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    private async ValueTask PrivateHandleReceivedData(ReadOnlyMemory<byte> memory, IRequestInfo requestInfo)
    {
        await this.OnNamedPipeReceived(this.m_receivedDataEventArgs.Reset(memory, requestInfo)).ConfigureDefaultAwait();
    }

    #region 事件&委托

    private readonly BytesReaderEventArgs m_bytesReaderEventArgs = new BytesReaderEventArgs();

    private readonly ReceivedDataEventArgs m_receivedDataEventArgs = new ReceivedDataEventArgs();

    private readonly SendingEventArgs m_sendingEventArgs = new SendingEventArgs();

    /// <summary>
    /// 当初始化完成时，执行在<see cref="OnNamedPipeConnecting(ConnectingEventArgs)"/>之前。
    /// </summary>
    protected virtual Task OnInitialized()
    {
        return EasyTask.CompletedTask;
    }

    /// <summary>
    /// 客户端已断开连接。
    /// </summary>
    protected virtual async Task OnNamedPipeClosed(ClosedEventArgs e)
    {
        await this.PluginManager.RaiseINamedPipeClosedPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 即将断开连接(仅主动断开时有效)。
    /// </summary>
    protected virtual async Task OnNamedPipeClosing(ClosingEventArgs e)
    {
        await this.PluginManager.RaiseINamedPipeClosingPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 当客户端完整建立连接。
    /// </summary>
    protected virtual async Task OnNamedPipeConnected(ConnectedEventArgs e)
    {
        await this.PluginManager.RaiseINamedPipeConnectedPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 客户端正在连接。
    /// </summary>
    protected virtual async Task OnNamedPipeConnecting(ConnectingEventArgs e)
    {
        await this.PluginManager.RaiseINamedPipeConnectingPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    private Task PrivateOnNamedPipeClosing(ClosingEventArgs e)
    {
        return this.OnNamedPipeClosing(e);
    }

    #endregion 事件&委托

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
                    if (!await this.OnNamedPipeReceiving(reader).ConfigureDefaultAwait())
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
    ///  如果客户端未连接，则抛出异常。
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
            await this.OnNamedPipeSending(memory).ConfigureDefaultAwait();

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
                    await this.OnNamedPipeSending(memory).ConfigureDefaultAwait();
                    writer.Write(memory.Span);
                }

                await writer.FlushAsync(cancellationToken).ConfigureDefaultAwait();
            }
            else
            {
                foreach (var memory in sequence)
                {
                    await this.OnNamedPipeSending(memory).ConfigureDefaultAwait();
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
