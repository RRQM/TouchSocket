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
using System.Diagnostics.CodeAnalysis;

namespace TouchSocket.Rpc;

/// <summary>
/// ContainerExtension
/// </summary>
public static partial class RpcContainerExtension
{
    /// <summary>
    /// 向容器中添加<see cref="RpcStore"/>。
    /// </summary>
    public static IServiceCollection AddRpcStore(this IServiceCollection registrator, Action<RpcStore> action)
    {
        AddRpcServerProvider(registrator);
        var rpcStore = new RpcStore(registrator);
        action.Invoke(rpcStore);
        registrator.AddSingleton(rpcStore);
        return registrator;
    }

    /// <summary>
    /// 添加Rpc服务器提供者
    /// </summary>
    /// <typeparam name="TRpcServerProvider"></typeparam>
    public static IServiceCollection AddRpcServerProvider<[DynamicallyAccessedMembers(AOT.Container)] TRpcServerProvider>(this IServiceCollection registrator) where TRpcServerProvider : class, IRpcServerProvider
    {
        registrator.AddSingleton<IRpcServerProvider, TRpcServerProvider>();
        return registrator;
    }

    /// <summary>
    /// 添加默认Rpc服务器提供者
    /// </summary>
    public static IServiceCollection AddRpcServerProvider(this IServiceCollection registrator)
    {
        return AddRpcServerProvider<InternalRpcServerProvider>(registrator);
    }
}
