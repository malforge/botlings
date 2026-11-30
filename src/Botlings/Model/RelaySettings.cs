namespace Botlings.Model;

/// <summary>
/// Where peers that cannot reach each other directly swap digests: a topic on an ntfy server. Any ntfy server works,
/// the free public one, a paid account's reserved topic, or a self-hosted one.
/// </summary>
public sealed class RelaySettings
{
    public string Server { get; set; } = "https://ntfy.sh";

    /// <summary>The topic both peers use. On a server without access control the name is all that keeps others out, so make it long and random.</summary>
    public string Topic { get; set; } = "";

    /// <summary>An ntfy access token, for a reserved topic or a server with access control; null for none.</summary>
    public string? AccessToken { get; set; }
}
