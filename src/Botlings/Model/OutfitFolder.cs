using System.Buffers.Binary;
using System.Text.Json;

namespace Botlings.Model;

/// <summary>One picture a subagent's drone can wear, with its optional colour mask.</summary>
public sealed record DroneLayer(string Picture, string? Tint);

/// <summary>An outfit's layers, as validated file paths, and how its drone pictures play.</summary>
public sealed record OutfitFiles(string Id, string Name, string? Author, double TintOpacity, string Overlay, string? Tint,
    IReadOnlyList<DroneLayer>? DroneLayers = null, int DroneFrames = 1, double DroneFps = 0)
{
    /// <summary>The drone pictures, taken in turn by a botling's subagents; empty when the outfit leaves the drones as they are.</summary>
    public IReadOnlyList<DroneLayer> Drones => DroneLayers ?? [];
}

/// <summary>
/// Reads an outfit folder: pictures drawn over the built-in botling and its drones, which keep their own drawing and
/// motion. An outfit is pictures and a few numbers only, under fixed names the app builds itself, so nothing in it can
/// point outside the folder or make the app do anything: every layer must be a real PNG of bounded size, and links are
/// refused. The format is described for outfit makers in Outfits/README.md.
/// </summary>
public static partial class OutfitFolder
{
    public const long MaxFileBytes = 2 * 1024 * 1024;
    public const int MaxSide = 1024;
    public const int MostDronePictures = 8, MostDroneFrames = 32;
    public const double FastestDroneFps = 30;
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
        var m = ReadManifest(manifest);
        return new OutfitFiles(id, m.Name ?? Clean(id), m.Author, m.TintOpacity, overlay, Png(folder, "tint.png"),
            DroneLayers(folder), m.DroneFrames, m.DroneFps);
    }

    /// <summary><c>drone-1.png</c>, <c>drone-2.png</c> and on to the first gap, else <c>drone.png</c>; each with its <c>-tint</c> mask.</summary>
    static List<DroneLayer> DroneLayers(string folder)
    {
        var layers = new List<DroneLayer>();
        for (var i = 1; i <= MostDronePictures && Png(folder, $"drone-{i}.png") is { } picture; i++)
            layers.Add(new DroneLayer(picture, Png(folder, $"drone-{i}-tint.png")));
        if (layers.Count == 0 && Png(folder, "drone.png") is { } single)
            layers.Add(new DroneLayer(single, Png(folder, "drone-tint.png")));
        return layers;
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

    sealed record Manifest(string? Name, string? Author, double TintOpacity, int DroneFrames, double DroneFps);

    static Manifest ReadManifest(string path)
    {
        var none = new Manifest(null, null, 0.6, 1, 0);
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return none;
            string? Text(string key) =>
                root.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String
                    ? Clean(v.GetString()!) is { Length: > 0 } s ? s : null
                    : null;
            double? Number(string key) =>
                root.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) ? d : null;
            var frames = Number("droneFrames") is { } f && f >= 1 ? (int)Math.Min(f, MostDroneFrames) : 1;
            var fps = Number("droneFps") is { } r && r > 0 ? Math.Min(r, FastestDroneFps) : 0;
            return new Manifest(Text("name"), Text("author"), Math.Clamp(Number("tintOpacity") ?? 0.6, 0, 1), frames, fps);
        }
        catch (JsonException)
        {
            return none;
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
