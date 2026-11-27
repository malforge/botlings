using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace Botlings.Platform;

/// <summary>Keeps the overlay visible on every Space, including over another app's fullscreen window.</summary>
static partial class MacWindow
{
    const string ObjC = "/usr/lib/libobjc.A.dylib";

    const nuint CanJoinAllSpaces = 1 << 0;
    const nuint Stationary = 1 << 4;
    const nuint FullScreenAuxiliary = 1 << 8;
    const nint StatusWindowLevel = 25;

    public static void FloatOverAllSpaces(Window window)
    {
        if (!OperatingSystem.IsMacOS() || window.TryGetPlatformHandle() is not { HandleDescriptor: "NSWindow", Handle: var ns and not 0 })
            return;

        Send(ns, Selector("setCollectionBehavior:"), CanJoinAllSpaces | Stationary | FullScreenAuxiliary);
        Send(ns, Selector("setLevel:"), StatusWindowLevel);
    }

    [LibraryImport(ObjC, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Selector(string name);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial void Send(nint receiver, nint selector, nuint value);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial void Send(nint receiver, nint selector, nint value);
}
