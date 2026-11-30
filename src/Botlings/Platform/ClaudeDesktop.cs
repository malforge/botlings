using System.Diagnostics;
using System.Runtime.InteropServices;
using Botlings.Model;

namespace Botlings.Platform;

/// <summary>Opens an agent's session, or failing that brings Claude Desktop forward.</summary>
static partial class ClaudeDesktop
{
    public static void Open(string? sessionUrl, string? desktopSession = null)
    {
        if (desktopSession is not null)
        {
            Process.Start(new ProcessStartInfo(DesktopSessions.Link(desktopSession)) { UseShellExecute = true });
            return;
        }

        if (SessionUrl.IsValid(sessionUrl))
        {
            // claude://claude.ai/<path> opens a claude.ai route inside the desktop app instead of the browser.
            var inDesktop = "claude://" + sessionUrl!["https://".Length..];
            Process.Start(new ProcessStartInfo(inDesktop) { UseShellExecute = true });
            return;
        }

        if (OperatingSystem.IsMacOS())
            Process.Start("open", ["-a", "Claude"]);
        else if (OperatingSystem.IsWindows())
            RaiseOnWindows();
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
