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

using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TouchSocket.Core;
using TouchSocket.Sockets;

[assembly: log4net.Config.XmlConfigurator(ConfigFile = "App.config", Watch = true)]

namespace Log4netConsoleApp;

internal class Program
{
    private static async Task Main(string[] args)
    {
        using var service = await CreateService();
        if (!Console.IsInputRedirected)
        {
            Console.ReadKey();
        }
    }

    private static async Task<TcpService> CreateService()
    {
        var service = new TcpService();
        service.Received = async (client, e) =>
        {
            var mes = e.Memory.Span.ToString(Encoding.UTF8);
            service.Logger.LogInformation("服务器已从{ClientId}接收到信息：{Message}", client.Id, mes);
            await client.SendAsync(mes);
        };
        await service.SetupAsync(new TouchSocketConfig()
            .SetListenIPHosts(7789)
            .ConfigureContainer(services =>
            {
                #region 日志容器配置文件日志
                services.AddLogging(builder => builder
                    .SetMinimumLevel(LogLevel.Debug)
                    .AddFileLogger(options => options.FileSizeLimitBytes = 1024 * 1024));
                #endregion

                #region 日志容器配置多日志记录器
                services.AddConsoleLogger();
                services.AddLogging(builder => builder.AddProvider(new Mylog4netLoggerProvider()));
                #endregion
            }));
        await service.StartAsync();
        service.Logger.LogInformation("服务器成功启动");
        return service;
    }
}

#region 日志Log4net自定义日志记录器
internal sealed class Mylog4netLoggerProvider : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new Mylog4netLogger(categoryName);
    public void Dispose() { } // log4net 的仓库由应用维护，提供器不关闭全局仓库。
}

internal sealed class Mylog4netLogger : ILogger
{
    private readonly log4net.ILog m_logger;
    public Mylog4netLogger(string categoryName) => this.m_logger = log4net.LogManager.GetLogger(categoryName);
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => logLevel switch
    {
        LogLevel.Trace or LogLevel.Debug => this.m_logger.IsDebugEnabled,
        LogLevel.Information => this.m_logger.IsInfoEnabled,
        LogLevel.Warning => this.m_logger.IsWarnEnabled,
        LogLevel.Error => this.m_logger.IsErrorEnabled,
        LogLevel.Critical => this.m_logger.IsFatalEnabled,
        _ => false
    };

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (!this.IsEnabled(logLevel)) return;
        var message = formatter(state, exception);
        switch (logLevel)
        {
            case LogLevel.Trace:
            case LogLevel.Debug: this.m_logger.Debug(message, exception); break;
            case LogLevel.Information: this.m_logger.Info(message, exception); break;
            case LogLevel.Warning: this.m_logger.Warn(message, exception); break;
            case LogLevel.Error: this.m_logger.Error(message, exception); break;
            case LogLevel.Critical: this.m_logger.Fatal(message, exception); break;
        }
    }
}
#endregion
