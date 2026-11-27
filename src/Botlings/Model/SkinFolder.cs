using System.Buffers.Binary;
using System.Text.Json;
using Botlings.Server;

namespace Botlings.Model;

/// <summary>The layers of a skin, as validated file paths. A missing optional layer is null or absent.</summary>
public sealed record SkinFiles(
    string Id,
    string Name,
    string? Author,
    double TintOpacity,
    string Shell,
    string? Tint,
    string? Overlay,
    string? DefaultFace,
    IReadOnlyDictionary<AgentState, string> Faces,
    IReadOnlyDictionary<string, string> Emotes);

/// <summary>
/// Reads a skin folder. A skin is pictures only, under fixed names the app builds itself, so nothing in it can point
/// outside the folder or make the app do anything: every layer must be a real PNG of bounded size, and links are refused.
/// </summary>
/// <remarks>
/// Layout: <c>skin.json</c> (name, author, tintOpacity), <c>shell.png</c> (required), and optionally <c>tint.png</c>
/// (where the agent's colour goes), <c>overlay.png</c> (drawn over the face, e.g. gloss), <c>face/default.png</c>,
/// <c>face/&lt;state&gt;.png</c> such as <c>face/needs_you.png</c>, and <c>emote/&lt;emote&gt;.png</c>.
/// </remarks>
public static class SkinFolder
{
    public const long MaxFileBytes = 2 * 1024 * 1024;
    public const int MaxSide = 1024;
    const int MaxManifestBytes = 16 * 1024, MaxName = 32;
    static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static SkinFiles? Read(string folder)
    {
        if (!IsPlainDirectory(folder))
            return null;
        var id = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
        var manifest = Path.Combine(folder, "skin.json");
        if (!IsPlainFile(manifest, MaxManifestBytes) || Png(folder, "shell.png") is not { } shell)
            return null;

        var (name, author, tintOpacity) = ReadManifest(manifest);
        var faces = Enum.GetValues<AgentState>()
            .Select(s => (State: s, Path: Png(folder, "face", StateName(s) + ".png")))
            .Where(f => f.Path is not null)
            .ToDictionary(f => f.State, f => f.Path!);
        var emotes = BotlingsTools.Emotes
            .Select(e => (Emote: e, Path: Png(folder, "emote", e + ".png")))
            .Where(e => e.Path is not null)
            .ToDictionary(e => e.Emote, e => e.Path!, StringComparer.Ordinal);

        return new SkinFiles(id, name ?? Clean(id), author, tintOpacity, shell,
            Png(folder, "tint.png"), Png(folder, "overlay.png"), Png(folder, "face", "default.png"), faces, emotes);
    }

    /// <summary>Every skin under the given roots, in order; a later root's skin replaces an earlier one with the same folder name.</summary>
    public static IReadOnlyList<SkinFiles> Discover(params string[] roots)
    {
        var found = new Dictionary<string, SkinFiles>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots.Where(IsPlainDirectory))
        {
            foreach (var dir in Directory.EnumerateDirectories(root).Order(StringComparer.OrdinalIgnoreCase))
                if (Read(dir) is { } skin)
                    found[skin.Id] = skin;
        }
        return [.. found.Values.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The file name a state's face uses: NeedsYou is needs_you.</summary>
    public static string StateName(AgentState state) =>
        string.Concat(state.ToString().Select((c, i) => char.IsUpper(c) && i > 0 ? "_" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));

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

    /// <summary>The path of a valid PNG layer under the skin folder, or null.</summary>
    static string? Png(string folder, params string[] parts)
    {
        if (parts.Length > 1 && !IsPlainDirectory(Path.Combine([folder, .. parts[..^1]])))
            return null;
        var path = Path.Combine([folder, .. parts]);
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
