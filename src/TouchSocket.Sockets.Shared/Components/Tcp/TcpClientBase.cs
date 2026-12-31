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

using System.Net;
using System.Net.Sockets;

namespace TouchSocket.Sockets;

/// <summary>
/// TcpClientBase 抽象基类，封装了TCP客户端的核心功能，包括连接、断开、数据收发、适配器设置、事件触发等。
/// 该类实现了 ITcpSession 接口，并继承自 SetupConfigObject。
/// </summary>
public abstract partial class TcpClientBase : SetupConfigObject, ITcpSession, IReceiveClosed
{
    /// <summary>
    /// 构造函数用于初始化TcpClientBase类的实例。
    /// </summary>
    public TcpClientBase()
    {
        // 设置协议为TCP
        this.Protocol = Protocol.Tcp;
    }

    #region 变量

    private readonly SemaphoreSlim m_semaphoreForConnectAndClose = new SemaphoreSlim(1, 1);
    private int m_closeFlag;
    private volatile SingleStreamDataHandlingAdapter m_dataHandlingAdapter;
    private EndPoint m_localEndPoint;
    private volatile bool m_online;
    private EndPoint m_remoteEndPoint;
    private Task m_runTask;
    private InternalTcpTransport m_transport;

    #endregion 变量

    #region 事件

    private readonly BytesReaderEventArgs m_bytesReaderEventArgs = new BytesReaderEventArgs();

    private readonly ReceivedDataEventArgs m_receivedDataEventArgs = new ReceivedDataEventArgs();

    private readonly SendingEventArgs m_sendingEventArgs = new SendingEventArgs();

    /// <summary>
    /// 在连接断开时触发。
    /// <para>
    /// 如果重写此方法，则不会触发<see cref="ITcpClosedPlugin"/>插件。
    /// </para>
    /// </summary>
    /// <param name="e">包含断开连接相关信息的事件参数</param>
    protected virtual async Task OnTcpClosed(ClosedEventArgs e)
    {
        // 调用插件管理器，触发所有ITcpClosedPlugin类型的插件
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
    /// 建立Tcp连接时触发。
    /// <para>
    /// 覆盖父类方法，将不会触发<see cref="ITcpConnectedPlugin"/>插件。
    /// </para>
    /// </summary>
    /// <param name="e">连接事件参数</param>
    protected virtual async Task OnTcpConnected(ConnectedEventArgs e)
    {
        // 调用插件管理器，异步触发所有ITcpConnectedPlugin类型的插件
        await this.PluginManager.RaiseITcpConnectedPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 准备连接的时候，此时已初始化Socket，但是并未建立Tcp连接。
    /// <para>
    /// 覆盖父类方法，将不会触发<see cref="ITcpConnectingPlugin"/>插件。
    /// </para>
    /// </summary>
    /// <param name="e">连接事件参数</param>
    protected virtual async Task OnTcpConnecting(ConnectingEventArgs e)
    {
        // 调用插件管理器，触发ITcpConnectingPlugin类型的插件进行相应操作
        await this.PluginManager.RaiseITcpConnectingPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    private Task PrivateOnTcpClosing(ClosingEventArgs e)
    {
        return this.OnTcpClosing(e);
    }

    /// <summary>执行原生 Connecting 通知，并安装配置的接收适配器。</summary>
    protected async Task PrepareTcpConnectingAsync(ConnectingEventArgs e)
    {
        await this.OnTcpConnecting(e).ConfigureDefaultAwait();
        if (this.m_dataHandlingAdapter == null)
        {
            var adapter = this.Config.GetValue(TouchSocketConfigExtension.SingleStreamDataHandlingAdapterProperty)?.Invoke();
            if (adapter != null)
            {
                this.SetAdapter(adapter);
            }
        }
    }

    /// <summary>复用原生连接通知、接收解析与关闭收束，传输的建立和 TLS 由派生类完成。</summary>
    protected void StartSession(ITransport transport)
    {
        this.ThrowIfDisposed();
        this.m_online = true;
        Interlocked.Exchange(ref this.m_closeFlag, 0);
        this.m_runTask = this.RunSessionAsync(transport);
    }

    private async Task RunSessionAsync(ITransport transport)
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

            // 后台收发完全退出后才允许复用 TcpCore。
            await transport.CloseAsync(transport.ClosedEventArgs.Message).ConfigureDefaultAwait();
            if (transport is IDisposableObject disposableObject)
            {
                disposableObject.SafeDispose();
            }
            else if (transport is IDisposable disposable)
            {
                disposable.Dispose();
            }

            this.m_online = false;
            var adapter = this.m_dataHandlingAdapter;
            this.m_dataHandlingAdapter = default;
            adapter.SafeDispose();

            await this.OnTcpClosed(transport.ClosedEventArgs).SafeWaitAsync().ConfigureDefaultAwait();
        }
    }

    #endregion 事件

    #region 属性

    /// <inheritdoc/>
    public CancellationToken ReceiveClosedToken => (this.Transport as IReceiveClosed)?.ReceiveClosedToken ?? default;

    /// <inheritdoc/>
    public CancellationToken ClosedToken => this.Transport?.ClosedToken ?? new CancellationToken(true);

    /// <inheritdoc/>
    public SingleStreamDataHandlingAdapter DataHandlingAdapter => this.m_dataHandlingAdapter;

    /// <inheritdoc/>
    public string IP => this.RemoteEndPoint.GetIP();

    /// <inheritdoc/>
    public bool IsClient => true;

    /// <inheritdoc/>
    public virtual DateTimeOffset LastReceivedTime => this.m_transport == null ? default : this.m_transport.LastReceivedTime;

    /// <inheritdoc/>
    public virtual DateTimeOffset LastSentTime => this.m_transport == null ? default : this.m_transport.LastSentTime;

    /// <inheritdoc/>
    public virtual EndPoint LocalEndPoint => this.m_localEndPoint;

    /// <inheritdoc/>
    public virtual bool Online => this.m_online;

    /// <inheritdoc/>
    public int Port => this.RemoteEndPoint.GetPort();

    /// <inheritdoc/>
    public Protocol Protocol { get; protected set; }

    /// <inheritdoc/>
    public virtual EndPoint RemoteEndPoint => this.m_remoteEndPoint;

    /// <summary>
    /// 远程IPHost
    /// </summary>
    public IPHost RemoteIPHost => this.Config.GetValue(TouchSocketConfigExtension.RemoteIPHostProperty);

    /// <inheritdoc/>
    public virtual bool UseSsl => this.m_transport != null && this.m_transport.UseSsl;

    /// <summary>当前连接通过 ALPN 协商的应用协议，未协商时返回 null。</summary>
    public string NegotiatedApplicationProtocol => this.m_transport?.NegotiatedApplicationProtocol;

    /// <summary>当前连接的自定义 TLS 引擎是否确认恢复了会话。</summary>
    public bool IsSessionResumed => this.m_transport?.IsSessionResumed == true;

    /// <summary>当前连接的 TLS 1.3 早期数据协商结果。</summary>
    public TlsEarlyDataStatus EarlyDataStatus => this.m_transport?.EarlyDataStatus ?? TlsEarlyDataStatus.NotSent;

    /// <summary>
    /// 获取当前TCP传输层对象。
    /// </summary>
    protected virtual ITransport Transport => this.m_transport;

    #endregion 属性

    #region 断开操作

    /// <inheritdoc/>
    public virtual async Task<Result> CloseAsync(string msg, CancellationToken cancellationToken = default)
    {
        ITransport transport = null;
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
                transport = this.Transport;
                runTask = this.m_runTask;

                // 先占用关闭原因：若远端断开等已先记录了原因，本次关闭不再视为主动关闭，不触发 Closing，保证 Closing 与 Closed 的原因一致。
                var notifyClosing = transport?.ClosedToken.IsCancellationRequested != true;
                if (transport is InternalTcpTransport tcpTransport)
                {
                    var closed = new ClosedEventArgs(msg);
                    notifyClosing = tcpTransport.TrySetClosedEventArgs(closed);
                }
                if (notifyClosing)
                {
                    await this.PrivateOnTcpClosing(new ClosingEventArgs(msg)).ConfigureDefaultAwait();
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

    /// <summary>为本次 TLS 握手创建独立引擎。默认返回 null，使用系统 SSL 实现。引擎由连接释放。</summary>
    protected virtual ITlsEngine CreateTlsEngine(ClientSslOption sslOption) => null;

    /// <summary>
    /// 异步进行 SSL/TLS 认证。
    /// </summary>
    /// <param name="sslOption">SSL 客户端配置选项。</param>
    protected Task AuthenticateAsync(ClientSslOption sslOption)
    {
        return this.m_transport.AuthenticateAsync(sslOption, option => this.CreateTlsEngine(option.ForConnection(this.RemoteIPHost?.Port ?? 0)));
    }

    /// <summary>
    /// 当收到适配器处理的数据时。
    /// </summary>
    /// <param name="e">包含接收到的数据事件的相关信息。</param>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    protected virtual async ValueTask OnTcpReceived(ReceivedDataEventArgs e)
    {
        await this.PluginManager.RaiseITcpReceivedPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 当收到原始数据时，触发相关插件进行处理。
    /// </summary>
    /// <param name="reader">包含收到的原始数据的字节块。</param>
    /// <returns>
    /// 如果返回<see langword="true"/>，则表示数据已被处理，且不会再向下传递。
    /// </returns>
    protected virtual ValueTask<bool> OnTcpReceiving(IBytesReader reader)
    {
        return this.PluginManager.RaiseITcpReceivingPluginAsync(this.ServiceProvider, this, this.m_bytesReaderEventArgs.Reset(reader));
    }

    /// <summary>
    /// 当即将发送时，如果覆盖父类方法，则不会触发插件。
    /// </summary>
    /// <param name="memory">待发送的数据，以只读内存形式提供。</param>
    /// <returns>返回值意义：表示是否继续发送数据的指示，true为继续，false为取消发送。</returns>
    protected virtual ValueTask<bool> OnTcpSending(ReadOnlyMemory<byte> memory)
    {
        return this.PluginManager.RaiseITcpSendingPluginAsync(this.ServiceProvider, this, this.m_sendingEventArgs.Reset(memory));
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

    /// <summary>
    /// 设置适配器。
    /// </summary>
    /// <param name="adapter">要设置的适配器实例。</param>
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

#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    private async ValueTask PrivateHandleReceivedData(ReadOnlyMemory<byte> memory, IRequestInfo requestInfo)
    {
        await this.OnTcpReceived(this.m_receivedDataEventArgs.Reset(memory, requestInfo)).ConfigureDefaultAwait();
    }

    private void SetEndPoints(Socket socket)
    {
        if (socket == null)
        {
            this.m_remoteEndPoint = default;
            this.m_localEndPoint = default;
            return;
        }
        this.m_remoteEndPoint = socket.RemoteEndPoint;
        this.m_localEndPoint = socket.LocalEndPoint;
    }

    private ClientSslOption m_defaultTls;

    private ClientSslOption ResolveClientSslOption(IPHost iPHost)
    {
        if (!this.Config.TryGetValue(TouchSocketConfigExtension.ClientSslOptionProperty, out var sslOption))
        {
            if (!iPHost.IsSsl)
            {
                return null;
            }

            if (this.m_defaultTls?.TargetHost != iPHost.Host)
                this.m_defaultTls = new ClientSslOption { TargetHost = iPHost.Host };
            sslOption = this.m_defaultTls;
        }

        sslOption.TargetHost ??= iPHost.Host;
        return sslOption;
    }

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
