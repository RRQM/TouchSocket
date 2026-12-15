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

using System.IO.Pipes;
using System.Security.Principal;

using TouchSocket.Sockets;

namespace TouchSocket.NamedPipe;

/// <summary>
/// 命名管道客户端客户端基类
/// </summary>
public abstract partial class NamedPipeClientBase : SetupConfigObject, INamedPipeSession, IReceiveClosed
{
    /// <summary>
    /// 命名管道客户端客户端基类
    /// </summary>
    public NamedPipeClientBase()
    {
        this.Protocol = Protocol.NamedPipe;
    }

    #region 变量

    private readonly SemaphoreSlim m_semaphoreForConnectAndClose = new SemaphoreSlim(1, 1);
    private int m_closeFlag;
    private volatile SingleStreamDataHandlingAdapter m_dataHandlingAdapter;
    private volatile bool m_online;
    private Task m_runTask;
    private NamedPipeTransport m_transport;

    #endregion 变量

    #region 事件

    private readonly BytesReaderEventArgs m_bytesReaderEventArgs = new BytesReaderEventArgs();

    private readonly ReceivedDataEventArgs m_receivedDataEventArgs = new ReceivedDataEventArgs();

    private readonly SendingEventArgs m_sendingEventArgs = new SendingEventArgs();

    /// <summary>
    /// 断开连接。在客户端未设置连接状态时，不会触发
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
    /// 已经建立管道连接
    /// </summary>
    protected virtual async Task OnNamedPipeConnected(ConnectedEventArgs e)
    {
        await this.PluginManager.RaiseINamedPipeConnectedPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 准备连接的时候
    /// </summary>
    protected virtual async Task OnNamedPipeConnecting(ConnectingEventArgs e)
    {
        await this.PluginManager.RaiseINamedPipeConnectingPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    private async Task PrivateOnNamedPipeClosing(ClosingEventArgs e)
    {
        await this.OnNamedPipeClosing(e).ConfigureDefaultAwait();
    }

    private async Task PrivateOnNamedPipeConnecting(ConnectingEventArgs e)
    {
        await this.OnNamedPipeConnecting(e).ConfigureDefaultAwait();
        if (this.m_dataHandlingAdapter == null)
        {
            var adapter = this.Config.GetValue(TouchSocketConfigExtension.SingleStreamDataHandlingAdapterProperty)?.Invoke();
            if (adapter != null)
            {
                this.SetAdapter(adapter);
            }
        }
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
        }
    }

    #endregion 事件

    #region 属性

    /// <inheritdoc/>
    public CancellationToken ClosedToken => this.m_transport == null ? new CancellationToken(true) : this.m_transport.ClosedToken;

    /// <inheritdoc/>
    public CancellationToken ReceiveClosedToken => this.m_transport?.ReceiveClosedToken ?? default;

    /// <inheritdoc/>
    public SingleStreamDataHandlingAdapter DataHandlingAdapter => this.m_dataHandlingAdapter;

    /// <inheritdoc/>
    public bool IsClient => true;

    /// <inheritdoc/>
    public DateTimeOffset LastReceivedTime => this.m_transport?.ReceiveCounter.LastIncrement ?? default;

    /// <inheritdoc/>
    public DateTimeOffset LastSentTime => this.m_transport?.SendCounter.LastIncrement ?? default;

    /// <inheritdoc/>
    public virtual bool Online => this.m_online;

    /// <inheritdoc/>
    public Protocol Protocol { get; protected set; }

    /// <summary>
    /// 获取命名管道的底层传输层对象。
    /// </summary>
    protected ITransport Transport => this.m_transport;

    #endregion 属性

    #region 断开操作

    /// <inheritdoc/>
    public virtual async Task<Result> CloseAsync(string msg, CancellationToken cancellationToken = default)
    {
        NamedPipeTransport transport = null;
        Task runTask;

        await this.m_semaphoreForConnectAndClose.WaitAsync(cancellationToken).ConfigureDefaultAwait();
        try
        {
            if (!this.m_online)
            {
                runTask = this.m_runTask;
                if (runTask == null)
                {
                    return Result.Success;
                }
            }
            else if (Interlocked.CompareExchange(ref this.m_closeFlag, 1, 0) != 0)
            {
                runTask = this.m_runTask;
            }
            else
            {
                transport = this.m_transport;
                runTask = this.m_runTask;

                // 先占用关闭原因：若远端断开等已先记录了原因，本次关闭不再视为主动关闭，不触发 Closing，保证 Closing 与 Closed 的原因一致。
                if (transport == null || transport.TrySetClosedEventArgs(new ClosedEventArgs(msg)))
                {
                    await this.PrivateOnNamedPipeClosing(new ClosingEventArgs(msg)).ConfigureDefaultAwait();
                }
            }
        }
        catch (Exception ex)
        {
            return Result.FromException(ex);
        }
        finally
        {
            this.m_semaphoreForConnectAndClose.Release();
        }

        try
        {
            if (transport != null)
            {
                await transport.CloseAsync(msg, cancellationToken).ConfigureDefaultAwait();
            }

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
    protected override void SafetyDispose(bool disposing)
    {
        if (disposing)
        {
            _ = this.DisposeConnectionAsync();
        }
        else
        {
            base.SafetyDispose(false);
        }
    }

    private async Task DisposeConnectionAsync()
    {
        try
        {
            await this.CloseAsync(TouchSocket.Core.Strings.DisposeActivelyDisconnects).ConfigureDefaultAwait();
            var runTask = this.m_runTask;
            if (runTask != null)
            {
                // Dispose不等待此后台任务；即使从会话回调释放，也可以在回调退出后再清理配置。
                await runTask.ConfigureDefaultAwait();
            }
        }
        catch (Exception ex)
        {
            this.Logger?.LogDebug(ex, ex.Message);
        }
        finally
        {
            this.m_semaphoreForConnectAndClose.SafeDispose();
            base.SafetyDispose(true);
        }
    }

    #endregion 断开操作

    #region Connect

    /// <summary>
    /// 建立管道的连接。
    /// </summary>
    /// <param name="cancellationToken">可取消令箭</param>
    protected virtual async Task NamedPipeConnectAsync(CancellationToken cancellationToken)
    {
        this.ThrowIfDisposed();
        this.ThrowIfConfigIsNull();

        await this.m_semaphoreForConnectAndClose.WaitAsync(cancellationToken).ConfigureDefaultAwait();
        try
        {
            if (this.m_online)
            {
                return;
            }

            await this.WaitClearConnect().ConfigureDefaultAwait();

            var pipeName = this.Config.GetValue(NamedPipeConfigExtension.PipeNameProperty);
            ThrowHelper.ThrowIfNull(pipeName, nameof(pipeName));

            var serverName = this.Config.GetValue(NamedPipeConfigExtension.PipeServerNameProperty);
            NamedPipeClientStream namedPipe = null;
            NamedPipeTransport transport = null;

            try
            {
                namedPipe = CreatePipeClient(serverName, pipeName);
                await this.PrivateOnNamedPipeConnecting(new ConnectingEventArgs()).ConfigureDefaultAwait();

                await namedPipe.ConnectAsync(cancellationToken).ConfigureDefaultAwait();

                if (!namedPipe.IsConnected)
                {
                    ThrowHelper.ThrowException(TouchSocket.Core.Strings.UnknownError);
                }

                transport = new NamedPipeTransport(namedPipe, this.Config.GetValue(TouchSocketConfigExtension.TransportOptionProperty));
                this.m_transport = transport;
                this.m_online = true;
                // 启动新任务，处理连接后的操作
                Interlocked.Exchange(ref this.m_closeFlag, 0);
                this.m_runTask = this.RunSessionAsync(transport);
            }
            catch
            {
                transport.SafeDispose();
                if (transport == null)
                {
                    namedPipe.SafeDispose();
                }

                this.m_transport = default;
                this.m_online = false;
                throw;
            }
        }
        finally
        {
            this.m_semaphoreForConnectAndClose.Release();
        }
    }

    /// <summary>
    /// 兼容旧命名的连接入口，内部转发到 <see cref="NamedPipeConnectAsync(CancellationToken)"/>。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    // Compatibility entry point for the old connect method name.
    protected Task PipeConnectAsync(CancellationToken cancellationToken)
    {
        return this.NamedPipeConnectAsync(cancellationToken);
    }

    private async Task WaitClearConnect()
    {
        // 确保上次接收任务已经结束
        var runTask = this.m_runTask;
        if (runTask != null && !SessionRunContext.IsInSession(this))
        {
            await runTask.ConfigureDefaultAwait();
        }
    }

    #endregion Connect

    /// <summary>
    /// 处理已接收到的数据。
    /// <para>根据不同的数据处理适配器，会传递不同的数据</para>
    /// </summary>
    /// <returns>如果返回<see langword="true"/>则表示数据已被处理，且不会再向下传递。</returns>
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
        // 将发送任务委托给插件管理器，以便在所有相关的插件中引发命名管道发送事件
        return this.PluginManager.RaiseINamedPipeSendingPluginAsync(this.ServiceProvider, this, this.m_sendingEventArgs.Reset(memory));
    }

    /// <summary>
    /// 设置适配器
    /// </summary>
    /// <param name="adapter">要设置的适配器实例</param>
    protected void SetAdapter(SingleStreamDataHandlingAdapter adapter)
    {
        // 检查当前实例是否已被释放
        this.ThrowIfDisposed();

        if (adapter is null)
        {
            this.m_dataHandlingAdapter = null;//允许Null赋值
            return;
        }

        if (this.Config != null)
        {
            adapter.Config(this.Config);
        }

        adapter.OnLoaded(this);
        adapter.ReceivedAsyncCallBack = this.PrivateHandleReceivedData;
        this.m_dataHandlingAdapter = adapter;
    }

    private static NamedPipeClientStream CreatePipeClient(string serverName, string pipeName)
    {
        var pipeClient = new NamedPipeClientStream(serverName, pipeName, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.None);
        return pipeClient;
    }

#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    private async ValueTask PrivateHandleReceivedData(ReadOnlyMemory<byte> memory, IRequestInfo requestInfo)
    {
        await this.OnNamedPipeReceived(this.m_receivedDataEventArgs.Reset(memory, requestInfo)).ConfigureDefaultAwait();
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
