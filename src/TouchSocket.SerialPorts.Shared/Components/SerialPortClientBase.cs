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

using System.IO.Ports;

using TouchSocket.Sockets;

namespace TouchSocket.SerialPorts;

/// <summary>
/// 串口客户端基类
/// </summary>
public abstract partial class SerialPortClientBase : SetupConfigObject, ISerialPortSession
{
    /// <summary>
    /// 串口客户端基类
    /// </summary>
    public SerialPortClientBase()
    {
        this.Protocol = SerialPortUtility.SerialPort;
    }

    #region 变量

    private readonly SemaphoreSlim m_semaphoreForConnectAndClose = new SemaphoreSlim(1, 1);
    private int m_closeFlag;
    private volatile SingleStreamDataHandlingAdapter m_dataHandlingAdapter;
    private volatile bool m_online;
    private Task m_runTask;
    private SerialPortTransport m_transport;

    #endregion 变量

    #region 事件

    private readonly BytesReaderEventArgs m_bytesReaderEventArgs = new BytesReaderEventArgs();
    private readonly ReceivedDataEventArgs m_receivedDataEventArgs = new ReceivedDataEventArgs();
    private readonly SendingEventArgs m_sendingEventArgs = new SendingEventArgs();

    /// <summary>
    /// 断开连接。在客户端未设置连接状态时，不会触发
    /// </summary>
    protected virtual async Task OnSerialClosed(ClosedEventArgs e)
    {
        await this.PluginManager.RaiseISerialClosedPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 即将断开连接(仅主动断开时有效)。
    /// </summary>
    protected virtual async Task OnSerialClosing(ClosingEventArgs e)
    {
        await this.PluginManager.RaiseISerialClosingPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 已经建立连接
    /// </summary>
    protected virtual async Task OnSerialConnected(ConnectedEventArgs e)
    {
        await this.PluginManager.RaiseISerialConnectedPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 准备连接的时候，此时并未建立连接
    /// </summary>
    protected virtual async Task OnSerialConnecting(ConnectingEventArgs e)
    {
        await this.PluginManager.RaiseISerialConnectingPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 当收到适配器处理的数据时。
    /// </summary>
    /// <returns>如果返回<see langword="true"/>则表示数据已被处理，且不会再向下传递。</returns>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    protected virtual async ValueTask OnSerialReceived(ReceivedDataEventArgs e)
    {
        await this.PluginManager.RaiseISerialReceivedPluginAsync(this.ServiceProvider, this, e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 当收到原始数据时
    /// </summary>
    /// <param name="byteBlock">包含接收数据的字节块</param>
    /// <returns>
    /// 如果返回<see langword="true"/>则表示数据已被处理，且不会再向下传递。
    /// 返回<see langword="false"/>则表示数据未被处理，可能会继续向下传递。
    /// </returns>
    protected virtual ValueTask<bool> OnSerialReceiving(IBytesReader byteBlock)
    {
        // 将原始数据传递给所有相关的预处理插件，以进行初步的数据处理
        return this.PluginManager.RaiseISerialReceivingPluginAsync(this.ServiceProvider, this, this.m_bytesReaderEventArgs.Reset(byteBlock));
    }

    /// <summary>
    /// 在序列化发送前调用的虚拟方法。
    /// </summary>
    /// <param name="memory">待发送的字节序列。</param>
    /// <returns>一个表示操作结果的<see cref="ValueTask{T}"/>，始终返回 true。</returns>
    /// <remarks>
    /// 此方法的存在是为了提供一个扩展点，允许在序列化数据发送之前进行自定义处理。
    /// 默认实现直接返回 true，表示默认情况下允许序列化发送继续进行。
    /// </remarks>
    protected virtual ValueTask<bool> OnSerialSending(ReadOnlyMemory<byte> memory)
    {
        return this.PluginManager.RaiseISerialSendingPluginAsync(this.ServiceProvider, this, this.m_sendingEventArgs.Reset(memory));
    }

    private Task PrivateOnClosing(ClosingEventArgs e)
    {
        return this.OnSerialClosing(e);
    }

    private async Task PrivateOnSerialConnecting(ConnectingEventArgs e)
    {
        await this.OnSerialConnecting(e).ConfigureDefaultAwait();
        if (this.m_dataHandlingAdapter == null)
        {
            var adapter = this.Config.GetValue(TouchSocketConfigExtension.SingleStreamDataHandlingAdapterProperty)?.Invoke();
            if (adapter != null)
            {
                this.SetAdapter(adapter);
            }
        }
    }

    private async Task RunSessionAsync(SerialPortTransport transport)
    {
        // 标记当前异步流程属于本会话，回调中调用关闭或重连时不再等待会话任务自身，避免死锁。
        SessionRunContext.Enter(this);

        try
        {
            await this.OnSerialConnected(new ConnectedEventArgs()).SafeWaitAsync().ConfigureDefaultAwait();
            await this.ReceiveLoopAsync(transport).ConfigureDefaultAwait();
        }
        catch (Exception ex)
        {
            this.Logger?.LogDebug(ex, ex.Message);
        }
        finally
        {
            await transport.CloseAsync(transport.ClosedEventArgs.Message).ConfigureDefaultAwait();
            transport.SafeDispose();

            this.m_online = false;
            var adapter = this.m_dataHandlingAdapter;
            this.m_dataHandlingAdapter = default;
            adapter.SafeDispose();

            await this.OnSerialClosed(transport.ClosedEventArgs).SafeWaitAsync().ConfigureDefaultAwait();
        }
    }

    #endregion 事件

    #region 属性

    /// <inheritdoc/>
    public CancellationToken ClosedToken => this.m_transport == null ? new CancellationToken(true) : this.m_transport.ClosedToken;

    /// <inheritdoc/>
    public bool IsClient => true;

    /// <inheritdoc/>
    public DateTimeOffset LastReceivedTime => this.m_transport?.ReceiveCounter.LastIncrement ?? default;

    /// <inheritdoc/>
    public DateTimeOffset LastSentTime => this.m_transport?.SendCounter.LastIncrement ?? default;

    /// <inheritdoc/>
    public bool Online => this.m_online && this.m_transport != null && this.m_transport.IsOpen;

    /// <inheritdoc/>
    public Protocol Protocol { get; protected set; }

    /// <inheritdoc/>
    protected SingleStreamDataHandlingAdapter ProtectedDataHandlingAdapter => this.m_dataHandlingAdapter;

    /// <summary>
    /// 获取底层传输层对象。
    /// </summary>
    protected ITransport Transport => this.m_transport;

    /// <summary>
    /// <see cref="SerialPortTransport"/>的<see cref="SerialPortTransport.SerialCore"/>属性的快捷访问器。
    /// </summary>
    /// https://gitee.com/RRQM_Home/TouchSocket/issues/IJM3F7
    protected SerialPort SerialPort => this.m_transport?.SerialCore?.SerialPort;
    #endregion 属性

    #region 断开操作

    /// <inheritdoc/>
    public virtual async Task<Result> CloseAsync(string msg, CancellationToken cancellationToken = default)
    {
        SerialPortTransport transport;
        Task runTask;

        await this.m_semaphoreForConnectAndClose.WaitAsync(cancellationToken).ConfigureDefaultAwait();
        try
        {
            runTask = this.m_runTask;
            // Closed 回调执行期间已离线，但同一会话的关闭调用仍需共享底层结果。
            if (!this.m_online && (runTask == null || runTask.IsCompleted))
            {
                return Result.Success;
            }

            transport = this.m_transport;
            if (this.m_online && Interlocked.CompareExchange(ref this.m_closeFlag, 1, 0) == 0)
            {
                // 先占用关闭原因：若远端断开等已先记录了原因，本次关闭不再视为主动关闭，不触发 Closing，保证 Closing 与 Closed 的原因一致。
                if (transport == null || transport.TrySetClosedEventArgs(new ClosedEventArgs(msg)))
                {
                    await this.PrivateOnClosing(new ClosingEventArgs(msg)).ConfigureDefaultAwait();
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
            var result = Result.Success;
            if (transport != null)
            {
                result = await transport.CloseAsync(msg, cancellationToken).ConfigureDefaultAwait();
            }

            if (runTask != null && !SessionRunContext.IsInSession(this))
            {
                await runTask.WithCancellation(cancellationToken).ConfigureDefaultAwait();
            }

            return result;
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
            _ = EasyTask.SafeRun(async () =>
            {
                await this.CloseAsync(TouchSocket.Core.Strings.DisposeActivelyDisconnects).ConfigureDefaultAwait();
                this.m_semaphoreForConnectAndClose.SafeDispose();
            });
        }
        base.SafetyDispose(disposing);
    }

    #endregion 断开操作

    #region Connect

    /// <summary>
    /// 异步连接到串口设备。
    /// </summary>
    /// <param name="cancellationToken">用于取消操作的 <see cref="CancellationToken"/>。</param>
    /// <returns>表示异步操作的任务。</returns>
    protected async Task SerialPortConnectAsync(CancellationToken cancellationToken)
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

            // 确保上次接收任务已经结束
            var runTask = this.m_runTask;
            if (runTask != null && !SessionRunContext.IsInSession(this))
            {
                await runTask.WithCancellation(cancellationToken).ConfigureDefaultAwait();
            }

            var serialPortOption = this.Config.GetValue(SerialPortConfigExtension.SerialPortOptionProperty);
            ThrowHelper.ThrowIfNull(serialPortOption, nameof(serialPortOption));

            SerialCore serialPort = null;
            SerialPortTransport transport = null;

            try
            {
                serialPort = this.CreateSerialCore(serialPortOption);
                await this.PrivateOnSerialConnecting(new ConnectingEventArgs()).ConfigureDefaultAwait();

                transport = new SerialPortTransport(serialPort, this.Config.GetValue(TouchSocketConfigExtension.TransportOptionProperty));
                this.m_transport = transport;
                this.m_online = true;
                Interlocked.Exchange(ref this.m_closeFlag, 0);
                this.m_runTask = this.RunSessionAsync(transport);
            }
            catch
            {
                transport.SafeDispose();
                if (transport == null)
                {
                    serialPort.SafeDispose();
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

    #endregion Connect

    /// <summary>
    /// 设置数据处理适配器。
    /// </summary>
    /// <param name="adapter">要设置的适配器实例。</param>
    /// <exception cref="ArgumentNullException">如果提供的适配器实例为<see langword="null"/>，则抛出此异常。</exception>
    protected void SetAdapter(SingleStreamDataHandlingAdapter adapter)
    {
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

    internal virtual SerialCore CreateSerialCore(SerialPortOption option)
    {
        var serialPort = new SerialPort(option.PortName, option.BaudRate, option.Parity, option.DataBits, option.StopBits)
        {
            Handshake = option.Handshake,
            RtsEnable = option.RtsEnable,
            DtrEnable = option.DtrEnable,

            //pr:https://github.com/RRQM/TouchSocket/pull/123
            ReadBufferSize = option.ReadBufferSize,
            WriteBufferSize = option.WriteBufferSize
        };

        serialPort.Open();

        if (!serialPort.IsOpen)
        {
            ThrowHelper.ThrowException(TouchSocket.Core.Strings.UnknownError);
        }
        return new SerialCore(serialPort, option.StreamAsync);
    }

#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    private async ValueTask PrivateHandleReceivedData(ReadOnlyMemory<byte> memory, IRequestInfo requestInfo)
    {
        await this.OnSerialReceived(this.m_receivedDataEventArgs.Reset(memory, requestInfo)).ConfigureDefaultAwait();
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
                    if (!await this.OnSerialReceiving(reader).ConfigureDefaultAwait())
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
            await this.OnSerialSending(memory).ConfigureDefaultAwait();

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
                    await this.OnSerialSending(memory).ConfigureDefaultAwait();
                    writer.Write(memory.Span);
                }

                await writer.FlushAsync(cancellationToken).ConfigureDefaultAwait();
            }
            else
            {
                foreach (var memory in sequence)
                {
                    await this.OnSerialSending(memory).ConfigureDefaultAwait();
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
