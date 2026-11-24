using System.Text.Json;
using System.Text.Json.Serialization;

namespace BotHeads.Model;

/// <summary>
/// The single source of truth for agent state. Thread-safe; raises <see cref="Changed"/> on the caller's thread.
/// </summary>
public sealed class AgentRegistry
{
    static readonly TimeSpan DoneDecay = TimeSpan.FromMinutes(20);

    readonly Lock _gate = new();
    readonly Dictionary<string, AgentSnapshot> _agents = new(StringComparer.OrdinalIgnoreCase);
    readonly BotHeadsConfig _config;
    readonly Timer _decay;
    readonly Timer _save;

    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public static string DefaultStatePath => Path.Combine(BotHeadsConfig.Folder, "state.json");

    readonly string? _statePath;

    /// <param name="statePath">Where this machine's agents persist across restarts; null keeps state in memory only.</param>
    public AgentRegistry(BotHeadsConfig config, string? statePath = null)
    {
        _config = config;
        _statePath = statePath;
        foreach (var mapping in config.Agents)
        {
            var key = KeyFor(Host, mapping.Name);
            _agents[key] = new AgentSnapshot(key, mapping.Name, Host, AgentState.Offline, null, DateTimeOffset.Now, false, false, mapping.Hue, mapping.Number);
        }
        Restore();
        _decay = new Timer(_ => Decay(), null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
        _save = new Timer(_ => Save());
        Changed += a => { if (!a.Remote) _save.Change(TimeSpan.FromSeconds(2), Timeout.InfiniteTimeSpan); };
    }

    /// <summary>Brings back this machine's agents as they were, since a session waiting on the user sends no hook to correct a blank.</summary>
    void Restore()
    {
        try
        {
            if (_statePath is null || !File.Exists(_statePath))
                return;
            foreach (var saved in JsonSerializer.Deserialize<List<AgentSnapshot>>(File.ReadAllText(_statePath), Json) ?? [])
            {
                if (saved.Remote || !saved.Host.Equals(Host, StringComparison.OrdinalIgnoreCase))
                    continue;
                var mapping = _config.Agents.FirstOrDefault(m => m.Name == saved.Name);
                _agents[saved.Key] = saved with { Hue = mapping?.Hue ?? saved.Hue ?? FreeHue(), Number = mapping?.Number ?? saved.Number };
            }
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            // A missing or damaged state file just means starting from offline.
        }
    }

    void Save()
    {
        if (_statePath is null)
            return;
        try
        {
            File.WriteAllText(_statePath, JsonSerializer.Serialize(All().Where(a => !a.Remote), Json));
        }
        catch (IOException)
        {
            // The next change tries again.
        }
    }

    public static string Host { get; } = Environment.MachineName;

    public event Action<AgentSnapshot>? Changed;

    public IReadOnlyList<AgentSnapshot> All()
    {
        lock (_gate) return [.. _agents.Values];
    }

    public string NameFor(string workingDirectory)
    {
        var segments = workingDirectory.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        foreach (var mapping in _config.Agents)
            if (segments.Any(s => s.Equals(mapping.Folder, StringComparison.OrdinalIgnoreCase)))
                return mapping.Name;
        return segments.LastOrDefault() ?? "?";
    }

    /// <summary>Applies a local state change for the agent working in <paramref name="workingDirectory"/>.</summary>
    public AgentSnapshot Update(string workingDirectory, Func<AgentSnapshot, AgentSnapshot?> change)
    {
        var name = NameFor(workingDirectory);
        var key = KeyFor(Host, name);
        AgentSnapshot? next;
        lock (_gate)
        {
            var current = _agents.GetValueOrDefault(key)
                ?? NewSnapshot(key, name);
            next = change(current);
            if (next is null || next == current)
                return current;
            if (next.State != current.State)
                next = next with { Since = DateTimeOffset.Now };
            _agents[key] = next;
        }
        Changed?.Invoke(next);
        return next;
    }

    /// <summary>Stores a snapshot received from a peer. Peers never overwrite this machine's own agents.</summary>
    public void ApplyRemote(AgentSnapshot snapshot)
    {
        if (snapshot.Host.Equals(Host, StringComparison.OrdinalIgnoreCase))
            return;
        var remote = snapshot with { Remote = true };
        lock (_gate)
        {
            if (_agents.TryGetValue(remote.Key, out var current) && current == remote)
                return;
            _agents[remote.Key] = remote;
        }
        Changed?.Invoke(remote);
    }

    void Decay()
    {
        List<AgentSnapshot> decayed;
        lock (_gate)
        {
            decayed = [.. _agents.Values
                .Where(a => !a.Remote && a.State == AgentState.Done && DateTimeOffset.Now - a.Since > DoneDecay)
                .Select(a => a with { State = AgentState.Idle, Detail = null, Declared = false, Since = DateTimeOffset.Now })];
            foreach (var a in decayed)
                _agents[a.Key] = a;
        }
        foreach (var a in decayed)
            Changed?.Invoke(a);
    }

    AgentSnapshot NewSnapshot(string key, string name)
    {
        var mapping = _config.Agents.FirstOrDefault(m => m.Name == name);
        return new AgentSnapshot(key, name, Host, AgentState.Offline, null, DateTimeOffset.Now, false, false, mapping?.Hue ?? FreeHue(), mapping?.Number);
    }

    /// <summary>The hue farthest from every hue already in use, so an unconfigured agent never looks like a configured one.</summary>
    int FreeHue()
    {
        var used = _config.Agents.Select(m => m.Hue).Concat(_agents.Values.Select(a => a.Hue)).OfType<int>()
            .Concat(BotHeadsConfig.DefaultHues).ToList();
        if (used.Count == 0)
            return 200;
        return Enumerable.Range(0, 72).Select(i => i * 5)
            .MaxBy(h => used.Min(u => Math.Min(Math.Abs(h - u), 360 - Math.Abs(h - u))));
    }

    static string KeyFor(string host, string name) => $"{host}/{name}";
}
