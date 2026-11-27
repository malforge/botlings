using Avalonia;

namespace Botlings.Views;

/// <summary>
/// Where the tray icon sits on a screen: at the far end of the bar that holds it, read from the edge the working area
/// gives up. That is bottom right on a default Windows taskbar and top right under the macOS menu bar.
/// </summary>
public static class TrayCorner
{
    public static PixelPoint For(PixelRect screen, PixelRect working, bool mac)
    {
        if (working.Y > screen.Y)
            return new PixelPoint(screen.Right, screen.Y);
        if (working.Bottom < screen.Bottom)
            return new PixelPoint(screen.Right, screen.Bottom);
        if (working.X > screen.X)
            return new PixelPoint(screen.X, screen.Bottom);
        if (working.Right < screen.Right)
            return new PixelPoint(screen.Right, screen.Bottom);
        return mac ? new PixelPoint(screen.Right, screen.Y) : new PixelPoint(screen.Right, screen.Bottom);
    }
}
