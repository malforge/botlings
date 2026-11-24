using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace BotHeads.Model;

public sealed class BotHeadsConfig
{
    public int Port { get; set; } = 7777;

    /// <summary>Shared secret that peers send on /peer. Empty disables peer sync.</summary>
    public string Token { get; set; } = "";

    /// <summary>Base URLs of other BotHeads instances, e.g. http://my-mac.local:7777.</summary>
    public List<string> Peers { get; set; } = [];

    public List<AgentMapping> Agents { get; set; } = [];

    public double? WindowX { get; set; }
    public double? WindowY { get; set; }

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    /// <summary>
    /// Selects an independent instance, e.g. one per Claude account: its own config, state and port.
    /// Null is the default instance.
    /// </summary>
    public static string? Profile { get; set; }

    public static string Folder => Profile is null
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BotHeads")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BotHeads", "profiles", Profile);

    public static string FilePath => Path.Combine(Folder, "config.json");

    public static BotHeadsConfig Load()
    {
        if (File.Exists(FilePath))
            return JsonSerializer.Deserialize<BotHeadsConfig>(File.ReadAllText(FilePath), Json) ?? new();

        var config = Profile is null
            ? new BotHeadsConfig { Agents = DefaultAgents() }
            : new BotHeadsConfig { Port = FreePort(7778) };
        config.Save();
        return config;
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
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
