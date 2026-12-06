using System.Net;
using TouchSocket.Core;
using TouchSocket.Http;
using TouchSocket.Sockets;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        try
        {
            if (args.Contains("--verify")) await VerifyAsync();
            else await RunServerAsync(args);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"HTTP_ERROR {ex.Message}");
            return 1;
        }
    }

    private static async Task RunServerAsync(string[] args)
    {
        #region HTTP快速开始启动可访问服务
        var port = args.Length > 0 ? int.Parse(args[0]) : 7789;
        using var service = new HttpService();
        await service.SetupAsync(new TouchSocketConfig()
            .SetListenIPHosts($"127.0.0.1:{port}")
            .ConfigurePlugins(plugins =>
            {
                plugins.Add<HelloHttpPlugin>();
                plugins.UseDefaultHttpServicePlugin();
            }));
        await service.StartAsync();
        var actualPort = ((IPEndPoint)service.Monitors.Single().Socket.LocalEndPoint!).Port;
        Console.WriteLine($"HTTP_READY {actualPort}");
        Console.WriteLine($"访问 http://127.0.0.1:{actualPort}/hello；按 Enter 停止。");
        try
        {
            await Console.In.ReadLineAsync();
        }
        finally
        {
            await service.StopAsync();
        }
        #endregion
    }

    private static async Task VerifyAsync()
    {
        #region HTTP快速开始自动验证响应
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var service = new HttpService();
        await service.SetupAsync(new TouchSocketConfig()
            .SetListenIPHosts("127.0.0.1:0")
            .ConfigurePlugins(plugins =>
            {
                plugins.Add<HelloHttpPlugin>();
                plugins.UseDefaultHttpServicePlugin();
            }));
        await service.StartAsync(timeout.Token);
        try
        {
            var port = ((IPEndPoint)service.Monitors.Single().Socket.LocalEndPoint!).Port;
            using var client = new System.Net.Http.HttpClient();
            using var response = await client.GetAsync($"http://127.0.0.1:{port}/hello", timeout.Token);
            var body = await response.Content.ReadAsStringAsync(timeout.Token);
            if (response.StatusCode != System.Net.HttpStatusCode.OK || body != "Hello TouchSocket")
                throw new InvalidDataException($"HTTP 响应错误：{response.StatusCode} {body}");
            using var missing = await client.GetAsync($"http://127.0.0.1:{port}/missing", timeout.Token);
            if (missing.StatusCode != System.Net.HttpStatusCode.NotFound)
                throw new InvalidDataException($"默认路由应返回 404，实际为 {missing.StatusCode}");
            Console.WriteLine("HTTP_PASS GET /hello=200; GET /missing=404");
        }
        finally
        {
            await service.StopAsync();
        }
        #endregion
    }
}

#region HTTP快速开始定义请求插件
internal sealed class HelloHttpPlugin : PluginBase, IHttpPlugin
{
    public async Task OnHttpRequest(IHttpSessionClient client, HttpContextEventArgs e)
    {
        if (e.Context.Request.IsGet() && e.Context.Request.UrlEquals("/hello"))
        {
            await e.Context.Response.SetStatusWithSuccess().FromText("Hello TouchSocket").AnswerAsync();
            return;
        }
        await e.InvokeNext();
    }
}
#endregion
