using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Raptra.Native;

/// What happens to the PC as a whole: it is locked, unlocked, wakes up, or must not fall asleep.
public static class Moments
{
    public static void Watch(Action locked, Action unlocked, Action woke)
    {
        SystemEvents.SessionSwitch += (_, e) => { if (e.Reason == SessionSwitchReason.SessionLock) locked(); if (e.Reason == SessionSwitchReason.SessionUnlock) unlocked(); };
        SystemEvents.PowerModeChanged += (_, e) => { if (e.Mode == PowerModes.Resume) woke(); };
    }

    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
    /// The system and the display: a dark display often locks the PC. Windows ties the wish to the thread that has it.
    public static void Awake(bool on) => SetThreadExecutionState(0x80000000 | (on ? 0x1u | 0x2u : 0));

    /// Is there a program for links such as whatsapp:// or tel: ?
    public static bool Handles(string scheme)
    {
        try { using var k = Registry.ClassesRoot.OpenSubKey(scheme); return k?.GetValue("URL Protocol") is not null; }
        catch (Exception e) when (e is System.Security.SecurityException or IOException or UnauthorizedAccessException) { return false; }
    }
}
