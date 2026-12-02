using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Botlings.Model;
using Botlings.Platform;

namespace Botlings.Server;

/// <summary>
/// Swaps sealed digests with peers through an ntfy topic, for machines that cannot reach each other directly. Sends
/// when <see cref="RelayPacing"/> says so, listens on one long-lived subscription, and says goodbye on the way out.
/// </summary>
public sealed partial class NtfyRelay : IDisposable
{
    static readonly TimeSpan TickEvery = TimeSpan.FromSeconds(5);
    static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(30);

    /// <summary>How far back a fresh subscription reads: longer than the slowest keep-alive, so the last digest is always there.</summary>
    const string Replay = "20m";

    readonly RelaySettings _settings;
    readonly AgentRegistry _registry;
    readonly RelayCipher _cipher;
    readonly RelayPacing _pacing = new();
    readonly RelayInbox _inbox;
    readonly HttpClient _publish = new() { Timeout = TimeSpan.FromSeconds(10) };
    readonly HttpClient _subscribe = new() { Timeout = Timeout.InfiniteTimeSpan };
    readonly SemaphoreSlim _sending = new(1, 1);
    readonly CancellationTokenSource _stop = new();
    readonly Timer _timer;
    readonly Lock _gate = new();
    DateTimeOffset _retryAt;
    string? _lastId;
    DateOnly _day;
    int _sent, _received;

    public NtfyRelay(BotlingsConfig config, AgentRegistry registry)
    {
        _settings = config.Relay!;
        _registry = registry;
        _cipher = new RelayCipher(config.Token, _settings.Topic);
        _inbox = new RelayInbox(registry);
        if (_settings.AccessToken is { Length: > 0 } token)
        {
            _publish.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            _subscribe.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
        registry.Changed += OnChanged;
        _timer = new Timer(_ => { _inbox.Check(DateTimeOffset.Now); _ = SendIfDueAsync(); }, null, TimeSpan.FromSeconds(2), TickEvery);
        PowerEvents.Sleeping += OnSleeping;
        PowerEvents.Woke += OnWoke;
        _ = Task.Run(ListenAsync);
    }

    void OnChanged(AgentSnapshot agent)
    {
        if (!agent.Remote)
            _ = SendIfDueAsync();
    }

    /// <summary>Peers learn at once that this machine went to sleep, rather than when its next digest is overdue.</summary>
    void OnSleeping() => SayGoodbye(TimeSpan.FromSeconds(2));

    /// <summary>On waking, the botlings come back with the first digest rather than at the next keep-alive.</summary>
    void OnWoke()
    {
        _retryAt = default;
        _pacing.Reset();
        _ = SendIfDueAsync();
    }

    /// <summary>Sends a goodbye, waiting at most <paramref name="wait"/>; the next digest after it goes out at once.</summary>
    void SayGoodbye(TimeSpan wait)
    {
        var now = DateTimeOffset.Now;
        using var bye = new CancellationTokenSource(wait);
        try
        {
            // Off the caller's thread: a UI thread that is ending runs no continuations.
            Task.Run(() => PublishAsync(new RelayDigest(AgentRegistry.Host, now, now, true, []), bye.Token)).Wait(wait);
        }
        catch (AggregateException)
        {
        }
        _pacing.Reset();
    }

    /// <summary>Whether the config sets up a relay: a plain topic name on an http(s) server, and the peer token to seal with.</summary>
    public static bool Enabled(BotlingsConfig config) =>
        config.Token.Length > 0
        && config.Relay is { Enabled: true } relay
        && RelaySettings.IsTopicName(relay.Topic)
        && Uri.TryCreate(relay.Server, UriKind.Absolute, out var server)
        && server.Scheme is "http" or "https";

    public static Uri TopicUri(RelaySettings settings) => new(settings.Server.TrimEnd('/') + "/" + settings.Topic);

    /// <summary>Today's message counts, so a day of real use shows which ntfy plan is enough.</summary>
    public string Status
    {
        get
        {
            lock (_gate)
            {
                RollDay();
                return $"relay {TopicUri(_settings).Host}: sent {_sent}, received {_received} today";
            }
        }
    }

    /// <summary>A message from a line of ntfy's JSON stream, or null for keep-alives and anything else.</summary>
    public static NtfyMessage? ParseLine(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("event", out var e) || e.ValueKind != JsonValueKind.String || e.GetString() != "message"
                || !root.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String
                || !root.TryGetProperty("time", out var time) || !time.TryGetInt64(out var seconds)
                || !root.TryGetProperty("message", out var text) || text.ValueKind != JsonValueKind.String || text.GetString() is not { Length: > 0 } message)
                return null;
            return new NtfyMessage(id.GetString()!, DateTimeOffset.FromUnixTimeSeconds(seconds), message);
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            return null;
        }
    }

    async Task SendIfDueAsync()
    {
        // A send already under way covers this change; the next tick catches anything it missed.
        if (!await _sending.WaitAsync(0))
            return;
        try
        {
            var now = DateTimeOffset.Now;
            if (now < _retryAt)
                return;
            var visible = RelayPacing.Visible(_registry.All().Where(a => !a.Remote), now);
            if (!_pacing.Due(now, visible))
                return;
            if (await PublishAsync(new RelayDigest(AgentRegistry.Host, now, _pacing.NextBy(now, visible), false, visible, Complete: true), _stop.Token))
                _pacing.Sent(now, visible);
            else
                _retryAt = now + RetryAfter;
        }
        finally
        {
            _sending.Release();
        }
    }

    /// <summary>Publishes a digest, shedding detail text and then agents if it would not fit one message.</summary>
    async Task<bool> PublishAsync(RelayDigest digest, CancellationToken cancel)
    {
        var text = _cipher.Seal(digest);
        if (text.Length > RelayCipher.MaxMessage)
            digest = digest with { Agents = [.. digest.Agents.Select(a => a with { Detail = null })] };
        while ((text = _cipher.Seal(digest)).Length > RelayCipher.MaxMessage && digest.Agents.Count > 0)
            digest = digest with { Agents = [.. digest.Agents.Take(digest.Agents.Count - 1)], Complete = false };

        try
        {
            using var response = await _publish.PostAsync(TopicUri(_settings), new StringContent(text, Encoding.UTF8, "text/plain"), cancel);
            if (!response.IsSuccessStatusCode)
                return false;
            lock (_gate)
            {
                RollDay();
                _sent++;
            }
            return true;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or ObjectDisposedException)
        {
            return false;
        }
    }

    async Task ListenAsync()
    {
        var wait = TimeSpan.FromSeconds(5);
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                var uri = new Uri(TopicUri(_settings) + "/json?since=" + Uri.EscapeDataString(_lastId ?? Replay));
                using var response = await _subscribe.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, _stop.Token);
                if (response.IsSuccessStatusCode)
                {
                    wait = TimeSpan.FromSeconds(5);
                    using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(_stop.Token));
                    while (await reader.ReadLineAsync(_stop.Token) is { } line)
                    {
                        if (line.Length > RelayCipher.MaxMessage * 4 || ParseLine(line) is not { } message)
                            continue;
                        _lastId = message.Id;
                        if (_cipher.Open(message.Text) is { } digest && _inbox.Accept(digest, message.Time))
                        {
                            lock (_gate)
                            {
                                RollDay();
                                _received++;
                            }
                        }
                    }
                }
            }
            catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException or ObjectDisposedException)
            {
                // A dropped connection or a sleeping network is normal; reconnect and pick up after the last message read.
            }
            if (_stop.IsCancellationRequested)
                return;
            try
            {
                await Task.Delay(wait, _stop.Token);
            }
            catch (TaskCanceledException)
            {
                return;
            }
            wait = TimeSpan.FromTicks(Math.Min(wait.Ticks * 2, TimeSpan.FromMinutes(1).Ticks));
        }
    }

    void RollDay()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        if (today == _day)
            return;
        _day = today;
        _sent = 0;
        _received = 0;
    }

    public void Dispose()
    {
        _registry.Changed -= OnChanged;
        PowerEvents.Sleeping -= OnSleeping;
        PowerEvents.Woke -= OnWoke;
        _timer.Dispose();
        _stop.Cancel();
        SayGoodbye(TimeSpan.FromSeconds(3));
        _publish.Dispose();
        _subscribe.Dispose();
        _stop.Dispose();
    }
}
