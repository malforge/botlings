using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Botlings.Model;
using Botlings.Platform;
using Botlings.Views;

namespace Botlings;

public partial class MainWindow : Window
{
    readonly BotlingsConfig _config;
    readonly AgentRegistry _registry;
    readonly Dictionary<string, Botling> _botlings = new(StringComparer.OrdinalIgnoreCase);
    readonly Stopwatch _clock = Stopwatch.StartNew();
    /// <summary>Scales every botling's motion; the overlay sits in view all day and should stay calm.</summary>
    const double AnimationSpeed = 0.6;

    /// <summary>The most frames a second the strip draws; motion this calm needs no more, and each frame costs.</summary>
    const double MaxFps = 30;

    readonly FrameLoop _animation;
    /// <summary>Sets the frame loop going again once something moves; the loop stops itself when nothing does.</summary>
    readonly DispatcherTimer _wake;
    readonly DispatcherTimer _savePosition;
    /// <summary>Hides botlings that have gone quiet: no hook or event marks the end of an active window, so it runs on a cadence.</summary>
    readonly DispatcherTimer _quietCheck;
    Point? _pressedAt;
    PointerPressedEventArgs? _press;
    int _pressClicks;

    public MainWindow() : this(new BotlingsConfig(), new AgentRegistry(new BotlingsConfig())) { }

    public MainWindow(BotlingsConfig config, AgentRegistry registry)
    {
        _config = config;
        InitializeComponent();
        if (BotlingsConfig.Profile is { } profile)
            Title = $"Botlings ({profile})";

        _outfit = OutfitFor(config.Outfit);
        _outfitWatcher = new OutfitWatcher([BotlingsConfig.BundledOutfits, BotlingsConfig.UserOutfits], TimeSpan.FromMilliseconds(400),
            () => Dispatcher.UIThread.Post(ReloadOutfit));
        // The server is already taking hooks and peer pushes, so listen before listing, or a change in between is lost;
        // and show each botling as it is when the change is handled, so a change queued earlier never undoes a later one.
        registry.Changed += agent => Dispatcher.UIThread.Post(() =>
        {
            if (registry.Find(agent.Key) is { } latest)
                Show(latest);
        });
        registry.Removed += key => Dispatcher.UIThread.Post(() => Forget(key));
        foreach (var agent in registry.All())
            Show(agent);
        ApplyScale(BotlingScale.Snap(config.Scale));
        Lineup.Orientation = config.Layout == BotlingLayout.Vertical ? Orientation.Vertical : Orientation.Horizontal;
        _registry = registry;
        ContextMenu = BuildMenu();

        _animation = new FrameLoop(this, MaxFps, Animate);
        _wake = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (_, _) =>
        {
            if (_botlings.Values.Any(h => h.IsVisible && h.Animated && !h.Dozing))
                _animation.Start();
        });
        _wake.Start();
        _quietCheck = new DispatcherTimer(TimeSpan.FromSeconds(30), DispatcherPriority.Background, (_, _) => RevealAll()) { IsEnabled = config.ActiveOnly };
        Opened += (_, _) => _animation.Start();

        Opened += (_, _) => MacWindow.FloatOverAllSpaces(this);

        if (config.WindowX is { } x && config.WindowY is { } y)
            Position = new PixelPoint((int)x, (int)y);
        else
            Opened += (_, _) => Dispatcher.UIThread.Post(PlaceHome, DispatcherPriority.Background);

        _savePosition = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) =>
        {
            _savePosition!.Stop();
            _config.Save();
        });

        PointerPressed += OnPointerPressed;
        PointerMoved += OnPointerMoved;
        PointerReleased += OnPointerReleased;
        PositionChanged += (_, e) =>
        {
            _config.WindowX = e.Point.X;
            _config.WindowY = e.Point.Y;
            _savePosition.Stop();
            _savePosition.Start();
        };
        Closing += (_, _) => _config.Save();
        Closed += (_, _) => _outfitWatcher.Dispose();
        Opened += (_, _) => PowerEvents.Watch(this);
    }

    void PlaceHome()
    {
        if (Home(Screens.Primary) is { } target)
            Position = target;
    }

    /// <summary>The <see cref="HomeSpot"/> on a screen for the current layout.</summary>
    PixelPoint? Home(Screen? screen)
    {
        if (screen is null)
            return null;
        var units = PositionUnitsPerDip();
        return HomeSpot.For(screen.WorkingArea, PixelSize.FromSize(Bounds.Size, units), _config.Layout, (int)Math.Round(8 * units),
            slot: BotlingsConfig.Profile is null ? 0 : 1);
    }

    DispatcherTimer? _glide;
    Action? _glideDone;

    /// <summary>Slides the strip to its home spot on the screen it is on.</summary>
    void GlideHome()
    {
        if (Home(Screens.ScreenFromWindow(this) ?? Screens.Primary) is { } target)
            Glide(target, 1, 1, 0.45);
    }

    /// <summary>Moves, fades and scales the strip, easing out; a newer glide or a drag cuts the running one short.</summary>
    void Glide(PixelPoint target, double opacity, double scale, double seconds, Action? done = null)
    {
        FinishGlide();
        var from = Position;
        var fromOpacity = Opacity;
        var fromScale = (Root.RenderTransform as ScaleTransform)?.ScaleX ?? 1;
        var clock = Stopwatch.StartNew();
        _glideDone = done;
        _glide = new DispatcherTimer(TimeSpan.FromMilliseconds(15), DispatcherPriority.Render, (_, _) =>
        {
            var t = Math.Min(1, clock.Elapsed.TotalSeconds / seconds);
            var eased = 1 - Math.Pow(1 - t, 3);
            Position = new PixelPoint(
                from.X + (int)Math.Round((target.X - from.X) * eased),
                from.Y + (int)Math.Round((target.Y - from.Y) * eased));
            Opacity = fromOpacity + (opacity - fromOpacity) * eased;
            SetShrink(fromScale + (scale - fromScale) * eased);
            if (t >= 1)
                FinishGlide();
        });
        _glide.Start();
    }

    void SetShrink(double scale) => Root.RenderTransform = scale >= 1 ? null : new ScaleTransform(scale, scale);

    void FinishGlide()
    {
        _glide?.Stop();
        _glide = null;
        var done = _glideDone;
        _glideDone = null;
        done?.Invoke();
    }

    /// <summary>Where the strip shrinks into: its centre on the tray icon's corner of the screen it is on.</summary>
    PixelPoint TrayTarget(PixelPoint rest)
    {
        if ((Screens.ScreenFromWindow(this) ?? Screens.Primary) is not { } screen)
            return rest;
        var corner = TrayCorner.For(screen.Bounds, screen.WorkingArea, OperatingSystem.IsMacOS());
        var size = PixelSize.FromSize(Bounds.Size, PositionUnitsPerDip());
        return new PixelPoint(corner.X - size.Width / 2, corner.Y - size.Height / 2);
    }

    PixelPoint? _rest;
    const double TraySeconds = 0.6, IconScale = 0.1;

    void Show(AgentSnapshot agent)
    {
        if (!_botlings.TryGetValue(agent.Key, out var botling))
        {
            botling = new Botling(agent) { Outfit = _outfit };
            _botlings[agent.Key] = botling;
            Place(botling);
            Reveal(botling);
            FitAroundCentre();
            return;
        }
        botling.Agent = agent;
        Place(botling);
        if (Reveal(botling))
            FitAroundCentre();
        // A change can set a botling moving; start at once rather than at the next wake-up.
        if (botling.IsVisible && botling.Animated)
            _animation?.Start();
    }

    /// <summary>Shows or hides the botling by the active-only filter; true if that changed whether it shows.</summary>
    bool Reveal(Botling botling)
    {
        var show = !_config.ActiveOnly || AgentActivity.IsActive(botling.Agent, DateTimeOffset.Now, _config.ActiveWindow);
        if (botling.IsVisible == show)
            return false;
        botling.IsVisible = show;
        return true;
    }

    /// <summary>Applies the active-only filter to every botling, resizing the strip if any changed.</summary>
    void RevealAll()
    {
        var changed = false;
        foreach (var botling in _botlings.Values)
            changed |= Reveal(botling);
        if (changed)
            FitAroundCentre();
    }

    /// <summary>Raised when the active-only filter is switched, so the tray menu can move its check mark.</summary>
    public event Action? ActiveOnlyChanged;

    /// <summary>Whether the strip shows only active botlings.</summary>
    public bool ActiveOnly => _config.ActiveOnly;

    /// <summary>Shows only active botlings, or every botling.</summary>
    public void SetActiveOnly(bool activeOnly)
    {
        if (activeOnly == _config.ActiveOnly)
            return;
        _config.ActiveOnly = activeOnly;
        _config.Save();
        _quietCheck.IsEnabled = activeOnly;
        RevealAll();
        ActiveOnlyChanged?.Invoke();
    }

    void ApplyScale(double scale)
    {
        _config.Scale = scale;
        Zoom.LayoutTransform = new ScaleTransform(scale, scale);
        Remote.CanGrow = scale < BotlingScale.Largest;
        Remote.CanShrink = scale > BotlingScale.Smallest;
    }

    /// <summary>Resizes the botlings, keeping the remote where it is on screen.</summary>
    public void Resize(double scale)
    {
        if (scale == _config.Scale)
            return;
        ApplyScale(scale);
        _config.Save();
        FitAroundCentre();
    }

    /// <summary>
    /// How far <see cref="Window.Position"/> moves per device-independent pixel. Read from the window itself, because
    /// it does not follow RenderScaling on a macOS Retina screen, where scaling by it doubles every shift.
    /// </summary>
    double PositionUnitsPerDip()
    {
        var origin = this.PointToScreen(new Point(0, 0));
        var far = this.PointToScreen(new Point(100, 0));
        var units = (far.X - origin.X) / 100.0;
        return units > 0 ? units : RenderScaling;
    }

    /// <summary>
    /// Resizes the window to its content around its current centre, so the remote stays put above the botlings. Size
    /// and position are set in one step: left to SizeToContent, macOS applies the new frame some time later, and until
    /// then clicks on the remote land on whatever the stale frame has under them.
    /// </summary>
    void FitAroundCentre()
    {
        if (!IsVisible || Bounds.Width <= 0)
            return;
        var units = PositionUnitsPerDip();
        var centre = Position.X + Bounds.Width * units / 2;
        Root.Measure(Size.Infinity);
        var size = Root.DesiredSize;
        if (size.Width == Bounds.Width && size.Height == Bounds.Height)
            return;
        SizeToContent = SizeToContent.Manual;
        Width = size.Width;
        Height = size.Height;
        Position = new PixelPoint((int)Math.Round(centre - size.Width * units / 2), Position.Y);
        SizeToContent = SizeToContent.WidthAndHeight;
    }

    OutfitArt? _outfit;
    readonly OutfitWatcher _outfitWatcher;

    /// <summary>Raised when the outfit changes, so the tray menu can move its check mark.</summary>
    public event Action? OutfitChanged;

    public string? OutfitId => _outfit?.Files.Id;

    /// <summary>The outfits on this machine, read afresh so a folder dropped in shows up the next time a menu opens.</summary>
    public static IReadOnlyList<OutfitFiles> Outfits() => OutfitFolder.Discover(BotlingsConfig.BundledOutfits, BotlingsConfig.UserOutfits);

    static OutfitArt? OutfitFor(string? id) =>
        id is null ? null : Outfits().FirstOrDefault(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) is { } files ? new OutfitArt(files) : null;

    /// <summary>Dresses every botling in the outfit of that folder name, or in none for null.</summary>
    public void SetOutfit(string? id)
    {
        _outfit = OutfitFor(id);
        _config.Outfit = _outfit?.Files.Id;
        _config.Save();
        foreach (var botling in _botlings.Values)
            botling.Outfit = _outfit;
        OutfitChanged?.Invoke();
    }

    /// <summary>
    /// Reads the chosen outfit afresh after its files change. An outfit whose folder is gone leaves the botlings undressed, and
    /// stays chosen, so it comes back with its folder.
    /// </summary>
    void ReloadOutfit()
    {
        _outfit = OutfitFor(_config.Outfit);
        foreach (var botling in _botlings.Values)
            botling.Outfit = _outfit;
        OutfitChanged?.Invoke();
    }

    public static void OpenOutfitsFolder()
    {
        Directory.CreateDirectory(BotlingsConfig.UserOutfits);
        Process.Start(new ProcessStartInfo(BotlingsConfig.UserOutfits) { UseShellExecute = true });
    }

    /// <summary>The outfit choices as menu items: none, each outfit found, and the folder to add more to.</summary>
    Control[] OutfitItems()
    {
        MenuItem Choice(string header, string? id)
        {
            var item = new MenuItem { Header = header, ToggleType = MenuItemToggleType.Radio, IsChecked = string.Equals(OutfitId, id, StringComparison.OrdinalIgnoreCase) };
            item.Click += (_, _) => SetOutfit(id);
            return item;
        }
        var open = new MenuItem { Header = AppMenu.OpenOutfits };
        open.Click += (_, _) => OpenOutfitsFolder();
        return [Choice(AppMenu.NoOutfit, null), .. Outfits().Select(s => Choice(s.Name, s.Id)), new Separator(), open];
    }

    /// <summary>Raised when the layout changes, so the tray menu can relabel its switch.</summary>
    public event Action? LayoutChanged;

    public BotlingLayout Layout => _config.Layout;

    /// <summary>Lines the botlings up in a row or a column, keeping the remote where it is on screen.</summary>
    public void SetLayout(BotlingLayout layout)
    {
        if (layout == _config.Layout)
            return;
        _config.Layout = layout;
        _config.Save();
        Lineup.Orientation = layout == BotlingLayout.Vertical ? Orientation.Vertical : Orientation.Horizontal;
        FitAroundCentre();
        LayoutChanged?.Invoke();
    }

    public void ToggleLayout() =>
        SetLayout(_config.Layout == BotlingLayout.Vertical ? BotlingLayout.Horizontal : BotlingLayout.Vertical);

    /// <summary>Shows or hides the whole app; hidden, only the tray icon is left.</summary>
    public void SetHidden(bool hidden)
    {
        _config.Hidden = hidden;
        _config.Save();
        if (hidden)
        {
            if (!IsVisible)
                return;
            var rest = _rest ?? Position;
            _rest = rest;
            Glide(TrayTarget(rest), 0, IconScale, TraySeconds, () =>
            {
                Hide();
                Position = rest;
                Opacity = 1;
                SetShrink(1);
                _rest = null;
            });
        }
        else
        {
            if (IsVisible && _glide is null)
                return;
            var rest = _rest ?? Position;
            _rest = rest;
            FinishGlide();
            Position = TrayTarget(rest);
            Opacity = 0;
            SetShrink(IconScale);
            Show();
            Glide(rest, 1, 1, TraySeconds, () => _rest = null);
        }
    }

    /// <summary>Keeps the botling at its <see cref="AgentOrder"/> place, so every machine shows the strip in the same order.</summary>
    void Place(Botling botling)
    {
        var others = Lineup.Children.OfType<Botling>().Where(h => h != botling);
        var index = others.Count(h => AgentOrder.Comparer.Compare(h.Agent, botling.Agent) < 0);
        var current = Lineup.Children.IndexOf(botling);
        if (current == index)
            return;
        if (current >= 0)
            Lineup.Children.RemoveAt(current);
        Lineup.Children.Insert(index, botling);
    }

    /// <summary>Draws the next frame of every moving botling; false when nothing moves, so the loop can rest.</summary>
    bool Animate()
    {
        var t = _clock.Elapsed.TotalSeconds;
        // Sleeping botlings ride along on frames drawn for others; alone, they cost nothing.
        var othersMoving = _botlings.Values.Any(h => h.IsVisible && h.Animated && !h.Dozing);
        foreach (var botling in _botlings.Values)
        {
            if (!botling.IsVisible)
                continue;
            if (botling.Dozing && botling.LowPower != !othersMoving)
            {
                botling.LowPower = !othersMoving;
                botling.InvalidateVisual();
            }
            if (!botling.Animated || (botling.Dozing && !othersMoving))
                continue;
            botling.Phase = t * AnimationSpeed;
            botling.InvalidateVisual();
        }
        return othersMoving;
    }

    void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        _pressedAt = e.GetPosition(this);
        _press = e;
        _pressClicks = e.ClickCount;
    }

    // A click that never became a drag acts on release. A remote button takes every click, however quickly it follows
    // the last; a botling opens its session on the first click only, so a habitual double-click opens it once.
    void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        var clicked = _pressedAt is not null && e.InitialPressMouseButton == MouseButton.Left;
        var source = e.Source as Visual;
        var button = clicked && source?.FindAncestorOfType<RemoteControl>(includeSelf: true) is { } remote
            ? remote.ButtonAt(e.GetPosition(remote))
            : null;
        var botling = clicked && _pressClicks == 1 ? source?.FindAncestorOfType<Botling>(includeSelf: true) : null;
        _pressedAt = null;
        _press = null;
        if (botling is not null)
            ClaudeDesktop.Open(botling.Agent.SessionUrl, botling.Agent.DesktopSession);
        switch (button)
        {
            case RemoteButton.Menu:
                ContextMenu?.Open(this);
                break;
            case RemoteButton.Bigger:
                Resize(BotlingScale.Bigger(_config.Scale));
                break;
            case RemoteButton.Smaller:
                Resize(BotlingScale.Smaller(_config.Scale));
                break;
            case RemoteButton.Home:
                GlideHome();
                break;
        }
    }

    // The window drag starts only once the pointer travels, so a click never begins a move.
    void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_pressedAt is not { } start || _press is not { } press || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _pressedAt = null;
            _press = null;
            return;
        }
        if (!DragThreshold.Exceeded((e.GetPosition(this) - start) * RenderScaling, DragThreshold.Limit()))
            return;
        _pressedAt = null;
        _press = null;
        FinishGlide();
        BeginMoveDrag(press);
    }

    SettingsWindow? _settings;

    /// <summary>Opens the settings window, or brings the open one forward.</summary>
    public void OpenSettings()
    {
        if (_settings is { } open)
        {
            open.Activate();
            return;
        }
        _settings = new SettingsWindow(this, _config);
        _settings.Closed += (_, _) => _settings = null;
        _settings.Show();
    }

    /// <summary>Asks for a name and starts a further instance under it.</summary>
    public static void NewInstance() => new NewInstanceWindow().Show();

    public void OpenConfig() =>
        Process.Start(new ProcessStartInfo(BotlingsConfig.FilePath) { UseShellExecute = true });

    public void ForgetOffline() => _registry.ForgetOffline();

    void Forget(string key)
    {
        if (!_botlings.Remove(key, out var botling))
            return;
        Lineup.Children.Remove(botling);
        FitAroundCentre();
    }

    /// <summary>The menu the remote's button and a right-click open; the tray icon shows the same items.</summary>
    ContextMenu BuildMenu()
    {
        var hide = new MenuItem { Header = AppMenu.Hide };
        hide.Click += (_, _) => SetHidden(true);
        var layout = new MenuItem { Header = AppMenu.SwitchTo(_config.Layout) };
        layout.Click += (_, _) => ToggleLayout();
        LayoutChanged += () => layout.Header = AppMenu.SwitchTo(_config.Layout);
        var outfit = new MenuItem { Header = AppMenu.Outfit, ItemsSource = OutfitItems() };
        var activeOnly = new MenuItem { Header = AppMenu.ActiveOnly, ToggleType = MenuItemToggleType.CheckBox, IsChecked = _config.ActiveOnly };
        activeOnly.Click += (_, _) => SetActiveOnly(!_config.ActiveOnly);
        ActiveOnlyChanged += () => activeOnly.IsChecked = _config.ActiveOnly;
        var forget = new MenuItem { Header = AppMenu.Forget };
        forget.Click += (_, _) => ForgetOffline();
        var settings = new MenuItem { Header = AppMenu.Settings };
        settings.Click += (_, _) => OpenSettings();
        var instance = new MenuItem { Header = AppMenu.NewInstance };
        instance.Click += (_, _) => NewInstance();
        var config = new MenuItem { Header = AppMenu.OpenConfig };
        config.Click += (_, _) => OpenConfig();
        var quit = new MenuItem { Header = AppMenu.Quit };
        quit.Click += (_, _) => App.Quit();
        var menu = new ContextMenu { ItemsSource = new Control[] { hide, layout, outfit, activeOnly, forget, new Separator(), settings, instance, config, new Separator(), quit } };
        menu.Opening += (_, _) => outfit.ItemsSource = OutfitItems();
        return menu;
    }
}
