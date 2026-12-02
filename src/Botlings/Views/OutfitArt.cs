using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Botlings.Model;

namespace Botlings.Views;

/// <summary>
/// An outfit's pictures, decoded once and shared by every botling. Each agent colour gets each picture and its tint
/// composed once into one finished picture, so a frame draws a single image and never resamples the mask. A layer that
/// fails to decode counts as missing.
/// </summary>
public sealed class OutfitArt(OutfitFiles files)
{
    readonly Layer _overlay = new(files.Overlay, files.Tint, files.TintOpacity);
    readonly Layer[] _drones = [.. files.Drones.Select(d => new Layer(d.Picture, d.Tint, files.TintOpacity))];

    public OutfitFiles Files { get; } = files;

    /// <summary>The outfit in the given colour, or without colour for null.</summary>
    public Bitmap? Dressed(Color? colour) => _overlay.In(colour);

    /// <summary>
    /// The outfit's drone picture for the drone with this number, its pictures taken in turn, in the given colour; null
    /// when the outfit leaves the drones as they are. With frames, the picture is the whole strip.
    /// </summary>
    public Bitmap? Drone(int number, Color? colour) => _drones.Length == 0 ? null : _drones[number % _drones.Length].In(colour);

    sealed class Layer(string? picturePath, string? tintPath, double tintOpacity)
    {
        readonly Dictionary<Color, Bitmap?> _dressed = [];
        Bitmap? _picture, _tint;
        bool _loaded;

        public Bitmap? In(Color? colour)
        {
            if (!_loaded)
            {
                _loaded = true;
                _picture = Decode(picturePath);
                _tint = Decode(tintPath);
            }
            if (_picture is null)
                return null;
            if (colour is not { } c || _tint is null)
                return _picture;
            if (_dressed.TryGetValue(c, out var done))
                return done;

            var size = _picture.PixelSize;
            var rect = new Rect(0, 0, size.Width, size.Height);
            var bitmap = new RenderTargetBitmap(size);
            using (var ctx = bitmap.CreateDrawingContext())
            {
                ctx.DrawImage(_picture, rect);
                using (ctx.PushOpacityMask(new ImageBrush(_tint) { Stretch = Stretch.Fill }, rect))
                    ctx.DrawRectangle(new SolidColorBrush(c, tintOpacity), null, rect);
            }
            _dressed[c] = bitmap;
            return bitmap;
        }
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
