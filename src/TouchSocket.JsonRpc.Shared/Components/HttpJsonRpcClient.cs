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

using System.Text.Json;
using TouchSocket.Http;
using TouchSocket.Rpc;

namespace TouchSocket.JsonRpc;

/// <summary>
/// 表示一个HTTP JSON-RPC客户端。
/// </summary>
public class HttpJsonRpcClient : HttpClientBase, IHttpJsonRpcClient
{
    private readonly JsonRpcActor m_jsonRpcActor;

    private readonly SemaphoreSlim m_semaphoreSlim = new SemaphoreSlim(1, 1);

    /// <summary>
    /// 初始化 <see cref="HttpJsonRpcClient"/> 类的新实例。
    /// </summary>
    public HttpJsonRpcClient()
    {
        this.m_jsonRpcActor = new JsonRpcActor()
        {
            SendAction = this.SendAction
        };
    }

    /// <summary>
    /// 获取或设置序列化选项。
    /// </summary>
    public JsonSerializerOptions SerializerOptions { get => this.m_jsonRpcActor.SerializerOptions; set => this.m_jsonRpcActor.SerializerOptions = value; }

    #region JsonRpcActor

#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    private async ValueTask SendAction(ReadOnlyMemory<byte> memory, CancellationToken cancellationToken)
    {
        var request = new HttpRequest
        {
            Method = HttpMethod.Post,
            URL = this.RemoteIPHost.PathAndQuery
        };
        request.SetContent(memory);

        using (var responseResult = await base.ProtectedRequestAsync(request, cancellationToken).ConfigureDefaultAwait())
        {
            var response = responseResult.Response;

            if (response.IsSuccess())
            {
                await this.m_jsonRpcActor.InputReceiveAsync(await response.GetContentAsync(cancellationToken).ConfigureDefaultAwait(), default);
            }
        }
    }

    #endregion JsonRpcActor

    /// <inheritdoc/>
    public async Task ConnectAsync(CancellationToken cancellationToken)
    {
        await this.m_semaphoreSlim.WaitAsync(cancellationToken).ConfigureDefaultAwait();
        try
        {
            await base.HttpConnectAsync(cancellationToken).ConfigureDefaultAwait();
        }
        finally
        {
            this.m_semaphoreSlim.Release();
        }
    }

    /// <summary>
    /// 异步调用远程方法。
    /// </summary>
    /// <param name="invokeKey">调用键。</param>
    /// <param name="returnType">返回类型。</param>
    /// <param name="invokeOption">调用选项。</param>
    /// <param name="parameters">参数。</param>
    /// <returns>表示异步操作的任务，包含调用结果。</returns>
    public Task<object> InvokeAsync(string invokeKey, Type returnType, InvokeOption invokeOption, params object[] parameters)
    {
        return this.m_jsonRpcActor.InvokeAsync(invokeKey, returnType, invokeOption, parameters);
    }

    /// <summary>
    /// 加载配置。
    /// </summary>
    /// <param name="config">配置。</param>
    protected override void LoadConfig(TouchSocketConfig config)
    {
        base.LoadConfig(config);
        this.m_jsonRpcActor.Logger = this.Logger;

        var jsonRpcOption = config.GetValue(JsonRpcConfigExtension.JsonRpcOptionProperty) ?? new JsonRpcOption();

        this.m_jsonRpcActor.SerializerOptions = jsonRpcOption.SerializerOptions;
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
}