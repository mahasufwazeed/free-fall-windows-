using System.Runtime.InteropServices;
using Raptra.Core;

namespace Raptra.Native;

public sealed record CapturedFrame(byte[] Jpeg, int Width, int Height, RectD Region, uint Display, int? Windows, ulong Hash, double CapturedAt);

public sealed class CaptureException(string message, bool fatal = false) : Exception(message) { public bool Fatal { get; } = fatal; }

/// A picture: 32 bits for each point, the top row first.
sealed unsafe class PixelCanvas : IDisposable
{
    public readonly int W, H;
    public readonly byte* Bits;
    readonly nint _p;

    public PixelCanvas(nint bits, int w, int h) { (_p, W, H) = (bits, w, h); Bits = (byte*)bits; }
    /// An empty one. Its memory comes from where the library frees it.
    public PixelCanvas(int w, int h) : this((nint)System.Runtime.InteropServices.NativeMemory.AllocZeroed((nuint)w * (nuint)h * 4), w, h) { }

    public void Black(int x, int y, int w, int h)
    {
        int x0 = Math.Clamp(x, 0, W), y0 = Math.Clamp(y, 0, H), x1 = Math.Clamp(x + w, 0, W), y1 = Math.Clamp(y + h, 0, H);
        for (var r = y0; r < y1; r++) new Span<byte>(Bits + (long)(r * W + x0) * 4, Math.Max(0, x1 - x0) * 4).Clear();
    }

    public ulong Hash()
    {
        ulong a = 1469598103934665603;
        var p = (ulong*)Bits;
        var n = (long)W * H / 2;
        for (long i = 0; i < n; i++) a = (a ^ p[i]) * 1099511628211;
        return a;
    }

    public byte[] Jpeg(int quality) => Jpeg(quality, 0, 0, W, H);
    public byte[] Jpeg(int quality, int x, int y, int w, int h) => Lib.Pack((nint)(Bits + ((long)y * W + x) * 4), w, h, W * 4, quality);
    public byte[] Jpeg(int quality, int x, int y, int w, int h, int smaller)
    {
        using var c = Part(x, y, w, h, (w + smaller - 1) / smaller, (h + smaller - 1) / smaller);
        return c.Jpeg(quality);
    }
    public PixelCanvas Part(int x, int y, int w, int h, int nw, int nh)
    {
        var p = Lib.Scale((nint)(Bits + ((long)y * W + x) * 4), w, h, W * 4, nw, nh);
        return p != 0 ? new(p, nw, nh) : throw new CaptureException("macOS could not make a picture that size");
    }
    public byte[] Png() => Lib.Pack(_p, W, H, W * 4, 0);

    public void Dispose() => Lib.Free(_p);
}

/// Screenshots: a whole display, or only the windows of one app (Private mode). Raptra's own windows are never in them.
public sealed unsafe class Capturer(Func<double> clock)
{
    public int MaxEdge { get; set; } = 1366;
    public int Quality { get; set; } = 78;
    public bool HidePasswordManagers { get; set; } = true;
    public Func<List<RectD>> Secrets { get; set; } = () => [];
    const int Padding = 8;
    public const string NotAllowed = "macOS does not let Raptra see the screen yet. Allow it in System Settings > Privacy & Security > Screen & System Audio Recording, then start Raptra again";

    static PixelCanvas Grab(uint display, RectD part, uint[]? only = null)
    {
        int w = Math.Max(1, (int)part.W), h = Math.Max(1, (int)part.H);
        fixed (uint* p = only)
        {
            var bits = Lib.Shot(display, p, only?.Length ?? 0, part.X, part.Y, w, h, out var why);
            return bits != 0 ? new(bits, w, h) : throw new CaptureException(why switch { 1 => NotAllowed, 2 => "The display is off or locked", _ => "macOS did not allow a screenshot right now" });
        }
    }

    public CapturedFrame Screen(DisplayInfo d)
    {
        var (full, at) = Pixels(d);
        using (full) return Encode(full!, d.Bounds, d.Id, null, at);
    }
    ulong? _was;
    (PixelCanvas?, double At) Pixels(DisplayInfo d, bool unless = false)
    {
        var hide = HidePasswordManagers ? PasswordManagers.Rects() : [];
        var at = clock();
        hide.AddRange(Secrets());
        var full = Grab(d.Id, d.Bounds);
        try
        {
            if (unless)
            {
                var hash = full.Hash();
                if (hash == _was) { full.Dispose(); return (null, at); }
                _was = hash;
            }
            // Read again after the grab: what opened in between is hidden too.
            hide.AddRange(Secrets());
            if (HidePasswordManagers) hide.AddRange(PasswordManagers.Rects());
            BlackOut(full, d.Bounds, hide);
            return (full, at);
        }
        catch { full.Dispose(); throw; }
    }

    public CapturedFrame App(Binding target)
    {
        var (o, region, display, windows, at) = Pixels(target);
        using (o) return Encode(o, region, display, windows, at);
    }
    (PixelCanvas, RectD Region, uint Display, int Windows, double At) Pixels(Binding target)
    {
        var mine = WindowList.All().Where(w => w.OnScreen && w.Pid == target.Pid && !WindowList.IsShell(w.Class)).ToList();
        if (!Processes.Alive(target)) throw new CaptureException("The shared app was closed", true);
        if (mine.Count == 0) throw new CaptureException("Show the shared app's window");
        var d = Displays.At(mine[0].Rect.X + mine[0].Rect.W / 2, mine[0].Rect.Y + mine[0].Rect.H / 2);
        var parts = mine.Where(w => w.Rect.Intersect(d.Bounds) is not null).Select(w => (Win: w, Part: w.Rect.Intersect(d.Bounds)!.Value)).ToList();
        if (parts.Count == 0) throw new CaptureException("Show the shared app's window");
        double x1 = parts.Min(p => p.Part.X), y1 = parts.Min(p => p.Part.Y), x2 = parts.Max(p => p.Part.Right), y2 = parts.Max(p => p.Part.Bottom);
        var region = new RectD(x1 - Padding, y1 - Padding, x2 - x1 + 2 * Padding, y2 - y1 + 2 * Padding).Intersect(d.Bounds)!.Value;
        var at = clock();
        var o = Grab(d.Id, region, [.. parts.Select(p => (uint)p.Win.Hwnd)]);
        try
        {
            if (parts.Any(p => WindowList.OwnerOf(p.Win.Hwnd).Pid is var now && now != 0 && now != target.Pid)) throw new CaptureException("A window changed owner");
            BlackOut(o, region, Secrets());
            return (o, region, d.Id, parts.Count, at);
        }
        catch { o.Dispose(); throw; }
    }

    internal (PixelCanvas? Canvas, int X, int Y) Live(DisplayInfo? d, Binding? target, bool must)
    {
        PixelCanvas? c;
        RectD r;
        if (target is { } t) (c, r, _, _, _) = Pixels(t);
        else { if (must) _was = null; (c, _) = Pixels(d!, true); r = d!.Bounds; }
        var small = c is null ? null : Smaller(c);
        if (small != c) c!.Dispose();
        var k = Math.Min(1.0, MaxEdge / Math.Max(r.W, r.H));
        Lib.Cursor(out var x, out var y);
        return !r.Contains(x, y) ? (small, -1, -1) : (small, (int)((x - r.X) * k), (int)((y - r.Y) * k));
    }

    /// What is on a display without Raptra's own windows, small, for the blur of the display lock.
    public static byte[] Small(DisplayInfo d, int w, int h)
    {
        using var full = Grab(d.Id, d.Bounds);
        using var small = full.Part(0, 0, full.W, full.H, w, h);
        return new ReadOnlySpan<byte>(small.Bits, w * h * 4).ToArray();
    }

    /// A PNG file for the user: the display the pointer is on.
    public static string Save(string folder)
    {
        var d = Displays.UnderPointer();
        using var c = Grab(d.Id, d.Bounds);
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, $"Screenshot {DateTime.Now:yyyy-MM-dd HHmmss}.png");
        for (var i = 2; File.Exists(file); i++) file = Path.Combine(folder, $"Screenshot {DateTime.Now:yyyy-MM-dd HHmmss} ({i}).png");
        File.WriteAllBytes(file, c.Png());
        return file;
    }

    static void BlackOut(PixelCanvas c, RectD region, IEnumerable<RectD> hide)
    {
        foreach (var r in hide)
            if (r.Intersect(region) is { } i)
                c.Black((int)Math.Floor(i.X - region.X), (int)Math.Floor(i.Y - region.Y), (int)Math.Ceiling(i.W) + 1, (int)Math.Ceiling(i.H) + 1);
    }

    CapturedFrame Encode(PixelCanvas c, RectD region, uint display, int? windows, double at)
    {
        var hash = c.Hash();
        var s = Smaller(c);
        try { return new(s.Jpeg(Quality), s.W, s.H, region, display, windows, hash, at); }
        finally { if (s != c) s.Dispose(); }
    }
    PixelCanvas Smaller(PixelCanvas c)
    {
        var k = Math.Min(1.0, MaxEdge / (double)Math.Max(c.W, c.H));
        return k >= 1 ? c : c.Part(0, 0, c.W, c.H, Math.Max(1, (int)Math.Round(c.W * k)), Math.Max(1, (int)Math.Round(c.H * k)));
    }

    /// `size` by `size` grey points of a JPEG.
    public static byte[]? Grey(byte[] jpeg, int x, int y, int size)
    {
        var o = new byte[size * size];
        fixed (byte* p = jpeg, q = o) return Lib.Grey(p, jpeg.Length, x, y, size, q) == 1 ? o : null;
    }
}
