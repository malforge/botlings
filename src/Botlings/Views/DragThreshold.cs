using System.Runtime.InteropServices;
using Avalonia;

namespace Botlings.Views;

/// <summary>
/// When a press on the strip stops being a click and starts moving the window: once the pointer has gone further than the
/// system's drag distance on either side of where it went down, as Windows itself decides. Measured in device pixels.
/// </summary>
public static partial class DragThreshold
{
    /// <summary>The distance on macOS and elsewhere, which publish none; the same as Windows' default.</summary>
    const int Fallback = 4;

    public static bool Exceeded(Vector moved, Size limit) => Math.Abs(moved.X) > limit.Width || Math.Abs(moved.Y) > limit.Height;

    /// <summary>The system's drag distance on each axis, read fresh so a change in the mouse settings applies at once.</summary>
    public static Size Limit()
    {
        if (!OperatingSystem.IsWindows())
            return new Size(Fallback, Fallback);
        int x = GetSystemMetrics(SmCxDrag), y = GetSystemMetrics(SmCyDrag);
        return new Size(x > 0 ? x : Fallback, y > 0 ? y : Fallback);
    }

    const int SmCxDrag = 68;
    const int SmCyDrag = 69;

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);
}
