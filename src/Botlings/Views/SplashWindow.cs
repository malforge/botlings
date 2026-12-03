using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Botlings.Views;

/// <summary>Pops the splash in at the centre of the screen on start, holds it a moment, then fades it away. A click ends it early.</summary>
public sealed class SplashWindow : Window
{
    const double PopSeconds = 0.55, HoldSeconds = 3.2, FadeSeconds = 0.5;

    readonly SplashArt _art = new();
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly FrameLoop _frames;
    double? _leaving;

    public SplashWindow()
    {
        WindowDecorations = WindowDecorations.None;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Topmost = true;
        ShowInTaskbar = false;
        CanResize = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Content = _art;
        Opacity = 0;
        _art.RenderTransformOrigin = RelativePoint.Center;

        // Every frame the display shows: the splash is brief and should move smoothly.
        _frames = new FrameLoop(this, 1000, Tick);
        Opened += (_, _) =>
        {
            Platform.MacWindow.FloatOverAllSpaces(this);
            _frames.Start();
        };
        Closed += (_, _) => _frames.Stop();
        PointerPressed += (_, _) => _leaving ??= _clock.Elapsed.TotalSeconds;
    }

    bool Tick()
    {
        var now = _clock.Elapsed.TotalSeconds;
        _art.Time = now;
        _art.InvalidateVisual();

        if (_leaving is null && now >= PopSeconds + HoldSeconds)
            _leaving = now;
        if (_leaving is { } start)
        {
            var f = Math.Min(1, (now - start) / FadeSeconds);
            Opacity = 1 - f;
            var s = 1 - 0.15 * f;
            _art.RenderTransform = new ScaleTransform(s, s);
            if (f >= 1)
            {
                Close();
                return false;
            }
            return true;
        }

        // Pops in with an overshoot, like a title card landing.
        var p = Math.Min(1, now / PopSeconds);
        var back = 1 + 2.2 * Math.Pow(p - 1, 3) + 1.2 * Math.Pow(p - 1, 2);
        var scale = 0.4 + 0.6 * back;
        _art.RenderTransform = new ScaleTransform(scale, scale);
        Opacity = Math.Min(1, p * 2.5);
        return true;
    }
}
