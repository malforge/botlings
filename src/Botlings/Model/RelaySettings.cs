using System.Text.RegularExpressions;

namespace Botlings.Model;

/// <summary>
/// Where peers that cannot reach each other directly swap digests: a topic on an ntfy server. Any ntfy server works,
/// the free public one, a paid account's reserved topic, or a self-hosted one.
/// </summary>
public sealed partial class RelaySettings
{
    /// <summary>Whether the relay runs; switching it off keeps the rest, so it can be switched on again as it was.</summary>
    public bool Enabled { get; set; } = true;

    public string Server { get; set; } = "https://ntfy.sh";

    [GeneratedRegex("^[-_A-Za-z0-9]{1,64}$")]
    private static partial Regex TopicName();

    /// <summary>Whether a topic is a plain name: one path segment on the server, nothing that could reach another endpoint.</summary>
    public static bool IsTopicName(string topic) => TopicName().IsMatch(topic);

    /// <summary>A new topic name: random enough that nobody finds it by guessing.</summary>
    public static string NewTopic() => "botlings-" + Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(12));

    /// <summary>The topic both peers use. On a server without access control the name is all that keeps others out, so make it long and random.</summary>
    public string Topic { get; set; } = "";

    /// <summary>An ntfy access token, for a reserved topic or a server with access control; null for none.</summary>
    public string? AccessToken { get; set; }
}
