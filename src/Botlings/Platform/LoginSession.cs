using System.Runtime.InteropServices;

namespace Botlings.Platform;

/// <summary>
/// When the user's login session began, which no process of theirs outlives: on Windows the logon time of this session,
/// which a restart and a sign-out both renew; on macOS the time the system booted. Null where the system does not say.
/// </summary>
static unsafe partial class LoginSession
{
    public static DateTimeOffset? Started()
    {
        try
        {
            if (OperatingSystem.IsWindows())
                return WindowsLogon();
            if (OperatingSystem.IsMacOS())
                return MacBoot();
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
        }
        return null;
    }

    const int WtsCurrentSession = -1, WtsSessionInfo = 24;
    // In WTSINFOW: eight 32-bit fields, three fixed strings of 32, 17 and 21 UTF-16 characters, padding to 8 bytes,
    // then ConnectTime, DisconnectTime and LastInputTime ahead of LogonTime.
    const int LogonTimeOffset = 200;

    static DateTimeOffset? WindowsLogon()
    {
        if (!WTSQuerySessionInformationW(0, WtsCurrentSession, WtsSessionInfo, out var info, out var bytes))
            return null;
        try
        {
            if (bytes < LogonTimeOffset + sizeof(long))
                return null;
            var logon = Marshal.ReadInt64(info, LogonTimeOffset);
            return logon > 0 ? DateTimeOffset.FromFileTime(logon) : null;
        }
        finally
        {
            WTSFreeMemory(info);
        }
    }

    static DateTimeOffset? MacBoot()
    {
        // struct timeval: seconds and microseconds since 1970.
        var boot = stackalloc long[2];
        var size = (nuint)(2 * sizeof(long));
        if (sysctlbyname("kern.boottime", boot, ref size, null, 0) != 0 || boot[0] <= 0)
            return null;
        return DateTimeOffset.FromUnixTimeSeconds(boot[0]).ToLocalTime();
    }

    [LibraryImport("wtsapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSQuerySessionInformationW(nint server, int sessionId, int infoClass, out nint buffer, out int bytes);

    [LibraryImport("wtsapi32.dll")]
    private static partial void WTSFreeMemory(nint memory);

    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int sysctlbyname(string name, void* value, ref nuint size, void* newValue, nuint newSize);
}
