using Avalonia;
using Botlings.Model;

namespace Botlings.Views;

/// <summary>
/// Where Default Position puts the window in a screen's working area: a row at the top centre, a column in the top
/// right corner. The working area leaves out a top taskbar on Windows and the menu bar, with the notch, on macOS.
/// </summary>
public static class HomeSpot
{
    public static PixelPoint For(PixelRect working, PixelSize window, BotlingLayout layout, int margin) => layout switch
    {
        BotlingLayout.Vertical => new PixelPoint(working.Right - window.Width - margin, working.Y + margin),
        _ => new PixelPoint(working.X + (working.Width - window.Width) / 2, working.Y + margin),
    };
}
