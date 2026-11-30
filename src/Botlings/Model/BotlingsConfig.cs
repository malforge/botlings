using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace Botlings.Model;

public sealed class BotlingsConfig
{
    public int Port { get; set; } = 7777;

    /// <summary>Shared secret that peers send on /peer. Empty disables peer sync.</summary>
    public string Token { get; set; } = "";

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

    public static string Folder => Profile is null
        ? Path.Combine(AppData, "Botlings")
        : Path.Combine(AppData, "Botlings", "profiles", Profile);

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

        var config = Profile is null
            ? new BotlingsConfig { Agents = DefaultAgents() }
            : new BotlingsConfig { Port = FreePort(7778) };
        config._path = FilePath;
        config.Save();
        return config;
    }

    /// <summary>Guards <see cref="Agents"/> and the file, which the UI and the server both write.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public Lock Gate { get; } = new();

    /// <summary>Where <see cref="Save"/> writes. Only a config from <see cref="Load"/> has one, so one built in code never touches the file.</summary>
    string? _path;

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

    static readonly List<AgentMapping> MacAgents = [new("Webshop", "Hazel", 185, 4), new("Webshop2", "Delia", 48, 5)];
    static readonly List<AgentMapping> WindowsAgents = [new("Webshop", "Ida", 115, 1), new("Webshop2", "Lena", 268, 2), new("Webshop3", "Rita", 345, 3)];

    /// <summary>Hues the default agents on every machine use, so a local guest avoids a peer's colour too.</summary>
    public static IEnumerable<int> DefaultHues => MacAgents.Concat(WindowsAgents).Select(a => a.Hue!.Value);

    static List<AgentMapping> DefaultAgents() => OperatingSystem.IsMacOS() ? [.. MacAgents] : [.. WindowsAgents];
}
