using System.Text.Json;
using System.Text.RegularExpressions;

namespace Botlings.Model;

/// <summary>
/// Sessions started in Claude Desktop. Their transcripts carry no claude.ai link, but the app keeps a record of each under
/// <c>claude-code-sessions</c> that pairs its own session id with the transcript's, and opens that id from a claude:// link.
/// </summary>
public static partial class DesktopSessions
{
    /// <summary>
    /// The only ids a link is built from. The app's own pattern for them; anything looser could steer the link to another
    /// route, such as a new chat with a prompt filled in.
    /// </summary>
    [GeneratedRegex("^local_[A-Za-z0-9-]{1,64}$")]
    private static partial Regex Id();

    /// <summary>Where Claude Desktop keeps its data: the Store app's own folder or the installer's on Windows, the app's on macOS.</summary>
    public static IReadOnlyList<string> DefaultRoots()
    {
        var roots = new List<string>();
        if (OperatingSystem.IsWindows())
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var store = Path.Combine(local, "Claude-Data");
            if (Directory.Exists(store))
                roots.AddRange(Directory.EnumerateDirectories(store, "claude_*"));
            roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Claude"));
        }
        else if (OperatingSystem.IsMacOS())
        {
            roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "Claude"));
        }
        return roots;
    }

    /// <summary>The desktop id of the session writing <paramref name="transcriptPath"/>, or null when the app has no record of it.</summary>
    public static string? Find(string transcriptPath, IReadOnlyList<string> roots)
    {
        var cli = Path.GetFileNameWithoutExtension(transcriptPath);
        if (cli.Length == 0)
            return null;
        foreach (var root in roots)
        {
            var records = Path.Combine(root, "claude-code-sessions");
            if (!Directory.Exists(records))
                continue;
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(records, "*.json", SearchOption.AllDirectories).ToList(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            foreach (var file in files)
            {
                if (IdIn(file, cli) is { } id)
                    return id;
            }
        }
        return null;
    }

    static string? IdIn(string file, string cli)
    {
        try
        {
            var text = File.ReadAllText(file);
            if (!text.Contains(cli, StringComparison.Ordinal))
                return null;
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            return root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("cliSessionId", out var named) && named.ValueKind == JsonValueKind.String && named.GetString() == cli
                && root.TryGetProperty("sessionId", out var own) && own.ValueKind == JsonValueKind.String && own.GetString() is { } id && Id().IsMatch(id)
                ? id
                : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>The link that brings the session forward in Claude Desktop.</summary>
    public static string Link(string sessionId) =>
        Id().IsMatch(sessionId) ? $"claude://code/continue?session={sessionId}" : throw new ArgumentException("Not a desktop session id.", nameof(sessionId));
}
