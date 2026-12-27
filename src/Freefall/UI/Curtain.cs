using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Freefall.Core;
using Freefall.Native;

namespace Freefall.UI;

/// The display lock: a blurred picture of the screen lies over the screen. It is left out of every picture that is taken,
/// so the phone and the model see what is really there. The mouse goes through it, or Freefall could not click any more.
public sealed class Curtain : IDisposable
{
    /// The blurred picture of one display.
    sealed class Sheet : FloatingWindow
    {
        public readonly DisplayInfo Display;
        readonly WriteableBitmap _picture;
        readonly TextBlock _title = new() { FontSize = 21, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center };
        readonly TextBlock _how = new() { FontSize = 13.5, Foreground = new SolidColorBrush(Color.FromArgb(0xD8, 255, 255, 255)), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 430, Margin = new(0, 8, 0, 0), LineHeight = 20 };
        public nint Window => Handle;
        public readonly int W, H;
        /// What it shows. Read and written by the painter only, once it runs.
        public byte[] Now = [];
        /// Another program that asks it to close is not enough.
        public bool Over;
        /// Its display is grey now, because something lies above it.
        public bool Grey, Tried;

        public Sheet(DisplayInfo d) : base(true)
        {
            Display = d;
            (W, H) = (Math.Max(1, (int)d.Bounds.W / Blur.Smaller), Math.Max(1, (int)d.Bounds.H / Blur.Smaller));
            _picture = new(W, H, 96, 96, PixelFormats.Bgr32, null);
            Title = "Freefall display lock";
            // Never see through, not even before the first picture.
            Background = new SolidColorBrush(Color.FromRgb(0x20, 0x23, 0x2A));
            var image = new Image { Source = _picture, Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.Linear);
            var card = new Border
            {
                CornerRadius = new(18), Background = new SolidColorBrush(Color.FromArgb(0xA8, 0x15, 0x17, 0x1C)), Padding = new(30, 24, 30, 26), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Child = new StackPanel { Children = { new TextBlock { Text = "\uE72E", Style = (Style)Application.Current.Resources["Glyph"], FontSize = 30, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 0, 0, 12) }, _title, _how } },
            };
            Content = new Grid { Children = { image, new Border { Background = new SolidColorBrush(Color.FromArgb(0x30, 0, 0, 0)) }, card } };
            // Another window that fills the screen makes Windows take the taskbar away. This one only lies on top.
            SourceInitialized += (_, _) => SetPropW(Handle, "NonRudeHWND", 1);
            Closing += (_, e) => e.Cancel = !Over;
            (Left, Top, Width, Height) = (d.Bounds.X / d.Scale, d.Bounds.Y / d.Scale, d.Bounds.W / d.Scale, d.Bounds.H / d.Scale);
        }

        public void Say(string title, string how) => (_title.Text, _how.Text) = (title, how);
        public void Lay() { var b = Display.Bounds; Win32.SetWindowPos(Handle, -1, (int)b.X, (int)b.Y, (int)b.W, (int)b.H, 0x0010 | 0x0200); }
        public bool Covers => Win32.GetWindowRect(Handle, out var r) && r.ToRectD() == Display.Bounds;
        public void Draw(byte[] bgrx) => _picture.WritePixels(new(0, 0, W, H), bgrx, W * 4, 0);
        public bool Hidden => Win32.GetWindowDisplayAffinity(Handle, out var a) && a == Win32.WDA_EXCLUDEFROMCAPTURE;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SetPropW(nint h, string name, nint v);
    [DllImport("user32.dll")] static extern nint GetWindow(nint h, uint which);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindowExW(nint parent, nint after, string? cls, string? title);
    [DllImport("user32.dll")] static extern bool GetWindowBand(nint h, out uint band);
    delegate void WinEvent(nint hook, uint what, nint window, int part, int child, uint thread, uint time);
    [DllImport("user32.dll")] static extern nint SetWinEventHook(uint first, uint last, nint module, WinEvent call, uint pid, uint thread, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(nint hook);

    /// How long between two pictures. What moves behind the blur only has to be a hint.
    const int Every = 500;
    readonly List<Sheet> _sheets = [];
    readonly DispatcherTimer _watch;
    readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    readonly string _title, _how;
    Thread? _painter;
    volatile bool _over;
    readonly List<nint> _high = [];
    readonly List<nint> _events = [];
    WinEvent? _appears;
    long _searched;

    Curtain(string title, string how)
    {
        (_title, _how) = (title, how);
        _watch = new(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(100) };
        _watch.Tick += (_, _) => Look();
    }

    /// Draws it, or says why this PC cannot. `seen`: tests only, so that a picture shows what is on the display. It keeps its
    /// first picture then, or it would make one of itself.
    public static Curtain? Draw(string title, string how, out string? problem, bool seen = false)
    {
        var c = new Curtain(title, how);
        problem = null;
        try
        {
            c.Hang(seen);
            if (seen || c._sheets.All(s => s.Hidden)) { c.Begin(!seen); return c; }
            problem = "This Windows cannot hide the display and still show it to the phone. That needs Windows 10 version 2004 or newer.";
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or COMException or CaptureException) { problem = $"The display could not be locked: {e.Message}"; }
        c.Dispose();
        return null;
    }

    void Hang(bool seen)
    {
        foreach (var d in Displays.All())
        {
            var s = new Sheet(d);
            _sheets.Add(s);
            s.Say(_title, _how);
            try { s.Draw(s.Now = Picture(d.Bounds, s.W, s.H)); } catch (CaptureException) { } // the painter tries again
            s.Show();
            if (seen) s.SeenByModel(true);
            s.Lay();
        }
    }

    void Begin(bool paints)
    {
        // The moment a window appears or goes, not up to a tenth of a second later: a message or a menu can be read quickly.
        _appears = (_, _, h, part, _, _, _) =>
        {
            if (_over || part != 0 || h == 0) return;
            if (High(h)) { if (!_high.Contains(h)) _high.Add(h); }
            else if (Win32.GetAncestor(h, 2) != h) return; // a part of a window
            Look();
        };
        foreach (var (first, last) in ((uint, uint)[])[(0x8002, 0x8003), (0x8017, 0x8018)]) if (SetWinEventHook(first, last, 0, _appears, 0, 0, 0) is var e and not 0) _events.Add(e);
        _watch.Start();
        Look();
        if (!paints) return;
        _painter = new Thread(Paint) { IsBackground = true, Name = "freefall-curtain", Priority = ThreadPriority.BelowNormal };
        _painter.Start();
    }

    public void Say(string title, string how) { foreach (var s in _sheets) s.Say(title, how); }

    /// The picture of each display, made small and soft, over and over.
    void Paint()
    {
        while (!_over)
        {
            foreach (var s in _sheets.ToArray())
                try
                {
                    var soft = Picture(s.Display.Bounds, s.W, s.H);
                    if (!Blur.Differs(s.Now, soft)) continue;
                    s.Now = soft;
                    _ui.BeginInvoke(DispatcherPriority.Render, () => { if (!_over) s.Draw(soft); });
                }
                catch (CaptureException) { } // the last one stays: a locked or changing display has none
                catch (Exception e) { Log.Write($"display lock: {e.GetType().Name}: {e.Message}"); }
            for (var i = 0; i < Every && !_over; i += 50) Thread.Sleep(50);
        }
    }
    internal static unsafe byte[] Picture(RectD r, int w, int h)
    {
        using var small = new PixelCanvas(w, h);
        var screen = Win32.GetDC(0);
        try
        {
            Win32.SetStretchBltMode(small.Dc, 4); // HALFTONE: every pixel counts
            Win32.SetBrushOrgEx(small.Dc, 0, 0, 0);
            if (!Win32.StretchBlt(small.Dc, 0, 0, w, h, screen, (int)r.X, (int)r.Y, (int)r.W, (int)r.H, Win32.SRCCOPY)) throw new CaptureException("no picture");
            Win32.GdiFlush();
        }
        finally { Win32.ReleaseDC(0, screen); }
        var o = new byte[w * h * 4];
        new ReadOnlySpan<byte>(small.Bits, o.Length).CopyTo(o);
        Blur.Soften(o, w, h);
        return o;
    }

    public void Raise() { foreach (var s in _sheets) s.Lay(); }

    /// Ten times a second: is it still on top, and does it cover all? The Start menu, messages in the corner and the list of open windows are drawn
    /// above everything a program can show. While one of them is there the display goes grey, and only the display.
    void Look()
    {
        if (_over || _sheets.Count == 0) return;
        if (Environment.TickCount64 - _searched > 1000) Search();
        if (_sheets.Any(s => Above(s) != 0 || !s.Covers)) Raise();
        foreach (var s in _sheets) Dark(s, Above(s) != 0);
    }

    /// Windows keeps what belongs to itself in layers above all programs, and leaves it out when a program walks from window
    /// to window: the Start menu, messages, quick settings, the search. Only this way finds them.
    void Search()
    {
        _searched = Environment.TickCount64;
        _high.Clear();
        var i = 0;
        for (var h = FindWindowExW(0, 0, null, null); h != 0 && i < 5000; h = FindWindowExW(0, h, null, null), i++) if (High(h)) _high.Add(h);
    }
    static bool High(nint h)
    {
        try { return GetWindowBand(h, out var band) && band > 1; }
        catch (EntryPointNotFoundException) { return Win32.ClassName(h) is "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow" or "ControlCenterWindow"; }
    }

    static bool Hides(nint h, Sheet s)
    {
        if (!Win32.IsWindowVisible(h) || Win32.IsIconic(h) || (Win32.DwmGetWindowAttribute(h, 14, out uint cloaked, 4) == 0 && cloaked != 0)) return false;
        if (Win32.DwmGetWindowAttribute(h, 9, out RECT r, 16) != 0 && !Win32.GetWindowRect(h, out r)) return false;
        return r.Width >= 2 && r.Height >= 2 && r.ToRectD().Intersect(s.Display.Bounds) is not null;
    }

    /// The first window that covers a part of this sheet.
    nint Above(Sheet s)
    {
        foreach (var h in _high) if (Hides(h, s)) return h;
        var i = 0;
        for (var h = GetWindow(s.Window, 3); h != 0 && i < 2000; h = GetWindow(h, 3), i++)
        {
            if (!Hides(h, s)) continue;
            if (Win32.ClassName(h) == "HwndWrapper[Freefall" || Win32.Title(h) == s.Title) continue; // the sheet of another display
            return h;
        }
        return 0;
    }
    /// What covers it now, for the log and the tests.
    public string? Over => _sheets.Select(Above).FirstOrDefault(h => h != 0) is var h and not 0 ? $"{Win32.ClassName(h)} of {Processes.Exe(Win32.PidOf(h))}" : null;
    public bool IsDark => _sheets.Any(s => s.Grey);

    /// One plain grey on the way to the display, for as long as it takes. A picture of the screen never has it.
    void Dark(Sheet s, bool on)
    {
        if (on == s.Grey && (!on || Gamma.IsFlat(s.Display.Device))) return;
        if (!on) { Gamma.Restore(s.Display.Device); s.Grey = false; return; }
        var first = !s.Tried;
        s.Tried = true;
        s.Grey = Gamma.Flatten(s.Display.Device);
        if (s.Grey) Log.Write($"display lock: grey while {Over ?? "something"} is above it");
        else if (first) Log.Write($"display lock: this display cannot be made grey, so {Over ?? "something"} stays readable above the blur");
    }

    public void Dispose()
    {
        if (_over) return;
        _over = true;
        _watch.Stop();
        foreach (var e in _events) UnhookWinEvent(e);
        Gamma.Restore();
        foreach (var s in _sheets) { s.Over = true; s.Close(); }
        _sheets.Clear();
    }
}

/// Only keyboard and mouse are locked: says so at the top of the display, and how to get them back.
public sealed class LockSign : FloatingWindow
{
    public LockSign() : base(true)
    {
        Title = "Freefall keyboard and mouse lock";
        SizeToContent = SizeToContent.WidthAndHeight;
        TextBlock Line(string text, double size, byte strength, FontWeight weight) => new() { Text = text, FontSize = size, FontWeight = weight, Foreground = new SolidColorBrush(Color.FromArgb(strength, 255, 255, 255)) };
        Content = new Border
        {
            CornerRadius = new(14), Background = new SolidColorBrush(Color.FromArgb(0xF0, 0x15, 0x17, 0x1C)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)), BorderThickness = new(1), Padding = new(16, 10, 18, 11), Margin = new(16),
            Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = 0.35, Direction = 270 },
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = {
                new TextBlock { Text = "\uE72E", Style = (Style)Application.Current.Resources["Glyph"], FontSize = 18, Foreground = Brushes.White, Margin = new(0, 0, 13, 0), VerticalAlignment = VerticalAlignment.Center },
                new StackPanel { Children = { Line("Keyboard and mouse are locked", 13.5, 0xFF, FontWeights.SemiBold), Line("Unlock on the phone. Or here: Ctrl+Alt+Del, “Lock”, and sign in to Windows.", 12, 0xD0, FontWeights.Normal) } } } },
        };
        SizeChanged += (_, _) => Place();
    }
    public void Place()
    {
        if (Handle == 0) return;
        var d = Displays.All().FirstOrDefault(x => x.Primary) ?? Displays.All()[0];
        MoveTo(d.Work.X + (d.Work.W - ActualWidth * d.Scale) / 2, d.Work.Y);
    }
}
