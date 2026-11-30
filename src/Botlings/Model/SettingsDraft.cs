namespace Botlings.Model;

/// <summary>
/// The settings window's working copy of the config. Switching a network on gets it the pairing key and topic it needs
/// at once, so they can be copied to the other machine before saving. Only a network that is on is checked.
/// </summary>
public sealed class SettingsDraft
{
    const int ShortestKey = 16;

    public BotlingLayout Layout { get; set; }
    public double Scale { get; set; }
    public string? Outfit { get; set; }
    public bool LocalNetwork { get; set; }
    public List<string> Peers { get; set; } = [];
    public bool Relay { get; set; }
    public string Server { get; set; } = "";
    public string Topic { get; set; } = "";
    public string? AccessToken { get; set; }
    public string Key { get; set; } = "";

    public static SettingsDraft From(BotlingsConfig config) => new()
    {
        Layout = config.Layout,
        Scale = config.Scale,
        Outfit = config.Outfit,
        LocalNetwork = config.LocalNetworkOn,
        Peers = [.. config.Peers],
        Relay = config.Relay is { Enabled: true },
        Server = config.Relay?.Server ?? new RelaySettings().Server,
        Topic = config.Relay?.Topic ?? "",
        AccessToken = config.Relay?.AccessToken,
        Key = config.Token,
    };

    /// <summary>Gives a network that is on the pairing key and topic it lacks.</summary>
    public void EnsureReady()
    {
        if ((LocalNetwork || Relay) && Key.Length == 0)
            Key = BotlingsConfig.NewPairingKey();
        if (Relay && Topic.Trim().Length == 0)
            Topic = RelaySettings.NewTopic();
    }

    /// <summary>What stops the draft from being saved, as sentences for the window.</summary>
    public IReadOnlyList<string> Problems()
    {
        List<string> problems = [];
        if ((LocalNetwork || Relay) && (Key.Length < ShortestKey || Key.Any(char.IsWhiteSpace)))
            problems.Add($"The pairing key must be at least {ShortestKey} characters, without spaces.");
        if (LocalNetwork)
        {
            foreach (var peer in Peers.Where(p => !IsPeerAddress(p)))
                problems.Add($"\"{peer}\" is not a peer address like http://other-machine:7777.");
        }
        if (Relay)
        {
            if (!IsWebAddress(Server.Trim()))
                problems.Add("The relay server must be an address like https://ntfy.sh.");
            if (!RelaySettings.IsTopicName(Topic.Trim()))
                problems.Add("The topic may only hold letters, digits, - and _, at most 64.");
        }
        return problems;
    }

    /// <summary>
    /// Writes the network settings to the config and says whether they changed, so the server restarts only then. The
    /// layout, size and outfit are applied by the window, which redraws for them.
    /// </summary>
    public bool ApplyTo(BotlingsConfig config)
    {
        EnsureReady();
        var before = Network(config);
        config.Token = Key;
        config.LocalNetwork = LocalNetwork;
        config.Peers = [.. Peers.Select(p => p.Trim().TrimEnd('/'))];
        if (Relay || config.Relay is not null)
        {
            config.Relay = new RelaySettings
            {
                Enabled = Relay,
                Server = Server.Trim(),
                Topic = Topic.Trim(),
                AccessToken = string.IsNullOrWhiteSpace(AccessToken) ? null : AccessToken.Trim(),
            };
        }
        return Network(config) != before;
    }

    static string Network(BotlingsConfig c) =>
        string.Join('\n', c.LocalNetworkOn, c.Token, string.Join(' ', c.Peers), c.Relay?.Enabled, c.Relay?.Server, c.Relay?.Topic, c.Relay?.AccessToken);

    static bool IsWebAddress(string text) =>
        Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";

    static bool IsPeerAddress(string text) =>
        Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"
        && uri.AbsolutePath == "/" && uri.Query.Length == 0 && uri.Fragment.Length == 0;
}
