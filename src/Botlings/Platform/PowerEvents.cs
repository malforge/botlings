using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace Botlings.Platform;

/// <summary>
/// Tells the app the machine is about to sleep or has woken, where the platform says so: on Windows through the power
/// broadcasts every top-level window receives, on macOS through IOKit's system power notifications. Handlers of
/// <see cref="Sleeping"/> run before the machine is let go, so they must finish within a couple of seconds.
/// </summary>
static unsafe partial class PowerEvents
{
    public static event Action? Sleeping;
    public static event Action? Woke;

    static bool _watching;

    /// <summary>Starts watching, once; Windows needs a window of the app's to receive the broadcasts.</summary>
    public static void Watch(TopLevel window)
    {
        if (_watching)
            return;
        _watching = true;
        if (OperatingSystem.IsWindows())
            Win32Properties.AddWndProcHookCallback(window, OnWindowMessage);
        else if (OperatingSystem.IsMacOS())
            new Thread(WatchMac) { IsBackground = true, Name = "Power events" }.Start();
    }

    static void Raise(Action? handlers)
    {
        foreach (var handler in handlers?.GetInvocationList() ?? [])
        {
            try
            {
                ((Action)handler)();
            }
            catch (Exception)
            {
                // One failing handler must not keep the others, or the machine, waiting.
            }
        }
    }

    const uint WmPowerBroadcast = 0x0218;
    const nint PbtApmSuspend = 0x4, PbtApmResumeSuspend = 0x7, PbtApmResumeAutomatic = 0x12;

    static nint OnWindowMessage(nint hWnd, uint msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg != WmPowerBroadcast)
            return 0;
        if (wParam == PbtApmSuspend)
            Raise(Sleeping);
        else if (wParam is PbtApmResumeAutomatic or PbtApmResumeSuspend)
            Raise(Woke);
        return 0;
    }

    const string IOKit = "/System/Library/Frameworks/IOKit.framework/IOKit";
    const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    const uint CanSystemSleep = 0xE0000270, SystemWillSleep = 0xE0000280, SystemHasPoweredOn = 0xE0000300;

    static uint _rootPort;

    static void WatchMac()
    {
        _rootPort = IORegisterForSystemPower(0, out var notifyPort, &OnPowerMessage, out _);
        if (_rootPort == 0)
            return;
        var mode = Marshal.ReadIntPtr(NativeLibrary.GetExport(NativeLibrary.Load(CoreFoundation), "kCFRunLoopDefaultMode"));
        CFRunLoopAddSource(CFRunLoopGetCurrent(), IONotificationPortGetRunLoopSource(notifyPort), mode);
        CFRunLoopRun();
    }

    // macOS waits for every registered app to allow the change; sleep goes ahead once this returns.
    [UnmanagedCallersOnly]
    static void OnPowerMessage(nint refcon, uint service, uint messageType, nint messageArgument)
    {
        switch (messageType)
        {
            case CanSystemSleep:
                IOAllowPowerChange(_rootPort, messageArgument);
                break;
            case SystemWillSleep:
                Raise(Sleeping);
                IOAllowPowerChange(_rootPort, messageArgument);
                break;
            case SystemHasPoweredOn:
                Raise(Woke);
                break;
        }
    }

    [LibraryImport(IOKit)]
    private static partial uint IORegisterForSystemPower(nint refcon, out nint notifyPort,
        delegate* unmanaged<nint, uint, uint, nint, void> callback, out uint notifier);

    [LibraryImport(IOKit)]
    private static partial nint IONotificationPortGetRunLoopSource(nint notifyPort);

    [LibraryImport(IOKit)]
    private static partial int IOAllowPowerChange(uint kernelPort, nint notificationId);

    [LibraryImport(CoreFoundation)]
    private static partial nint CFRunLoopGetCurrent();

    [LibraryImport(CoreFoundation)]
    private static partial void CFRunLoopAddSource(nint runLoop, nint source, nint mode);

    [LibraryImport(CoreFoundation)]
    private static partial void CFRunLoopRun();
}
