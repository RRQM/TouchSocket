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
using System.Reflection;

namespace TouchSocket.Rpc;

internal sealed class InternalRpcServerProvider : IRpcServerProvider
{
    private readonly ILogger m_logger;
    private readonly RpcStore m_rpcStore;

    public InternalRpcServerProvider(ILogger logger, RpcStore rpcStore)
    {
        this.m_logger = logger;
        this.m_rpcStore = rpcStore;
    }

    public async Task<InvokeResult> ExecuteAsync(ICallContext callContext, InvokeResult invokeResult)
    {
        var rpcCallContextAccessor = callContext.ServiceProvider.GetService<IRpcCallContextAccessor>();
        if (rpcCallContextAccessor is not null)
        {
            rpcCallContextAccessor.CallContext = callContext;
        }
        var ps = callContext.Parameters;
        var method = callContext.RpcMethod;
        var rpcScope = RpcTelemetry.Default.StartExecution(method);
        if (method is null)
        {
            var notFound = new InvokeResult(InvokeStatus.UnFound);
            rpcScope.Complete(notFound);
            return notFound;
        }

        var filters = method.GetFilters(this.m_rpcStore.Filters, callContext.ServiceProvider);
        try
        {
            for (var i = 0; i < filters.Count; i++)
            {
                invokeResult = await filters[i].ExecutingAsync(callContext, ps, invokeResult)
                    .ConfigureDefaultAwait();
            }

            if (invokeResult.Status == InvokeStatus.Ready)
            {
                var rpcServer = this.GetRpcServer(callContext);

                if (method.IsAwaitable)
                {
                    invokeResult.Result = await callContext.RpcMethod.InvokeAsync(rpcServer, ps)
                                .ConfigureDefaultAwait();
                }
                else
                {
                    invokeResult.Result = callContext.RpcMethod.Invoke(rpcServer, ps);
                }
                invokeResult.Status = InvokeStatus.Success;
            }
        }
        catch (TargetInvocationException ex)
        {
            invokeResult.Status = InvokeStatus.InvocationException;
            invokeResult.Message = ex.InnerException != null ? TouchSocket.Core.Strings.FunctionExceptionMessage(ex.InnerException.Message) : TouchSocket.Core.Strings.FunctionThrewUnknownException;
            invokeResult.Exception = ex.InnerException;
        }
        catch (Exception ex)
        {
            invokeResult.Status = InvokeStatus.Exception;
            invokeResult.Message = ex.Message;
            invokeResult.Exception = ex;
        }
        finally
        {
            for (var i = 0; i < filters.Count; i++)
            {
                invokeResult = await filters[i].ExecutedAsync(callContext, ps, invokeResult, invokeResult.Exception)
                    .ConfigureDefaultAwait();
            }

            rpcScope.Complete(invokeResult);
            rpcCallContextAccessor?.CallContext = default;
        }

        return invokeResult;
    }

    /// <inheritdoc/>
    public RpcMethod[] GetMethods()
    {
        return this.m_rpcStore.GetAllMethods();
    }

    private object GetRpcServer(ICallContext callContext)
    {
        try
        {
            var rpcServer = callContext.ServiceProvider.GetService(callContext.RpcMethod.ServerFromType);
            if (rpcServer is ITransientRpcServer transientRpcServer)
            {
                transientRpcServer.CallContext = callContext;
            }
            else if (rpcServer is IScopedRpcServer scopedRpcServer)
            {
                scopedRpcServer.CallContext = callContext;
            }
            return rpcServer;
        }
        catch (Exception ex)
        {
            this.m_logger?.LogError(ex, ex.Message);
            throw;
        }
    }
}
