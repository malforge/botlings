using Botlings.Model;

namespace Botlings.Server;

/// <summary>
/// What a peer may say: how its own botlings look, and nothing else. Every field is rebuilt from a checked value, so a
/// peer holding the token can neither touch this machine's agents nor make it open, read or run anything.
/// </summary>
public static class PeerInput
{
    public const int MaxText = 80;
    const int MaxName = 32;
    public const int MaxHost = 64;
    public const int MaxSnapshots = 64;
    public const int MaxDrones = 8;
    public const long MaxBodyBytes = 256 * 1024;
    static readonly TimeSpan LongestEmote = TimeSpan.FromSeconds(30);

    /// <summary>A display-only copy of a peer's snapshot, or null when it cannot describe a botling.</summary>
    public static AgentSnapshot? Accept(AgentSnapshot s)
    {
        var host = Clip(s.Host, MaxHost);
        var name = Clip(s.Name, MaxName);
        if (host is null || name is null || !Enum.IsDefined(s.State))
            return null;

        var now = DateTimeOffset.Now;
        var emote = s.Emote is { } e && (BotlingsTools.Emotes.Contains(e) || e is AgentSnapshot.Glitch or AgentSnapshot.Compact) ? e : null;
        var longest = emote == AgentSnapshot.Compact ? AgentSnapshot.LongestCompact : LongestEmote;
        DateTimeOffset? until = emote is null ? null : s.EmoteUntil is { } u && u < now + longest ? u : now + longest;

        return new AgentSnapshot(
            AgentRegistry.KeyFor(host, name), name, host, s.State, Clip(s.Detail, MaxText),
            s.Since > now ? now : s.Since, s.Declared, Remote: true,
            Hue: s.Hue is >= 0 and < 360 ? s.Hue : null,
            Number: s.Number is >= 0 and < 100 ? s.Number : null,
            Emote: emote, EmoteUntil: until,
            SessionUrl: SessionUrl.IsValid(s.SessionUrl) ? s.SessionUrl : null,
            Silent: s.Silent, Asleep: s.Asleep, White: s.White,
            Drones: Math.Clamp(s.Drones, 0, MaxDrones));
    }

    /// <summary>What this machine sends: its botlings, without local file paths, bookkeeping or links only this machine can open.</summary>
    public static AgentSnapshot Outgoing(AgentSnapshot s) => s with { TranscriptPath = null, LastHook = null, DesktopSession = null, Subagents = null, ClearedAt = null };

    static string? Clip(string? text, int max)
    {
        if (text is null)
            return null;
        var clean = new string([.. text.Where(c => !char.IsControl(c))]).Trim();
        if (clean.Length == 0)
            return null;
        return clean.Length <= max ? clean : clean[..max];
    }
}
