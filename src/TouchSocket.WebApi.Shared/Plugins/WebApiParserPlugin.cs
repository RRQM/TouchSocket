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

using System.Diagnostics.CodeAnalysis;
using TouchSocket.Http;
using TouchSocket.Rpc;

namespace TouchSocket.WebApi;

/// <summary>
/// WebApi解析器
/// </summary>
[PluginOption(Singleton = true)]
public sealed class WebApiParserPlugin : PluginBase, IHttpPlugin
{
    private readonly InternalWebApiMapping m_mapping = new InternalWebApiMapping();
    private readonly Dictionary<RpcParameter, WebApiParameterInfo> m_pairsForParameterInfo = new Dictionary<RpcParameter, WebApiParameterInfo>();
    private readonly Dictionary<RpcMethod, string> m_routeTemplates = new Dictionary<RpcMethod, string>();
    private readonly IRpcServerProvider m_rpcServerProvider;

    /// <summary>
    /// 构造函数
    /// </summary>
    public WebApiParserPlugin(IRpcServerProvider rpcServerProvider, WebApiOption option)
    {
        ThrowHelper.ThrowIfNull(rpcServerProvider, nameof(IRpcServerProvider));
        this.RegisterServer(rpcServerProvider.GetMethods());
        this.m_rpcServerProvider = rpcServerProvider;
        this.Converter = option.Converter;
    }

    /// <summary>
    /// 转化器
    /// </summary>
    public WebApiSerializerConverter Converter { get; }

    /// <summary>
    /// 获取WebApi映射
    /// </summary>
    public IWebApiMapping Mapping => this.m_mapping;

    /// <inheritdoc/>
    public async Task OnHttpRequest(IHttpSessionClient client, HttpContextEventArgs e)
    {
        var httpMethod = e.Context.Request.Method;
        var url = e.Context.Request.RelativeURL;

        // 尝试匹配路由
        var matchResult = this.m_mapping.TryMatch(url, httpMethod);

        switch (matchResult.Status)
        {
            case RouteMatchStatus.Success:
                // 路由和方法都匹配,执行RPC调用
                await this.ExecuteRpcMethodAsync(client, e, matchResult.RpcMethod).ConfigureDefaultAwait();
                return;

            case RouteMatchStatus.Options:
                // OPTIONS请求,返回允许的方法列表
                await ResponseOptionsAsync(client, e.Context, matchResult.AllowedMethods).ConfigureDefaultAwait();
                return;

            case RouteMatchStatus.MethodNotAllowed:
                // 路由匹配但方法不允许,返回405
                await this.ResponseMethodNotAllowedAsync(client, e.Context, matchResult.AllowedMethods).ConfigureDefaultAwait();
                return;

            case RouteMatchStatus.NotFound:
            default:
                // 路由未找到,继续执行后续插件
                await e.InvokeNext().ConfigureDefaultAwait();
                return;
        }
    }

    private static bool IsSimpleType(Type type)
    {
        if (type.IsPrimitive || type.IsEnum || type == TouchSocketCoreUtility.StringType)
        {
            return true;
        }

        if (type.IsNullableType(out var actualType))
        {
            return IsSimpleType(actualType);
        }
        return false;
    }

    private static object ParseSimpleType(string source, Type targetType)
    {
        if (targetType.IsNullableType(out var actualType))
        {
            targetType = actualType;
        }

        if (StringExtension.TryParseToType(source, targetType, out var target))
        {
            return target;
        }

        return default;
    }

    private async Task ExecuteRpcMethodAsync(IHttpSessionClient client, HttpContextEventArgs e, RpcMethod rpcMethod)
    {
        this.m_routeTemplates.TryGetValue(rpcMethod, out var routeTemplate);
        using var webApiScope = WebApiTelemetry.Default.StartServerCall(e.Context.Request.Method.ToString(), routeTemplate, rpcMethod);
        var callContext = new WebApiCallContext(client, rpcMethod, e.Context, client.ServiceProvider, client.ClosedToken);
        try
        {
            var invokeResult = new InvokeResult();
            var ps = new object[rpcMethod.Parameters.Length];

            try
            {
                for (var i = 0; i < rpcMethod.Parameters.Length; i++)
                {
                    var parameter = rpcMethod.Parameters[i];
                    ps[i] = await this.ParseParameterAsync(parameter, callContext)
                        .ConfigureDefaultAwait();
                }
            }
            catch (Exception ex)
            {
                invokeResult.Status = InvokeStatus.Exception;
                invokeResult.Message = ex.Message;
                invokeResult.Exception = ex;
            }

            callContext.SetParameters(ps);
            invokeResult = await this.m_rpcServerProvider.ExecuteAsync(callContext, invokeResult)
                .ConfigureDefaultAwait();
            webApiScope.Complete(invokeResult.Status, invokeResult.Exception);

            if (e.Context.Response.Responsed)
            {
                return;
            }

            if (!client.Online)
            {
                return;
            }

            await this.ResponseAsync(client, e.Context, invokeResult)
                .ConfigureDefaultAwait();
        }
        catch (Exception ex)
        {
            webApiScope.Fail(ex);
            throw;
        }
        finally
        {
            callContext.Dispose();
        }
    }

    private WebApiParameterInfo GetParameterInfo(RpcParameter parameter)
    {
        if (this.m_pairsForParameterInfo.TryGetValue(parameter, out var webApiParameterInfo))
        {
            return webApiParameterInfo;
        }

        lock (this.m_pairsForParameterInfo)
        {
            if (!this.m_pairsForParameterInfo.ContainsKey(parameter))
            {
                this.m_pairsForParameterInfo.Add(parameter, new WebApiParameterInfo(parameter));
            }
        }
        return this.GetParameterInfo(parameter);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2072", Justification = "WebApi基础设施相信动态代码是有效的")]
    [UnconditionalSuppressMessage("Trimming", "IL2067", Justification = "WebApi基础设施相信动态代码是有效的")]
    private async Task<object> ParseParameterAsync(RpcParameter parameter, WebApiCallContext callContext)
    {
        var request = callContext.HttpContext.Request;

        if (parameter.IsCallContext)
        {
            return callContext;
        }
        else if (parameter.IsFromServices)
        {
            return callContext.ServiceProvider.GetService(parameter.Type);
        }
        else if (parameter.Type == typeof(CancellationToken))
        {
            return callContext.Token;
        }
        else if (IsSimpleType(parameter.Type))
        {
            var parameterInfo = this.GetParameterInfo(parameter);
            if (parameterInfo.IsFromBody)
            {
                var body = await request.GetBodyAsync().ConfigureDefaultAwait();
                if (body.HasValue())
                {
                    return WebApiParserPlugin.ParseSimpleType(body, parameter.Type);
                }
                else if (parameter.ParameterInfo.HasDefaultValue)
                {
                    return parameter.ParameterInfo.DefaultValue;
                }
                else
                {
                    return parameter.Type.GetDefault();
                }
            }
            else if (parameterInfo.IsFromHeader)
            {
                var value = request.Headers.Get(parameterInfo.FromHeaderName);
                if (!value.IsEmpty)
                {
                    return WebApiParserPlugin.ParseSimpleType(value.First, parameter.Type);
                }
                else if (parameter.ParameterInfo.HasDefaultValue)
                {
                    return parameter.ParameterInfo.DefaultValue;
                }
                else
                {
                    return parameter.Type.GetDefault();
                }
            }
            else if (parameterInfo.IsFromForm)
            {
                var value = (await request.GetFormCollectionAsync().ConfigureDefaultAwait()).Get(parameterInfo.FromFormName);
                if (value.HasValue())
                {
                    return WebApiParserPlugin.ParseSimpleType(value, parameter.Type);
                }
                else if (parameter.ParameterInfo.HasDefaultValue)
                {
                    return parameter.ParameterInfo.DefaultValue;
                }
                else
                {
                    return parameter.Type.GetDefault();
                }
            }
            else
            {
                var value = request.Query.Get(parameterInfo.FromQueryName ?? parameter.Name);
                if (!value.IsEmpty)
                {
                    return WebApiParserPlugin.ParseSimpleType(value, parameter.Type);
                }
                else if (parameter.ParameterInfo.HasDefaultValue)
                {
                    return parameter.ParameterInfo.DefaultValue;
                }
                else
                {
                    return parameter.Type.GetDefault();
                }
            }
        }
        else
        {
            var str = await request.GetBodyAsync().ConfigureDefaultAwait();
            return this.Converter.Deserialize(callContext.HttpContext, str, parameter.Type);
        }
    }

    private void RegisterServer(RpcMethod[] rpcMethods)
    {
        foreach (var rpcMethod in rpcMethods)
        {
            this.m_mapping.AddRpcMethod(rpcMethod);
            if (rpcMethod.GetAttribute<WebApiAttribute>() is WebApiAttribute attribute)
            {
                var route = attribute.GetRouteUrls(rpcMethod)?.FirstOrDefault()
                    ?? attribute.GetRegexRouteUrls(rpcMethod)?.FirstOrDefault();
                if (!string.IsNullOrEmpty(route))
                {
                    this.m_routeTemplates[rpcMethod] = route;
                }
            }
        }

        this.m_mapping.MakeReadonly();
    }

    private async Task ResponseAsync(IHttpSessionClient client, HttpContext httpContext, InvokeResult invokeResult)
    {
        var httpResponse = httpContext.Response;
        var httpRequest = httpContext.Request;

        string contentType;

        switch (httpRequest.Accept)
        {
            case "application/json":
            case "application/xml":
            case "text/json":
            case "text/xml":
            case "text/plain":
                {
                    contentType = httpRequest.Accept;
                    break;
                }
            default:
                contentType = "application/json";
                break;
        }

        if (httpResponse.ContentType.IsEmpty)
        {
            httpResponse.ContentType = contentType;
        }

        switch (invokeResult.Status)
        {
            case InvokeStatus.Success:
                {
                    httpResponse.SetContent(this.Converter.Serialize(httpContext, invokeResult.Result)).SetStatusWithSuccess();
                    break;
                }
            case InvokeStatus.UnFound:
                {
                    var jsonString = this.Converter.Serialize(httpContext, new ActionResult() { Status = invokeResult.Status, Message = invokeResult.Message });
                    httpResponse.SetContent(jsonString).SetStatus(404, "Not Found");
                    break;
                }
            case InvokeStatus.UnEnable:
                {
                    var jsonString = this.Converter.Serialize(httpContext, new ActionResult() { Status = invokeResult.Status, Message = invokeResult.Message });
                    httpResponse.SetContent(jsonString).SetStatus(405, "Method Not Allowed");
                    break;
                }
            case InvokeStatus.InvocationException:
            case InvokeStatus.Exception:
                {
                    var jsonString = this.Converter.Serialize(httpContext, new ActionResult() { Status = invokeResult.Status, Message = invokeResult.Message });
                    httpResponse.SetContent(jsonString).SetStatus(422, "Unprocessable Entity");
                    break;
                }
        }

        await httpResponse.AnswerAsync().ConfigureDefaultAwait();
    }

    private async Task ResponseMethodNotAllowedAsync(IHttpSessionClient client, HttpContext httpContext, IEnumerable<HttpMethod> allowedMethods)
    {
        var httpResponse = httpContext.Response;

        // 设置Allow头,列出允许的方法
        if (allowedMethods != null)
        {
            var allowHeader = string.Join(", ", allowedMethods.Select(m => m.ToString()));
            httpResponse.Headers.TryAdd("Allow", allowHeader);
        }

        var jsonString = this.Converter.Serialize(httpContext, new ActionResult()
        {
            Status = InvokeStatus.UnEnable,
            Message = TouchSocket.Core.Strings.HttpMethodNotAllowed
        });

        await httpResponse
            .SetContent(jsonString)
            .SetStatus(405, "Method Not Allowed")
            .AnswerAsync()
            .ConfigureDefaultAwait();
    }

    private static async Task ResponseOptionsAsync(IHttpSessionClient client, HttpContext httpContext, IEnumerable<HttpMethod> allowedMethods)
    {
        var httpResponse = httpContext.Response;

        // 设置Allow头,列出允许的方法
        if (allowedMethods != null)
        {
            var allowHeader = string.Join(", ", allowedMethods.Select(m => m.ToString()));
            httpResponse.Headers.TryAdd("Allow", allowHeader);
        }

        await httpResponse
            .SetStatus(204, "No Content")
            .AnswerAsync()
            .ConfigureDefaultAwait();
    }
}
