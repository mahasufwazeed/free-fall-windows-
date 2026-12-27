using System.Runtime.InteropServices;

namespace Freefall.Native;

/// What the keyboard and mouse lock cannot reach: Windows' own secure screen, and windows that run as administrator.
public static class Desk
{
    [DllImport("user32.dll", SetLastError = true)] static extern nint OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] static extern bool CloseDesktop(nint d);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindowW(string cls, string? title);
    [DllImport("kernel32.dll", SetLastError = true)] static extern nint OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint h);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(nint process, uint access, out nint token);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetTokenInformation(nint token, int what, out uint value, int size, out int needed);

    /// Ctrl+Alt+Del, the question of an administrator or the sign-in page is on the screen. No program can look there.
    public static bool Secure { get { var d = OpenInputDesktop(0, false, 0x0001); if (d == 0) return true; CloseDesktop(d); return false; } }

    static readonly Lazy<bool> Self = new(() => Admin(Processes.Self));
    /// Freefall runs as administrator itself, so it sees every key.
    public static bool Admins => Self.Value;

    /// Whether this program runs as administrator, or as Windows itself. One that does not even say so does.
    public static bool Admin(uint pid)
    {
        if (pid is 0 or 4) return pid == 4;
        var p = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if (p == 0) return Marshal.GetLastWin32Error() == 5; // access denied; otherwise it is gone
        try
        {
            if (!OpenProcessToken(p, 0x0008, out var token)) return Marshal.GetLastWin32Error() == 5;
            try { return GetTokenInformation(token, 20, out var on, 4, out _) && on != 0; } finally { CloseHandle(token); } // TokenElevation
        }
        finally { CloseHandle(p); }
    }

    /// The desktop gets the keyboard, so that keys no longer go to that window. Windows does not always allow it.
    public static bool Away(nint window)
    {
        Win32.SetForegroundWindow(FindWindowW("Progman", null));
        return Win32.GetForegroundWindow() != window;
    }

    /// A finger on the display is not kept away from every app.
    public static bool Touch => (Win32.GetSystemMetrics(94) & 0x03) != 0;
}
