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
using System.Xml;
using TouchSocket.Http;
using TouchSocket.Rpc;
using TouchSocket.Sockets;

namespace TouchSocket.XmlRpc;

/// <summary>
/// XmlRpc解析器
/// </summary>
[PluginOption(Singleton = true)]
public class XmlRpcParserPlugin : PluginBase, IHttpPlugin
{
    private readonly IRpcServerProvider m_rpcServerProvider;

    /// <summary>
    /// 构造函数
    /// </summary>
    public XmlRpcParserPlugin(IRpcServerProvider rpcServerProvider, XmlRpcOption option)
    {
        this.ActionMap = new ActionMap(true);
        this.RegisterServer(rpcServerProvider.GetMethods());
        this.m_rpcServerProvider = rpcServerProvider;
        this.m_allowXmlRpc = option.AllowXmlRpc;
    }

    /// <summary>
    /// XmlRpc调用
    /// </summary>
    public ActionMap ActionMap { get; private set; }

    /// <summary>
    /// 所属服务器
    /// </summary>
    public RpcStore RpcStore { get; private set; }

    private readonly Func<IHttpSessionClient, HttpContext, Task<bool>> m_allowXmlRpc;

    /// <inheritdoc/>
    [UnconditionalSuppressMessage("ReflectionAnalysis", "IL2072",
        Justification = "RpcParameter.Type 无法静态标注 DynamicallyAccessedMembers，调用方应确保所有必要类型已被保留。")]
    [UnconditionalSuppressMessage("AotAnalysis", "IL3050",
        Justification = "GetValue 方法用于 XML-RPC 动态类型传递，不适用于 Native AOT 场景。")]
    public async Task OnHttpRequest(IHttpSessionClient client, HttpContextEventArgs e)
    {
        if (e.Context.Request.Method == HttpMethod.Post)
        {
            var allowXmlRpc = await this.m_allowXmlRpc.Invoke(client, e.Context);
            if (allowXmlRpc)
            {
                e.Handled = true;
                XmlRpcCallContext callContext = null;
                try
                {
                    var xml = new XmlDocument();
                    var xmlstring = await e.Context.Request.GetBodyAsync().ConfigureDefaultAwait();
                    xml.LoadXml(xmlstring);
                    var methodName = xml.SelectSingleNode("methodCall/methodName");
                    var actionKey = methodName.InnerText;

                    object[] ps = null;
                    var invokeResult = new InvokeResult();
                    var found = this.ActionMap.TryGetRpcMethod(actionKey, out var rpcMethod);
                    using var scope = XmlRpcTelemetry.Default.StartCall(TouchSocketDiagnostics.Roles.Server, rpcMethod?.Name ?? actionKey, found);
                    if (found)
                    {
                        try
                        {
                            callContext = new XmlRpcCallContext(client, rpcMethod, client.ServiceProvider, e.Context, xmlstring, client.ClosedToken);

                            ps = new object[rpcMethod.Parameters.Length];
                            var paramsNode = xml.SelectSingleNode("methodCall/params");

                            var index = 0;
                            for (var i = 0; i < ps.Length; i++)
                            {
                                var parameter = rpcMethod.Parameters[i];
                                if (parameter.IsCallContext)
                                {
                                    ps[i] = callContext;
                                }
                                else if (parameter.IsFromServices)
                                {
                                    ps[i] = callContext.ServiceProvider.GetService(parameter.Type);
                                }
                                else if (parameter.Type == typeof(CancellationToken))
                                {
                                    ps[i] = callContext.Token;
                                }
                                else if (index < paramsNode.ChildNodes.Count)
                                {
                                    var valueNode = paramsNode.ChildNodes[index++].FirstChild.FirstChild;
                                    ps[i] = XmlDataTool.GetValue(valueNode, parameter.Type);
                                }
                                else if (parameter.ParameterInfo.HasDefaultValue)
                                {
                                    ps[i] = parameter.ParameterInfo.DefaultValue;
                                }
                                else
                                {
                                    ps[i] = parameter.Type.GetDefault();
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            invokeResult.Status = InvokeStatus.Exception;
                            invokeResult.Message = ex.Message;
                        }
                    }
                    else
                    {
                        invokeResult.Status = InvokeStatus.UnFound;
                        invokeResult.Message = TouchSocket.Core.Strings.RpcServiceNotFound;
                    }

                    callContext.SetParameters(ps);
                    invokeResult = await this.m_rpcServerProvider.ExecuteAsync(callContext, invokeResult).ConfigureDefaultAwait();
                    scope.Complete(invokeResult.Status, invokeResult.Exception);

                    var httpResponse = e.Context.Response;

                    var byteBlock = new ByteBlock(1024 * 64);

                    if (invokeResult.Status == InvokeStatus.Success)
                    {
                        XmlDataTool.CreatResponse(httpResponse, invokeResult.Result);
                    }
                    else
                    {
                        httpResponse.StatusCode = 201;
                        httpResponse.StatusMessage = invokeResult.Message;
                    }
                    try
                    {
                        await httpResponse.AnswerAsync().ConfigureDefaultAwait();
                    }
                    finally
                    {
                        byteBlock.Dispose();
                    }

                    if (!e.Context.Request.KeepAlive)
                    {
                        await client.CloseAsync().ConfigureDefaultAwait();
                    }
                }
                finally
                {
                    callContext.SafeDispose();
                }

            }
        }

        await e.InvokeNext().ConfigureDefaultAwait();
    }

    private void RegisterServer(RpcMethod[] rpcMethods)
    {
        foreach (var rpcMethod in rpcMethods)
        {
            if (rpcMethod.GetAttribute<XmlRpcAttribute>() is XmlRpcAttribute attribute)
            {
                this.ActionMap.Add(attribute.GetInvokeKey(rpcMethod), rpcMethod);
            }
        }
    }
}