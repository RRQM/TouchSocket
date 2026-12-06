using TouchSocket.Core;
namespace SemiConsoleApp;
internal static partial class Program
{
    private static async Task Main(string[] args)
    {
        var commands = new ConsoleAction();
        commands.OnException += exception => throw new InvalidOperationException("Example failed.", exception);
        commands.Add("semi-server", "SEMI：StartHsmsPassiveServiceAsync", SemiExamples.StartHsmsPassiveServiceAsync);
        commands.Add("semi-client", "SEMI：StartHsmsActiveClientAsync", SemiExamples.StartHsmsActiveClientAsync);
        commands.Add("semi-codec", "SECS-II 数据项编解码", () => Task.Run(SemiExamples.ParseSecsItemFromBytes));
        RegisterRoles(commands);
        if (args.Length == 0 || args[0] == "--list") { commands.ShowAll(); return; }
        if (!await commands.RunAsync(args[0])) throw new ArgumentException("Unknown example command: " + args[0]);
    }
    static partial void RegisterRoles(ConsoleAction commands);
}
