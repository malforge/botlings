namespace Botlings.Model;

/// <summary>
/// One agent's state at a point in time. <see cref="Declared"/> marks a state set through MCP, which a Stop hook leaves alone.
/// <see cref="Emote"/> overrides the face until <see cref="EmoteUntil"/>. <see cref="SessionUrl"/> is where a click on the botling goes.
/// <see cref="Asleep"/> marks an agent that put itself to sleep and has not declared itself awake since.
/// <see cref="Silent"/> flags a thinking agent that has shown no sign of life for a while, so it may be dead.
/// <see cref="White"/> draws the botling white instead of in its <see cref="Hue"/>.
/// </summary>
public sealed record AgentSnapshot(
    string Key,
    string Name,
    string Host,
    AgentState State,
    string? Detail,
    DateTimeOffset Since,
    bool Declared,
    bool Remote,
    int? Hue = null,
    int? Number = null,
    string? Emote = null,
    DateTimeOffset? EmoteUntil = null,
    string? SessionUrl = null,
    string? TranscriptPath = null,
    DateTimeOffset? LastHook = null,
    bool Silent = false,
    bool Asleep = false,
    bool White = false,
    string? DesktopSession = null,
    int Drones = 0,
    IReadOnlyDictionary<string, DateTimeOffset>? Subagents = null,
    DateTimeOffset? ClearedAt = null)
{
    /// <summary>The face a botling pulls for a moment when its session is cleared. Only a clear shows it; agents cannot.</summary>
    public const string Glitch = "glitch";

    /// <summary>The emote a session shows while it compacts its conversation: data being compressed on the face.</summary>
    public const string Compact = "compact";

    /// <summary>The longest a compaction shows, should the session never say it is over.</summary>
    public static readonly TimeSpan LongestCompact = TimeSpan.FromMinutes(10);

    public bool Emoting => Emote is not null && EmoteUntil > DateTimeOffset.Now;

    /// <summary>This agent running exactly these subagents, each last heard from at its time.</summary>
    public AgentSnapshot WithSubagents(IReadOnlyDictionary<string, DateTimeOffset> subagents) =>
        this with { Subagents = subagents.Count == 0 ? null : subagents, Drones = subagents.Count };
}
