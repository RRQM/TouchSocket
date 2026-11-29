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
using TouchSocket.Rpc;

namespace TouchSocket.Dmtp.Rpc;

internal sealed class DmtpRpcCallContext : CallContext, IDmtpRpcCallContext
{
    private readonly Lock m_locker = new Lock();
    private readonly IServiceScope m_serviceScope;
    private bool m_canceled;
    private CancellationTokenSource m_tokenSource;

    public DmtpRpcCallContext(IDmtpActor actor, RpcMethod rpcMethod, DmtpRpcRequestPackage dmtpRpcPackage, IServiceScope serviceScope)
        : base(actor.Client, rpcMethod, serviceScope.ServiceProvider)
    {
        this.Actor = actor;
        this.DmtpRpcPackage = dmtpRpcPackage;
        this.m_serviceScope = serviceScope;
    }

    public DmtpRpcCallContext(IDmtpActor actor, RpcMethod rpcMethod, DmtpRpcRequestPackage dmtpRpcPackage, IServiceProvider resolver)
        : base(actor.Client, rpcMethod, resolver)
    {
        this.Actor = actor;
        this.DmtpRpcPackage = dmtpRpcPackage;
        this.m_serviceScope = default;
    }

    public IDmtpActor Actor { get; }

    /// <inheritdoc/>
    public DmtpRpcRequestPackage DmtpRpcPackage { get; }

    IDmtpRpcRequestPackage IDmtpRpcCallContext.DmtpRpcPackage => this.DmtpRpcPackage;

    /// <inheritdoc/>
    public Metadata Metadata => this.DmtpRpcPackage.Metadata;

    /// <inheritdoc/>
    public SerializationType SerializationType => this.DmtpRpcPackage == null ? (SerializationType)byte.MaxValue : this.DmtpRpcPackage.SerializationType;

    public override CancellationToken Token
    {
        get
        {
            lock (this.m_locker)
            {
                if (this.m_canceled)
                {
                    return new CancellationToken(true);
                }

                if (this.m_tokenSource != null)
                {
                    return this.m_tokenSource.Token;
                }
                this.m_tokenSource = CancellationTokenSource.CreateLinkedTokenSource(this.Actor.ClosedToken);
                return this.m_tokenSource.Token;
            }
        }
    }

    /// <inheritdoc/>
    public void Cancel()
    {
        lock (this.m_locker)
        {
            if (this.m_tokenSource != null)
            {
                this.m_tokenSource.Cancel();
            }
            else
            {
                this.m_canceled = true;
            }
        }
    }

    public void SetParameters(object[] ps)
    {
        base.Parameters = ps;
    }

    /// <inheritdoc/>
    protected override void SafetyDispose(bool disposing)
    {
        if (disposing)
        {
            this.m_serviceScope?.Dispose();
            lock (this.m_locker)
            {
                this.m_tokenSource?.Dispose();
            }
        }
        base.SafetyDispose(disposing);
    }
}