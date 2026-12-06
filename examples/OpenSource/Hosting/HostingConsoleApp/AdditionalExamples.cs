using System.Buffers;
using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TouchSocket.Core;
using TouchSocket.Sockets;
using Microsoft.Extensions.Hosting;

namespace HostingConsoleApp;

internal static class AdditionalExamples
{
    #region GenericHost生命周期
    public static async Task RunHostingAsync()
    {
        using var host = Host.CreateDefaultBuilder()
            .ConfigureServices(services => services.AddTcpService(config => config.SetListenIPHosts("127.0.0.1:0")))
            .Build();
        await host.StartAsync();
        var service = host.Services.GetRequiredService<ITcpService>();
        if (service.ServerState != ServerState.Running) throw new InvalidOperationException("Hosted TCP service did not start.");
        await host.StopAsync();
        if (service.ServerState != ServerState.Stopped) throw new InvalidOperationException("Hosted TCP service did not stop.");
        Console.WriteLine("HOSTING_PASS");
    }
    #endregion
}
