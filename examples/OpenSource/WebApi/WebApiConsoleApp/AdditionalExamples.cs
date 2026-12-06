using System.Buffers;
using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TouchSocket.Core;
using TouchSocket.Sockets;
using TouchSocket.Http;
using TouchSocket.Rpc;
using TouchSocket.WebApi;
using TouchSocket.WebApi.Swagger;

namespace WebApiConsoleApp;

internal static class AdditionalExamples
{
    #region WebAPI与Swagger请求
    public static async Task RunWebApiAsync()
    {
        using var service = new HttpService();
        await service.SetupAsync(new TouchSocketConfig()
            .SetListenIPHosts("127.0.0.1:0")
            .ConfigureContainer(services => services.AddRpcStore(store => store.RegisterServer<DemoApi>()))
            .ConfigurePlugins(plugins =>
            {
                plugins.UseWebApi();
                plugins.UseSwagger();
                plugins.UseDefaultHttpServicePlugin();
            }));
        await service.StartAsync();
        try
        {
            var port = ((IPEndPoint)service.Monitors.Single().Socket.LocalEndPoint).Port;
            using var client = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            var result = await client.GetStringAsync($"http://127.0.0.1:{port}/pro/add?left=19&right=23");
            if (result.Trim() != "42") throw new InvalidDataException("WebAPI response mismatch: " + result);
            Console.WriteLine("WEBAPI_PASS");
        }
        finally { await service.StopAsync(); }
    }
    #endregion

    #region WebAPI定义服务
    public sealed class DemoApi : SingletonRpcServer
    {
        [Router("/pro/add")]
        [WebApi(Method = HttpMethodType.Get)]
        public int Add(int left, int right) => left + right;
    }
    #endregion
}
