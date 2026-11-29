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
using System.Runtime.CompilerServices;
using System.Security.Principal;

namespace TouchSocket.NamedPipe;

/// <summary>
/// 命名管道客户端客户端基类
/// </summary>
[CodeInject.RegionInject(FileName = "TcpClientBase.cs", RegionName = "ReceiveLoopAsync", Placeholders = new[] { "OnTcpReceiving", "OnNamedPipeReceiving" })]
[CodeInject.RegionInject(FileName = "TcpClientBase.cs", RegionName = "内置常规数据发送", Placeholders = new[] { "OnTcpSending", "OnNamedPipeSending" })]
public abstract partial class NamedPipeClientBase : SetupConfigObject, INamedPipeSession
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
    protected virtual async Task OnNamedPipeReceived(ReceivedDataEventArgs e)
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
        return this.PluginManager.RaiseINamedPipeReceivingPluginAsync(this.ServiceProvider, this, m_bytesReaderEventArgs.Reset(reader));
    }

    /// <summary>
    /// 触发命名管道发送事件的异步方法。
    /// </summary>
    /// <param name="memory">待发送的字节内存。</param>
    /// <returns>一个等待任务，结果指示发送操作是否成功。</returns>
    protected virtual ValueTask<bool> OnNamedPipeSending(ReadOnlyMemory<byte> memory)
    {
        // 将发送任务委托给插件管理器，以便在所有相关的插件中引发命名管道发送事件
        return this.PluginManager.RaiseINamedPipeSendingPluginAsync(this.ServiceProvider, this, m_sendingEventArgs.Reset(memory));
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

    private async Task PrivateHandleReceivedData(ReadOnlyMemory<byte> memory, IRequestInfo requestInfo)
    {
        await this.OnNamedPipeReceived(m_receivedDataEventArgs.Reset(memory, requestInfo)).ConfigureDefaultAwait();
    }
}
