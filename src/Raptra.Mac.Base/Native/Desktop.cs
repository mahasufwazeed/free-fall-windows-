using System.Runtime.InteropServices;
using System.Text.Json;
using Raptra.Core;

namespace Raptra.Native;

public struct POINT { public int X, Y; }
public struct RECT
{
    public int Left, Top, Right, Bottom;
    public readonly int Width => Right - Left;
    public readonly int Height => Bottom - Top;
    public readonly RectD ToRectD() => new(Left, Top, Width, Height);
}

/// Which window is where, and which is in front. A window goes by the number macOS gives it.
public static class Desktop
{
    /// Raptra's own windows that clicks go through: they are never what lies at a place.
    internal static readonly System.Collections.Concurrent.ConcurrentDictionary<uint, bool> Through = new();

    public static bool GetCursorPos(out POINT p) { Lib.Cursor(out var x, out var y); p = new() { X = (int)Math.Floor(x), Y = (int)Math.Floor(y) }; return true; }
    /// There is only one kind of window here, so the outermost one is always the window itself.
    public static nint GetAncestor(nint h, uint _) => h;
    /// Windows draws later than it says. A Mac hands over finished pictures.
    public static void GdiFlush() { }
    public static bool IsWindow(nint h) => h != 0 && Lib.WindowPid((uint)h) != 0;
    public static bool IsIconic(nint h) => Do(h, Lib.Move.Minimised);
    internal static bool Do(nint h, Lib.Move what, RectD r = default) => Lib.WindowPid((uint)h) is var pid and not 0 && Lib.WindowDo(pid, (uint)h, what, r.X, r.Y, r.W, r.H) == 1;
    public static uint PidOf(nint h) => (uint)Lib.WindowPid((uint)h);
    public static string Title(nint h) => WindowList.All().FirstOrDefault(w => w.Hwnd == h)?.Title ?? "";
    public static bool GetWindowRect(nint h, out RECT r)
    {
        r = default;
        if (WindowList.All().FirstOrDefault(w => w.Hwnd == h) is not { } w) return false;
        r = new() { Left = (int)w.Rect.X, Top = (int)w.Rect.Y, Right = (int)w.Rect.Right, Bottom = (int)w.Rect.Bottom };
        return true;
    }
    public static nint GetForegroundWindow() => WindowList.Front()?.Hwnd ?? 0;

    /// The topmost window that a click at this place reaches.
    public static nint WindowFromPoint(POINT p)
    {
        foreach (var w in WindowList.All())
            if (w.OnScreen && !w.SeeThrough && w.Rect.Contains(p.X, p.Y) && w.Class != WindowList.Veil) return w.Hwnd;
        return 0;
    }

    /// Brings a window to the front, and says whether it is there now.
    public static bool Activate(nint h)
    {
        if (PidOf(h) is var pid && pid == 0) return false;
        Lib.Activate((int)pid, (uint)h);
        for (var i = 0; i < 40; i++) { if (Lib.Front() == pid) return true; Thread.Sleep(20); }
        return false;
    }

    /// Below zero while that key is held. Only for the modifiers, by their Windows numbers.
    public static short GetAsyncKeyState(int vk)
    {
        var f = Lib.Flags();
        var held = vk switch { 0xA0 => f & 0x2, 0xA1 => f & 0x4, 0xA2 => f & 0x1, 0xA3 => f & 0x2000, 0xA4 => f & 0x20, 0xA5 => f & 0x40, 0x5B => f & 0x8, 0x5C => f & 0x10, _ => 0UL };
        return held != 0 ? short.MinValue : (short)0;
    }
}

static class DispatcherWords { public static void BeginInvoke(this Dispatcher d, Action a) => d.Post(a); }

public static class Displays
{
    static (long At, List<DisplayInfo> All) _now;

    public static List<DisplayInfo> All()
    {
        if (_now is { All: { Count: > 0 } known } n && Environment.TickCount64 - n.At < 1000) return known;
        var o = new List<DisplayInfo>();
        foreach (var d in Lib.Displays()?.EnumerateArray() ?? default)
            o.Add(new((uint)d.GetProperty("id").GetInt64(), 0, Rect(d.GetProperty("bounds")), Rect(d.GetProperty("work")), 1, d.GetProperty("name").GetString() ?? "", d.GetProperty("primary").GetBoolean()));
        if (o.Count == 0) throw new CaptureException("macOS names no display");
        _now = (Environment.TickCount64, o);
        return o;
    }
    internal static RectD Rect(JsonElement e) => new(e[0].GetDouble(), e[1].GetDouble(), e[2].GetDouble(), e[3].GetDouble());

    public static DisplayInfo At(double x, double y)
    {
        var all = All();
        return all.Find(d => d.Bounds.Contains(x, y)) ?? all.Find(d => d.Primary) ?? all[0];
    }
    public static DisplayInfo UnderPointer() { Lib.Cursor(out var x, out var y); return At(x, y); }
}

public static class Processes
{
    public static readonly uint Self = (uint)Environment.ProcessId;
    static readonly System.Collections.Concurrent.ConcurrentDictionary<Binding, (string Name, string Exe, string Path)> Known = new();

    public static long? StartTime(uint pid) => Lib.Started((int)pid) is var t and > 0 ? t : null;
    public static Binding? Bind(uint pid) => StartTime(pid) is { } s ? new Binding(pid, s) : null;
    public static bool Alive(Binding b) => StartTime(b.Pid) == b.Start;

    static (string Name, string Exe, string Path) Of(uint pid)
    {
        if (Bind(pid) is not { } b) return ("", "", "");
        if (Known.TryGetValue(b, out var k)) return k;
        if (Lib.Process((int)pid) is not { } e) return ("", "", "");
        k = (e.Str("name"), e.Str("exe"), e.Str("path"));
        if (Known.Count > 500) Known.Clear();
        return Known[b] = k;
    }
    public static string ImagePath(uint pid) => Of(pid).Path;
    /// The short name the rest of Raptra knows a browser by, so that its rules for browsers hold here too.
    public static string Exe(uint pid) => Of(pid).Exe switch { "Google Chrome" => "chrome", "Microsoft Edge" => "msedge", "Brave Browser" => "brave", "Opera" => "opera", "Vivaldi" => "vivaldi", var s => s.ToLowerInvariant() };
    public static string Name(uint pid) => Of(pid).Name;
}

public static class WindowList
{
    /// The desktop, the Dock and the menu bar. And layers over the whole screen that only macOS draws into.
    public const string Shell = "shell", Veil = "veil";
    public static bool IsShell(string cls) => cls is Shell or Veil;
    /// The layer of the menu bar (kCGMainMenuWindowLevel)
    const int MenuBar = 24;

    public static (uint Pid, nint Hwnd) OwnerOf(nint h) => ((uint)Lib.WindowPid((uint)h), h);

    static (long At, List<AppWindow> All) _now = (0, []);
    /// Every window, front to back; then the ones that are hidden or minimised.
    public static List<AppWindow> All()
    {
        var now = _now;
        if (Environment.TickCount64 - now.At < 12 && now.All.Count > 0) return now.All;
        var o = new List<AppWindow>();
        foreach (var w in Lib.Windows()?.EnumerateArray() ?? default)
        {
            var (id, pid, layer) = ((uint)w.GetProperty("id").GetInt64(), (uint)w.GetProperty("pid").GetInt64(), w.GetProperty("layer").GetInt32());
            var (owner, r) = (w.Str("owner"), Displays.Rect(w.GetProperty("rect")));
            var cls = layer < 0 || owner is "Window Server" or "Dock" or "Wallpaper" or "WindowManager" ? (layer >= 0 && r is { W: > 600, H: > 400 } ? Veil : Shell)
                : layer > 0 && owner is "Notification Center" or "Control Center" or "ControlCenter" or "Spotlight" && r is { W: > 600, H: > 600 } ? Veil : "";
            // Where macOS draws the pointer itself (a Mac in a machine room, a shared screen) it is a window on top of everything,
            // right where it points. No click ever reaches it, nor the other small signs of the window server: only its menu bar.
            var sign = owner == "Window Server" && layer >= 0 && layer != MenuBar;
            o.Add(new((nint)id, pid, (nint)id, cls, r, w.GetProperty("shown").GetBoolean(), sign || w.GetProperty("alpha").GetDouble() < 0.05 || Desktop.Through.ContainsKey(id), !w.GetProperty("shared").GetBoolean(), layer != 0, w.Str("title")));
        }
        _now = (Environment.TickCount64, o);
        return o;
    }

    /// The app in front, with its topmost window. No window: 0, the keys still go to that app.
    public static (uint Pid, nint Hwnd)? Front()
    {
        var pid = (uint)Lib.Front();
        if (pid == 0) return null;
        var w = All().FirstOrDefault(w => w.Pid == pid && w.OnScreen && !w.Tool && !w.SeeThrough) ?? All().FirstOrDefault(w => w.Pid == pid && w.OnScreen && !w.SeeThrough);
        return (pid, w?.Hwnd ?? 0);
    }

    /// The app a person sees behind Raptra's own windows.
    public static (uint Pid, nint Hwnd)? Behind() =>
        All().FirstOrDefault(w => w.OnScreen && w.Pid != Processes.Self && !w.Tool && !w.SeeThrough && !IsShell(w.Class)) is { } b ? (b.Pid, b.Hwnd) : null;

    public static string? PrivateRefusal(string exe) =>
        exe is "terminal" or "iterm2" ? "Private mode cannot share a terminal: its tabs can hold other programs." : null;

    public static List<(string Exe, string Name)> Shareable() =>
        [.. All().Where(w => w.OnScreen && !w.Tool && w.Pid != Processes.Self && !IsShell(w.Class))
            .Select(w => (Exe: Processes.Exe(w.Pid), Name: Processes.Name(w.Pid)))
            .Where(a => a.Exe.Length > 0 && PrivateRefusal(a.Exe) is null && !PasswordManagers.Is(a.Exe, ""))
            .DistinctBy(a => a.Exe).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)];

    public static Binding? Find(string exe)
    {
        foreach (var w in All())
            if (w.OnScreen && !IsShell(w.Class) && Processes.Exe(w.Pid).Equals(exe, StringComparison.OrdinalIgnoreCase)) return Processes.Bind(w.Pid);
        return null;
    }
}
