using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security;

namespace Botlings.Platform;

/// <summary>
/// Starts a further instance now and at every login: on Windows through a shortcut in the user's Startup folder, on
/// macOS through a launch agent, which also starts it now.
/// </summary>
static partial class StartAtLogin
{
    public static void AddAndStart(string profile)
    {
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("The app's own path is unknown.");
        if (OperatingSystem.IsWindows())
        {
            var startup = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            CreateShortcut(Path.Combine(startup, $"Botlings ({profile}).lnk"), exe, $"--profile {profile}");
            Start(exe, profile);
        }
        else if (OperatingSystem.IsMacOS())
        {
            var label = $"botlings.{profile}";
            var agents = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "LaunchAgents");
            Directory.CreateDirectory(agents);
            var plist = Path.Combine(agents, label + ".plist");
            File.WriteAllText(plist, LaunchAgent(label, exe, profile));
            using var bootstrap = Process.Start("launchctl", ["bootstrap", $"gui/{getuid()}", plist]);
            bootstrap?.WaitForExit(5000);
        }
        else
        {
            Start(exe, profile);
        }
    }

    static void Start(string exe, string profile)
    {
        using var _ = Process.Start(new ProcessStartInfo(exe) { ArgumentList = { "--profile", profile }, UseShellExecute = false });
    }

    [SupportedOSPlatform("windows")]
    static void CreateShortcut(string path, string target, string arguments)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("Windows Script Host is unavailable.");
        dynamic shell = Activator.CreateInstance(shellType)!;
        try
        {
            var link = shell.CreateShortcut(path);
            link.TargetPath = target;
            link.Arguments = arguments;
            link.WorkingDirectory = Path.GetDirectoryName(target);
            link.Save();
        }
        finally
        {
            Marshal.FinalReleaseComObject(shell);
        }
    }

    static string LaunchAgent(string label, string exe, string profile) => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
        <plist version="1.0">
        <dict>
            <key>Label</key><string>{SecurityElement.Escape(label)}</string>
            <key>ProgramArguments</key>
            <array>
                <string>{SecurityElement.Escape(exe)}</string>
                <string>--profile</string>
                <string>{SecurityElement.Escape(profile)}</string>
            </array>
            <key>RunAtLoad</key><true/>
        </dict>
        </plist>
        """;

    [LibraryImport("libc")]
    private static partial uint getuid();
}
