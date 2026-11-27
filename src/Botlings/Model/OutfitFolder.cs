using System.Buffers.Binary;
using System.Text.Json;

namespace Botlings.Model;

/// <summary>An outfit's layers, as validated file paths.</summary>
public sealed record OutfitFiles(string Id, string Name, string? Author, double TintOpacity, string Overlay, string? Tint);

/// <summary>
/// Reads an outfit folder: accessories drawn over the built-in botling, which keeps its own drawing and animation. An
/// outfit is pictures only, under fixed names the app builds itself, so nothing in it can point outside the folder or
/// make the app do anything: every layer must be a real PNG of bounded size, and links are refused.
/// </summary>
/// <remarks>
/// Layout: <c>outfit.json</c> (name, author, tintOpacity), <c>overlay.png</c> (required, drawn over the botling), and
/// optionally <c>tint.png</c>, a mask of where the agent's colour goes on top of the overlay. Both cover the area above
/// the botling's name, 104 by 84 units; 208 by 168 pixels is a good size.
/// </remarks>
public static class OutfitFolder
{
    public const long MaxFileBytes = 2 * 1024 * 1024;
    public const int MaxSide = 1024;
    const int MaxManifestBytes = 16 * 1024, MaxName = 32;
    static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static OutfitFiles? Read(string folder)
    {
        if (!IsPlainDirectory(folder))
            return null;
        var id = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
        var manifest = Path.Combine(folder, "outfit.json");
        if (!IsPlainFile(manifest, MaxManifestBytes) || Png(folder, "overlay.png") is not { } overlay)
            return null;
        var (name, author, tintOpacity) = ReadManifest(manifest);
        return new OutfitFiles(id, name ?? Clean(id), author, tintOpacity, overlay, Png(folder, "tint.png"));
    }

    /// <summary>Every outfit under the given roots, in order; a later root's outfit replaces an earlier one with the same folder name.</summary>
    public static IReadOnlyList<OutfitFiles> Discover(params string[] roots)
    {
        var found = new Dictionary<string, OutfitFiles>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots.Where(IsPlainDirectory))
        {
            foreach (var dir in Directory.EnumerateDirectories(root).Order(StringComparer.OrdinalIgnoreCase))
                if (Read(dir) is { } outfit)
                    found[outfit.Id] = outfit;
        }
        return [.. found.Values.OrderBy(o => o.Name, StringComparer.OrdinalIgnoreCase)];
    }

    static (string? Name, string? Author, double TintOpacity) ReadManifest(string path)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var root = doc.RootElement;
            string? Text(string key) =>
                root.ValueKind == JsonValueKind.Object && root.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String
                    ? Clean(v.GetString()!) is { Length: > 0 } s ? s : null
                    : null;
            var opacity = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("tintOpacity", out var o) && o.TryGetDouble(out var d)
                ? Math.Clamp(d, 0, 1)
                : 0.6;
            return (Text("name"), Text("author"), opacity);
        }
        catch (JsonException)
        {
            return (null, null, 0.6);
        }
    }

    static string Clean(string text)
    {
        var s = new string([.. text.Where(c => !char.IsControl(c))]).Trim();
        return s.Length > MaxName ? s[..MaxName] : s;
    }

    /// <summary>The path of a valid PNG layer in the outfit folder, or null.</summary>
    static string? Png(string folder, string file)
    {
        var path = Path.Combine(folder, file);
        if (!IsPlainFile(path, MaxFileBytes))
            return null;
        try
        {
            Span<byte> head = stackalloc byte[24];
            using var stream = File.OpenRead(path);
            if (stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false) < head.Length
                || !head[..8].SequenceEqual(PngSignature) || !head[12..16].SequenceEqual("IHDR"u8))
                return null;
            var width = BinaryPrimitives.ReadInt32BigEndian(head[16..]);
            var height = BinaryPrimitives.ReadInt32BigEndian(head[20..]);
            return width is > 0 and <= MaxSide && height is > 0 and <= MaxSide ? path : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    static bool IsPlainDirectory(string path)
    {
        var info = new DirectoryInfo(path);
        return info.Exists && !info.Attributes.HasFlag(FileAttributes.ReparsePoint);
    }

    static bool IsPlainFile(string path, long maxBytes)
    {
        var info = new FileInfo(path);
        return info.Exists && !info.Attributes.HasFlag(FileAttributes.ReparsePoint) && info.Length <= maxBytes;
    }
}
