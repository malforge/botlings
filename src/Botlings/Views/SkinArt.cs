using Avalonia.Media.Imaging;
using Botlings.Model;

namespace Botlings.Views;

/// <summary>
/// A skin's pictures, decoded once on first use and shared by every botling. A layer that fails to decode counts as
/// missing, so a damaged file falls back like an absent one.
/// </summary>
public sealed class SkinArt(SkinFiles files)
{
    readonly Dictionary<string, Bitmap?> _cache = new(StringComparer.Ordinal);

    public SkinFiles Files { get; } = files;

    public Bitmap? Shell => Load(Files.Shell);
    public Bitmap? Tint => Load(Files.Tint);
    public Bitmap? Overlay => Load(Files.Overlay);
    public Bitmap? DefaultFace => Load(Files.DefaultFace);

    public Bitmap? Face(AgentState state) => Load(Files.Faces.GetValueOrDefault(state));

    public Bitmap? Emote(string emote) => Load(Files.Emotes.GetValueOrDefault(emote));

    Bitmap? Load(string? path)
    {
        if (path is null)
            return null;
        if (_cache.TryGetValue(path, out var bitmap))
            return bitmap;
        try
        {
            bitmap = new Bitmap(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            bitmap = null;
        }
        _cache[path] = bitmap;
        return bitmap;
    }
}
