using System.Diagnostics;
using System.Runtime.InteropServices;
using Botlings.Model;

namespace Botlings.Platform;

/// <summary>Opens an agent's session, or failing that brings Claude Desktop forward.</summary>
static partial class ClaudeDesktop
{
    public static void Open(string? sessionUrl, string? desktopSession = null)
    {
        // Launching can wait on the system for a moment, which the window that was clicked should not.
        Task.Run(() =>
        {
            if (desktopSession is not null && Launch(DesktopSessions.Link(desktopSession)))
                return;

            if (SessionUrl.IsValid(sessionUrl))
            {
                // claude://claude.ai/<path> opens a claude.ai route inside the desktop app instead of the browser. Without the
                // desktop app nothing handles claude://, and the browser takes the same link.
                if (Launch("claude://" + sessionUrl!["https://".Length..]) || Launch(sessionUrl))
                    return;
            }

            if (OperatingSystem.IsMacOS())
                Launch("Claude", application: true);
            else if (OperatingSystem.IsWindows())
                RaiseOnWindows();
        });
    }

    /// <summary>Opens a link, or an application by name on macOS; false when nothing on the system can.</summary>
    static bool Launch(string target, bool application = false)
    {
        if (OperatingSystem.IsMacOS())
        {
            // open reports a scheme with no handler only through its exit code.
            using var open = Process.Start("open", application ? ["-a", target] : [target]);
            return open.WaitForExit(10_000) && open.ExitCode == 0;
        }
        // Windows asks the user to pick an app for a scheme nobody handles, so look for a handler first.
        if (OperatingSystem.IsWindows() && Uri.TryCreate(target, UriKind.Absolute, out var uri) && uri.Scheme is not ("http" or "https"))
        {
            using var handler = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(uri.Scheme);
            if (handler?.GetValue("URL Protocol") is null)
                return false;
        }
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            return true;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    static void RaiseOnWindows()
    {
        // The CLI is also claude.exe, but only the desktop app owns a titled top-level window.
        var window = Process.GetProcessesByName("claude")
            .Select(p => (p.MainWindowHandle, p.MainWindowTitle))
            .FirstOrDefault(w => w.MainWindowHandle != 0 && w.MainWindowTitle.Length > 0)
            .MainWindowHandle;
        if (window == 0)
            return;

        // The app closes to the tray by hiding its window, which a restore alone does not bring back.
        if (IsIconic(window))
            ShowWindow(window, SwRestore);
        else if (!IsWindowVisible(window))
            ShowWindow(window, SwShow);
        SetForegroundWindow(window);
    }

    const int SwRestore = 9;
    const int SwShow = 5;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint hWnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint hWnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint hWnd, int nCmdShow);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint hWnd);
}
