using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Botlings.Model;

namespace Botlings.Views;

/// <summary>
/// An outfit's pictures, decoded once and shared by every botling. Each agent colour gets the overlay and its tint
/// composed once into one finished picture, so a frame draws a single image and never resamples the mask. A layer that
/// fails to decode counts as missing.
/// </summary>
public sealed class OutfitArt(OutfitFiles files)
{
    readonly Dictionary<Color, Bitmap?> _dressed = [];
    Bitmap? _overlay, _tint;
    bool _loaded;

    public OutfitFiles Files { get; } = files;

    /// <summary>The outfit in the given colour, or without colour for null.</summary>
    public Bitmap? Dressed(Color? colour)
    {
        Load();
        if (_overlay is null)
            return null;
        if (colour is not { } c || _tint is null)
            return _overlay;
        if (_dressed.TryGetValue(c, out var done))
            return done;

        var size = _overlay.PixelSize;
        var rect = new Rect(0, 0, size.Width, size.Height);
        var bitmap = new RenderTargetBitmap(size);
        using (var ctx = bitmap.CreateDrawingContext())
        {
            ctx.DrawImage(_overlay, rect);
            using (ctx.PushOpacityMask(new ImageBrush(_tint) { Stretch = Stretch.Fill }, rect))
                ctx.DrawRectangle(new SolidColorBrush(c, Files.TintOpacity), null, rect);
        }
        _dressed[c] = bitmap;
        return bitmap;
    }

    void Load()
    {
        if (_loaded)
            return;
        _loaded = true;
        _overlay = Decode(Files.Overlay);
        _tint = Decode(Files.Tint);
    }

    static Bitmap? Decode(string? path)
    {
        if (path is null)
            return null;
        try
        {
            return new Bitmap(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }
}
