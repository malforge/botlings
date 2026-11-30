using Botlings.Model;

namespace Botlings.Server;

/// <summary>
/// When a machine sends its digest through the relay, which counts every message: when something visible changes, at
/// most once per <see cref="Gap"/>; at once when an agent starts needing the user; otherwise a keep-alive every
/// <see cref="Quiet"/>, slowing to <see cref="Resting"/> while no agent is at work.
/// </summary>
public sealed class RelayPacing
{
    public static readonly TimeSpan Gap = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan Quiet = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan Resting = TimeSpan.FromMinutes(15);

    IReadOnlyList<AgentSnapshot>? _sent;
    DateTimeOffset _sentAt;

    public bool Due(DateTimeOffset now, IReadOnlyList<AgentSnapshot> agents)
    {
        if (_sent is null)
            return true;
        var since = now - _sentAt;
        if (agents.SequenceEqual(_sent))
            return since >= QuietFor(agents);
        return Calls(agents).Except(Calls(_sent)).Any() || since >= Gap;
    }

    public void Sent(DateTimeOffset now, IReadOnlyList<AgentSnapshot> agents)
    {
        _sent = agents;
        _sentAt = now;
    }

    /// <summary>Forgets the last digest, so the next goes out at once: after a goodbye, or on waking.</summary>
    public void Reset() => _sent = null;

    /// <summary>The latest the next digest goes out if nothing changes.</summary>
    public DateTimeOffset NextBy(DateTimeOffset now, IReadOnlyList<AgentSnapshot> agents) => now + QuietFor(agents);

    /// <summary>What a peer would see of this machine's agents, in a stable order, so an unchanged view compares equal.</summary>
    public static IReadOnlyList<AgentSnapshot> Visible(IEnumerable<AgentSnapshot> agents, DateTimeOffset now) =>
        [.. agents
            .Select(PeerInput.Outgoing)
            .Select(a => a.EmoteUntil > now ? a : a with { Emote = null, EmoteUntil = null })
            .OrderBy(a => a.Key, StringComparer.Ordinal)];

    static TimeSpan QuietFor(IReadOnlyList<AgentSnapshot> agents) =>
        agents.All(a => a.State is AgentState.Sleeping or AgentState.Idle or AgentState.Offline) ? Resting : Quiet;

    static IEnumerable<(string Key, string? Detail)> Calls(IReadOnlyList<AgentSnapshot> agents) =>
        agents.Where(a => a.State == AgentState.NeedsYou).Select(a => (a.Key, a.Detail));
}
