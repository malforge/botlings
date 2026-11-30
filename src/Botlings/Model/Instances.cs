using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Botlings.Model;

/// <summary>
/// Further instances of Botlings beside the default one, each a profile under <c>profiles</c> in the Botlings folder
/// with its own config, state and port. A new one starts with no agents and no network.
/// </summary>
public static partial class Instances
{
    const int FirstPort = 7778;

    [GeneratedRegex("^[A-Za-z0-9_-]{1,32}$")]
    private static partial Regex Name();

    /// <summary>A name that is one plain folder name, and not the default instance's.</summary>
    public static bool IsValidName(string name) => Name().IsMatch(name) && !name.Equals("default", StringComparison.OrdinalIgnoreCase);

    public static string Folder(string root, string name) => Path.Combine(root, "profiles", name);

    public static bool Exists(string root, string name) => File.Exists(Path.Combine(Folder(root, name), "config.json"));

    /// <summary>Creates the instance's folder and config, and returns the folder.</summary>
    public static string Create(string root, string name)
    {
        if (!IsValidName(name))
            throw new ArgumentException($"'{name}' is not a valid instance name.", nameof(name));
        if (Exists(root, name))
            throw new InvalidOperationException($"An instance named '{name}' already exists.");
        var folder = Folder(root, name);
        Directory.CreateDirectory(folder);
        new BotlingsConfig { Port = FreePort(root) }.SaveAs(Path.Combine(folder, "config.json"));
        return folder;
    }

    /// <summary>A port above every instance's, including ones not running now, that nothing else holds either.</summary>
    static int FreePort(string root)
    {
        var taken = ConfigFiles(root).Select(PortIn).OfType<int>().ToHashSet();
        taken.Add(new BotlingsConfig().Port);
        for (var port = Math.Max(FirstPort, taken.Max() + 1); port < 65535; port++)
        {
            if (taken.Contains(port))
                continue;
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
        throw new InvalidOperationException("No free port.");
    }

    static IEnumerable<string> ConfigFiles(string root)
    {
        var main = Path.Combine(root, "config.json");
        if (File.Exists(main))
            yield return main;
        var profiles = Path.Combine(root, "profiles");
        if (!Directory.Exists(profiles))
            yield break;
        foreach (var dir in Directory.EnumerateDirectories(profiles))
        {
            var file = Path.Combine(dir, "config.json");
            if (File.Exists(file))
                yield return file;
        }
    }

    static int? PortIn(string configFile)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(configFile));
            return doc.RootElement.TryGetProperty("Port", out var port) && port.TryGetInt32(out var value) ? value : null;
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            return null;
        }
    }
}
