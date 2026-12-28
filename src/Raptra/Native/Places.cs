using Raptra.Core;

namespace Raptra.Native;

// What a window, a display and an app are, on Windows and on a Mac.

public readonly record struct Binding(uint Pid, long Start);

public sealed record AppWindow(nint Hwnd, uint Pid, nint OwnerHwnd, string Class, RectD Rect, bool OnScreen, bool SeeThrough, bool Excluded, bool Tool, string Title);

public sealed record DisplayInfo(uint Id, nint Handle, RectD Bounds, RectD Work, double Scale, string Device, bool Primary);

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
