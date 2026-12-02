using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Botlings.Model;

namespace Botlings.Server;

/// <summary>
/// Pushes this machine's agents to every peer on change and on a heartbeat, and marks a peer's agents
/// offline when its heartbeat stops.
/// </summary>
public sealed class PeerSync : IDisposable
{
    public const string TokenHeader = "X-Botlings-Token";

    /// <summary>The sender's own listening port, so the receiver can push back to it.</summary>
    public const string PortHeader = "X-Botlings-Port";

    /// <summary>Names the sending machine on a push that carries all its botlings, so the receiver drops the ones it no longer has.</summary>
    public const string CompleteHeader = "X-Botlings-Complete";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    static readonly TimeSpan Heartbeat = TimeSpan.FromSeconds(30);
    static readonly TimeSpan Stale = TimeSpan.FromSeconds(100);

    readonly BotlingsConfig _config;
    readonly AgentRegistry _registry;
    readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(3) };
    readonly ConcurrentDictionary<string, DateTimeOffset> _lastSeen = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Where each host last pushed from, so a peer on DHCP needs no fixed address in the config.</summary>
    readonly ConcurrentDictionary<string, string> _learned = new(StringComparer.OrdinalIgnoreCase);
    readonly Timer _timer;

    public PeerSync(BotlingsConfig config, AgentRegistry registry)
    {
        _config = config;
        _registry = registry;
        _http.DefaultRequestHeaders.Add(TokenHeader, config.Token);
        _http.DefaultRequestHeaders.Add(PortHeader, config.Port.ToString(System.Globalization.CultureInfo.InvariantCulture));
        registry.Changed += OnChanged;
        _timer = new Timer(_ => Tick(), null, TimeSpan.FromSeconds(2), Heartbeat);
    }

    void OnChanged(AgentSnapshot agent)
    {
        if (!agent.Remote)
            _ = PushAsync([agent]);
    }

    /// <summary>Every base URL this machine pushes to: the configured peers and the ones that pushed here.</summary>
    public IReadOnlyList<string> Targets =>
        [.. _config.Peers.Select(p => p.TrimEnd('/')).Concat(_learned.Values).Distinct(StringComparer.OrdinalIgnoreCase)];

    public void Receive(IReadOnlyList<AgentSnapshot> snapshots, IPAddress? from = null, int? port = null, string? completeFrom = null)
    {
        if (from is not null && port is > 0 and <= 65535)
        {
            var address = from.IsIPv4MappedToIPv6 ? from.MapToIPv4() : from;
            var url = new UriBuilder("http", address.ToString(), port.Value).Uri.GetLeftPart(UriPartial.Authority);
            foreach (var host in snapshots.Select(PeerInput.Accept).OfType<AgentSnapshot>().Select(s => s.Host).Distinct(StringComparer.OrdinalIgnoreCase))
                _learned[host] = url;
        }

        var accepted = snapshots.Select(PeerInput.Accept).OfType<AgentSnapshot>().ToList();
        foreach (var s in accepted)
        {
            _lastSeen[s.Host] = DateTimeOffset.Now;
            _registry.ApplyRemote(s);
        }

        // A complete list from a machine is all it has: its botlings missing from it have gone there.
        if (completeFrom is { Length: > 0 and <= PeerInput.MaxHost } sender)
            _registry.ForgetRemote(sender, [.. accepted.Where(s => s.Host.Equals(sender, StringComparison.OrdinalIgnoreCase)).Select(s => s.Key)]);
    }

    void Tick()
    {
        _ = PushAsync([.. _registry.All().Where(a => !a.Remote)], complete: true);

        foreach (var (host, seen) in _lastSeen)
        {
            if (DateTimeOffset.Now - seen < Stale)
                continue;
            foreach (var a in _registry.All().Where(a => a.Remote && a.Host.Equals(host, StringComparison.OrdinalIgnoreCase) && a.State != AgentState.Offline))
                _registry.ApplyRemote(a with { State = AgentState.Offline, Detail = "unreachable", Declared = false });
        }
    }

    async Task PushAsync(IReadOnlyList<AgentSnapshot> local, bool complete = false)
    {
        var snapshots = local.Select(PeerInput.Outgoing).ToList();
        foreach (var peer in Targets)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, $"{peer}/peer") { Content = JsonContent.Create(snapshots, options: Json) };
                if (complete)
                    request.Headers.Add(CompleteHeader, AgentRegistry.Host);
                using var _ = await _http.SendAsync(request);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            {
                // A sleeping or absent peer is normal; the heartbeat catches it up when it returns.
            }
        }
    }

    public void Dispose()
    {
        _registry.Changed -= OnChanged;
        _timer.Dispose();
        _http.Dispose();
    }
}
