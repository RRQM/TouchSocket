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
using System.Threading.RateLimiting;

namespace TouchSocket.Rpc.RateLimiting;

/// <summary>
/// 使用限流策略
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class | AttributeTargets.Interface, AllowMultiple = false)]
public class EnableRateLimitingAttribute : RpcActionFilterAttribute
{
    private RateLimitLease m_rateLimitLease;

    /// <summary>
    /// 策略名称
    /// </summary>
    public string PolicyName { get; }

    /// <summary>
    /// 构造函数：初始化EnableRateLimitingAttribute对象
    /// </summary>
    /// <param name="policyName">限流策略的名称</param>
    public EnableRateLimitingAttribute(string policyName)
    {
        this.PolicyName = policyName; // 设置限流策略名称
    }

    /// <inheritdoc/>
    public override async Task<InvokeResult> ExecutingAsync(ICallContext callContext, object[] parameters, InvokeResult invokeResult)
    {
        var rateLimitService = callContext.ServiceProvider.GetService<IRateLimitService>() ?? throw new Exception(TouchSocket.Core.Strings.RpcRateLimitServiceIsNotRegistered(typeof(IRateLimitService)));

        var rateLimiterPolicy = rateLimitService.GetRateLimiterPolicy(this.PolicyName) ?? throw new Exception(TouchSocket.Core.Strings.RpcRateLimitPolicyIsNotFound(this.PolicyName));

        var rateLimiter = rateLimiterPolicy.GetRateLimiter(callContext);
        var rateLimitLease = await rateLimiter.AcquireAsync().ConfigureDefaultAwait();
        if (rateLimitLease.IsAcquired)
        {
            RateLimitingTelemetry.Default.RecordLease(this.PolicyName, true);
            this.m_rateLimitLease = rateLimitLease;
            return new InvokeResult() { Status = InvokeStatus.Ready };
        }
        else
        {
            RateLimitingTelemetry.Default.RecordLease(this.PolicyName, false);
            return new InvokeResult() { Status = InvokeStatus.Exception, Message = TouchSocket.Core.Strings.RateLimitAccessRestricted };
        }
    }

    /// <inheritdoc/>
    public override Task<InvokeResult> ExecutedAsync(ICallContext callContext, object[] parameters, InvokeResult invokeResult, Exception exception)
    {
        this.m_rateLimitLease.SafeDispose();
        return Task.FromResult(invokeResult);
    }
}
