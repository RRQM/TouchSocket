using TouchSocket.Core;
namespace MqttRpcDispatchProxyConsoleApp;
internal static partial class Program
{
    private static async Task Main(string[] args)
    {
        var commands = new ConsoleAction();
        commands.OnException += exception => throw new InvalidOperationException("Example failed.", exception);
        commands.Add("mqttrpc-1", "MQTTRPC：StartMqttRpcServerAsync", MqttRpcExamples.StartMqttRpcServerAsync);
        commands.Add("mqttrpc-2", "MQTTRPC：StartMqttRpcClientAsync", MqttRpcExamples.StartMqttRpcClientAsync);
        commands.Add("mqttrpc-3", "MQTTRPC：RunMqttRpcDemoAsync", MqttRpcExamples.RunMqttRpcDemoAsync);
        commands.Add("mqtt-rpc", "MQTTRPC：RunMqttRpcProxyDemoAsync", MqttRpcExamples.RunMqttRpcProxyDemoAsync);
        RegisterRoles(commands);
        if (args.Length == 0 || args[0] == "--list") { commands.ShowAll(); return; }
        if (!await commands.RunAsync(args[0])) throw new ArgumentException("Unknown example command: " + args[0]);
    }
    static partial void RegisterRoles(ConsoleAction commands);
}
