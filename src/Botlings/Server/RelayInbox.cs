using Botlings.Model;

namespace Botlings.Server;

/// <summary>
/// Shows the botlings of machines heard through the relay. A digest counts only if it is newer than the last one from
/// its machine and speaks for that machine alone; the machine's botlings go offline on its goodbye, or when its next
/// digest is overdue. Deadlines count from arrival, so the two machines' clocks need not agree.
/// </summary>
public sealed class RelayInbox(AgentRegistry registry)
{
    /// <summary>Slack for a digest held up on the way.</summary>
    public static readonly TimeSpan Grace = TimeSpan.FromSeconds(90);

    /// <summary>The longest a digest may say the next one can take.</summary>
    public static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(20);

    readonly Dictionary<string, DateTimeOffset> _latest = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, DateTimeOffset> _deadline = new(StringComparer.OrdinalIgnoreCase);
    readonly Lock _gate = new();

    /// <summary>Applies a digest that arrived at <paramref name="arrived"/>; false when it was ignored.</summary>
    public bool Accept(RelayDigest digest, DateTimeOffset arrived)
    {
        var host = digest.Host;
        if (string.IsNullOrWhiteSpace(host) || host.Equals(AgentRegistry.Host, StringComparison.OrdinalIgnoreCase))
            return false;
        lock (_gate)
        {
            if (_latest.TryGetValue(host, out var latest) && digest.SentAt <= latest)
                return false;
            _latest[host] = digest.SentAt;
            var wait = digest.NextBy - digest.SentAt;
            if (digest.Goodbye)
                _deadline.Remove(host);
            else
                _deadline[host] = arrived + (wait < TimeSpan.Zero ? TimeSpan.Zero : wait > LongestWait ? LongestWait : wait) + Grace;
        }

        if (digest.Goodbye)
        {
            TakeOffline(host, null);
            return true;
        }
        var shown = digest.Agents
            .Take(PeerInput.MaxSnapshots)
            .Where(a => host.Equals(a.Host, StringComparison.OrdinalIgnoreCase))
            .Select(PeerInput.Accept)
            .OfType<AgentSnapshot>()
            .ToList();
        foreach (var snapshot in shown)
            registry.ApplyRemote(snapshot);
        if (digest.Complete && digest.Agents.Count <= PeerInput.MaxSnapshots)
            registry.ForgetRemote(host, [.. shown.Select(s => s.Key)]);
        return true;
    }

    /// <summary>Takes offline every machine whose next digest is overdue.</summary>
    public void Check(DateTimeOffset now)
    {
        List<string> overdue;
        lock (_gate)
        {
            overdue = [.. _deadline.Where(d => now > d.Value).Select(d => d.Key)];
            foreach (var host in overdue)
                _deadline.Remove(host);
        }
        foreach (var host in overdue)
            TakeOffline(host, "unreachable");
    }

    void TakeOffline(string host, string? detail)
    {
        foreach (var a in registry.All().Where(a => a.Remote && a.Host.Equals(host, StringComparison.OrdinalIgnoreCase) && a.State != AgentState.Offline))
            registry.ApplyRemote(a with { State = AgentState.Offline, Detail = detail, Declared = false });
    }
}
