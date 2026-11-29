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

namespace TouchSocket.Core
{
    /// <summary>已弃用的依赖注入容器。</summary>
    [Obsolete("请使用 Microsoft.Extensions.DependencyInjection.ServiceCollection 和 BuildServiceProvider()。", true)]
    public sealed class Container
    {
    }

    /// <summary>已弃用的容器接口。</summary>
    [Obsolete("请使用 IServiceCollection 注册服务，使用 IServiceProvider 解析服务。", true)]
    public interface IContainer
    {
    }

    /// <summary>已弃用的服务注册接口。</summary>
    [Obsolete("请使用 Microsoft.Extensions.DependencyInjection.IServiceCollection。", true)]
    public interface IRegistrator
    {
    }

    /// <summary>已弃用的注册查询接口。</summary>
    [Obsolete("请查询 IServiceCollection 中的服务描述符，或使用 IServiceProviderIsService。", true)]
    public interface IRegistered
    {
    }

    /// <summary>已弃用的服务解析接口。</summary>
    [Obsolete("请使用 System.IServiceProvider 和 GetService() 或 GetRequiredService()。", true)]
    public interface IResolver
    {
    }

    /// <summary>已弃用的服务作用域接口。</summary>
    [Obsolete("请使用 Microsoft.Extensions.DependencyInjection.IServiceScope 和 IServiceScope.ServiceProvider。", true)]
    public interface IScopedResolver
    {
    }

    /// <summary>已弃用的解析器对象接口。</summary>
    [Obsolete("请使用 IServiceProviderObject 和 ServiceProvider 属性。", true)]
    public interface IResolverObject
    {
    }

    /// <summary>已弃用的解析器配置对象接口。</summary>
    [Obsolete("请使用 IServiceProviderConfigObject 和 ServiceProvider 属性。", true)]
    public interface IResolverConfigObject
    {
    }

    /// <summary>已弃用的解析器配置对象。</summary>
    [Obsolete("请使用 ServiceProviderConfigObject 和 ServiceProvider 属性。", true)]
    public abstract class ResolverConfigObject
    {
    }

    /// <summary>已弃用的服务描述符。</summary>
    [Obsolete("请使用 Microsoft.Extensions.DependencyInjection.ServiceDescriptor。", true)]
    public class DependencyDescriptor
    {
    }

    /// <summary>已弃用的服务生命周期。</summary>
    [Obsolete("请使用 Microsoft.Extensions.DependencyInjection.ServiceLifetime。", true)]
    public enum Lifetime
    {
        /// <summary>单例。</summary>
        Singleton,

        /// <summary>作用域。</summary>
        Scoped,

        /// <summary>瞬态。</summary>
        Transient
    }

    /// <summary>已弃用的依赖注入构造函数标记。</summary>
    [Obsolete("使用 ActivatorUtilities 时，请使用 ActivatorUtilitiesConstructorAttribute。", true)]
    [AttributeUsage(AttributeTargets.Constructor)]
    public sealed class DependencyInjectAttribute : Attribute
    {
    }

    /// <summary>已弃用的容器扩展。</summary>
    [Obsolete("请使用 Microsoft.Extensions.DependencyInjection 的注册、解析和实例创建 API。", true)]
    public static class CoreContainerExtension
    {
        /// <summary>已弃用的服务解析方法。</summary>
        [Obsolete("请使用 IServiceProvider.GetService<T>() 或 GetRequiredService<T>()。", true)]
        public static T Resolve<T>(this IServiceProvider provider) => default;

        /// <summary>已弃用的实例创建方法。</summary>
        [Obsolete("请使用 ActivatorUtilities.CreateInstance()。", true)]
        public static object ResolveWithoutRoot(this IServiceProvider provider, Type type) => default;

        /// <summary>已弃用的实例创建方法。</summary>
        [Obsolete("请使用 ActivatorUtilities.CreateInstance<T>()。", true)]
        public static T ResolveWithoutRoot<T>(this IServiceProvider provider) => default;
    }

    /// <summary>已弃用的 Autofac 容器。</summary>
    [Obsolete("请使用 Microsoft.Extensions.DependencyInjection 的 IServiceCollection 和 IServiceProvider。", true)]
    public class AutofacContainer
    {
    }

    /// <summary>已弃用的 Autofac 配置扩展。</summary>
    [Obsolete("请使用 TouchSocketConfig.SetServiceCollection() 或 SetServiceProvider()。", true)]
    public static class AutofacConfigExtension
    {
    }

    /// <summary>已弃用的 ASP.NET Core 容器配置扩展。</summary>
    [Obsolete("请使用 TouchSocketConfig.SetServiceCollection() 或 SetServiceProvider()。", true)]
    public static class AspNetCoreConfigExtension
    {
        /// <summary>已弃用的容器注册方法。</summary>
        [Obsolete("请直接在 IServiceCollection 上调用 AddSingleton()、AddScoped() 或 AddTransient()。", true)]
        public static IServiceCollection ConfigureContainer(this IServiceCollection services, Action<IRegistrator> action) => default;

        /// <summary>已弃用的服务集合配置方法。</summary>
        [Obsolete("请使用 TouchSocketConfig.SetServiceCollection()。", true)]
        public static TouchSocketConfig UseAspNetCoreContainer(this TouchSocketConfig config, IServiceCollection services) => default;

        /// <summary>已弃用的服务提供者配置方法。</summary>
        [Obsolete("请使用 TouchSocketConfig.SetServiceProvider()。", true)]
        public static void SetResolver(this TouchSocketConfig config, IServiceProvider provider)
        {
        }
    }
}

namespace TouchSocket.Core.AspNetCore
{
    /// <summary>已弃用的 ASP.NET Core 容器。</summary>
    [Obsolete("请使用 Microsoft.Extensions.DependencyInjection 的 IServiceCollection 和 IServiceProvider。", true)]
    public class AspNetCoreContainer
    {
    }
}
