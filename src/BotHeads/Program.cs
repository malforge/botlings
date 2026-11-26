using Avalonia;
using BotHeads.Model;
using BotHeads.Platform;
using BotHeads.Server;

namespace BotHeads;

class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        BotHeadsConfig.Profile = ProfileArgument(args) ?? Environment.GetEnvironmentVariable("BOTHEADS_PROFILE");
        App.Config = BotHeadsConfig.Load();
        App.Registry = new AgentRegistry(App.Config, AgentRegistry.DefaultStatePath);
        var server = ServerHost.StartAsync(App.Config, App.Registry).GetAwaiter().GetResult();
        MacDisplay.WaitUntilAwake();

        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            server.StopAsync().GetAwaiter().GetResult();
        }
    }

    static string? ProfileArgument(string[] args)
    {
        var i = Array.IndexOf(args, "--profile");
        return i >= 0 && i + 1 < args.Length && args[i + 1].Length > 0 ? args[i + 1] : null;
    }

    // Used by the visual designer as well.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new MacOSPlatformOptions { ShowInDock = false })
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();
}
