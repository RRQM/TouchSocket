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

using System.Reflection;
using TouchSocket.Rpc;

namespace TouchSocket.WebApi;

/// <summary>
/// 该自定义属性用于标记 Web API 方法。
/// 继承自 <see cref="RpcAttribute"/>，用于实现远程过程调用的功能。
/// 通过该属性，可以更便捷地将方法暴露为 Web API 服务。
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
[DynamicMethod]
public sealed class WebApiAttribute : RpcAttribute
{
    private string m_method;

    /// <summary>
    /// 使用Get函数的WebApi特性
    /// </summary>
    public WebApiAttribute()
    {
    }

    /// <summary>
    /// 按代理源码的引用顺序提供 HTTP 与 Web API 命名空间。
    /// </summary>
    protected override List<string> CreateNamespaces() => new()
    {
        "using TouchSocket.Http;",
        "using TouchSocket.WebApi;"
    };

    /// <summary>
    /// 请求方法。只复用大小写完全相同的常用动词，保留自定义方法的原始文本。
    /// </summary>
    public string Method
    {
        get => this.m_method;
        set => this.m_method = value switch
        {
            HttpMethodType.Get => HttpMethodType.Get,
            HttpMethodType.Post => HttpMethodType.Post,
            HttpMethodType.Put => HttpMethodType.Put,
            HttpMethodType.Delete => HttpMethodType.Delete,
            "GET" => "GET",
            "POST" => "POST",
            "PUT" => "PUT",
            "DELETE" => "DELETE",
            _ => value
        };
    }

    /// <inheritdoc/>
    public override Type[] GetGenericConstraintTypes()
    {
        return new Type[] { typeof(IWebApiClientBase) };
    }

    /// <inheritdoc/>
    protected override string GetExtensionInstanceMethod(RpcMethod rpcMethod, List<string> parametersStr, RpcParameter[] parameters, bool isAsync)
    {
        if (rpcMethod.GetAttribute<WebApiAttribute>() is not WebApiAttribute webApiAttribute)
        {
            return string.Empty;
        }
        var webApiParameterInfos = parameters.Select(p => new WebApiParameterInfo(p));
        var returnTypeString = rpcMethod.HasReturn ? string.Format("typeof({0})", this.GetProxyParameterName(rpcMethod.Info.ReturnParameter)) : "null";

        var codeString = new StringBuilder();

        codeString.AppendLine("var _request=new WebApiRequest();");
        codeString.AppendLine($"_request.Method = \"{webApiAttribute.Method}\";");
        codeString.AppendLine($"_request.Headers = {this.GetFromHeaderString(rpcMethod, webApiParameterInfos)};");
        codeString.AppendLine($"_request.Querys = {this.GetFromQueryString(webApiParameterInfos)};");
        codeString.AppendLine($"_request.Forms = {this.GetFromFormString(webApiParameterInfos)};");

        var url = this.GetRouteUrls(rpcMethod).First();
        string bodyName = default;

        foreach (var webApiParameterInfo in webApiParameterInfos)
        {
            if (IsSimpleType(webApiParameterInfo.Parameter.Type))
            {
                if (webApiParameterInfo.IsFromBody)
                {
                    bodyName = webApiParameterInfo.Parameter.Name;
                }
            }
            else
            {
                bodyName = webApiParameterInfo.Parameter.Name;
            }
        }

        if (bodyName != null)
        {
            codeString.AppendLine($"_request.Body = {bodyName};");
        }

        if (isAsync)
        {
            if (rpcMethod.HasReturn)
            {
                if (bodyName == null)
                {
                    codeString.AppendLine($"return ({this.GetProxyParameterName(rpcMethod.Info.ReturnParameter)}) await client.InvokeAsync(\"{url}\", {returnTypeString}, invokeOption, _request);");
                }
                else
                {
                    codeString.AppendLine($"return ({this.GetProxyParameterName(rpcMethod.Info.ReturnParameter)}) await client.InvokeAsync(\"{url}\", {returnTypeString}, invokeOption, _request);");
                }
            }
            else
            {
                if (bodyName == null)
                {
                    codeString.AppendLine($"return client.InvokeAsync(\"{url}\", default, invokeOption, _request);");
                }
                else
                {
                    codeString.AppendLine($"return client.InvokeAsync(\"{url}\", default, invokeOption, _request);");
                }
            }
        }
        else
        {
            if (rpcMethod.HasReturn)
            {
                if (bodyName == null)
                {
                    codeString.AppendLine($"return ({this.GetProxyParameterName(rpcMethod.Info.ReturnParameter)}) client.Invoke(\"{url}\", {returnTypeString}, invokeOption, _request);");
                }
                else
                {
                    codeString.AppendLine($"return ({this.GetProxyParameterName(rpcMethod.Info.ReturnParameter)}) client.Invoke(\"{url}\", {returnTypeString}, invokeOption, _request);");
                }
            }
            else
            {
                if (bodyName == null)
                {
                    codeString.AppendLine($"client.Invoke(\"{url}\", default, invokeOption, _request);");
                }
                else
                {
                    codeString.AppendLine($"client.Invoke(\"{url}\", default, invokeOption, _request);");
                }
            }
        }

        return codeString.ToString();
    }

    private static string GetParameterToString(RpcParameter parameter)
    {
        if (parameter.ParameterInfo.ParameterType.IsValueType)
        {
            return $"{parameter.Name}.ToString()";
        }

        return $"{parameter.Name}?.ToString()";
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

    private string GetFromHeaderString(RpcMethod rpcMethod, IEnumerable<WebApiParameterInfo> webApiParameterInfos)
    {
        var parameterInfos = webApiParameterInfos.Where(a => a.IsFromHeader);
        var list = parameterInfos.Select(a => $"new KeyValuePair<string, string>(\"{a.FromHeaderName}\",{GetParameterToString(a.Parameter)})").ToList();

        if (rpcMethod.HasReturn && rpcMethod.RealReturnType == typeof(string))
        {
            list.Add($"new KeyValuePair<string, string>(\"Accept\",\"text/plain\")");
        }

        if (list.Count > 0)
        {
            var codeString = new StringBuilder();
            codeString.Append("new KeyValuePair<string, string>[] {");
            codeString.Append(string.Join(",", list));
            codeString.Append('}');
            return codeString.ToString();
        }
        return "null";
    }

    private string GetFromFormString(IEnumerable<WebApiParameterInfo> webApiParameterInfos)
    {
        var parameterInfos = webApiParameterInfos.Where(a => a.IsFromForm);
        if (!parameterInfos.Any())
        {
            return "null";
        }

        var codeString = new StringBuilder();
        codeString.Append("new KeyValuePair<string, string>[] {");
        codeString.Append(string.Join(",", parameterInfos.Select(a => $"new KeyValuePair<string, string>(\"{a.FromFormName}\",{GetParameterToString(a.Parameter)})")));
        codeString.Append('}');

        return codeString.ToString();
    }

    private string GetFromQueryString(IEnumerable<WebApiParameterInfo> webApiParameterInfos)
    {
        var parameterInfos = webApiParameterInfos.Where(a =>
        {
            if (IsSimpleType(a.Parameter.Type))
            {
                if (a.IsFromBody)
                {
                    return false;
                }
                else if (a.IsFromHeader)
                {
                    return false;
                }
                else if (a.IsFromForm)
                {
                    return false;
                }
                else
                {
                    return true;
                }
            }
            return false;
        });
        if (!parameterInfos.Any())
        {
            return "null";
        }

        var codeString = new StringBuilder();
        codeString.Append("new KeyValuePair<string, string>[] {");
        codeString.Append(string.Join(",", parameterInfos.Select(a => $"new KeyValuePair<string, string>(\"{a.FromQueryName ?? a.Parameter.Name}\",{GetParameterToString(a.Parameter)})")));
        codeString.Append('}');

        return codeString.ToString();
    }

    /// <inheritdoc/>
    protected override string GetInstanceMethod(RpcMethod rpcMethod, List<string> parametersStr, RpcParameter[] parameters, bool isAsync)
    {
        if (rpcMethod.GetAttribute<WebApiAttribute>() is not WebApiAttribute webApiAttribute)
        {
            return string.Empty;
        }
        var webApiParameterInfos = parameters.Select(p => new WebApiParameterInfo(p));
        var returnTypeString = rpcMethod.HasReturn ? string.Format("typeof({0})", this.GetProxyParameterName(rpcMethod.Info.ReturnParameter)) : "null";

        var codeString = new StringBuilder();
        codeString.AppendLine("if(this.Client==null)");
        codeString.AppendLine("{");
        codeString.AppendLine($"throw new RpcException(\"{TouchSocket.Core.Strings.RpcClientInstanceNull}\");");
        codeString.AppendLine("}");

        codeString.AppendLine("var _request=new WebApiRequest();");
        codeString.AppendLine($"_request.Method = \"{webApiAttribute.Method}\";");
        codeString.AppendLine($"_request.Headers = {this.GetFromHeaderString(rpcMethod, webApiParameterInfos)};");
        codeString.AppendLine($"_request.Querys = {this.GetFromQueryString(webApiParameterInfos)};");
        codeString.AppendLine($"_request.Forms = {this.GetFromFormString(webApiParameterInfos)};");

        var url = this.GetRouteUrls(rpcMethod).First();
        string bodyName = default;

        foreach (var webApiParameterInfo in webApiParameterInfos)
        {
            if (IsSimpleType(webApiParameterInfo.Parameter.Type))
            {
                if (webApiParameterInfo.IsFromBody)
                {
                    bodyName = webApiParameterInfo.Parameter.Name;
                }
            }
            else
            {
                bodyName = webApiParameterInfo.Parameter.Name;
            }
        }

        if (bodyName != null)
        {
            codeString.AppendLine($"_request.Body = {bodyName};");
        }

        if (isAsync)
        {
            if (rpcMethod.HasReturn)
            {
                if (bodyName == null)
                {
                    codeString.AppendLine($"return ({this.GetProxyParameterName(rpcMethod.Info.ReturnParameter)}) await this.Client.InvokeAsync(\"{url}\", {returnTypeString}, invokeOption, _request);");
                }
                else
                {
                    codeString.AppendLine($"return ({this.GetProxyParameterName(rpcMethod.Info.ReturnParameter)}) await this.Client.InvokeAsync(\"{url}\", {returnTypeString}, invokeOption, _request);");
                }
            }
            else
            {
                if (bodyName == null)
                {
                    codeString.AppendLine($"return this.Client.InvokeAsync(\"{url}\", default, invokeOption, _request);");
                }
                else
                {
                    codeString.AppendLine($"return this.Client.InvokeAsync(\"{url}\", default, invokeOption, _request);");
                }
            }
        }
        else
        {
            if (rpcMethod.HasReturn)
            {
                if (bodyName == null)
                {
                    codeString.AppendLine($"return ({this.GetProxyParameterName(rpcMethod.Info.ReturnParameter)}) this.Client.Invoke(\"{url}\", {returnTypeString}, invokeOption, _request);");
                }
                else
                {
                    codeString.AppendLine($"return ({this.GetProxyParameterName(rpcMethod.Info.ReturnParameter)}) this.Client.Invoke(\"{url}\", {returnTypeString}, invokeOption, _request);");
                }
            }
            else
            {
                if (bodyName == null)
                {
                    codeString.AppendLine($"this.Client.Invoke(\"{url}\", default, invokeOption, _request);");
                }
                else
                {
                    codeString.AppendLine($"this.Client.Invoke(\"{url}\", default, invokeOption, _request);");
                }
            }
        }

        return codeString.ToString();
    }

    /// <summary>
    /// 获取路由路径。
    /// <para>路由路径的第一个值会被当做调用值。</para>
    /// </summary>
    public string[] GetRouteUrls(RpcMethod rpcMethod)
    {
        if (rpcMethod.GetAttribute<WebApiAttribute>() is WebApiAttribute webApiAttribute)
        {
            var urls = new List<string>();
            //如果方法有特性，则会覆盖类的特性
            var attrs = rpcMethod.Info.GetCustomAttributes(typeof(RouterAttribute), false);
            if (attrs.Length > 0)
            {
                foreach (var item in attrs.Cast<RouterAttribute>())
                {
                    var url = item.RouteTemple.ToLower()
                        .Replace("[api]", rpcMethod.ServerFromType.Name)
                        .Replace("[action]", webApiAttribute.GetMethodName(rpcMethod, false)).ToLower();

                    if (!urls.Contains(url))
                    {
                        urls.Add(url);
                    }
                }
            }
            else
            {
                attrs = rpcMethod.ServerFromType.GetCustomAttributes(typeof(RouterAttribute), false);
                if (attrs.Length > 0)
                {
                    foreach (var item in attrs.Cast<RouterAttribute>())
                    {
                        var url = item.RouteTemple.ToLower()
                            .Replace("[api]", rpcMethod.ServerFromType.Name)
                            .Replace("[action]", webApiAttribute.GetMethodName(rpcMethod, false)).ToLower();

                        if (!urls.Contains(url))
                        {
                            urls.Add(url);
                        }
                    }
                }
                else
                {
                    urls.Add($"/{rpcMethod.Info.DeclaringType.Name}/{rpcMethod.Name}".ToLower());
                }
            }

            return urls.ToArray();
        }
        return default;
    }

    /// <summary>
    /// 获取正则路由路径。
    /// <para>正则路由路径的第一个值会被当做调用值。</para>
    /// </summary>
    /// <param name="rpcMethod">表示远程过程调用方法的对象。</param>
    /// <returns>返回正则路由路径的字符串数组。</returns>
    public string[] GetRegexRouteUrls(RpcMethod rpcMethod)
    {
        if (rpcMethod.GetAttribute<WebApiAttribute>() is WebApiAttribute webApiAttribute)
        {
            var routes = new List<string>();
            // 如果方法有特性，则会覆盖类的特性
            var attributes = rpcMethod.Info.GetCustomAttributes(typeof(RegexRouterAttribute), false);
            if (attributes.Length > 0)
            {
                foreach (var item in attributes.Cast<RegexRouterAttribute>())
                {
                    var route = item.RegexTemple.ToLower();

                    if (!routes.Contains(route))
                    {
                        routes.Add(route);
                    }
                }
            }
            else
            {
                attributes = rpcMethod.ServerFromType.GetCustomAttributes(typeof(RegexRouterAttribute), false);
                if (attributes.Length > 0)
                {
                    foreach (var item in attributes.Cast<RegexRouterAttribute>())
                    {
                        var route = item.RegexTemple.ToLower();

                        if (!routes.Contains(route))
                        {
                            routes.Add(route);
                        }
                    }
                }
            }

            return routes.ToArray();
        }
        return default;
    }

    /// <inheritdoc/>
    protected override PropertyInfo[] GetPublicProperties()
    {
        return typeof(WebApiAttribute).GetProperties(BindingFlags.Public | BindingFlags.Instance);
    }
}
