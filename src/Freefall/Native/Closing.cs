using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using Freefall.Core;

namespace Freefall.Native;

/// Windows asks every program before it shuts down or signs out, and tells them afterwards whether it really does. WPF
/// quits at the question already. When another program then holds the shutdown up, or the user cancels it, Windows goes
/// on and Freefall is gone. Here it says yes to the question and quits only when the end is certain.
static class Closing
{
    const uint QueryEndSession = 0x11, EndSession = 0x16;
    delegate nint SubclassProc(nint h, uint msg, nint w, nint l, nint id, nint data);
    [DllImport("comctl32.dll")] static extern bool SetWindowSubclass(nint h, SubclassProc proc, nint id, nint data);
    [DllImport("comctl32.dll")] static extern nint DefSubclassProc(nint h, uint msg, nint w, nint l);
    static SubclassProc? _proc; // must outlive the window

    public static void Watch(Application app, Action<string> end)
    {
        Microsoft.Win32.SystemEvents.PowerModeChanged += (_, e) =>
        {
            if (e.Mode == Microsoft.Win32.PowerModes.Suspend) Log.Write("the PC goes to sleep");
            else if (e.Mode == Microsoft.Win32.PowerModes.Resume) Log.Write("the PC woke up");
        };
        // WPF listens in a hidden window of its own that it does not offer to anyone.
        var hidden = typeof(Application).GetField("_parkingHwnd", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(app);
        var h = hidden?.GetType().GetProperty("Handle", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(hidden) is nint n ? n : 0;
        _proc = (hwnd, msg, w, l, _, _) =>
        {
            if (msg == QueryEndSession) { Log.Write($"Windows asks to close: {Why(l)}"); return 1; }
            if (msg == EndSession)
            {
                if (w == 0) Log.Write("Windows does not close after all: Freefall stays open");
                else end(Why(l));
                return 0;
            }
            return DefSubclassProc(hwnd, msg, w, l);
        };
        if (h != 0 && SetWindowSubclass(h, _proc, 1, 0)) return;
        app.SessionEnding += (_, e) => LastEnd.Say(e.ReasonSessionEnding == ReasonSessionEnding.Logoff ? "you signed out of Windows" : "Windows is shutting down");
    }

    static string Why(nint l) => (l & 1) != 0 ? "an installer or Windows Update asked for it" : (l & unchecked((int)0x80000000)) != 0 ? "you signed out of Windows" : "Windows is shutting down";
}
