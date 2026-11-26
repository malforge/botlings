using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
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
        PointerReleased += (_, _) => { _pressedAt = null; _press = null; };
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
        if (Screens.Primary is not { } screen)
            return;
        var area = screen.WorkingArea;
        var width = (int)(Bounds.Width * screen.Scaling);
        Position = new PixelPoint(area.X + (area.Width - width) / 2, area.Y + 8);
    }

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
        BeginMoveDrag(press);
    }

    void OnOpenConfig(object? sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo(BotHeadsConfig.FilePath) { UseShellExecute = true });

    void OnQuit(object? sender, RoutedEventArgs e) => Close();
}
