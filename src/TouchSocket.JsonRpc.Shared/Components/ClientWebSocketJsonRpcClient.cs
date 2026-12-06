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
using System.Buffers;
using System.Net.WebSockets;
using System.Text.Json;
using TouchSocket.Http.WebSockets;
using TouchSocket.Rpc;

namespace TouchSocket.JsonRpc;

/// <summary>
/// 基于WebSocket协议的JsonRpc客户端。
/// </summary>
public class ClientWebSocketJsonRpcClient : SetupClientWebSocket, IWebSocketJsonRpcClient
{
    private readonly JsonRpcActor m_jsonRpcActor;

    /// <summary>
    /// 初始化 <see cref="ClientWebSocketJsonRpcClient"/> 类的新实例。
    /// </summary>
    public ClientWebSocketJsonRpcClient()
    {
        this.m_jsonRpcActor = new JsonRpcActor()
        {
            SendAction = this.SendAction
        };
    }

    /// <summary>
    /// JsonRpc的调用键。
    /// </summary>
    public ActionMap ActionMap => this.m_jsonRpcActor.ActionMap;

    /// <inheritdoc/>
    public JsonSerializerOptions SerializerOptions { get => this.m_jsonRpcActor.SerializerOptions; set => this.m_jsonRpcActor.SerializerOptions = value; }

    #region JsonRpcActor

    private ValueTask SendAction(ReadOnlyMemory<byte> memory, CancellationToken cancellationToken)
    {
        return base.ProtectedSendAsync(memory, WebSocketMessageType.Text, true, cancellationToken);
    }

    #endregion JsonRpcActor

    /// <inheritdoc/>
    public Task<object> InvokeAsync(string invokeKey, Type returnType, InvokeOption invokeOption, params object[] parameters)
    {
        return this.m_jsonRpcActor.InvokeAsync(invokeKey, returnType, invokeOption, parameters);
    }

    /// <inheritdoc/>
    protected override void LoadConfig(TouchSocketConfig config)
    {
        base.LoadConfig(config);

        this.m_jsonRpcActor.Logger = this.Logger;
        this.m_jsonRpcActor.ServiceProvider = this.ServiceProvider;
        var rpcServerProvider = this.ServiceProvider.GetService<IRpcServerProvider>();
        if (rpcServerProvider is not null)
        {
            this.m_jsonRpcActor.SetRpcServerProvider(rpcServerProvider);
        }

        var jsonRpcOption = config.GetValue(JsonRpcConfigExtension.JsonRpcOptionProperty) ?? new JsonRpcOption();

        this.m_jsonRpcActor.SerializerOptions = jsonRpcOption.SerializerOptions;
    }

    /// <inheritdoc/>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    protected override async ValueTask OnWebSocketReceived(WebSocketMessageType messageType, ReadOnlySequence<byte> sequence)
    {
        if (messageType == WebSocketMessageType.Text)
        {
            using (var buffer = new ContiguousMemoryBuffer(sequence))
            {
                var jsonMemory = buffer.Memory;

                if (jsonMemory.IsEmpty)
                {
                    return;
                }

                var callContext = new WebSocketJsonRpcCallContext(this, this.ClosedToken);
                await this.m_jsonRpcActor.InputReceiveAsync(jsonMemory, callContext).ConfigureDefaultAwait();
            }
        }
    }

    /// <inheritdoc/>
    protected override void SafetyDispose(bool disposing)
    {
        if (disposing)
        {
            this.m_jsonRpcActor.SafeDispose();
        }
        base.SafetyDispose(disposing);
    }

    /// <inheritdoc/>
    public Task ConnectAsync(CancellationToken cancellationToken)
    {
        return base.WebSocketConnectAsync(cancellationToken);
    }
}