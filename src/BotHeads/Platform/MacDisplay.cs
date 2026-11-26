using System.Runtime.InteropServices;

namespace BotHeads.Platform;

/// <summary>
/// The UI cannot start while the Mac's display sleeps: Avalonia's render timer needs an awake display and fails
/// outright without one. Starting at login with the screen locked and dark is normal, so the app waits instead.
/// </summary>
static partial class MacDisplay
{
    const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    static readonly TimeSpan Poll = TimeSpan.FromSeconds(5);

    /// <summary>Returns once the main display is awake; on other platforms at once.</summary>
    public static void WaitUntilAwake()
    {
        if (!OperatingSystem.IsMacOS())
            return;
        while (!Awake())
            Thread.Sleep(Poll);
    }

    static bool Awake()
    {
        var display = CGMainDisplayID();
        return display != 0 && CGDisplayIsAsleep(display) == 0;
    }

    [LibraryImport(CoreGraphics)]
    private static partial uint CGMainDisplayID();

    [LibraryImport(CoreGraphics)]
    private static partial int CGDisplayIsAsleep(uint display);
}
