using System.Diagnostics;
using System.Text;
using Freefall.Core;

namespace Freefall.Native;

/// One app, by process id and start time, so a reused pid is never mistaken for it.
public readonly record struct Binding(uint Pid, long Start);

public sealed record AppWindow(nint Hwnd, uint Pid, nint OwnerHwnd, string Class, RectD Rect, bool OnScreen, bool SeeThrough, bool Excluded, bool Tool, string Title);

public sealed record DisplayInfo(uint Id, nint Handle, RectD Bounds, RectD Work, double Scale, string Device, bool Primary);

public static class Displays
{
    sealed record Snapshot(long At, List<DisplayInfo> List);
    static volatile Snapshot _last = new(-10_000, []);

    /// Read at most twice a second. While displays are changing Windows can report none: the last list stands.
    public static List<DisplayInfo> All()
    {
        var last = _last;
        if (last.List.Count > 0 && Environment.TickCount64 - last.At < 500) return last.List;
        var now = Read();
        if (now.Count == 0) now = last.List.Count > 0 ? last.List : [new(1, 0, new(0, 0, 1280, 720), new(0, 0, 1280, 680), 1, "", true)];
        _last = new(Environment.TickCount64, now);
        return now;
    }

    static List<DisplayInfo> Read()
    {
        var found = new List<(nint, MONITORINFOEX)>();
        Win32.EnumDisplayMonitors(0, 0, (m, _, _, _) =>
        {
            var mi = new MONITORINFOEX { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFOEX>() };
            if (Win32.GetMonitorInfoW(m, ref mi)) found.Add((m, mi));
            return true;
        }, 0);
        return [.. found.OrderBy(f => (f.Item2.dwFlags & 1) == 0).ThenBy(f => f.Item2.rcMonitor.Left).ThenBy(f => f.Item2.rcMonitor.Top)
            .Select((f, i) =>
            {
                var scale = Win32.GetDpiForMonitor(f.Item1, 0, out var dx, out _) == 0 ? dx / 96.0 : 1.0;
                return new DisplayInfo((uint)i + 1, f.Item1, f.Item2.rcMonitor.ToRectD(), f.Item2.rcWork.ToRectD(), scale, f.Item2.szDevice, (f.Item2.dwFlags & 1) != 0);
            })];
    }
    public static DisplayInfo At(double x, double y)
    {
        var all = All();
        return all.FirstOrDefault(d => d.Bounds.Contains(x, y)) ?? all[0];
    }
    public static DisplayInfo UnderPointer() { Win32.GetCursorPos(out var p); return At(p.X, p.Y); }
}

public static class Processes
{
    static readonly Lock Gate = new();
    static readonly Dictionary<Binding, (string Path, string Name)> Names = [];
    public static readonly uint Self = (uint)Environment.ProcessId;

    public static long? StartTime(uint pid)
    {
        if (pid == 0) return null;
        var h = Win32.OpenProcess(0x1000 | 0x100000, false, pid);
        if (h == 0) return null;
        try
        {
            if (Win32.WaitForSingleObject(h, 0) != 0x102) return null; // already exited
            return Win32.GetProcessTimes(h, out var c, out _, out _, out _) && c != 0 ? c : null;
        }
        finally { Win32.CloseHandle(h); }
    }

    public static Binding? Bind(uint pid) => StartTime(pid) is { } s ? new Binding(pid, s) : null;
    public static bool Alive(Binding b) => StartTime(b.Pid) == b.Start;

    public static string ImagePath(uint pid)
    {
        var h = Win32.OpenProcess(0x1000, false, pid);
        if (h == 0) return "";
        try
        {
            var s = new StringBuilder(1024);
            uint n = 1024;
            return Win32.QueryFullProcessImageNameW(h, 0, s, ref n) ? s.ToString() : "";
        }
        finally { Win32.CloseHandle(h); }
    }

    public static string Exe(uint pid) => System.IO.Path.GetFileNameWithoutExtension(ImagePath(pid));

    /// The name people know: "Google Chrome", not "chrome".
    public static string Name(uint pid)
    {
        if (Bind(pid) is not { } b) return "";
        lock (Gate) if (Names.TryGetValue(b, out var n)) return n.Name;
        var path = ImagePath(pid);
        var name = System.IO.Path.GetFileNameWithoutExtension(path);
        try
        {
            var v = FileVersionInfo.GetVersionInfo(path);
            var d = (v.FileDescription ?? "").Trim();
            if (d.Length is > 0 and <= 60 && !d.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = d;
        }
        catch (Exception e) when (e is System.IO.FileNotFoundException or ArgumentException) { }
        lock (Gate) Names[b] = (path, name);
        return name;
    }
}

public static class WindowList
{
    const string FrameHost = "ApplicationFrameWindow", CoreWindow = "Windows.UI.Core.CoreWindow";
    static readonly HashSet<string> Shell = ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "#32769"];
    public static bool IsShell(string cls) => Shell.Contains(cls);

    /// Store apps are drawn inside a shared host window; the app itself is a child of it.
    public static (uint Pid, nint Hwnd) OwnerOf(nint h)
    {
        var pid = Win32.PidOf(h);
        if (Win32.ClassName(h) != FrameHost || !Processes.Exe(pid).Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase)) return (pid, h);
        (uint, nint) o = (pid, h);
        Win32.EnumChildWindows(h, (c, _) =>
        {
            var p = Win32.PidOf(c);
            if (p == pid || Win32.ClassName(c) != CoreWindow) return true;
            o = (p, c);
            return false;
        }, 0);
        return o;
    }

    /// Every top-level window, front to back.
    public static List<AppWindow> All()
    {
        var hs = new List<nint>();
        Win32.EnumWindows((h, _) => { hs.Add(h); return true; }, 0);
        var o = new List<AppWindow>(hs.Count);
        foreach (var h in hs)
        {
            if (!Win32.IsWindowVisible(h)) continue;
            var cloaked = Win32.DwmGetWindowAttribute(h, 14, out uint c, 4) == 0 && c != 0;
            if (Win32.DwmGetWindowAttribute(h, 9, out RECT r, 16) != 0) Win32.GetWindowRect(h, out r);
            var ex = (long)Win32.GetWindowLongPtrW(h, Win32.GWL_EXSTYLE);
            var (pid, owner) = OwnerOf(h);
            var excluded = !Win32.GetWindowDisplayAffinity(h, out var aff) || aff != 0;
            o.Add(new(h, pid, owner, Win32.ClassName(h), r.ToRectD(), !cloaked && !Win32.IsIconic(h) && r.Width > 0 && r.Height > 0,
                (ex & (Win32.WS_EX_LAYERED | Win32.WS_EX_TRANSPARENT)) != 0, excluded,
                (ex & Win32.WS_EX_TOOLWINDOW) != 0 && (ex & Win32.WS_EX_APPWINDOW) == 0, Win32.Title(h)));
        }
        return o;
    }

    public static (uint Pid, nint Hwnd)? Front()
    {
        var h = Win32.GetForegroundWindow();
        return h == 0 ? null : (OwnerOf(h).Pid, h);
    }

    /// The app a person sees behind Freefall's own windows.
    public static (uint Pid, nint Hwnd)? Behind() =>
        All().FirstOrDefault(w => w.OnScreen && w.Pid != Processes.Self && !w.Tool && !w.SeeThrough && w.Title.Length > 0 && !IsShell(w.Class)) is { } b ? (b.Pid, b.Hwnd) : null;

    static readonly string[] NeverShare = ["WindowsTerminal", "ApplicationFrameHost"];
    public static string? PrivateRefusal(string exe) =>
        exe.Equals("WindowsTerminal", StringComparison.OrdinalIgnoreCase)
            ? "Private mode cannot share Windows Terminal: its tabs can hold other programs."
            : exe.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase) ? "Private mode cannot share the Store app host. Pick the app itself." : null;

    /// Apps with a window on screen, for the Private mode picker.
    public static List<(string Exe, string Name)> Shareable() =>
        [.. All().Where(w => w.OnScreen && !w.Tool && w.Pid != Processes.Self && !IsShell(w.Class) && w.Title.Length > 0)
            .Select(w => (Exe: Processes.Exe(w.Pid), Name: Processes.Name(w.Pid)))
            .Where(a => a.Exe.Length > 0 && !NeverShare.Contains(a.Exe, StringComparer.OrdinalIgnoreCase) && !PasswordManagers.Is(a.Exe, ""))
            .DistinctBy(a => a.Exe.ToLowerInvariant()).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)];

    public static Binding? Find(string exe)
    {
        foreach (var w in All())
            if (w.OnScreen && !IsShell(w.Class) && Processes.Exe(w.Pid).Equals(exe, StringComparison.OrdinalIgnoreCase)) return Processes.Bind(w.Pid);
        return null;
    }
}

/// Password managers are painted black in every frame.
public static class PasswordManagers
{
    static readonly string[] Apps = ["1password", "bitwarden", "keepassxc", "keepass", "dashlane", "lastpass", "protonpass", "credentialuibroker", "enpass", "nordpass", "roboform", "keeperpasswordmanager"];
    static string Squash(string s) => string.Concat(s.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    public static bool Is(string exe, string title)
    {
        var app = Squash(exe);
        if (app.Length > 0 && Apps.Any(app.StartsWith)) return true;
        return app == "explorer" && Squash(title) == "credentialmanager";
    }

    /// The visible parts of password manager windows, given what lies on top of them.
    public static List<RectD> Rects(IReadOnlyList<AppWindow> frontToBack, Func<uint, string> exe)
    {
        var o = new List<RectD>();
        var above = new List<RectD>();
        foreach (var w in frontToBack)
        {
            if (!w.OnScreen) continue;
            if (Is(exe(w.Pid), w.Title)) o.AddRange(VisibleParts(w.Rect, above));
            if (!w.SeeThrough && !w.Excluded) above.Add(w.Rect);
        }
        return o;
    }
    public static List<RectD> Rects() { var seen = new Dictionary<uint, string>(); return Rects(WindowList.All(), p => seen.TryGetValue(p, out var n) ? n : seen[p] = Processes.Exe(p)); }

    public static List<RectD> VisibleParts(RectD rect, IEnumerable<RectD> above)
    {
        List<RectD> parts = [rect];
        foreach (var hole in above)
        {
            var next = new List<RectD>();
            foreach (var p in parts)
            {
                if (p.Intersect(hole) is not { } h) { next.Add(p); continue; }
                if (h.Y > p.Y) next.Add(new(p.X, p.Y, p.W, h.Y - p.Y));
                if (h.Bottom < p.Bottom) next.Add(new(p.X, h.Bottom, p.W, p.Bottom - h.Bottom));
                if (h.X > p.X) next.Add(new(p.X, h.Y, h.X - p.X, h.H));
                if (h.Right < p.Right) next.Add(new(h.Right, h.Y, p.Right - h.Right, h.H));
            }
            parts = next;
        }
        return parts;
    }
}
