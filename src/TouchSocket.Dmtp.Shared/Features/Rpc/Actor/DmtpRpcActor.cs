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
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using TouchSocket.Resources;
using TouchSocket.Rpc;

namespace TouchSocket.Dmtp.Rpc;

/// <summary>
/// DmtpRpcActor 类，继承自 ConcurrentDictionary，并实现 IDmtpRpcActor 接口。
/// 该类用于管理远程过程调用(RPC)的上下文，通过关联任务和超时逻辑来实现。
/// </summary>
public class DmtpRpcActor : DisposableObject, IDmtpRpcActor
{
    private readonly ConcurrentDictionary<long, DmtpRpcCallContext> m_callContextDic = new ConcurrentDictionary<long, DmtpRpcCallContext>();

    /// <summary>
    /// 初始化DmtpRpcActor类的实例。
    /// </summary>
    /// <param name="dmtpActor">IDmtpActor接口的实现，提供Dmtp通信能力。</param>
    /// <param name="rpcServerProvider">IRpcServerProvider接口的实现，用于提供RPC服务。</param>
    /// <param name="m_resolver">IServiceProvider接口的实现，用于解析服务提供者。</param>
    /// <param name="dispatcher">RPC分发器。</param>
    public DmtpRpcActor(IDmtpActor dmtpActor, IRpcServerProvider rpcServerProvider, IServiceProvider m_resolver, IRpcDispatcher<IDmtpActor, IDmtpRpcCallContext> dispatcher)
    {
        this.DmtpActor = dmtpActor;
        this.m_rpcServerProvider = rpcServerProvider;
        this.m_resolver = m_resolver;
        this.Dispatcher = dispatcher;
    }

    /// <inheritdoc/>
    public IDmtpActor DmtpActor { get; }

    /// <inheritdoc/>
    public IRpcDispatcher<IDmtpActor, IDmtpRpcCallContext> Dispatcher { get; }

    /// <summary>
    /// 获取调用的函数
    /// </summary>
    public Func<string, RpcMethod> GetInvokeMethod { get; set; }

    /// <inheritdoc/>
    public ISerializationSelector SerializationSelector { get => this.m_serializationSelector; set => this.m_serializationSelector = value; }

    #region 字段

    private readonly IServiceProvider m_resolver;
    private readonly IRpcServerProvider m_rpcServerProvider;
    private ushort m_cancelInvoke;
    private ushort m_invoke_Request;
    private ushort m_invoke_Response;
    private ISerializationSelector m_serializationSelector;

    #endregion 字段

    /// <summary>
    /// 处理收到的消息
    /// </summary>
    /// <param name="message">接收到的消息对象</param>
    /// <returns>返回一个异步任务，指示处理是否成功</returns>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder<>))]
#endif
    public async ValueTask<bool> InputReceivedData(DmtpMessage message)
    {
        var reader = new BytesReader(message.Memory);

        if (message.ProtocolFlags == this.m_invoke_Request)
        {
            try
            {
                var rpcPackage = new DmtpRpcRequestPackage();

                rpcPackage.UnpackageRouter(ref reader);
                if (rpcPackage.Route && this.DmtpActor.AllowRoute)
                {
                    DmtpRpcResponsePackage rpcResponsePackage;
                    var routeEventArgs = new PackageRouterEventArgs(RouteType.Rpc, rpcPackage);
                    if (await this.DmtpActor.TryRouteAsync(routeEventArgs).ConfigureDefaultAwait())
                    {
                        if (await this.DmtpActor.TryFindDmtpActor(rpcPackage.TargetId).ConfigureDefaultAwait() is DmtpActor actor)
                        {
                            await actor.SendAsync(this.m_invoke_Request, message.Memory).ConfigureDefaultAwait();
                            return true;
                        }
                        else
                        {
                            rpcResponsePackage = new DmtpRpcResponsePackage(rpcPackage, this.m_serializationSelector, TouchSocketDmtpStatus.ClientNotFind, default);
                        }
                    }
                    else
                    {
                        rpcResponsePackage = new DmtpRpcResponsePackage(rpcPackage, this.m_serializationSelector, TouchSocketDmtpStatus.RoutingNotAllowed, routeEventArgs.Message);
                    }

                    await this.DmtpActor.SendAsync(this.m_invoke_Response, rpcResponsePackage).ConfigureDefaultAwait();
                }
                else
                {
                    var rpcMethod = this.GetInvokeMethod.Invoke(rpcPackage.InvokeKey);
                    if (rpcMethod == null)
                    {
                        if (rpcPackage.Feedback == FeedbackType.WaitInvoke)
                        {
                            await this.DmtpActor.SendAsync(this.m_invoke_Response,
                                new DmtpRpcResponsePackage(rpcPackage, this.m_serializationSelector, TouchSocketDmtpStatus.RpcMethodNotFind, default)).ConfigureDefaultAwait();
                        }
                        else if (rpcPackage.Feedback == FeedbackType.WaitSend)
                        {
                            await this.DmtpActor.SendAsync(this.m_invoke_Response,
                                new DmtpRpcResponsePackage(rpcPackage, this.m_serializationSelector, null)).ConfigureDefaultAwait();
                        }
                        return true;
                    }
                    DmtpRpcCallContext callContext;
                    if (rpcMethod.Reenterable == false || this.Dispatcher.Reenterable == false)
                    {
                        //不可重入
                        callContext = new DmtpRpcCallContext(this.DmtpActor, rpcMethod, rpcPackage, this.m_resolver);
                    }
                    else
                    {
                        callContext = new DmtpRpcCallContext(this.DmtpActor, rpcMethod, rpcPackage, this.m_resolver.CreateScope());
                    }

                    try
                    {
                        rpcPackage.LoadInfo(callContext, this.m_serializationSelector);
                        rpcPackage.UnpackageBody(ref reader);
                        await this.Dispatcher.Dispatcher(this.DmtpActor, callContext, this.InvokeThisAsync)
                            .ConfigureDefaultAwait();
                    }
                    catch
                    {
                        // 调度成功后由执行路径释放；解包或调度失败时仍由接收路径持有。
                        callContext.SafeDispose();
                        throw;
                    }
                }
            }
            catch (Exception ex)
            {
                this.DmtpActor.Logger?.LogError(TouchSocket.Core.Strings.ProtocolProcessingError(message.ProtocolFlags, ex.Message));
            }
            return true;
        }
        else if (message.ProtocolFlags == this.m_invoke_Response)
        {
            try
            {
                var rpcPackage = new DmtpRpcResponsePackage();

                rpcPackage.UnpackageRouter(ref reader);
                if (this.DmtpActor.AllowRoute && rpcPackage.Route)
                {
                    if (await this.DmtpActor.TryFindDmtpActor(rpcPackage.TargetId).ConfigureDefaultAwait() is DmtpActor actor)
                    {
                        await actor.SendAsync(this.m_invoke_Response, message.Memory).ConfigureDefaultAwait();
                    }
                }
                else
                {
                    if (this.DmtpActor.WaitHandlePool.TryGetDataAsync(rpcPackage.Sign, out var waitDataAsync))
                    {
                        var sourcePackage = (DmtpRpcRequestPackage)waitDataAsync.PendingData;
                        rpcPackage.LoadInfo(sourcePackage.ReturnType, this.m_serializationSelector, sourcePackage.SerializationType);
                        rpcPackage.UnpackageBody(ref reader);

                        waitDataAsync.Set(rpcPackage);
                    }
                }
            }
            catch (Exception ex)
            {
                this.DmtpActor.Logger?.LogError(TouchSocket.Core.Strings.ProtocolProcessingError(message.ProtocolFlags, ex.Message));
            }
            return true;
        }
        else if (message.ProtocolFlags == this.m_cancelInvoke)
        {
            try
            {
                var canceledPackage = new CanceledPackage();

                canceledPackage.UnpackageRouter(ref reader);
                if (this.DmtpActor.AllowRoute && canceledPackage.Route)
                {
                    if (await this.DmtpActor.TryFindDmtpActor(canceledPackage.TargetId).ConfigureDefaultAwait() is DmtpActor actor)
                    {
                        await actor.SendAsync(this.m_cancelInvoke, message.Memory).ConfigureDefaultAwait();
                    }
                }
                else
                {
                    canceledPackage.UnpackageBody(ref reader);
                    if (this.m_callContextDic.TryGetValue(canceledPackage.Sign, out var context))
                    {
                        context.Cancel();
                    }
                }
            }
            catch (Exception ex)
            {
                this.DmtpActor.Logger?.LogError(TouchSocket.Core.Strings.ProtocolProcessingError(message.ProtocolFlags, ex.Message));
            }
            return true;
        }

        return false;
    }

    /// <summary>
    /// 设置处理协议标识的起始标识。
    /// </summary>
    /// <param name="start">起始标识值，将以此值为基准递增分配协议标识。</param>
    public void SetProtocolFlags(ushort start)
    {
        // 设置请求调用协议标识，基于起始值递增
        this.m_invoke_Request = start++;

        // 设置响应调用协议标识，基于上一个标识值递增
        this.m_invoke_Response = start++;

        // 设置取消调用协议标识，使用上一个递增后的值
        this.m_cancelInvoke = start;
    }

    private static void ThrowExceptionIfNotSetRunning(WaitDataStatus status)
    {
        switch (status)
        {
            case WaitDataStatus.Success:
                return;

            case WaitDataStatus.Canceled: throw new OperationCanceledException();
            case WaitDataStatus.Overtime: throw new TimeoutException();
            case WaitDataStatus.Disposed:
            case WaitDataStatus.Default:
            default:
                {
                    throw new UnknownErrorException();
                }
        }
    }

    private async Task CanceledInvokeAsync(string targetId, long sign)
    {
        try
        {
            // https://github.com/RRQM/TouchSocket/pull/146：限制取消通知的发送等待，避免调用取消后继续阻塞。
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(this.DmtpActor.ClosedToken);
            cts.CancelAfter(1000);
            await this.DmtpActor.SendAsync(this.m_cancelInvoke, new CanceledPackage { SourceId = this.DmtpActor.Id, TargetId = targetId, Sign = sign }, cts.Token).ConfigureDefaultAwait();
        }
        catch
        {
            // 取消通知是尽力而为，失败不影响调用方退出。
        }
    }

    private async Task InvokeThisAsync(IDmtpRpcCallContext o)
    {
        var callContext = Unsafe.As<DmtpRpcCallContext>(o);
        var rpcRequestPackage = callContext.DmtpRpcPackage;
        callContext.SetParameters(rpcRequestPackage.Parameters);
        var rpcMethod = callContext.RpcMethod;

        using var rpcScope = DmtpTelemetry.Default.StartRpcServer(rpcRequestPackage.InvokeKey, rpcRequestPackage.Metadata, this.DmtpActor.Id);
        try
        {
            DmtpRpcResponsePackage rpcResponsePackage;
            if (rpcRequestPackage.Feedback == FeedbackType.WaitSend)
            {
                //立即返回
                rpcResponsePackage = new DmtpRpcResponsePackage(rpcRequestPackage, this.m_serializationSelector, null);
                await this.DmtpActor.SendAsync(this.m_invoke_Response, rpcResponsePackage).ConfigureDefaultAwait();
            }

            var invokeResult = new InvokeResult();
            if (rpcMethod == null)
            {
                invokeResult.Status = InvokeStatus.UnFound;
            }
            else
            {
                if (rpcRequestPackage.Feedback == FeedbackType.WaitInvoke)
                {
                    this.m_callContextDic.AddOrUpdate(rpcRequestPackage.Sign, callContext);
                }
            }

            invokeResult = await this.m_rpcServerProvider.ExecuteAsync(callContext, invokeResult).ConfigureDefaultAwait();
            rpcScope.Complete(invokeResult.Status);

            if (rpcRequestPackage.Feedback != FeedbackType.WaitInvoke)
            {
                //调用方不关心结果
                return;
            }
            switch (invokeResult.Status)
            {
                case InvokeStatus.UnFound:
                    {
                        rpcResponsePackage = new DmtpRpcResponsePackage(rpcRequestPackage, this.m_serializationSelector, TouchSocketDmtpStatus.RpcMethodNotFind, default);
                        break;
                    }
                case InvokeStatus.Success:
                    {
                        rpcResponsePackage = new DmtpRpcResponsePackage(rpcRequestPackage, this.m_serializationSelector, invokeResult.Result);
                        break;
                    }
                case InvokeStatus.UnEnable:
                    {
                        rpcResponsePackage = new DmtpRpcResponsePackage(rpcRequestPackage, this.m_serializationSelector, TouchSocketDmtpStatus.RpcMethodDisable, default);
                        break;
                    }
                case InvokeStatus.InvocationException:
                    {
                        rpcResponsePackage = new DmtpRpcResponsePackage(rpcRequestPackage, this.m_serializationSelector, TouchSocketDmtpStatus.RpcInvokeException, invokeResult.Message);
                        break;
                    }
                case InvokeStatus.Exception:
                    {
                        rpcResponsePackage = new DmtpRpcResponsePackage(rpcRequestPackage, this.m_serializationSelector, TouchSocketDmtpStatus.Exception, invokeResult.Message);
                        break;
                    }
                default:
                    return;
            }
            await this.DmtpActor.SendAsync(this.m_invoke_Response, rpcResponsePackage).ConfigureDefaultAwait();
        }
        catch (Exception ex)
        {
            rpcScope.Fail(ex);
            this.DmtpActor.Logger?.LogError(ex, ex.Message);
        }
        finally
        {
            if (rpcRequestPackage.Feedback == FeedbackType.WaitInvoke)
            {
                this.m_callContextDic.TryRemove(rpcRequestPackage.Sign, out _);
            }
            callContext.Dispose();
        }
    }

    private async Task<DmtpRpcActor> TryFindDmtpRpcActor(string targetId)
    {
        if (targetId == this.DmtpActor.Id)
        {
            return this;
        }
        if (await this.DmtpActor.TryFindDmtpActor(targetId).ConfigureDefaultAwait() is DmtpActor dmtpActor)
        {
            if (dmtpActor.GetDmtpRpcActor() is DmtpRpcActor newActor)
            {
                return newActor;
            }
        }
        return default;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            this.Dispatcher.SafeDispose();
        }
        base.Dispose(disposing);
    }

    #region Rpc

    /// <inheritdoc/>
    [UnconditionalSuppressMessage("Trimming", "IL2067", Justification = "RPC基础设施相信动态代码是有效的")]
    public async Task<object> InvokeAsync(string invokeKey, Type returnType, InvokeOption invokeOption, params object[] parameters)
    {
        invokeOption ??= InvokeOption.WaitInvoke;

        var cancellationToken = invokeOption.Token;
        CancellationTokenSource cts = null;
        if (!cancellationToken.CanBeCanceled)
        {
            cts = new CancellationTokenSource(invokeOption.Timeout);
            cancellationToken = cts.Token;
        }
        var rpcPackage = new DmtpRpcRequestPackage(invokeKey, invokeOption, parameters, returnType, this.m_serializationSelector)
        {
            SourceId = this.DmtpActor.Id
        };
        var metadata = rpcPackage.Metadata;
        using var rpcScope = DmtpTelemetry.Default.StartRpcClient(invokeKey, null, ref metadata);
        rpcPackage.Metadata = metadata;
        var waitData = this.DmtpActor.WaitHandlePool.GetWaitDataAsync(rpcPackage);

        try
        {
            // https://github.com/RRQM/TouchSocket/pull/146：请求发送阶段也必须响应调用取消或超时。
            await this.DmtpActor.SendAsync(this.m_invoke_Request, rpcPackage, cancellationToken).ConfigureDefaultAwait();

            switch (invokeOption.FeedbackType)
            {
                case FeedbackType.OnlySend:
                    {
                        rpcScope.Complete();
                        return returnType?.GetDefault();
                    }
                case FeedbackType.WaitSend:
                    {
                        ThrowExceptionIfNotSetRunning(await waitData.WaitAsync(cancellationToken).ConfigureDefaultAwait());
                        rpcScope.Complete();
                        return returnType?.GetDefault();
                    }
                case FeedbackType.WaitInvoke:
                    {
                        var waitDataStatus = await waitData.WaitAsync(cancellationToken).ConfigureDefaultAwait();
                        if (waitDataStatus == WaitDataStatus.Canceled)
                        {
                            await this.CanceledInvokeAsync(rpcPackage.TargetId, rpcPackage.Sign).ConfigureDefaultAwait();
                        }
                        ThrowExceptionIfNotSetRunning(waitDataStatus);
                        var resultRpcPackage = (DmtpRpcResponsePackage)waitData.CompletedData;
                        resultRpcPackage.ThrowStatus();
                        rpcScope.Complete();
                        return resultRpcPackage.ReturnParameter;
                    }
                default:
                    throw new Exception();
            }
        }
        catch (Exception ex)
        {
            rpcScope.Fail(ex);
            throw;
        }
        finally
        {
            waitData.Dispose();
            cts?.Dispose();
        }
    }

    /// <inheritdoc/>
    public async Task<object> InvokeAsync(string targetId, string invokeKey, [DynamicallyAccessedMembers(AOT.RpcInvoke)] Type returnType, InvokeOption invokeOption, params object[] parameters)
    {
        if (string.IsNullOrEmpty(targetId))
        {
            throw new ArgumentException(TouchSocket.Core.Strings.ArgumentCannotBeNullOrEmptyMessage(nameof(targetId)), nameof(targetId));
        }

        if (this.DmtpActor.AllowRoute && this.TryFindDmtpRpcActor(targetId).GetFalseAwaitResult() is DmtpRpcActor actor)
        {
            return await actor.InvokeAsync(invokeKey, returnType, invokeOption, parameters);
        }

        invokeOption ??= InvokeOption.WaitInvoke;

        var cancellationToken = invokeOption.Token;
        CancellationTokenSource cts = null;
        if (!cancellationToken.CanBeCanceled)
        {
            cts = new CancellationTokenSource(invokeOption.Timeout);
            cancellationToken = cts.Token;
        }

        var rpcPackage = new DmtpRpcRequestPackage(invokeKey, invokeOption, parameters, returnType, this.m_serializationSelector)
        {
            SourceId = this.DmtpActor.Id,
            TargetId = targetId
        };
        var metadata = rpcPackage.Metadata;
        using var rpcScope = DmtpTelemetry.Default.StartRpcClient(invokeKey, targetId, ref metadata);
        rpcPackage.Metadata = metadata;

        var waitData = this.DmtpActor.WaitHandlePool.GetWaitDataAsync(rpcPackage);

        if (invokeOption == default)
        {
            invokeOption = InvokeOption.WaitInvoke;
        }

        try
        {
            var byteBlock = new ByteBlock(1024 * 64);
            try
            {
                rpcPackage.Package(ref byteBlock);

                // https://github.com/RRQM/TouchSocket/pull/146：路由请求发送阶段同样应用调用令牌。
                await this.DmtpActor.SendAsync(this.m_invoke_Request, byteBlock.Memory, cancellationToken).ConfigureDefaultAwait();
            }
            finally
            {
                byteBlock.Dispose();
            }

            switch (invokeOption.FeedbackType)
            {
                case FeedbackType.OnlySend:
                    {
                        rpcScope.Complete();
                        return returnType?.GetDefault();
                    }
                case FeedbackType.WaitSend:
                    {
                        ThrowExceptionIfNotSetRunning(await waitData.WaitAsync(cancellationToken).ConfigureDefaultAwait());
                        rpcScope.Complete();
                        return returnType?.GetDefault();
                    }
                case FeedbackType.WaitInvoke:
                    {
                        var waitDataStatus = await waitData.WaitAsync(cancellationToken).ConfigureDefaultAwait();
                        if (waitDataStatus == WaitDataStatus.Canceled)
                        {
                            await this.CanceledInvokeAsync(rpcPackage.TargetId, rpcPackage.Sign).ConfigureDefaultAwait();
                        }

                        ThrowExceptionIfNotSetRunning(waitDataStatus);

                        var resultRpcPackage = (DmtpRpcResponsePackage)waitData.CompletedData;
                        resultRpcPackage.ThrowStatus();

                        rpcScope.Complete();
                        return resultRpcPackage.ReturnParameter;
                    }
                default:
                    throw new Exception();
            }
        }
        catch (Exception ex)
        {
            rpcScope.Fail(ex);
            throw;
        }
        finally
        {
            waitData.Dispose();
            cts?.Dispose();
        }
    }

    #endregion Rpc
}
