using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using BotHeads.Model;
using BotHeads.Views;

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
        {
            // The window is not the lifetime's MainWindow, so the app can start hidden and stay alive while hidden.
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var window = new MainWindow(Config, Registry);
            desktop.Exit += (_, _) => Config.Save();

            var toggle = new NativeMenuItem("Hide BotHeads");
            void Sync() => toggle.Header = window.IsVisible ? "Hide BotHeads" : "Show BotHeads";
            toggle.Click += (_, _) => { window.SetHidden(window.IsVisible); Sync(); };
            var quit = new NativeMenuItem("Quit");
            quit.Click += (_, _) => Quit();

            var tray = new TrayIcon
            {
                Icon = TrayIconImage.Create(),
                ToolTipText = BotHeadsConfig.Profile is { } profile ? $"BotHeads ({profile})" : "BotHeads",
                Menu = new NativeMenu { Items = { toggle, quit } },
            };
            tray.Clicked += (_, _) => { window.SetHidden(window.IsVisible); Sync(); };
            window.PropertyChanged += (_, e) => { if (e.Property == Visual.IsVisibleProperty) Sync(); };
            TrayIcon.SetIcons(this, [tray]);

            if (!Config.Hidden)
                window.Show();
            Sync();
        }

        base.OnFrameworkInitializationCompleted();
    }

    public static void Quit()
    {
        if (Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
    }
}
