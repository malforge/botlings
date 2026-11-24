using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using BotHeads.Model;

namespace BotHeads;

public partial class App : Application
{
    public static BotHeadsConfig Config { get; set; } = null!;
    public static AgentRegistry Registry { get; set; } = null!;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow(Config, Registry);

        base.OnFrameworkInitializationCompleted();
    }
}
