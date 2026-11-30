using System.Text.Json;
using System.Text.Json.Serialization;

namespace Botlings.Model;

/// <summary>
/// The single source of truth for agent state. Thread-safe; raises <see cref="Changed"/> on the caller's thread.
/// </summary>
public sealed class AgentRegistry
{
    readonly Lock _gate = new();
    readonly Dictionary<string, AgentSnapshot> _agents = new(StringComparer.OrdinalIgnoreCase);
    readonly BotlingsConfig _config;
    readonly Timer _save;
    readonly Timer _silence;

    public static readonly TimeSpan SilenceLimit = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan BackToSleep = TimeSpan.FromMinutes(2);

    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public static string DefaultStatePath => Path.Combine(BotlingsConfig.Folder, "state.json");

    readonly string? _statePath;

    /// <param name="statePath">Where this machine's agents persist across restarts; null keeps state in memory only.</param>
    public AgentRegistry(BotlingsConfig config, string? statePath = null)
    {
        _config = config;
        _statePath = statePath;
        foreach (var mapping in config.Mappings)
        {
            var key = KeyFor(Host, mapping.Name);
            _agents[key] = new AgentSnapshot(key, mapping.Name, Host, AgentState.Offline, null, DateTimeOffset.Now, false, false, mapping.Hue, mapping.Number,
                White: mapping.White);
        }
        Restore();
        _save = new Timer(_ => Save());
        Changed += _ => _save.Change(TimeSpan.FromSeconds(2), Timeout.InfiniteTimeSpan);
        Removed += _ => _save.Change(TimeSpan.FromSeconds(2), Timeout.InfiniteTimeSpan);
        _silence = new Timer(_ => { var now = DateTimeOffset.Now; CheckSilence(now); CheckSleep(now); DiscoverSessionUrls(); }, null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
    }

    /// <summary>
    /// Brings back this machine's agents as they were, since a session waiting on the user sends no hook to correct a
    /// blank, and every peer botling seen before as offline, so the strip keeps its botlings until its peers check in.
    /// </summary>
    void Restore()
    {
        try
        {
            if (_statePath is null || !File.Exists(_statePath))
                return;
            foreach (var saved in JsonSerializer.Deserialize<List<AgentSnapshot>>(File.ReadAllText(_statePath), Json) ?? [])
            {
                if (!saved.Host.Equals(Host, StringComparison.OrdinalIgnoreCase))
                {
                    if (saved.Remote && saved.Name.Length > 0 && saved.Host.Length > 0)
                    {
                        var key = KeyFor(saved.Host, saved.Name);
                        _agents[key] = new AgentSnapshot(key, saved.Name, saved.Host, AgentState.Offline, null, saved.Since,
                            false, Remote: true, saved.Hue, saved.Number, SessionUrl: SessionUrl.IsValid(saved.SessionUrl) ? saved.SessionUrl : null,
                            White: saved.White);
                    }
                    continue;
                }
                if (saved.Remote)
                    continue;
                var mapping = _config.Mappings.FirstOrDefault(m => m.Name == saved.Name);
                _agents[saved.Key] = saved with
                {
                    Hue = mapping?.Hue ?? saved.Hue ?? FreeHue(),
                    Number = mapping?.Number ?? saved.Number,
                    White = mapping?.White ?? saved.White,
                };
            }
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            // A missing or damaged state file just means starting from offline.
        }
    }

    /// <summary>Writes the state file now rather than after the usual pause.</summary>
    public void SaveNow() => Save();

    void Save()
    {
        if (_statePath is null)
            return;
        try
        {
            File.WriteAllText(_statePath, JsonSerializer.Serialize(All().Select(a => a with { TranscriptPath = a.Remote ? null : a.TranscriptPath }), Json));
        }
        catch (IOException)
        {
            // The next change tries again.
        }
    }

    public static string Host { get; } = Environment.MachineName;

    /// <summary>
    /// Flags thinking agents with no hook and no transcript write within <see cref="SilenceLimit"/>. A crashed or killed
    /// session sends no SessionEnd, and would otherwise look busy forever.
    /// </summary>
    public void CheckSilence(DateTimeOffset now)
    {
        List<AgentSnapshot> silenced;
        lock (_gate)
        {
            silenced = [.. _agents.Values
                .Where(a => !a.Remote && !a.Silent && a.State == AgentState.Thinking && a.LastHook is not null)
                .Where(a => now - LastSignOfLife(a) >= SilenceLimit)
                .Select(a => a with { Silent = true })];
            foreach (var a in silenced)
                _agents[a.Key] = a;
        }
        foreach (var a in silenced)
            Changed?.Invoke(a);
    }

    /// <summary>
    /// Returns an asleep agent to Sleeping once activity has stopped for <see cref="BackToSleep"/>. Only the agent declaring
    /// another state wakes it for real; a question waiting on the user is left showing.
    /// </summary>
    public void CheckSleep(DateTimeOffset now)
    {
        List<AgentSnapshot> dozed;
        lock (_gate)
        {
            dozed = [.. _agents.Values
                .Where(a => !a.Remote && a.Asleep && a.State is not (AgentState.Sleeping or AgentState.NeedsYou or AgentState.Offline))
                .Where(a => a.LastHook is null || now - a.LastHook >= BackToSleep)
                .Select(a => a with { State = AgentState.Sleeping, Detail = null, Declared = true, Silent = false, Since = now })];
            foreach (var a in dozed)
                _agents[a.Key] = a;
        }
        foreach (var a in dozed)
            Changed?.Invoke(a);
    }

    static DateTimeOffset LastSignOfLife(AgentSnapshot agent)
    {
        var last = agent.LastHook!.Value;
        try
        {
            if (agent.TranscriptPath is { } path && File.Exists(path))
            {
                var written = new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero);
                if (written > last)
                    last = written;
            }
        }
        catch (IOException)
        {
        }
        return last;
    }

    public event Action<AgentSnapshot>? Changed;

    /// <summary>Raised with the key of each botling that <see cref="ForgetOffline"/> removes.</summary>
    public event Action<string>? Removed;

    /// <summary>Drops every offline botling. One that is heard from again comes back.</summary>
    public void ForgetOffline()
    {
        List<string> gone;
        lock (_gate)
        {
            gone = [.. _agents.Values.Where(a => a.State == AgentState.Offline).Select(a => a.Key)];
            foreach (var key in gone)
                _agents.Remove(key);
        }
        foreach (var key in gone)
            Removed?.Invoke(key);
    }

    public IReadOnlyList<AgentSnapshot> All()
    {
        lock (_gate) return [.. _agents.Values];
    }

    /// <summary>
    /// The agent for a working directory: the mapping of its outermost folder that has one. A checkout can hold a
    /// folder named like another checkout (Webshop2/Source/Webshop), and the checkout is the one that names the agent.
    /// </summary>
    public string NameFor(string workingDirectory)
    {
        var segments = workingDirectory.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        var mappings = _config.Mappings;
        foreach (var segment in segments)
            if (mappings.FirstOrDefault(m => m.Folder.Equals(segment, StringComparison.OrdinalIgnoreCase)) is { } mapping)
                return mapping.Name;
        return segments.LastOrDefault() ?? "?";
    }

    /// <summary>
    /// Records the transcript a hook names. A different transcript means a new session in the same folder, so the old
    /// session's URL no longer applies.
    /// </summary>
    public static AgentSnapshot WithTranscript(AgentSnapshot agent, string? transcript) =>
        transcript is null || transcript == agent.TranscriptPath
            ? agent
            : agent with { TranscriptPath = transcript, SessionUrl = agent.TranscriptPath is null ? agent.SessionUrl : null };

    readonly Dictionary<string, long> _scanned = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Fills in the claude.ai URL of every local agent that has none, from its transcript. A transcript is read again
    /// only once it has grown, since the URL line can first appear partway through a session.
    /// </summary>
    public void DiscoverSessionUrls()
    {
        foreach (var agent in All().Where(a => !a.Remote && a.SessionUrl is null && a.TranscriptPath is not null))
        {
            var path = agent.TranscriptPath!;
            long length;
            try { length = new FileInfo(path).Length; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            lock (_scanned)
            {
                if (_scanned.TryGetValue(path, out var seen) && seen == length)
                    continue;
                _scanned[path] = length;
            }
            if (SessionUrlFinder.Find(path) is not { } url)
                continue;
            lock (_gate)
            {
                if (!_agents.TryGetValue(agent.Key, out var current) || current.SessionUrl is not null || current.TranscriptPath != path)
                    continue;
                _agents[agent.Key] = current with { SessionUrl = url };
            }
            Changed?.Invoke(All().Single(a => a.Key == agent.Key));
        }
    }

    /// <summary>Applies a local state change for the agent working in <paramref name="workingDirectory"/>.</summary>
    public AgentSnapshot Update(string workingDirectory, Func<AgentSnapshot, AgentSnapshot?> change) =>
        Update(workingDirectory, null, change);

    /// <summary>
    /// Applies a hook's change to the agent it came from. A hook's working directory follows the session's shell, which
    /// can move into another folder, so a transcript that already belongs to an agent decides first; the folder decides
    /// for a new transcript, and for one the folder's own agent holds.
    /// </summary>
    public AgentSnapshot Update(string workingDirectory, string? transcript, Func<AgentSnapshot, AgentSnapshot?> change)
    {
        var name = NameFor(workingDirectory);
        AgentSnapshot? next;
        lock (_gate)
        {
            var key = KeyFor(Host, name);
            if (transcript is not null
                && _agents.GetValueOrDefault(key)?.TranscriptPath != transcript
                && _agents.Values.FirstOrDefault(a => !a.Remote && a.TranscriptPath == transcript) is { } owner)
                key = owner.Key;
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

    /// <summary>Gives the agent in <paramref name="workingDirectory"/> a hue of its own choosing, kept in the config.</summary>
    public AgentSnapshot SetHue(string workingDirectory, int hue)
    {
        var name = NameFor(workingDirectory);
        _config.SetHue(name, workingDirectory.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? name, hue);
        return Update(workingDirectory, current => current with { Hue = hue, White = false });
    }

    /// <summary>Makes the agent in <paramref name="workingDirectory"/> white, kept in the config.</summary>
    public AgentSnapshot SetWhite(string workingDirectory)
    {
        var name = NameFor(workingDirectory);
        var hue = All().FirstOrDefault(a => !a.Remote && a.Name == name)?.Hue ?? FreeHue();
        _config.SetWhite(name, workingDirectory.Split(['/', '\\'],StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? name, hue);
        return Update(workingDirectory, current => current with { White = true });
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


    AgentSnapshot NewSnapshot(string key, string name)
    {
        var mapping = _config.Mappings.FirstOrDefault(m => m.Name == name);
        return new AgentSnapshot(key, name, Host, AgentState.Offline, null, DateTimeOffset.Now, false, false, mapping?.Hue ?? FreeHue(), mapping?.Number,
            White: mapping?.White ?? false);
    }

    /// <summary>The hue farthest from every hue already in use, so an unconfigured agent never looks like a configured one.</summary>
    int FreeHue()
    {
        var used = _config.Mappings.Select(m => m.Hue).Concat(_agents.Values.Select(a => a.Hue)).OfType<int>()
            .Concat(BotlingsConfig.DefaultHues).ToList();
        if (used.Count == 0)
            return 200;
        return Enumerable.Range(0, 72).Select(i => i * 5)
            .MaxBy(h => used.Min(u => Math.Min(Math.Abs(h - u), 360 - Math.Abs(h - u))));
    }

    public static string KeyFor(string host, string name) => $"{host}/{name}";
}
