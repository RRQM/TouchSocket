using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TouchSocket.Core;
using TouchSocket.Sockets;

namespace LoggerConsoleApp;

internal static class ConfigurationExamples
{
    internal static async Task RunStandaloneAsync()
    {
        #region 日志独立程序注册控制台
        using var client = new TouchSocket.Sockets.TcpClient();
        await client.SetupAsync(new TouchSocketConfig()
            .ConfigureContainer(services => services.AddConsoleLogger()));
        client.Logger.LogInformation("独立程序无需先调用 AddLogging");
        #endregion
    }

    internal static void RunHostFiltering()
    {
        #region 日志宿主工厂过滤
        var services = new ServiceCollection();
        services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Warning));
        services.AddConsoleLogger();
        using var provider = services.BuildServiceProvider();
        var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("HostDemo");
        logger.LogInformation("此消息被宿主过滤");
        logger.LogWarning("此消息经过宿主工厂输出");
        #endregion
    }

    internal static async Task RunMultipleProvidersAsync()
    {
        #region 日志独立程序多个提供器
        using var client = new TouchSocket.Sockets.TcpClient();
        await client.SetupAsync(new TouchSocketConfig().ConfigureContainer(services =>
        {
            services.AddConsoleLogger();
            services.AddFileLogger();
        }));
        client.Logger.LogInformation("同时输出到控制台和文件");
        #endregion
        LogStructured(client.Logger, "client-01", Guid.NewGuid().ToString("N"));
    }

    private static void LogStructured(ILogger logger, string clientId, string requestId)
    {
        #region 日志结构化字段与异常
        logger.LogInformation("客户端 {ClientId} 已连接", clientId);
        using (logger.BeginScope("RequestId={RequestId}", requestId))
        {
            try
            {
                // 示例故意抛出异常，演示保留异常对象和堆栈的日志写法。
                throw new InvalidOperationException("示例请求处理失败");
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "处理客户端 {ClientId} 的请求失败", clientId);
            }
        }
        #endregion
    }
}
