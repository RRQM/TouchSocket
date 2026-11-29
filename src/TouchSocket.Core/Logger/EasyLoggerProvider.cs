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

using Microsoft.Extensions.Logging;

namespace TouchSocket.Core;

/// <summary>支持结构化日志及外部作用域的同步委托日志提供器。</summary>
public sealed class EasyLoggerProvider : ILoggerProvider, ISupportExternalScope
{
    private volatile EasyLoggerOptions m_options;
    private IExternalScopeProvider m_scopeProvider = new LoggerExternalScopeProvider();
    private int m_disposed;

    /// <summary>使用宿主配置的选项创建提供器。</summary>
    public EasyLoggerProvider(EasyLoggerOptions options)
    {
        ThrowHelper.ThrowIfNull(options, nameof(options));
        this.m_options = Snapshot(options);
    }

    /// <summary>直接创建接收日志记录的提供器。调用者负责释放。</summary>
    public EasyLoggerProvider(Action<LogRecord> writeLog)
    {
        ThrowHelper.ThrowIfNull(writeLog, nameof(writeLog));
        this.m_options = new EasyLoggerOptions { WriteLog = writeLog };
    }

    /// <inheritdoc/>
    public ILogger CreateLogger(string categoryName)
    {
        ThrowHelper.ThrowIfNull(categoryName, nameof(categoryName));
        if (Volatile.Read(ref this.m_disposed) != 0)
        {
            throw new ObjectDisposedException(nameof(EasyLoggerProvider));
        }
        return new EasyLogger(this, categoryName);
    }

    /// <inheritdoc/>
    public void SetScopeProvider(IExternalScopeProvider scopeProvider)
    {
        ThrowHelper.ThrowIfNull(scopeProvider, nameof(scopeProvider));
        Volatile.Write(ref this.m_scopeProvider, scopeProvider);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Interlocked.Exchange(ref this.m_disposed, 1);
    }

    /// <summary>更新后续日志使用的选项，可由宿主的选项监视器调用。</summary>
    public void UpdateOptions(EasyLoggerOptions options)
    {
        ThrowHelper.ThrowIfNull(options, nameof(options));
        this.m_options = Snapshot(options);
    }

    private static EasyLoggerOptions Snapshot(EasyLoggerOptions options) => new EasyLoggerOptions
    {
        WriteLog = options.WriteLog,
        IncludeScopes = options.IncludeScopes,
        UseUtcTimestamp = options.UseUtcTimestamp
    };

    private sealed class EasyLogger : ILogger
    {
        private readonly EasyLoggerProvider m_provider;
        private readonly string m_categoryName;

        public EasyLogger(EasyLoggerProvider provider, string categoryName)
        {
            this.m_provider = provider;
            this.m_categoryName = categoryName;
        }

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => Volatile.Read(ref this.m_provider.m_scopeProvider).Push(state);

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Trace && logLevel <= LogLevel.Critical
            && Volatile.Read(ref this.m_provider.m_disposed) == 0 && this.m_provider.m_options.WriteLog != null;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
        {
            if (!this.IsEnabled(logLevel))
            {
                return;
            }
            var options = this.m_provider.m_options;
            var entry = LoggerFormatter.Capture(this.m_categoryName, logLevel, eventId, state, exception, formatter,
                Volatile.Read(ref this.m_provider.m_scopeProvider), options.IncludeScopes, options.UseUtcTimestamp);
            options.WriteLog?.Invoke(entry);
        }
    }
}
