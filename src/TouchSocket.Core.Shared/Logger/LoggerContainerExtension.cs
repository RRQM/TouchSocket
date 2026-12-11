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
using Microsoft.Extensions.Logging.Abstractions;

namespace TouchSocket.Core;

/// <summary>
/// 日志提供器注册扩展。Core 只依赖日志抽象；独立使用时自动连接提供器，
/// 存在宿主 ILoggerFactory 时优先使用宿主的过滤、配置和作用域。
/// </summary>
public static class LoggerContainerExtension
{
    /// <summary>注册输出到控制台的委托提供器，无需额外调用 AddLogging。</summary>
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

    /// <summary>注册文件提供器，无需额外调用 AddLogging。</summary>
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

    /// <summary>注册接收格式化文本的委托提供器，无需额外调用 AddLogging。</summary>
    public static IServiceCollection AddEasyLogger(this IServiceCollection services, Action<string> writeLog)
    {
        ThrowHelper.ThrowIfNull(writeLog, nameof(writeLog));
        services.AddLoggerInfrastructure();
        new ProviderLoggingBuilder(services).AddEasyLogger(options => options.WriteLog = entry => writeLog(entry.ToString()));
        return services;
    }

    /// <summary>优先获取宿主分类日志；没有宿主工厂时使用已注册的提供器。</summary>
    public static ILogger GetLogger(this IServiceProvider serviceProvider, Type categoryType)
    {
        ThrowHelper.ThrowIfNull(categoryType, nameof(categoryType));
        return serviceProvider?.GetService<ILoggerFactory>()?.CreateLogger(categoryType)
            ?? serviceProvider?.GetService<ProviderLoggerAdapter>()?.CreateLogger(categoryType.FullName ?? categoryType.Name)
            ?? NullLogger.Instance;
    }

    /// <summary>获取指定类型分类的日志。</summary>
    public static ILogger GetLogger<TCategory>(this IServiceProvider serviceProvider) => serviceProvider.GetLogger(typeof(TCategory));

    /// <summary>注册独立日志适配；不占用 ILoggerFactory 的注册，保留宿主 AddLogging 的优先级。</summary>
    public static IServiceCollection AddLoggerInfrastructure(this IServiceCollection services)
    {
        ThrowHelper.ThrowIfNull(services, nameof(services));
        services.TryAddSingleton(provider => new ProviderLoggerAdapter(provider.GetServices<ILoggerProvider>()));
        services.TryAddSingleton(typeof(ILogger<>), typeof(HostLogger<>));
        services.TryAddSingleton<ILogger>(provider => provider.GetLogger(typeof(TouchSocketConfig)));
        return services;
    }

    private sealed class HostLogger<T> : ILogger<T>
    {
        private readonly ILogger m_logger;

        public HostLogger(IServiceProvider provider)
        {
            this.m_logger = provider.GetService<ILoggerFactory>()?.CreateLogger<T>() ?? provider.GetLogger(typeof(T));
        }

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => this.m_logger.BeginScope(state);
        public bool IsEnabled(LogLevel logLevel) => this.m_logger.IsEnabled(logLevel);
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
            => this.m_logger.Log(logLevel, eventId, state, exception, formatter);
    }

    // This concrete service is deliberately not an ILoggerFactory registration:
    // a host registered before or after AddConsoleLogger must retain its own factory.
    private sealed class ProviderLoggerAdapter : IDisposable
    {
        private readonly ILoggerProvider[] m_providers;
        private readonly IExternalScopeProvider m_scopes = new LoggerExternalScopeProvider();
        private int m_disposed;

        public ProviderLoggerAdapter(IEnumerable<ILoggerProvider> providers)
        {
            this.m_providers = providers.ToArray();
            foreach (var provider in this.m_providers)
            {
                if (provider is ISupportExternalScope scoped)
                {
                    scoped.SetScopeProvider(this.m_scopes);
                }
            }
        }

        public ILogger CreateLogger(string categoryName)
            => this.m_providers.Length == 0 ? NullLogger.Instance : new ProviderLogger(this, categoryName);

        // Providers belong to the DI container; do not dispose them a second time.
        public void Dispose() => Interlocked.Exchange(ref this.m_disposed, 1);

        private sealed class ProviderLogger : ILogger
        {
            private readonly ProviderLoggerAdapter m_adapter;
            private readonly ILogger[] m_loggers;

            public ProviderLogger(ProviderLoggerAdapter adapter, string categoryName)
            {
                this.m_adapter = adapter;
                this.m_loggers = adapter.m_providers.Select(provider => provider.CreateLogger(categoryName)).ToArray();
            }

            public bool IsEnabled(LogLevel logLevel)
                => Volatile.Read(ref this.m_adapter.m_disposed) == 0 && this.m_loggers.Any(logger => logger.IsEnabled(logLevel));

            public IDisposable BeginScope<TState>(TState state) where TState : notnull
            {
                var scopes = new List<IDisposable> { this.m_adapter.m_scopes.Push(state) };
                try
                {
                    for (var index = 0; index < this.m_loggers.Length; index++)
                    {
                        if (!(this.m_adapter.m_providers[index] is ISupportExternalScope))
                        {
                            scopes.Add(this.m_loggers[index].BeginScope(state));
                        }
                    }
                    return new ProviderScope(scopes);
                }
                catch
                {
                    new ProviderScope(scopes).Dispose();
                    throw;
                }
            }

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
            {
                if (Volatile.Read(ref this.m_adapter.m_disposed) != 0)
                {
                    return;
                }

                List<Exception> errors = null;
                foreach (var logger in this.m_loggers)
                {
                    try
                    {
                        if (logger.IsEnabled(logLevel))
                        {
                            logger.Log(logLevel, eventId, state, exception, formatter);
                        }
                    }
                    catch (Exception error) { (errors ??= new List<Exception>()).Add(error); }
                }
                if (errors != null)
                {
                    throw new AggregateException(TouchSocket.Core.Strings.LogProviderWriteFailed, errors);
                }
            }
        }

        private sealed class ProviderScope : IDisposable
        {
            private List<IDisposable> m_scopes;
            public ProviderScope(List<IDisposable> scopes) => this.m_scopes = scopes;
            public void Dispose()
            {
                var scopes = Interlocked.Exchange(ref this.m_scopes, null);
                if (scopes == null)
                {
                    return;
                }

                for (var index = scopes.Count - 1; index >= 0; index--)
                {
                    scopes[index]?.Dispose();
                }
            }
        }
    }

    private sealed class ProviderLoggingBuilder : ILoggingBuilder
    {
        public ProviderLoggingBuilder(IServiceCollection services) => this.Services = services;
        public IServiceCollection Services { get; }
    }
}
