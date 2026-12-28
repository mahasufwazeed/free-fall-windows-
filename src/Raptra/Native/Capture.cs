using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Raptra.Core;

namespace Raptra.Native;

public sealed record CapturedFrame(byte[] Jpeg, int Width, int Height, RectD Region, uint Display, int? Windows, ulong Hash, double CapturedAt);

public sealed class CaptureException(string message, bool fatal = false) : Exception(message) { public bool Fatal { get; } = fatal; }

/// A top-down 32-bit picture GDI can draw into.
sealed unsafe class PixelCanvas : IDisposable
{
    public readonly int W, H;
    public readonly nint Dc;
    public readonly byte* Bits;
    readonly nint _bmp, _old;

    public PixelCanvas(int w, int h)
    {
        (W, H) = (w, h);
        Dc = Win32.CreateCompatibleDC(0);
        var bi = new Win32.BITMAPINFOHEADER { biSize = sizeof(Win32.BITMAPINFOHEADER), biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
        _bmp = Win32.CreateDIBSection(Dc, ref bi, 0, out var bits, 0, 0);
        if (_bmp == 0) { Win32.DeleteDC(Dc); throw new CaptureException("Windows could not make a picture that size"); }
        _old = Win32.SelectObject(Dc, _bmp);
        Bits = (byte*)bits;
    }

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
    public byte[] Jpeg(int quality, int x, int y, int w, int h)
    {
        Win32.GdiFlush();
        var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, (nint)(Bits + ((long)y * W + x) * 4), (h - 1) * W * 4 + w * 4, W * 4);
        var enc = new JpegBitmapEncoder { QualityLevel = quality };
        enc.Frames.Add(BitmapFrame.Create(src));
        using var ms = new MemoryStream(256 * 1024);
        enc.Save(ms);
        return ms.ToArray();
    }

    /// The same place `smaller` times smaller in each direction.
    public byte[] Jpeg(int quality, int x, int y, int w, int h, int smaller)
    {
        using var c = new PixelCanvas((w + smaller - 1) / smaller, (h + smaller - 1) / smaller);
        Win32.SetStretchBltMode(c.Dc, 4); // HALFTONE: every pixel counts
        Win32.StretchBlt(c.Dc, 0, 0, c.W, c.H, Dc, x, y, w, h, Win32.SRCCOPY);
        return c.Jpeg(quality);
    }

    public unsafe void Png(Stream to)
    {
        Win32.GdiFlush();
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgr32, null, (nint)Bits, W * H * 4, W * 4)));
        using var ms = new MemoryStream();
        enc.Save(ms);
        ms.Position = 0;
        ms.CopyTo(to);
    }

    public void Dispose() { Win32.SelectObject(Dc, _old); Win32.DeleteObject(_bmp); Win32.DeleteDC(Dc); }
}

/// Screenshots: a whole display, or only the windows of one app (Private mode).
public sealed class Capturer(Func<double> clock)
{
    public int MaxEdge { get; set; } = 1366;
    public int Quality { get; set; } = 78;
    public bool HidePasswordManagers { get; set; } = true;
    /// Password fields to black out, in screen pixels.
    public Func<List<RectD>> Secrets { get; set; } = () => [];
    const int Padding = 8;

    public CapturedFrame Screen(DisplayInfo d)
    {
        var (full, at) = Pixels(d);
        using (full) return Encode(full!, d.Bounds, d.Id, null, at);
    }
    ulong? _was; // of the last picture for a phone, as Windows gave it
    /// `unless`: nothing comes back if the screen is still the same as at the last call.
    (PixelCanvas?, double At) Pixels(DisplayInfo d, bool unless = false)
    {
        var hide = HidePasswordManagers ? PasswordManagers.Rects() : [];
        var at = clock();
        hide.AddRange(Secrets());
        var full = Grab(d.Bounds);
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

    /// Only the target's own windows. Anything else in the region stays black.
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
        var parts = mine.Select(w => (Win: w, Part: w.Rect.Intersect(d.Bounds))).Where(x => x.Part is not null).Select(x => (x.Win, Part: x.Part!.Value)).ToList();
        if (parts.Count == 0) throw new CaptureException("Show the shared app's window");
        double x1 = parts.Min(p => p.Part.X), y1 = parts.Min(p => p.Part.Y), x2 = parts.Max(p => p.Part.Right), y2 = parts.Max(p => p.Part.Bottom);
        var region = new RectD(x1 - Padding, y1 - Padding, x2 - x1 + 2 * Padding, y2 - y1 + 2 * Padding).Intersect(d.Bounds)!.Value;
        var at = clock();
        var o = new PixelCanvas((int)region.W, (int)region.H);
        try
        {
            o.Black(0, 0, o.W, o.H);
            foreach (var (w, part) in Enumerable.Reverse(parts)) // back to front
            {
                if (WindowList.OwnerOf(w.Hwnd).Pid != target.Pid) throw new CaptureException("A window changed owner");
                Win32.GetWindowRect(w.Hwnd, out var outer);
                if (outer.Width <= 0 || outer.Height <= 0) continue;
                using var c = new PixelCanvas(outer.Width, outer.Height);
                if (!Win32.PrintWindow(w.Hwnd, c.Dc, 2)) continue;
                if (WindowList.OwnerOf(w.Hwnd).Pid != target.Pid || !Processes.Alive(target)) throw new CaptureException("The shared app was closed", true);
                Win32.BitBlt(o.Dc, (int)(part.X - region.X), (int)(part.Y - region.Y), (int)part.W, (int)part.H, c.Dc, (int)part.X - outer.Left, (int)part.Y - outer.Top, Win32.SRCCOPY);
            }
            Win32.GdiFlush();
            BlackOut(o, region, Secrets());
            return (o, region, d.Id, parts.Count, at);
        }
        catch { o.Dispose(); throw; }
    }

    /// The same picture as for the model, not packed, with the place of the pointer in it (-1: elsewhere).
    /// No picture if it is the same as last time, except when there `must` be one.
    internal (PixelCanvas? Canvas, int X, int Y) Live(DisplayInfo? d, Binding? target, bool must)
    {
        PixelCanvas? c;
        RectD r;
        if (target is { } t) (c, r, _, _, _) = Pixels(t);
        else { if (must) _was = null; (c, _) = Pixels(d!, true); r = d!.Bounds; }
        var small = c is null ? null : Smaller(c);
        if (small != c) c!.Dispose();
        var k = Math.Min(1.0, MaxEdge / Math.Max(r.W, r.H));
        return !Win32.GetCursorPos(out var p) || p.X < r.X || p.Y < r.Y || p.X >= r.Right || p.Y >= r.Bottom ? (small, -1, -1) : (small, (int)((p.X - r.X) * k), (int)((p.Y - r.Y) * k));
    }

    /// All screens as a PNG file, for the user.
    public static string Save(string folder)
    {
        var all = Displays.All();
        double x = all.Min(d => d.Bounds.X), y = all.Min(d => d.Bounds.Y);
        using var c = Grab(new(x, y, all.Max(d => d.Bounds.Right) - x, all.Max(d => d.Bounds.Bottom) - y));
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, $"Screenshot {DateTime.Now:yyyy-MM-dd HHmmss}.png");
        for (var i = 2; File.Exists(file); i++) file = Path.Combine(folder, $"Screenshot {DateTime.Now:yyyy-MM-dd HHmmss} ({i}).png");
        using var f = File.Create(file);
        c.Png(f);
        return file;
    }

    /// `size` by `size` grey points of a JPEG.
    public static byte[]? Grey(byte[] jpeg, int x, int y, int size)
    {
        var o = new byte[size * size];
        var all = new JpegBitmapDecoder(new MemoryStream(jpeg), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        new FormatConvertedBitmap(all, PixelFormats.Gray8, null, 0).CopyPixels(new System.Windows.Int32Rect(x, y, size, size), o, size, 0);
        return o;
    }

    static PixelCanvas Grab(RectD r)
    {
        var c = new PixelCanvas((int)r.W, (int)r.H);
        var screen = Win32.GetDC(0);
        try
        {
            if (!Win32.BitBlt(c.Dc, 0, 0, c.W, c.H, screen, (int)r.X, (int)r.Y, Win32.SRCCOPY))
                throw new CaptureException("Windows did not allow a screenshot right now (the screen may be locked)");
            Win32.GdiFlush();
            return c;
        }
        catch { c.Dispose(); throw; }
        finally { Win32.ReleaseDC(0, screen); }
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
    /// At most MaxEdge long, or the same one.
    PixelCanvas Smaller(PixelCanvas c)
    {
        var k = Math.Min(1.0, MaxEdge / (double)Math.Max(c.W, c.H));
        if (k >= 1) return c;
        var s = new PixelCanvas(Math.Max(1, (int)Math.Round(c.W * k)), Math.Max(1, (int)Math.Round(c.H * k)));
        Win32.SetStretchBltMode(s.Dc, 4); // HALFTONE
        Win32.SetBrushOrgEx(s.Dc, 0, 0, 0);
        Win32.StretchBlt(s.Dc, 0, 0, s.W, s.H, c.Dc, 0, 0, c.W, c.H, Win32.SRCCOPY);
        return s;
    }
}
