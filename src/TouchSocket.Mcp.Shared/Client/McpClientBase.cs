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

using Microsoft.Extensions.AI;
using System.Text.Json;

namespace TouchSocket.Mcp;

/// <summary>
/// 提供 MCP 客户端的基础实现，管理请求/响应的等待匹配。
/// </summary>
public abstract class McpClientBase : IMcpClient
{
    private readonly WaitHandlePool<McpWaitResult> m_waitHandlePool = new WaitHandlePool<McpWaitResult>();
    private McpClientOptions m_options = new McpClientOptions();

    /// <summary>
    /// 获取客户端选项。
    /// </summary>
    protected McpClientOptions Options => this.m_options;

    /// <summary>
    /// 设置客户端选项。
    /// </summary>
    /// <param name="options">客户端选项。</param>
    protected void SetOptions(McpClientOptions options)
    {
        this.m_options = options ?? new McpClientOptions();
    }

    /// <summary>
    /// 验证当前客户端是否已完成连接准备。
    /// </summary>
    protected abstract void ThrowIfNotConnected();

    /// <summary>
    /// 验证当前客户端是否已完成配置。
    /// </summary>
    protected abstract void ThrowIfNotSetup();

    /// <summary>
    /// 使用当前客户端选项初始化 <see cref="McpClientBase"/>。
    /// </summary>
    protected McpClientBase()
    {
    }

    private McpClientOptions ClientOptions => this.m_options;

    /// <inheritdoc/>
    public async Task<McpInitializeResult> InitializeAsync(CancellationToken cancellationToken = default)
    {
        this.ThrowIfNotConnected();

        var result = await this.InvokeAsync<McpInitializeResult>(McpMethods.Initialize, new McpInitializeParams
        {
            ProtocolVersion = this.ClientOptions.ProtocolVersion,
            ClientInfo = this.ClientOptions.ClientInfo,
            Capabilities = this.ClientOptions.Capabilities
        }, cancellationToken).ConfigureAwait(false);

        var notification = new McpNotification { Method = McpMethods.NotificationsInitialized, SerializerOptions = this.ClientOptions.JsonSerializerOptions };
        await this.SendMessageAsync(notification, cancellationToken).ConfigureAwait(false);

        return result;
    }

    /// <inheritdoc/>
    public Task<McpListToolsResult> ListToolsAsync(CancellationToken cancellationToken = default)
    {
        return this.ListToolsAsync(null, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<McpListToolsResult> ListToolsAsync(string cursor, CancellationToken cancellationToken = default)
    {
        return this.InvokeAsync<McpListToolsResult>(McpMethods.ToolsList, CreateListParams(cursor), cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<McpListToolsResult> ListAllToolsAsync(CancellationToken cancellationToken = default)
    {
        var result = new McpListToolsResult();
        var cursor = default(string);
        var visitedCursors = new HashSet<string>(StringComparer.Ordinal);

        while (true)
        {
            var page = await this.ListToolsAsync(cursor, cancellationToken).ConfigureAwait(false);
            if (page?.Tools != null)
            {
                result.Tools.AddRange(page.Tools);
            }

            cursor = page?.NextCursor;
            if (string.IsNullOrEmpty(cursor))
            {
                return result;
            }

            if (!visitedCursors.Add(cursor))
            {
                throw new InvalidOperationException(TouchSocket.Core.Strings.McpConnectionRunFailedToolsListReturnedARepeated);
            }
        }
    }

    /// <inheritdoc/>
    public async Task<List<AIFunction>> ListAllAIFunctionsAsync(CancellationToken cancellationToken = default)
    {
        var toolsResult = await this.ListAllToolsAsync(cancellationToken).ConfigureAwait(false);
        var functions = new List<AIFunction>();
        if (toolsResult?.Tools == null)
        {
            return functions;
        }

        foreach (var tool in toolsResult.Tools)
        {
            functions.Add(new McpAIFunction(this, tool));
        }

        return functions;
    }

    /// <inheritdoc/>
    public async Task<List<AITool>> ListAllAIToolsAsync(CancellationToken cancellationToken = default)
    {
        var functions = await this.ListAllAIFunctionsAsync(cancellationToken).ConfigureAwait(false);
        var tools = new List<AITool>(functions.Count);
        foreach (var function in functions)
        {
            tools.Add(function);
        }

        return tools;
    }

    /// <inheritdoc/>
    public Task<McpCallToolResult> CallToolAsync(string name, Dictionary<string, object> arguments = null, CancellationToken cancellationToken = default)
    {
        object paramsObj;
        if (arguments != null && arguments.Count > 0)
        {
            var argsElement = JsonSerializer.SerializeToElement(arguments, this.ClientOptions.JsonSerializerOptions.GetTypeInfo(typeof(Dictionary<string, object>)));
            paramsObj = new McpCallToolParams { Name = name, Arguments = argsElement };
        }
        else
        {
            paramsObj = new McpCallToolParams { Name = name };
        }

        return this.InvokeAsync<McpCallToolResult>(McpMethods.ToolsCall, paramsObj, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<McpListResourcesResult> ListResourcesAsync(CancellationToken cancellationToken = default)
    {
        return this.ListResourcesAsync(null, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<McpListResourcesResult> ListResourcesAsync(string cursor, CancellationToken cancellationToken = default)
    {
        return this.InvokeAsync<McpListResourcesResult>(McpMethods.ResourcesList, CreateListParams(cursor), cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<McpListResourcesResult> ListAllResourcesAsync(CancellationToken cancellationToken = default)
    {
        var result = new McpListResourcesResult();
        var cursor = default(string);
        var visitedCursors = new HashSet<string>(StringComparer.Ordinal);

        while (true)
        {
            var page = await this.ListResourcesAsync(cursor, cancellationToken).ConfigureAwait(false);
            if (page?.Resources != null)
            {
                result.Resources.AddRange(page.Resources);
            }

            cursor = page?.NextCursor;
            if (string.IsNullOrEmpty(cursor))
            {
                return result;
            }

            ThrowIfCursorRepeated(visitedCursors, cursor, McpMethods.ResourcesList);
        }
    }

    /// <inheritdoc/>
    public Task<McpListResourceTemplatesResult> ListResourceTemplatesAsync(CancellationToken cancellationToken = default)
    {
        return this.ListResourceTemplatesAsync(null, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<McpListResourceTemplatesResult> ListResourceTemplatesAsync(string cursor, CancellationToken cancellationToken = default)
    {
        return this.InvokeAsync<McpListResourceTemplatesResult>(McpMethods.ResourcesTemplatesList, CreateListParams(cursor), cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<McpListResourceTemplatesResult> ListAllResourceTemplatesAsync(CancellationToken cancellationToken = default)
    {
        var result = new McpListResourceTemplatesResult();
        var cursor = default(string);
        var visitedCursors = new HashSet<string>(StringComparer.Ordinal);

        while (true)
        {
            var page = await this.ListResourceTemplatesAsync(cursor, cancellationToken).ConfigureAwait(false);
            if (page?.ResourceTemplates != null)
            {
                result.ResourceTemplates.AddRange(page.ResourceTemplates);
            }

            cursor = page?.NextCursor;
            if (string.IsNullOrEmpty(cursor))
            {
                return result;
            }

            ThrowIfCursorRepeated(visitedCursors, cursor, McpMethods.ResourcesTemplatesList);
        }
    }

    /// <inheritdoc/>
    public Task<McpReadResourceResult> ReadResourceAsync(string uri, CancellationToken cancellationToken = default)
    {
        return this.InvokeAsync<McpReadResourceResult>(McpMethods.ResourcesRead, new McpReadResourceParams { Uri = uri }, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<McpListPromptsResult> ListPromptsAsync(CancellationToken cancellationToken = default)
    {
        return this.ListPromptsAsync(null, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<McpListPromptsResult> ListPromptsAsync(string cursor, CancellationToken cancellationToken = default)
    {
        return this.InvokeAsync<McpListPromptsResult>(McpMethods.PromptsList, CreateListParams(cursor), cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<McpListPromptsResult> ListAllPromptsAsync(CancellationToken cancellationToken = default)
    {
        var result = new McpListPromptsResult();
        var cursor = default(string);
        var visitedCursors = new HashSet<string>(StringComparer.Ordinal);

        while (true)
        {
            var page = await this.ListPromptsAsync(cursor, cancellationToken).ConfigureAwait(false);
            if (page?.Prompts != null)
            {
                result.Prompts.AddRange(page.Prompts);
            }

            cursor = page?.NextCursor;
            if (string.IsNullOrEmpty(cursor))
            {
                return result;
            }

            ThrowIfCursorRepeated(visitedCursors, cursor, McpMethods.PromptsList);
        }
    }

    /// <inheritdoc/>
    public Task<McpGetPromptResult> GetPromptAsync(string name, Dictionary<string, string> arguments = null, CancellationToken cancellationToken = default)
    {
        return this.InvokeAsync<McpGetPromptResult>(McpMethods.PromptsGet, new McpGetPromptParams { Name = name, Arguments = arguments }, cancellationToken);
    }

    private static McpListRequestParams CreateListParams(string cursor)
    {
        return string.IsNullOrEmpty(cursor)
            ? null
            : new McpListRequestParams { Cursor = cursor };
    }

    private static void ThrowIfCursorRepeated(HashSet<string> visitedCursors, string cursor, string method)
    {
        if (!visitedCursors.Add(cursor))
        {
            throw new InvalidOperationException(string.Format(TouchSocket.Core.Strings.McpConnectionRunFailedReturnedARepeatedCursor, method));
        }
    }

    /// <summary>
    /// 子类实现，用于发送原始字节到传输层。
    /// </summary>
    /// <param name="data">要发送的字节数据。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    protected abstract ValueTask SendDataAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken);

    internal virtual async ValueTask SendMessageAsync(IBytesBuilder message, CancellationToken cancellationToken)
    {
        using var owner = new ByteBlock(1024);
        var writer = owner;
        message.Build(ref writer);
        await this.SendDataAsync(owner.Memory, cancellationToken).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 当传输层接收到数据时调用，处理响应消息并完成对应的等待。
    /// </summary>
    /// <param name="data">接收到的原始字节数据。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    protected void OnReceiveData(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
    {
        if (!McpMessageSerializer.TryParseMessage(data.Span, out _, out var response, out _, this.ClientOptions.JsonSerializerOptions))
        {
            return;
        }

        if (response == null)
        {
            return;
        }

        if (!response.Id.HasValue)
        {
            return;
        }

        int sign;
        var idElement = response.Id.Value;
        if (idElement.ValueKind == JsonValueKind.Number)
        {
            if (!idElement.TryGetInt32(out sign))
            {
                return;
            }
        }
        else if (idElement.ValueKind == JsonValueKind.String)
        {
            if (!int.TryParse(idElement.GetString(), out sign))
            {
                return;
            }
        }
        else
        {
            return;
        }

        this.m_waitHandlePool.Set(new McpWaitResult { Sign = sign, Response = response });
    }

    private async Task<T> InvokeAsync<T>(string method, object paramObj, CancellationToken cancellationToken)
    {
        using var mcpScope = McpTelemetry.Default.StartClientRequest(method, paramObj);
        try
        {
            var waitResult = new McpWaitResult();
            using var waitData = this.m_waitHandlePool.GetWaitDataAsync(waitResult);

            var sign = waitResult.Sign;
            using var signDoc = JsonDocument.Parse(sign.ToString());
            var idElement = signDoc.RootElement.Clone();

            JsonElement? paramsElement = null;
            if (paramObj != null)
            {
                var json = JsonSerializer.Serialize(paramObj, this.ClientOptions.JsonSerializerOptions.GetTypeInfo(paramObj.GetType()));
                using var doc = JsonDocument.Parse(json);
                paramsElement = doc.RootElement.Clone();
            }

            var request = new McpRequest
            {
                Id = idElement,
                Method = method,
                Params = paramsElement,
                SerializerOptions = this.ClientOptions.JsonSerializerOptions
            };

            await this.SendMessageAsync(request, cancellationToken).ConfigureAwait(false);

            this.ThrowIfNotConnected();

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(this.ClientOptions.Timeout);

            var status = await waitData.WaitAsync(cts.Token).ConfigureAwait(false);

            if (status == WaitDataStatus.Canceled)
            {
                throw new OperationCanceledException(cancellationToken);
            }

            if (status != WaitDataStatus.Success)
            {
                throw new TimeoutException(string.Format(TouchSocket.Core.Strings.McpConnectionRunFailedRequestTimedOut, method));
            }

            var completedResult = waitData.CompletedData;
            if (completedResult?.Response == null)
            {
                throw new InvalidOperationException(string.Format(TouchSocket.Core.Strings.McpConnectionRunFailedRequestReceivedNullResponse, method));
            }

            var response = completedResult.Response;
            if (!response.IsSuccess)
            {
                throw new InvalidOperationException(string.Format(TouchSocket.Core.Strings.McpConnectionRunFailedError, response.Error.Code, response.Error.Message));
            }

            mcpScope.Complete();

            if (!response.Result.HasValue || response.Result.Value.ValueKind == JsonValueKind.Null)
            {
                return default;
            }

            return (T)JsonSerializer.Deserialize(response.Result.Value.GetRawText(), this.ClientOptions.JsonSerializerOptions.GetTypeInfo(typeof(T)));
        }
        catch (Exception ex)
        {
            mcpScope.Fail(ex);
            throw;
        }
    }
}
