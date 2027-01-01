using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Raptra.Native;

/// What happens to the PC as a whole: it is locked, unlocked, wakes up, or must not fall asleep.
public static class Moments
{
    public static void Watch(Action locked, Action unlocked, Action woke, Action sleeps)
    {
        SystemEvents.SessionSwitch += (_, e) => { if (e.Reason == SessionSwitchReason.SessionLock) locked(); if (e.Reason == SessionSwitchReason.SessionUnlock) unlocked(); };
        SystemEvents.PowerModeChanged += (_, e) => { if (e.Mode == PowerModes.Resume) woke(); if (e.Mode == PowerModes.Suspend) sleeps(); };
    }

    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
    /// The system, and the display too: a dark display often locks the PC. Windows ties the wish to the thread that has it.
    public static void Awake(bool system, bool display) => SetThreadExecutionState(0x80000000 | (system ? 0x1u : 0) | (display ? 0x2u : 0));

    [StructLayout(LayoutKind.Sequential)] struct Power { public byte Mains, Flag, Percent, Saver; public int Left, Full; }
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out Power p);
    /// Plugged in, or a PC that has no battery at all.
    public static bool Mains => GetSystemPowerStatus(out var p) && (p.Mains == 1 || (p.Flag & 128) != 0);

    /// Is there a program for links such as whatsapp:// or tel: ?
    public static bool Handles(string scheme)
    {
        try { using var k = Registry.ClassesRoot.OpenSubKey(scheme); return k?.GetValue("URL Protocol") is not null; }
        catch (Exception e) when (e is System.Security.SecurityException or IOException or UnauthorizedAccessException) { return false; }
    }
}
