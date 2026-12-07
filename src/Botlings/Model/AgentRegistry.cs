using System.Text.Json;
using System.Text.Json.Serialization;
using Botlings.Platform;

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

    /// <summary>How long the botling of an unmapped session stays, offline, after the session ends.</summary>
    public static readonly TimeSpan EndedLinger = TimeSpan.FromMinutes(10);

    /// <summary>How long a session's announcement of a call to these tools waits for the call to arrive.</summary>
    static readonly TimeSpan AnnouncementLife = TimeSpan.FromSeconds(15);

    readonly List<(string Cwd, string Transcript, DateTimeOffset At)> _announced = [];
    readonly Dictionary<string, string?> _repositories = new(StringComparer.OrdinalIgnoreCase);

    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public static string DefaultStatePath => Path.Combine(BotlingsConfig.Folder, "state.json");

    readonly string? _statePath;
    readonly DateTimeOffset? _sessionStarted;

    public IReadOnlyList<string> DesktopRoots { get; init; } = DesktopSessions.DefaultRoots();

    /// <param name="statePath">Where this machine's agents persist across restarts; null keeps state in memory only.</param>
    /// <param name="sessionStarted">
    /// When the user's login session began; no session of Claude Code outlives it. Null reads it from the system.
    /// </param>
    public AgentRegistry(BotlingsConfig config, string? statePath = null, DateTimeOffset? sessionStarted = null)
    {
        _config = config;
        _statePath = statePath;
        _sessionStarted = sessionStarted ?? (statePath is null ? null : LoginSession.Started());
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
        _silence = new Timer(_ =>
        {
            var now = DateTimeOffset.Now;
            CheckSilence(now);
            CheckSleep(now);
            ClearEnded(now);
            DiscoverSessionUrls();
        }, null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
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
                var restored = saved with
                {
                    Hue = mapping?.Hue ?? saved.Hue ?? FreeHue(),
                    Number = mapping?.Number ?? saved.Number,
                    White = mapping?.White ?? saved.White,
                };
                // A session last heard from before this login has ended with it, sending nothing on its way out.
                if (restored.State != AgentState.Offline && (restored.LastHook ?? restored.Since) < _sessionStarted)
                    restored = restored.WithSubagents(new Dictionary<string, DateTimeOffset>()) with
                    {
                        State = AgentState.Offline, Detail = null, Declared = false, Asleep = false, Silent = false,
                        SessionUrl = null, DesktopSession = null, Emote = null, EmoteUntil = null,
                    };
                _agents[saved.Key] = restored;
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

            // A subagent that died without a word would orbit for ever.
            var docked = _agents.Values
                .Where(a => !a.Remote && a.Subagents is { } s && s.Values.Any(seen => now - seen > SilenceLimit))
                .Select(a => a.WithSubagents(a.Subagents!.Where(s => now - s.Value <= SilenceLimit).ToDictionary(StringComparer.Ordinal)))
                .ToList();
            silenced.AddRange(docked);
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

    /// <summary>The botling with this key as it is now, or null once it is gone.</summary>
    public AgentSnapshot? Find(string key)
    {
        lock (_gate) return _agents.GetValueOrDefault(key);
    }

    /// <summary>
    /// The name for sessions in a working directory. A mapping by full path names everything under it, the longest path
    /// winning; then a mapping by folder name, for the outermost folder that has one, since a checkout can hold a folder
    /// named like another checkout (Webshop2/Source/Webshop) and the checkout is the one that names the agent; then the
    /// repository the directory is in; then the directory itself. Two sessions with one name are numbered apart.
    /// </summary>
    public string NameFor(string workingDirectory)
    {
        var segments = Segments(workingDirectory);
        var mappings = _config.Mappings;
        if (mappings.Where(m => IsPath(m.Folder) && Within(workingDirectory, m.Folder)).MaxBy(m => Segments(m.Folder).Length) is { } byPath)
            return byPath.Name;
        foreach (var segment in segments)
            if (mappings.FirstOrDefault(m => !IsPath(m.Folder) && m.Folder.Equals(segment, StringComparison.OrdinalIgnoreCase)) is { } mapping)
                return mapping.Name;
        return RepositoryName(workingDirectory) ?? segments.LastOrDefault() ?? "?";
    }

    static string[] Segments(string path) => path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);

    static bool IsPath(string folder) => folder.Contains('/') || folder.Contains('\\');

    /// <summary>Whether <paramref name="path"/> is <paramref name="folder"/> or inside it, by whole folders and ignoring case.</summary>
    static bool Within(string path, string folder)
    {
        var p = Segments(path);
        var f = Segments(folder);
        return f.Length > 0 && p.Length >= f.Length && f.Select((s, i) => s.Equals(p[i], StringComparison.OrdinalIgnoreCase)).All(same => same);
    }

    /// <summary>
    /// The folder name of the repository holding the directory: the nearest one with a .git folder or file. Only a fully
    /// qualified path is looked up, since a relative one would resolve against this app's own folder.
    /// </summary>
    string? RepositoryName(string workingDirectory)
    {
        if (!Path.IsPathFullyQualified(workingDirectory))
            return null;
        lock (_repositories)
        {
            if (_repositories.TryGetValue(workingDirectory, out var known))
                return known;
        }
        string? name = null;
        try
        {
            for (var dir = new DirectoryInfo(workingDirectory); dir is not null && name is null; dir = dir.Parent)
            {
                var marker = Path.Combine(dir.FullName, ".git");
                if (Directory.Exists(marker) || File.Exists(marker))
                    name = dir.Name;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException)
        {
        }
        lock (_repositories)
            _repositories[workingDirectory] = name;
        return name;
    }

    /// <summary>Whether <paramref name="name"/> is <paramref name="baseName"/> or one of its numbered seats.</summary>
    static bool InFamily(string name, string baseName) =>
        name.Equals(baseName, StringComparison.OrdinalIgnoreCase)
        || (name.Length > baseName.Length + 1
            && name.StartsWith(baseName + " ", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(name.AsSpan(baseName.Length + 1), out var n) && n >= 2);

    static string Seat(string baseName, int n) => n == 1 ? baseName : $"{baseName} {n}";

    /// <summary>
    /// Whether a new session may take over this botling: its session has ended, gone silent, or shown no sign of life
    /// for <see cref="SilenceLimit"/>. A session waiting on the user keeps its botling however long it waits.
    /// </summary>
    static bool Vacant(AgentSnapshot agent, DateTimeOffset now) =>
        agent.TranscriptPath is null
        || agent.ClearedAt is not null
        || agent.State == AgentState.Offline
        || agent.Silent
        || (agent.State != AgentState.NeedsYou && (agent.LastHook is null || now - LastSignOfLife(agent) > SilenceLimit));

    /// <summary>The botling for a session: the one already holding its transcript, else the first vacant seat of its name.</summary>
    string SessionSeat(string baseName, string transcript, DateTimeOffset now)
    {
        var holders = _agents.Values.Where(a => !a.Remote && a.TranscriptPath == transcript).ToList();
        if (holders.Count > 0)
            return (holders.FirstOrDefault(a => InFamily(a.Name, baseName)) ?? holders[0]).Name;
        for (var n = 1; ; n++)
        {
            var name = Seat(baseName, n);
            if (!_agents.TryGetValue(KeyFor(Host, name), out var held) || Vacant(held, now))
                return name;
        }
    }

    /// <summary>The most recently active botling of a name, for a change that does not say which session it is from.</summary>
    string LatestSeat(string baseName) =>
        _agents.Values
            .Where(a => !a.Remote && InFamily(a.Name, baseName))
            .OrderByDescending(a => a.LastHook ?? DateTimeOffset.MinValue)
            .ThenBy(a => a.Name.Length)
            .FirstOrDefault()?.Name ?? baseName;

    /// <summary>
    /// Records that the session with <paramref name="transcript"/> is about to call one of these tools. The tools are
    /// told only a working directory, which several sessions can share; the call that follows goes to this session.
    /// </summary>
    public void NoteOwnTool(string workingDirectory, string transcript)
    {
        lock (_gate)
        {
            var now = DateTimeOffset.Now;
            _announced.RemoveAll(a => now - a.At > AnnouncementLife);
            _announced.Add((workingDirectory, transcript, now));
        }
    }

    /// <summary>The session that announced a tool call from this directory, or the only recent announcement at all.</summary>
    (string Cwd, string Transcript)? TakeAnnouncement(string workingDirectory)
    {
        lock (_gate)
        {
            var now = DateTimeOffset.Now;
            _announced.RemoveAll(a => now - a.At > AnnouncementLife);
            var related = _announced.FindLastIndex(a => Within(a.Cwd, workingDirectory) || Within(workingDirectory, a.Cwd));
            var index = related >= 0 ? related : _announced.Count == 1 ? 0 : -1;
            if (index < 0)
                return null;
            var (cwd, transcript, _) = _announced[index];
            _announced.RemoveAt(index);
            return (cwd, transcript);
        }
    }

    /// <summary>Removes the botlings of unmapped sessions that ended more than <see cref="EndedLinger"/> ago.</summary>
    public void ClearEnded(DateTimeOffset now)
    {
        var mapped = _config.Mappings.Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<string> gone;
        lock (_gate)
        {
            gone = [.. _agents.Values
                .Where(a => !a.Remote && a.State == AgentState.Offline && !mapped.Contains(a.Name) && now - a.Since > EndedLinger)
                .Select(a => a.Key)];
            foreach (var key in gone)
                _agents.Remove(key);
        }
        foreach (var key in gone)
            Removed?.Invoke(key);
    }

    /// <summary>
    /// Records the transcript a hook names. A different transcript means a new session in the same folder, so the old
    /// session's URL no longer applies.
    /// </summary>
    public static AgentSnapshot WithTranscript(AgentSnapshot agent, string? transcript) =>
        transcript is null || transcript == agent.TranscriptPath
            ? agent
            : agent with
            {
                TranscriptPath = transcript,
                SessionUrl = agent.TranscriptPath is null ? agent.SessionUrl : null,
                DesktopSession = agent.TranscriptPath is null ? agent.DesktopSession : null,
                ClearedAt = null,
            };

    readonly Dictionary<string, long> _scanned = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Fills in where a click takes every local agent that has nowhere yet: the claude.ai URL from its transcript, else
    /// the Claude Desktop session the app keeps a record of. A transcript is read again only once it has grown, since the
    /// URL line can first appear partway through a session.
    /// </summary>
    public void DiscoverSessionUrls()
    {
        foreach (var agent in All().Where(a => !a.Remote && a.SessionUrl is null && a.DesktopSession is null && a.TranscriptPath is not null))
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
            var url = SessionUrlFinder.Find(path);
            var desktop = url is null ? DesktopSessions.Find(path, DesktopRoots) : null;
            if (url is null && desktop is null)
                continue;
            lock (_gate)
            {
                if (!_agents.TryGetValue(agent.Key, out var current) || current.SessionUrl is not null || current.DesktopSession is not null || current.TranscriptPath != path)
                    continue;
                _agents[agent.Key] = current with { SessionUrl = url, DesktopSession = desktop };
            }
            Changed?.Invoke(All().Single(a => a.Key == agent.Key));
        }
    }

    /// <summary>
    /// Applies a tool's change to the agent working in <paramref name="workingDirectory"/>: the session that announced
    /// the call, else the most recently active session there.
    /// </summary>
    public AgentSnapshot Update(string workingDirectory, Func<AgentSnapshot, AgentSnapshot?> change) =>
        TakeAnnouncement(workingDirectory) is { } announced
            ? Update(announced.Cwd, announced.Transcript, change)
            : Update(workingDirectory, null, change);

    /// <summary>
    /// Applies a hook's change to the session it came from. A hook's working directory follows the session's shell,
    /// which can move into another folder, so the botling already holding the transcript decides first; a new transcript
    /// takes the first vacant seat of its folder's name. Without a transcript, the folder's latest session takes it.
    /// </summary>
    public AgentSnapshot Update(string workingDirectory, string? transcript, Func<AgentSnapshot, AgentSnapshot?> change)
    {
        var baseName = NameFor(workingDirectory);
        AgentSnapshot? next;
        lock (_gate)
        {
            var name = transcript is null ? LatestSeat(baseName) : SessionSeat(baseName, transcript, DateTimeOffset.Now);
            var key = KeyFor(Host, name);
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

    /// <summary>
    /// Applies a change to the botling of the session writing <paramref name="transcript"/>, if it has one, and never gives
    /// it one: for a session's start and end, which on their own say nothing worth showing. A run that opens and closes
    /// without a prompt, such as a tool checking for Claude Code, would otherwise leave a botling behind.
    /// </summary>
    public AgentSnapshot? UpdateShown(string transcript, Func<AgentSnapshot, AgentSnapshot?> change)
    {
        AgentSnapshot? next;
        lock (_gate)
        {
            if (_agents.Values.FirstOrDefault(a => !a.Remote && a.TranscriptPath == transcript) is not { } current)
                return null;
            next = change(current);
            if (next is null || next == current)
                return current;
            if (next.State != current.State)
                next = next with { Since = DateTimeOffset.Now };
            _agents[current.Key] = next;
        }
        Changed?.Invoke(next);
        return next;
    }

    /// <summary>How long a cleared botling waits for the fresh session to take it over.</summary>
    static readonly TimeSpan ClearHandover = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Hands the session writing <paramref name="transcript"/>, which has just started, a botling its folder already has
    /// and no session holds: the one cleared moments ago, so a cleared session carries on under the same name, else the
    /// first seat that has ended or never run. A session that is only quiet keeps its botling. Never adds a botling, so
    /// null when there is none free.
    /// </summary>
    public AgentSnapshot? TakeFreeSeat(string workingDirectory, string transcript, Func<AgentSnapshot, AgentSnapshot?> change)
    {
        var baseName = NameFor(workingDirectory);
        var now = DateTimeOffset.Now;
        AgentSnapshot? next;
        lock (_gate)
        {
            var family = _agents.Values.Where(a => !a.Remote && InFamily(a.Name, baseName)).ToList();
            var free = family
                .Where(a => a.ClearedAt is { } at && now - at <= ClearHandover)
                .OrderByDescending(a => a.ClearedAt)
                .Concat(family
                    .Where(a => a.TranscriptPath is null || a.State == AgentState.Offline || a.ClearedAt is not null)
                    .OrderBy(a => a.Name.Length)
                    .ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase))
                .FirstOrDefault();
            if (free is null)
                return null;
            var handed = free with { TranscriptPath = transcript, SessionUrl = null, DesktopSession = null, ClearedAt = null };
            next = change(handed) ?? handed;
            if (next.State != free.State)
                next = next with { Since = now };
            _agents[free.Key] = next;
        }
        Changed?.Invoke(next);
        return next;
    }

    /// <summary>Gives the agent in <paramref name="workingDirectory"/> a hue of its own choosing, kept in the config.</summary>
    public AgentSnapshot SetHue(string workingDirectory, int hue)
    {
        var agent = Update(workingDirectory, current => current with { Hue = hue, White = false });
        if (IsSeatOne(agent, workingDirectory))
            _config.SetHue(agent.Name, agent.Name, hue);
        return agent;
    }

    /// <summary>Makes the agent in <paramref name="workingDirectory"/> white, kept in the config.</summary>
    public AgentSnapshot SetWhite(string workingDirectory)
    {
        var agent = Update(workingDirectory, current => current with { White = true });
        if (IsSeatOne(agent, workingDirectory))
            _config.SetWhite(agent.Name, agent.Name, agent.Hue ?? FreeHue());
        return agent;
    }

    /// <summary>
    /// Whether a colour choice belongs in the config: only for the botling that carries the folder's own name. A
    /// numbered one is a passing second session and keeps its colour in its own state. An unmapped name is its folder's
    /// name, so the mapping it gets is keyed by that folder.
    /// </summary>
    bool IsSeatOne(AgentSnapshot agent, string workingDirectory) => agent.Name.Equals(NameFor(workingDirectory), StringComparison.OrdinalIgnoreCase);

    /// <summary>Removes a peer's botlings other than <paramref name="keep"/>, after it sent its complete list. Never this machine's own.</summary>
    public void ForgetRemote(string host, IReadOnlyCollection<string> keep)
    {
        if (host.Equals(Host, StringComparison.OrdinalIgnoreCase))
            return;
        var kept = keep.ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<string> gone;
        lock (_gate)
        {
            gone = [.. _agents.Values
                .Where(a => a.Remote && a.Host.Equals(host, StringComparison.OrdinalIgnoreCase) && !kept.Contains(a.Key))
                .Select(a => a.Key)];
            foreach (var key in gone)
                _agents.Remove(key);
        }
        foreach (var key in gone)
            Removed?.Invoke(key);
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
            .ToList();
        if (used.Count == 0)
            return 200;
        return Enumerable.Range(0, 72).Select(i => i * 5)
            .MaxBy(h => used.Min(u => Math.Min(Math.Abs(h - u), 360 - Math.Abs(h - u))));
    }

    public static string KeyFor(string host, string name) => $"{host}/{name}";
}
