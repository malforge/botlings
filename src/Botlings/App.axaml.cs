using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Botlings.Model;
using Botlings.Server;
using Microsoft.AspNetCore.Builder;
using Botlings.Views;

namespace Botlings;

public partial class App : Application
{
    public static BotlingsConfig Config { get; set; } = null!;
    public static AgentRegistry Registry { get; set; } = null!;

    /// <summary>The server for hooks, MCP and peers; replaced when the network settings change.</summary>
    public static WebApplication Server { get; set; } = null!;

    /// <summary>Applies changed network settings: stops the server and starts it again with the config as it now is.</summary>
    public static async Task RestartServerAsync()
    {
        var old = Server;
        await Task.Run(() => old.StopAsync());
        Server = await Task.Run(() => ServerHost.StartAsync(Config, Registry));
    }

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
            var outfits = new NativeMenu();
            void FillOutfits()
            {
                outfits.Items.Clear();
                NativeMenuItem Choice(string header, string? id)
                {
                    var item = new NativeMenuItem(header) { ToggleType = MenuItemToggleType.Radio, IsChecked = string.Equals(window.OutfitId, id, StringComparison.OrdinalIgnoreCase) };
                    item.Click += (_, _) => window.SetOutfit(id);
                    return item;
                }
                outfits.Items.Add(Choice(AppMenu.NoOutfit, null));
                foreach (var s in MainWindow.Outfits())
                    outfits.Items.Add(Choice(s.Name, s.Id));
                outfits.Items.Add(new NativeMenuItemSeparator());
                var open = new NativeMenuItem(AppMenu.OpenOutfits);
                open.Click += (_, _) => MainWindow.OpenOutfitsFolder();
                outfits.Items.Add(open);
            }
            FillOutfits();
            outfits.Opening += (_, _) => FillOutfits();
            window.OutfitChanged += FillOutfits;
            var outfit = new NativeMenuItem(AppMenu.Outfit) { Menu = outfits };
            var activeOnly = new NativeMenuItem(AppMenu.ActiveOnly) { ToggleType = MenuItemToggleType.CheckBox, IsChecked = window.ActiveOnly };
            activeOnly.Click += (_, _) => window.SetActiveOnly(!window.ActiveOnly);
            window.ActiveOnlyChanged += () => activeOnly.IsChecked = window.ActiveOnly;
            var forget = new NativeMenuItem(AppMenu.Forget);
            forget.Click += (_, _) => window.ForgetOffline();
            var settings = new NativeMenuItem(AppMenu.Settings);
            settings.Click += (_, _) => window.OpenSettings();
            var instance = new NativeMenuItem(AppMenu.NewInstance);
            instance.Click += (_, _) => MainWindow.NewInstance();
            var config = new NativeMenuItem(AppMenu.OpenConfig);
            config.Click += (_, _) => window.OpenConfig();
            var quit = new NativeMenuItem(AppMenu.Quit);
            quit.Click += (_, _) => Quit();

            var tray = new TrayIcon
            {
                Icon = TrayIconImage.Create(),
                ToolTipText = BotlingsConfig.Profile is { } profile ? $"Botlings ({profile})" : "Botlings",
                Menu = new NativeMenu { Items = { toggle, layout, outfit, activeOnly, forget, new NativeMenuItemSeparator(), settings, instance, config, new NativeMenuItemSeparator(), quit } },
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
