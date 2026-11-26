using System.Text.RegularExpressions;

namespace BotHeads.Model;

/// <summary>
/// Reads a session's claude.ai URL from its transcript. Claude Code repeats the session's own URL on a
/// "Claude-Session:" line throughout, so the URL named most often is the session's own even when another is quoted.
/// </summary>
public static partial class SessionUrlFinder
{
    public static string? Find(string transcriptPath)
    {
        try
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            using var stream = new FileStream(transcriptPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            while (reader.ReadLine() is { } line)
            {
                foreach (Match m in Line().Matches(line))
                {
                    var url = m.Groups[1].Value;
                    if (SessionUrl.IsValid(url))
                        counts[url] = counts.GetValueOrDefault(url) + 1;
                }
            }
            return counts.Count == 0 ? null : counts.MaxBy(c => c.Value).Key;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // The id must end at a non-identifier character, so a URL with more path after the id never matches.
    [GeneratedRegex(@"Claude-Session: (https://claude\.ai/code/session_[A-Za-z0-9]{1,64})(?![A-Za-z0-9/?#])")]
    private static partial Regex Line();
}
