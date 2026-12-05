using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace Botlings.Model;

public sealed class BotlingsConfig
{
    public int Port { get; set; } = 7777;

    /// <summary>The pairing key: every machine that pairs holds the same one. Peers send it on /peer, and the relay seals with it.</summary>
    public string Token { get; set; } = "";

    /// <summary>Whether to sync with peers on the local network, which listens beyond this machine; null in a config from before the setting.</summary>
    public bool? LocalNetwork { get; set; }

    /// <summary>Whether local network sync runs: switched on, or set up before the switch existed, and with a key to pair by.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool LocalNetworkOn => Token.Length > 0 && (LocalNetwork ?? true);

    /// <summary>A new pairing key: 32 random bytes, in characters that survive copying between machines.</summary>
    public static string NewPairingKey() => System.Buffers.Text.Base64Url.EncodeToString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));

    /// <summary>Base URLs of other Botlings instances, e.g. http://my-mac.local:7777.</summary>
    public List<string> Peers { get; set; } = [];

    /// <summary>
    /// A relay for peers that cannot reach each other directly, or null for none: an ntfy server, public, paid or
    /// self-hosted, that carries digests encrypted with <see cref="Token"/>.
    /// </summary>
    public RelaySettings? Relay { get; set; }

    public List<AgentMapping> Agents { get; set; } = [];

    public double? WindowX { get; set; }
    public double? WindowY { get; set; }

    /// <summary>Whether the whole app is hidden; the tray icon brings it back.</summary>
    public bool Hidden { get; set; }

    /// <summary>The botlings' size, one of <see cref="BotlingScale.Steps"/>.</summary>
    public double Scale { get; set; } = 1.0;

    /// <summary>Whether the botlings line up in a row or a column under the remote.</summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<BotlingLayout>))]
    public BotlingLayout Layout { get; set; }

    /// <summary>Whether the strip shows only active botlings, as <see cref="AgentActivity.IsActive"/> decides.</summary>
    public bool ActiveOnly { get; set; }

    /// <summary>Minutes a botling stays active after its session was last heard from, or null for <see cref="AgentActivity.DefaultWindow"/>.</summary>
    public double? ActiveMinutes { get; set; }

    /// <summary>How long a botling stays active after its session was last heard from.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public TimeSpan ActiveWindow => ActiveMinutes is { } minutes && minutes > 0
        ? TimeSpan.FromMinutes(Math.Min(minutes, LongestActiveWindow.TotalMinutes))
        : AgentActivity.DefaultWindow;

    /// <summary>The longest <see cref="ActiveWindow"/> a config can ask for.</summary>
    public static readonly TimeSpan LongestActiveWindow = TimeSpan.FromDays(30);

    /// <summary>The folder name of the outfit this machine dresses every botling in, or null for none.</summary>
    public string? Outfit { get; set; }

    /// <summary>Outfits that ship with the app, next to it.</summary>
    public static string BundledOutfits => Path.Combine(AppContext.BaseDirectory, "Outfits");

    /// <summary>Outfits added by the user; one here replaces a bundled outfit of the same folder name.</summary>
    public static string UserOutfits => Path.Combine(Folder, "Outfits");

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    /// <summary>
    /// Selects an independent instance, e.g. one per Claude account: its own config, state and port.
    /// Null is the default instance.
    /// </summary>
    public static string? Profile { get; set; }

    /// <summary>The default instance's folder, which also holds every other instance's under <c>profiles</c>.</summary>
    public static string Root => Path.Combine(AppData, "Botlings");

    public static string Folder => Profile is null ? Root : Instances.Folder(Root, Profile);

    public static string FilePath => Path.Combine(Folder, "config.json");

    static string AppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    /// <summary>Moves the folder of the app's former name, BotHeads, into place, unless the new one already exists.</summary>
    public static void MoveLegacyFolder(string legacy, string current)
    {
        if (Directory.Exists(legacy) && !Directory.Exists(current))
            Directory.Move(legacy, current);
    }

    public static BotlingsConfig Load()
    {
        MoveLegacyFolder(Path.Combine(AppData, "BotHeads"), Path.Combine(AppData, "Botlings"));
        if (File.Exists(FilePath))
        {
            var loaded = JsonSerializer.Deserialize<BotlingsConfig>(File.ReadAllText(FilePath), Json) ?? new();
            loaded._path = FilePath;
            return loaded;
        }

        var config = CreateDefault();
        config._path = FilePath;
        config.Save();
        return config;
    }

    /// <summary>Guards <see cref="Agents"/> and the file, which the UI and the server both write.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public Lock Gate { get; } = new();

    /// <summary>Where <see cref="Save"/> writes. Only a config from <see cref="Load"/> has one, so one built in code never touches the file.</summary>
    string? _path;

    /// <summary>Writes this config to <paramref name="path"/>, where every later <see cref="Save"/> goes too.</summary>
    public void SaveAs(string path)
    {
        _path = path;
        Save();
    }

    public void Save()
    {
        if (_path is null)
            return;
        lock (Gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(this, Json));
        }
    }

    /// <summary>A copy of <see cref="Agents"/> that is safe to read while another thread changes it.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<AgentMapping> Mappings
    {
        get { lock (Gate) return [.. Agents]; }
    }

    /// <summary>Records an agent's chosen hue, adding a mapping for an agent that had none.</summary>
    public void SetHue(string name, string folder, int hue) => SetColour(name, folder, hue, white: false);

    /// <summary>Records that an agent chose white, keeping its hue for when it picks a colour again.</summary>
    public void SetWhite(string name, string folder, int hue) => SetColour(name, folder, hue, white: true);

    void SetColour(string name, string folder, int hue, bool white)
    {
        lock (Gate)
        {
            var i = Agents.FindIndex(a => a.Name == name);
            if (i >= 0)
                Agents[i] = Agents[i] with { Hue = white ? Agents[i].Hue ?? hue : hue, White = white };
            else
                Agents.Add(new AgentMapping(folder, name, hue, White: white));
        }
        Save();
    }

    static int FreePort(int from)
    {
        for (var port = from; port < from + 100; port++)
        {
            try
            {
                var probe = new TcpListener(IPAddress.Loopback, port);
                probe.Start();
                probe.Stop();
                return port;
            }
            catch (SocketException)
            {
            }
        }
        throw new InvalidOperationException($"No free port from {from}.");
    }

    /// <summary>
    /// The config a first start writes: no agents, since every session is found from its hooks and named after its
    /// repository. A profile gets a port of its own beside the default instance.
    /// </summary>
    public static BotlingsConfig CreateDefault() => Profile is null ? new() : new() { Port = FreePort(7778) };
}
