// ------------------------------------------------------------------------------
// 此代码版权（除特别声明或在XREF结尾的命名空间的代码）归作者本人若汝棋茗所有
// 源代码使用协议遵循本仓库的开源协议及附加协议，若本仓库没有设置，则按MIT开源协议授权
// CSDN博客：https://blog.csdn.net/qq_40374647
// 哔哩哔哩视频：https://space.bilibili.com/94253567
// Gitee源代码仓库：https://gitee.com/RRQM_Home
// Github源代码仓库：https://github.com/RRQM
// API首页：https://touchsocket.net/
// 交流QQ群：234762506
// 感谢您的下载和使用
// ------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;
using TouchSocket.Core;

namespace LoggerConsoleApp;

internal class Program
{
    private static async Task Main(string[] args)
    {
        await ConfigurationExamples.RunStandaloneAsync();
        ConfigurationExamples.RunHostFiltering();
        await ConfigurationExamples.RunMultipleProvidersAsync();
        TestConsoleLogger();
        TestFileLogger();
        TestFileLogger_MaxSize();
        TestFileLogger_Folder();
        TestFileLogger_FolderByLogLevel();
        TestEasyLogger();
        new MyLogger().LogInformation("Custom logger message");
    }

    private static void TestConsoleLogger()
    {
        #region 日志控制台日志记录器使用
        using var provider = new EasyLoggerProvider(entry => Console.WriteLine(entry.ToString()));
        var logger = provider.CreateLogger(nameof(Program));
        logger.LogInformation("Message");
        logger.LogWarning("Warning");
        logger.LogError("Error");
        #endregion
    }

    private static void TestFileLogger()
    {
        #region 日志文件日志记录器默认配置
        using var provider = new FileLoggerProvider(new FileLoggerOptions());
        var logger = provider.CreateLogger(nameof(Program));
        logger.LogInformation("Message");
        logger.LogWarning("Warning");
        logger.LogError("Error");
        #endregion
    }

    private static void TestFileLogger_MaxSize()
    {
        #region 日志文件日志记录器配置文件大小
        using var provider = new FileLoggerProvider(new FileLoggerOptions
        {
            FileSizeLimitBytes = 1024 * 1024 * 2
        });
        provider.CreateLogger(nameof(Program)).LogInformation("File size limit: 2 MiB");
        #endregion
    }

    private static void TestFileLogger_Folder()
    {
        #region 日志文件日志记录器配置文件路径默认
        using var provider = new FileLoggerProvider(new FileLoggerOptions
        {
            DirectoryPath = Path.Combine("logs", DateTime.Now.ToString("yyyy-MM-dd"))
        });
        provider.CreateLogger(nameof(Program)).LogInformation("Date folder message");
        #endregion
    }

    private static void TestFileLogger_FolderByLogLevel()
    {
        #region 日志文件日志记录器配置文件路径按日志类型
        foreach (var level in new[] { LogLevel.Information, LogLevel.Warning, LogLevel.Error })
        {
            using var provider = new FileLoggerProvider(new FileLoggerOptions
            {
                DirectoryPath = Path.Combine("logs", DateTime.Now.ToString("yyyy-MM-dd"), level.ToString())
            });
            provider.CreateLogger(nameof(Program)).Log(level, "Level folder message");
        }
        #endregion
    }

    private static void TestEasyLogger()
    {
        #region 日志简易日志记录器使用
        using var provider = new EasyLoggerProvider(entry => LoggerOutput(entry.ToString()));
        var logger = provider.CreateLogger(nameof(Program));
        logger.LogInformation("Message");
        logger.LogWarning("Warning");
        logger.LogError("Error");
        #endregion
    }

    #region 日志简易日志记录器回调方法
    private static void LoggerOutput(string loggerString) => Console.WriteLine(loggerString);
    #endregion
}

#region 日志自定义日志记录器
internal class MyLogger : ILogger
{
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Debug && logLevel < LogLevel.None;
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (this.IsEnabled(logLevel))
        {
            Console.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss.ffff} [{logLevel}] {formatter(state, exception)} {exception}");
        }
    }
}
#endregion
