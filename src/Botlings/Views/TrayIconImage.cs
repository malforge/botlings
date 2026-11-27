using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Botlings.Views;

/// <summary>A tiny botling for the tray and menu bar, drawn in code so the app ships no image files.</summary>
static class TrayIconImage
{
    public static WindowIcon Create()
    {
        using var bitmap = new RenderTargetBitmap(new PixelSize(64, 64));
        using (var ctx = bitmap.CreateDrawingContext())
        {
            var shell = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0.3, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.7, 1, RelativeUnit.Relative),
                GradientStops = { new(Color.Parse("#E4F6F8"), 0), new(Color.Parse("#9ED4DB"), 1) },
            };
            ctx.DrawEllipse(shell, new Pen(new SolidColorBrush(Color.Parse("#3D5A60")), 2), new Point(32, 32), 27, 29);
            ctx.DrawRectangle(new SolidColorBrush(Color.Parse("#14181D")), null, new Rect(12, 24, 40, 22), 11, 11);
            var eye = new SolidColorBrush(Color.Parse("#5CC8FF"));
            ctx.DrawEllipse(eye, null, new Point(23, 35), 5, 4);
            ctx.DrawEllipse(eye, null, new Point(41, 35), 5, 4);
        }
        using var png = new MemoryStream();
        bitmap.Save(png, PngBitmapEncoderOptions.Default);
        png.Position = 0;
        return new WindowIcon(png);
    }
}
