namespace BotHeads.Model;

/// <summary>
/// One agent's state at a point in time. <see cref="Declared"/> marks a state set through MCP, which a Stop hook leaves alone.
/// <see cref="Emote"/> overrides the face until <see cref="EmoteUntil"/>. <see cref="SessionUrl"/> is where a double-click goes.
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
    string? SessionUrl = null)
{
    public bool Emoting => Emote is not null && EmoteUntil > DateTimeOffset.Now;
}
