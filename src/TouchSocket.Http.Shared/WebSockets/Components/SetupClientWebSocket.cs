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

using System.Buffers;
using System.Net.WebSockets;
using TouchSocket.Sockets;

namespace TouchSocket.Http.WebSockets;

/// <summary>
/// 表示一个WebSocket客户端的设置配置对象。
/// </summary>
public abstract class SetupClientWebSocket : SetupConfigObject, IClosableClient, IOnlineClient, IDependencyClient
{
    /// <summary>
    /// 初始化 <see cref="SetupClientWebSocket"/> 类的新实例。
    /// </summary>
    public SetupClientWebSocket()
    {
        this.m_receiveCounter = new ValueCounter(TimeSpan.FromSeconds(1), this.OnReceivePeriod);
        this.m_sendCounter = new ValueCounter(TimeSpan.FromSeconds(1), this.OnSendPeriod);
    }

    #region 字段

    private static readonly AsyncLocal<SetupClientWebSocket> s_sessionOwner = new();
    private readonly SemaphoreSlim m_semaphoreForConnect = new SemaphoreSlim(1, 1);
    private readonly SemaphoreSlim m_semaphoreForSend = new SemaphoreSlim(1, 1);
    private ClientWebSocket m_client;
    private Task m_runTask;
    private bool m_online;
    private ValueCounter m_receiveCounter;
    private ValueCounter m_sendCounter;
    private CancellationTokenSource m_tokenSourceForOnline;
    private ClosedEventArgs m_closedEventArgs;
    #endregion 字段

    #region 连接

    /// <summary>
    /// 异步连接 WebSocket。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <param name="option">WebSocket 客户端选项配置委托。</param>
    protected async Task WebSocketConnectAsync(CancellationToken cancellationToken, Action<ClientWebSocketOptions> option = null)
    {
        this.ThrowIfDisposed();
        await this.m_semaphoreForConnect.WaitAsync(cancellationToken).ConfigureDefaultAwait();
        try
        {
            if (this.m_online)
            {
                return;
            }

            if (this.m_client == null || this.m_client.State != WebSocketState.Open)
            {
                this.m_client.SafeDispose();
                this.m_client = new ClientWebSocket();

                try
                {
                    var wsOption = this.Config.GetValue(WebSocketConfigExtension.WebSocketOptionProperty);
                    var clientSslOption = this.Config.ClientSslOption;
                    var proxy = this.Config.Proxy;

                    if (wsOption != null && wsOption.KeepAliveInterval > TimeSpan.Zero)
                    {
                        this.m_client.Options.KeepAliveInterval = wsOption.KeepAliveInterval;
                    }

                    if (proxy != null)
                    {
                        this.m_client.Options.Proxy = proxy;
                    }

                    if (clientSslOption != null)
                    {
                        if (clientSslOption.ClientCertificates != null && clientSslOption.ClientCertificates.Count > 0)
                        {
                            this.m_client.Options.ClientCertificates = clientSslOption.ClientCertificates;
                        }

#if NET6_0_OR_GREATER || NETSTANDARD2_1_OR_GREATER
                        if (clientSslOption.CertificateValidationCallback != null)
                        {
                            this.m_client.Options.RemoteCertificateValidationCallback = clientSslOption.CertificateValidationCallback;
                        }
#endif
                    }

                    option?.Invoke(this.m_client.Options);

                    await this.m_client.ConnectAsync(this.RemoteIPHost, cancellationToken).ConfigureDefaultAwait();

                    this.m_closedEventArgs = null;
                    this.m_tokenSourceForOnline = new CancellationTokenSource();

                    this.m_online = true;
                    this.m_runTask = EasyTask.SafeRun(this.PrivateOnConnected, this.m_tokenSourceForOnline.Token);
                }
                catch
                {
                    this.m_client.SafeDispose();
                    this.m_client = null;
                    throw;
                }
            }
        }
        finally
        {
            this.m_semaphoreForConnect.Release();
        }
    }

    private async Task PrivateOnConnected(CancellationToken cancellationToken)
    {
        s_sessionOwner.Value = this;
        var receiveTask = EasyTask.SafeRun(this.ReceiveLoopAsync, cancellationToken);

        await receiveTask.ConfigureDefaultAwait();
        this.m_online = false;
        await this.OnWebSocketClosed(this.m_closedEventArgs).ConfigureDefaultAwait();
    }

    #endregion 连接

    /// <inheritdoc/>
    public DateTimeOffset LastReceivedTime => this.m_receiveCounter.LastIncrement;

    /// <inheritdoc/>
    public DateTimeOffset LastSentTime => this.m_sendCounter.LastIncrement;

    /// <inheritdoc/>
    public Protocol Protocol { get; set; } = Protocol.WebSocket;

    /// <inheritdoc/>
    public IPHost RemoteIPHost => this.Config.GetValue(TouchSocketConfigExtension.RemoteIPHostProperty);

    /// <summary>
    /// 通讯实际客户端
    /// </summary>
    protected ClientWebSocket ClientWebSocket => this.m_client;

    /// <inheritdoc/>
    public virtual bool Online => this.m_client != null && this.m_client.State == WebSocketState.Open && this.m_client.CloseStatus == null && this.m_online;

    /// <inheritdoc/>
    public CancellationToken ClosedToken => this.m_tokenSourceForOnline.GetTokenOrCanceled();

    /// <inheritdoc/>
    public bool IsClient => true;

    /// <inheritdoc/>
    public virtual Task<Result> CloseAsync(string msg, CancellationToken cancellationToken = default)
    {
        return this.WebSocketCloseAsync(msg, true, cancellationToken);
    }

    /// <summary>
    /// 关闭当前WebSocket传输，可在握手失败时仅关闭传输而不等待用户回调。
    /// </summary>
    /// <param name="msg">关闭原因。</param>
    /// <param name="waitForClosed">是否等待关闭回调完成。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    protected async Task<Result> WebSocketCloseAsync(string msg, bool waitForClosed, CancellationToken cancellationToken)
    {
        // 回调可能重连，因此关闭和等待必须始终针对调用时的连接。
        var client = this.m_client;
        var runTask = this.m_runTask;
        var tokenSource = this.m_tokenSourceForOnline;
        try
        {
            var result = Result.Success;
            if (this.m_online && client != null)
            {
                Interlocked.CompareExchange(ref this.m_closedEventArgs, new ClosedEventArgs(msg), null);
                result = await client.SafeCloseClientAsync(msg, cancellationToken).ConfigureDefaultAwait();
                tokenSource.SafeCancel();
                if (ReferenceEquals(this.m_tokenSourceForOnline, tokenSource))
                {
                    this.m_tokenSourceForOnline = null;
                }
                tokenSource.SafeDispose();
            }
            if (waitForClosed && runTask != null && !ReferenceEquals(s_sessionOwner.Value, this))
            {
                await runTask.WithCancellation(cancellationToken).ConfigureDefaultAwait();
            }
            return result;
        }
        catch (Exception ex)
        {
            client?.Abort();
            tokenSource.SafeCancel();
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
            if (this.m_runTask != null)
            {
                await this.m_runTask.ConfigureDefaultAwait();
            }
        }
        catch (Exception ex)
        {
            this.Logger?.LogDebug(ex, ex.Message);
        }
        finally
        {
            this.m_client.SafeDispose();
            this.m_semaphoreForConnect.SafeDispose();
            base.SafetyDispose(true);
        }
    }

    /// <summary>
    /// 已断开连接。
    /// </summary>
    protected virtual Task OnWebSocketClosed(ClosedEventArgs e)
    {
        return EasyTask.CompletedTask;
    }

    /// <summary>
    /// 当收到 WebSocket 消息时调用。
    /// </summary>
    /// <param name="messageType">WebSocket 消息类型。</param>
    /// <param name="sequence">消息数据序列。</param>
    protected abstract ValueTask OnWebSocketReceived(WebSocketMessageType messageType, ReadOnlySequence<byte> sequence);

    /// <summary>
    /// 发送数据
    /// </summary>
    /// <param name="memory">数据</param>    /// <param name="messageType">消息类型。</param>
    /// <param name="endOfMessage">是否是消息的最后一帧。</param>    /// <param name="cancellationToken">可取消令箭</param>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    protected async ValueTask ProtectedSendAsync(ReadOnlyMemory<byte> memory, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken)
    {
        await this.m_semaphoreForSend.WaitAsync(cancellationToken).ConfigureDefaultAwait();
        try
        {
#if NET6_0_OR_GREATER || NETSTANDARD2_1_OR_GREATER
            await this.m_client.SendAsync(memory, messageType, endOfMessage, cancellationToken).ConfigureDefaultAwait();
#else
            var array = memory.GetArray();
            await this.m_client.SendAsync(array, messageType, endOfMessage, cancellationToken).ConfigureDefaultAwait();
#endif

            this.m_sendCounter.Increment(memory.Length);
        }
        finally
        {
            this.m_semaphoreForSend.Release();
        }
    }

    private async Task ReceiveLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var writer = new SegmentedBytesWriter(1024);
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    var client = this.m_client;

                    if (client == null || client.State != WebSocketState.Open)
                    {
                        break;
                    }
                    var segment = writer.GetMemory(1024);
#if NET6_0_OR_GREATER
                    var result = await client.ReceiveAsync(segment, cancellationToken).ConfigureDefaultAwait();
#else
                    var result = await client.ReceiveAsync(segment.GetArray(), cancellationToken).ConfigureDefaultAwait();
#endif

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
                        await this.OnWebSocketReceived(result.MessageType, writer.Sequence).ConfigureDefaultAwait();
                        writer.Clear();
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

    private void OnReceivePeriod(long value)
    {
        //this.m_receiveBufferSize = TouchSocketCoreUtility.HitBufferLength(value);
    }

    private void OnSendPeriod(long value)
    {
        //this.m_sendBufferSize = TouchSocketCoreUtility.HitBufferLength(value);
    }
}
