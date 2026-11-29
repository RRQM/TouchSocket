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
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace TouchSocket.Core;

/// <summary>
/// 日志提供器注册扩展。Core 只依赖日志抽象；ILoggerFactory 及过滤、配置由宿主注册。
/// 独立使用时，可直接通过提供器 CreateLogger 创建 ILogger。
/// </summary>
public static class LoggerContainerExtension
{
    /// <summary>注册输出到控制台的委托提供器，工厂由宿主提供。</summary>
    public static IServiceCollection AddConsoleLogger(this IServiceCollection services) => services.AddEasyLogger(Console.WriteLine);

    /// <summary>向宿主的标准日志构建器添加文件日志。</summary>
    public static ILoggingBuilder AddFileLogger(this ILoggingBuilder builder, Action<FileLoggerOptions> configure = null)
    {
        ThrowHelper.ThrowIfNull(builder, nameof(builder));
        var options = new FileLoggerOptions();
        configure?.Invoke(options);
        builder.Services.AddSingleton(options);
        builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<ILoggerProvider, FileLoggerProvider>());
        return builder;
    }

    /// <summary>注册文件提供器。需要宿主注册 ILoggerFactory；独立使用可直接创建提供器。</summary>
    public static IServiceCollection AddFileLogger(this IServiceCollection services, Action<FileLoggerOptions> configure = null)
    {
        services.AddLoggerInfrastructure();
        new ProviderLoggingBuilder(services).AddFileLogger(configure);
        return services;
    }

    /// <summary>向宿主的标准日志构建器添加结构化委托日志。</summary>
    public static ILoggingBuilder AddEasyLogger(this ILoggingBuilder builder, Action<EasyLoggerOptions> configure)
    {
        ThrowHelper.ThrowIfNull(builder, nameof(builder));
        ThrowHelper.ThrowIfNull(configure, nameof(configure));
        var options = new EasyLoggerOptions();
        configure(options);
        builder.Services.AddSingleton(options);
        builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<ILoggerProvider, EasyLoggerProvider>());
        return builder;
    }

    /// <summary>注册接收格式化文本的委托提供器，工厂由宿主提供。</summary>
    public static IServiceCollection AddEasyLogger(this IServiceCollection services, Action<string> writeLog)
    {
        ThrowHelper.ThrowIfNull(writeLog, nameof(writeLog));
        services.AddLoggerInfrastructure();
        new ProviderLoggingBuilder(services).AddEasyLogger(options => options.WriteLog = entry => writeLog(entry.ToString()));
        return services;
    }

    /// <summary>获取宿主日志工厂创建的分类日志；没有日志设施时返回空日志。</summary>
    public static ILogger GetLogger(this IServiceProvider serviceProvider, Type categoryType)
    {
        ThrowHelper.ThrowIfNull(categoryType, nameof(categoryType));
        return serviceProvider?.GetService<ILoggerFactory>()?.CreateLogger(categoryType) ?? NullLogger.Instance;
    }

    /// <summary>获取指定类型分类的日志。</summary>
    public static ILogger GetLogger<TCategory>(this IServiceProvider serviceProvider) => serviceProvider.GetLogger(typeof(TCategory));

    /// <summary>注册日志注入适配，不替换宿主工厂，也不注册会阻止宿主 AddLogging 的空工厂。</summary>
    public static IServiceCollection AddLoggerInfrastructure(this IServiceCollection services)
    {
        ThrowHelper.ThrowIfNull(services, nameof(services));
        services.TryAddSingleton(typeof(ILogger<>), typeof(HostLogger<>));
        services.TryAddSingleton<ILogger>(provider => provider.GetLogger(typeof(TouchSocketConfig)));
        return services;
    }

    private sealed class HostLogger<T> : Logger<T>
    {
        public HostLogger(IServiceProvider provider) : base(provider.GetService<ILoggerFactory>() ?? NullLoggerFactory.Instance) { }
    }

    private sealed class ProviderLoggingBuilder : ILoggingBuilder
    {
        public ProviderLoggingBuilder(IServiceCollection services) => this.Services = services;
        public IServiceCollection Services { get; }
    }
}
