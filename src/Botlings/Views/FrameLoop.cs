using System.Diagnostics;
using Avalonia.Controls;

namespace Botlings.Views;

/// <summary>
/// Runs a step on the window's display frames, in step with the screen's refresh, at most <paramref name="maxFps"/>
/// times a second. A timer drifts against the refresh, so its frames land unevenly and motion judders. The step returns
/// whether to carry on; <see cref="Start"/> sets a stopped loop going again, and also one whose frames stopped coming,
/// as they do while the window is hidden.
/// </summary>
public sealed class FrameLoop(TopLevel window, double maxFps, Func<bool> step)
{
    /// <summary>How long without a frame before a running loop counts as stalled.</summary>
    static readonly TimeSpan Stall = TimeSpan.FromSeconds(0.5);

    readonly Stopwatch _sinceFrame = new();
    // Slightly under the frame interval, so a display whose refresh divides it evenly keeps a steady rhythm.
    readonly double _interval = 0.9 / maxFps;
    bool _running;
    // A restarted loop leaves its old chain of frame requests behind; only the latest chain steps.
    int _chain;
    TimeSpan? _stepped;

    public void Start()
    {
        if (_running && _sinceFrame.Elapsed < Stall)
            return;
        _running = true;
        _stepped = null;
        _sinceFrame.Restart();
        Request(++_chain);
    }

    public void Stop() => _running = false;

    void Request(int chain) => window.RequestAnimationFrame(at => OnFrame(at, chain));

    void OnFrame(TimeSpan at, int chain)
    {
        if (!_running || chain != _chain)
            return;
        _sinceFrame.Restart();
        if (_stepped is null || (at - _stepped.Value).TotalSeconds >= _interval)
        {
            _stepped = at;
            if (!step())
            {
                _running = false;
                return;
            }
        }
        Request(chain);
    }
}
