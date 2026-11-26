using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BotHeads.Model;
using BotHeads.Platform;
using BotHeads.Views;

namespace BotHeads;

public partial class MainWindow : Window
{
    readonly BotHeadsConfig _config;
    readonly Dictionary<string, BotHead> _heads = new(StringComparer.OrdinalIgnoreCase);
    readonly Stopwatch _clock = Stopwatch.StartNew();
    /// <summary>Scales every head's motion; the overlay sits in view all day and should stay calm.</summary>
    const double AnimationSpeed = 0.6;

    readonly DispatcherTimer _animation;
    readonly DispatcherTimer _savePosition;
    Point? _pressedAt;
    PointerPressedEventArgs? _press;

    public MainWindow() : this(new BotHeadsConfig(), new AgentRegistry(new BotHeadsConfig())) { }

    public MainWindow(BotHeadsConfig config, AgentRegistry registry)
    {
        _config = config;
        InitializeComponent();
        if (BotHeadsConfig.Profile is { } profile)
            Title = $"BotHeads ({profile})";

        foreach (var agent in registry.All())
            Show(agent);
        ApplyScale(HeadScale.Snap(config.Scale));

        registry.Changed += agent => Dispatcher.UIThread.Post(() => Show(agent));

        _animation = new DispatcherTimer(TimeSpan.FromMilliseconds(33), DispatcherPriority.Render, (_, _) => Animate());
        _animation.Start();

        Opened += (_, _) => MacWindow.FloatOverAllSpaces(this);

        if (config.WindowX is { } x && config.WindowY is { } y)
            Position = new PixelPoint((int)x, (int)y);
        else
            Opened += (_, _) => Dispatcher.UIThread.Post(PlaceTopCentre, DispatcherPriority.Background);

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
    }

    void PlaceTopCentre()
    {
        if (TopCentre(Screens.Primary) is { } target)
            Position = target;
    }

    /// <summary>
    /// The top centre of a screen's working area, which leaves out a top taskbar on Windows and the menu bar, with
    /// the notch, on macOS.
    /// </summary>
    PixelPoint? TopCentre(Screen? screen)
    {
        if (screen is null)
            return null;
        var area = screen.WorkingArea;
        var width = (int)(Bounds.Width * screen.Scaling);
        return new PixelPoint(area.X + (area.Width - width) / 2, area.Y + (int)(8 * screen.Scaling));
    }

    DispatcherTimer? _glide;
    Action? _glideDone;

    /// <summary>Slides the strip to the top centre of the screen it is on.</summary>
    void GlideToTopCentre()
    {
        if (TopCentre(Screens.ScreenFromWindow(this) ?? Screens.Primary) is { } target)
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
        var size = PixelSize.FromSize(Bounds.Size, screen.Scaling);
        return new PixelPoint(corner.X - size.Width / 2, corner.Y - size.Height / 2);
    }

    PixelPoint? _rest;
    const double TraySeconds = 0.6, IconScale = 0.1;

    void Show(AgentSnapshot agent)
    {
        if (!_heads.TryGetValue(agent.Key, out var head))
        {
            head = new BotHead(agent);
            _heads[agent.Key] = head;
        }
        else
        {
            head.Agent = agent;
        }
        Place(head);
    }

    void ApplyScale(double scale)
    {
        _config.Scale = scale;
        Zoom.LayoutTransform = new ScaleTransform(scale, scale);
        Remote.CanGrow = scale < HeadScale.Largest;
        Remote.CanShrink = scale > HeadScale.Smallest;
    }

    /// <summary>Resizes the heads, keeping the remote where it is on screen.</summary>
    void Resize(double scale)
    {
        if (scale == _config.Scale)
            return;
        var scaling = RenderScaling;
        var right = Position.X + (int)Math.Round(Bounds.Width * scaling);
        ApplyScale(scale);
        _config.Save();

        // Size and place the window in one step. Left to SizeToContent, macOS applies the new frame some time later,
        // and until then clicks on the remote land on whatever the stale frame has under them.
        Root.Measure(Size.Infinity);
        var size = Root.DesiredSize;
        SizeToContent = SizeToContent.Manual;
        Width = size.Width;
        Height = size.Height;
        Position = new PixelPoint(right - (int)Math.Round(size.Width * scaling), Position.Y);
        SizeToContent = SizeToContent.WidthAndHeight;
    }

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

    /// <summary>Keeps the head at its <see cref="AgentOrder"/> place, so every machine shows the strip in the same order.</summary>
    void Place(BotHead head)
    {
        var others = Heads.Children.OfType<BotHead>().Where(h => h != head);
        var index = others.Count(h => AgentOrder.Comparer.Compare(h.Agent, head.Agent) < 0);
        var current = Heads.Children.IndexOf(head);
        if (current == index)
            return;
        if (current >= 0)
            Heads.Children.RemoveAt(current);
        Heads.Children.Insert(index, head);
    }

    void Animate()
    {
        var t = _clock.Elapsed.TotalSeconds;
        // Sleeping heads ride along on frames drawn for others; alone, they cost nothing.
        var othersMoving = _heads.Values.Any(h => h.Animated && !h.Dozing);
        foreach (var head in _heads.Values)
        {
            if (head.Dozing && head.LowPower != !othersMoving)
            {
                head.LowPower = !othersMoving;
                head.InvalidateVisual();
            }
            if (!head.Animated || (head.Dozing && !othersMoving))
                continue;
            head.Phase = t * AnimationSpeed;
            head.InvalidateVisual();
        }
    }

    void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        if (e.ClickCount == 2 && (e.Source as Visual)?.FindAncestorOfType<BotHead>(includeSelf: true) is { } head)
        {
            _pressedAt = null;
            ClaudeDesktop.Open(head.Agent.SessionUrl);
            e.Handled = true;
            return;
        }

        _pressedAt = e.GetPosition(this);
        _press = e;
    }

    // A click on a remote button that never became a drag presses it, however quickly it follows the last one.
    void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        var button = _pressedAt is not null && e.InitialPressMouseButton == MouseButton.Left
            && (e.Source as Visual)?.FindAncestorOfType<RemoteControl>(includeSelf: true) is { } remote
            ? remote.ButtonAt(e.GetPosition(remote))
            : null;
        _pressedAt = null;
        _press = null;
        switch (button)
        {
            case RemoteButton.Hide:
                SetHidden(true);
                break;
            case RemoteButton.Bigger:
                Resize(HeadScale.Bigger(_config.Scale));
                break;
            case RemoteButton.Smaller:
                Resize(HeadScale.Smaller(_config.Scale));
                break;
            case RemoteButton.Home:
                GlideToTopCentre();
                break;
        }
    }

    // The window drag starts only once the pointer travels, so a double-click never begins a move.
    void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_pressedAt is not { } start || _press is not { } press || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _pressedAt = null;
            _press = null;
            return;
        }
        var delta = e.GetPosition(this) - start;
        if (Math.Abs(delta.X) + Math.Abs(delta.Y) < 4)
            return;
        _pressedAt = null;
        _press = null;
        FinishGlide();
        BeginMoveDrag(press);
    }

    void OnOpenConfig(object? sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo(BotHeadsConfig.FilePath) { UseShellExecute = true });

    void OnQuit(object? sender, RoutedEventArgs e) => App.Quit();
}
