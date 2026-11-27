using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Botlings.Model;
using Botlings.Views;

namespace Botlings;

public partial class App : Application
{
    public static BotlingsConfig Config { get; set; } = null!;
    public static AgentRegistry Registry { get; set; } = null!;

    /// <summary>Shows only the splash and quits after it, to preview it without starting the app.</summary>
    public static bool SplashOnly { get; set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { } previewing && SplashOnly)
        {
            var preview = new SplashWindow();
            preview.Closed += (_, _) => previewing.Shutdown();
            previewing.MainWindow = preview;
        }
        else if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // The window is not the lifetime's MainWindow, so the app can start hidden and stay alive while hidden.
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var window = new MainWindow(Config, Registry);
            desktop.Exit += (_, _) => Config.Save();

            var toggle = new NativeMenuItem(AppMenu.Hide);
            void Sync() => toggle.Header = window.IsVisible ? AppMenu.Hide : AppMenu.Show;
            toggle.Click += (_, _) => { window.SetHidden(window.IsVisible); Sync(); };
            var layout = new NativeMenuItem(AppMenu.SwitchTo(window.Layout));
            layout.Click += (_, _) => window.ToggleLayout();
            window.LayoutChanged += () => layout.Header = AppMenu.SwitchTo(window.Layout);
            var forget = new NativeMenuItem(AppMenu.Forget);
            forget.Click += (_, _) => window.ForgetOffline();
            var config = new NativeMenuItem(AppMenu.OpenConfig);
            config.Click += (_, _) => window.OpenConfig();
            var quit = new NativeMenuItem(AppMenu.Quit);
            quit.Click += (_, _) => Quit();

            var tray = new TrayIcon
            {
                Icon = TrayIconImage.Create(),
                ToolTipText = BotlingsConfig.Profile is { } profile ? $"Botlings ({profile})" : "Botlings",
                Menu = new NativeMenu { Items = { toggle, layout, forget, config, new NativeMenuItemSeparator(), quit } },
            };
            tray.Clicked += (_, _) => { window.SetHidden(window.IsVisible); Sync(); };
            window.PropertyChanged += (_, e) => { if (e.Property == Visual.IsVisibleProperty) Sync(); };
            TrayIcon.SetIcons(this, [tray]);

            new SplashWindow().Show();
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
