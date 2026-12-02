using System.Text.Json;
using System.Text.RegularExpressions;

namespace Botlings.Model;

/// <summary>
/// Reads a session's claude.ai URL from its transcript. While Remote Control is on, Claude Code records the session's
/// own URL in status records of its own, and the latest of those wins. Failing that, Claude Code repeats the session's
/// URL on a "Claude-Session:" line, so the URL named most often there is the session's own even when another is quoted.
/// </summary>
public static partial class SessionUrlFinder
{
    public static string? Find(string transcriptPath)
    {
        try
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            string? announced = null;
            using var stream = new FileStream(transcriptPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            while (reader.ReadLine() is { } line)
            {
                if (Announced(line) is { } url)
                    announced = url;
                foreach (Match m in Line().Matches(line))
                {
                    if (SessionUrl.IsValid(m.Groups[1].Value))
                        counts[m.Groups[1].Value] = counts.GetValueOrDefault(m.Groups[1].Value) + 1;
                }
            }
            return announced ?? (counts.Count == 0 ? null : counts.MaxBy(c => c.Value).Key);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// The URL in a record Claude Code itself writes about the session's Remote Control link: a <c>bridge_status</c>
    /// system record, or a <c>remote_session_change</c> attachment. A message that merely quotes one is another record.
    /// </summary>
    static string? Announced(string line)
    {
        if (!line.Contains("bridge_status", StringComparison.Ordinal) && !line.Contains("remote_session_change", StringComparison.Ordinal))
            return null;
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String)
                return null;
            var record = type.GetString() switch
            {
                "system" when root.TryGetProperty("subtype", out var sub) && sub.ValueKind == JsonValueKind.String && sub.GetString() == "bridge_status" => root,
                "attachment" when root.TryGetProperty("attachment", out var a) && a.ValueKind == JsonValueKind.Object
                    && a.TryGetProperty("type", out var at) && at.ValueKind == JsonValueKind.String && at.GetString() == "remote_session_change" => a,
                _ => default,
            };
            return record.ValueKind == JsonValueKind.Object && record.TryGetProperty("url", out var url) && url.ValueKind == JsonValueKind.String
                && SessionUrl.IsValid(url.GetString()) ? url.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // The id must end at a non-identifier character, so a URL with more path after the id never matches.
    [GeneratedRegex(@"Claude-Session: (https://claude\.ai/code/session_[A-Za-z0-9]{1,64})(?![A-Za-z0-9/?#])")]
    private static partial Regex Line();
}
