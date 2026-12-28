using Raptra.Core;
using Raptra.Native;

namespace Raptra.UI;

/// The display lock on a Mac: a blurred picture of the screen lies over the screen, on the layer macOS keeps for its own
/// locks, so the menu bar, the Dock and messages lie below it. Raptra's pictures leave its own windows out, so the phone
/// and the model see what is really there.
public sealed class Curtain : IDisposable
{
    sealed class Sheet : FloatingWindow
    {
        public readonly DisplayInfo Display;
        readonly Avalonia.Media.Imaging.WriteableBitmap _picture;
        readonly Image _image;
        readonly TextBlock _title = new() { FontSize = 21, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center };
        readonly TextBlock _how = new() { FontSize = 13.5, Foreground = new SolidColorBrush(Color.FromArgb(0xD8, 255, 255, 255)), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 430, Margin = new(0, 8, 0, 0), LineHeight = 20 };
        public readonly int W, H;
        public byte[] Now = [];
        public bool Over;
        protected override int Kind => 3;

        public Sheet(DisplayInfo d) : base(true)
        {
            Display = d;
            (W, H) = (Math.Max(1, (int)d.Bounds.W / Blur.Smaller), Math.Max(1, (int)d.Bounds.H / Blur.Smaller));
            _picture = new(new(W, H), new(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Opaque);
            Title = "Raptra display lock";
            // Never see through, not even before the first picture.
            Background = new SolidColorBrush(Color.FromRgb(0x12, 0x16, 0x1A));
            _image = new() { Source = _picture, Stretch = Stretch.Fill };
            var card = new Cut
            {
                Corner = 26, Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x0A, 0x0C, 0x0F)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)), Spark = new SolidColorBrush(RaptorMark.Eye(Raptra.Agent.Status.Idle)), Padding = new(44, 34, 44, 34), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Child = new StackPanel { Children = { new RaptorMark { Width = 92, Height = 92, Badge = false, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 0, 0, 18) }, _title, _how } },
            };
            Content = new Grid { Children = { _image, new Border { Background = new SolidColorBrush(Color.FromArgb(0x30, 0, 0, 0)) }, card } };
            Closing += (_, e) => e.Cancel = !Over;
            Lay();
        }

        public void Say(string title, string how) => (_title.Text, _how.Text) = (Host.Here(title), Host.Here(how));
        public void Lay() => Cover(Display.Bounds);
        public void Draw(byte[] bgrx)
        {
            using (var f = _picture.Lock())
                for (var y = 0; y < H; y++) System.Runtime.InteropServices.Marshal.Copy(bgrx, y * W * 4, f.Address + y * f.RowBytes, W * 4);
            _image.InvalidateVisual();
        }
    }

    /// How long between two pictures. What moves behind the blur only has to be a hint.
    const int Every = 700;
    readonly List<Sheet> _sheets = [];
    readonly Dispatcher _ui = Dispatcher.UIThread;
    volatile bool _over;

    public static Curtain? Draw(string title, string how, out string? problem)
    {
        var c = new Curtain();
        problem = null;
        try
        {
            foreach (var d in Displays.All())
            {
                var s = new Sheet(d);
                c._sheets.Add(s);
                s.Say(title, how);
                try { s.Draw(s.Now = Picture(d, s.W, s.H)); } catch (CaptureException) { } // the painter tries again
                s.Show();
                s.Lay();
            }
            new Thread(c.Paint) { IsBackground = true, Name = "raptra-curtain", Priority = ThreadPriority.BelowNormal }.Start();
            return c;
        }
        catch (Exception e) when (e is InvalidOperationException or CaptureException) { problem = $"The display could not be locked: {e.Message}"; }
        c.Dispose();
        return null;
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
                    var soft = Picture(s.Display, s.W, s.H);
                    if (!Blur.Differs(s.Now, soft)) continue;
                    s.Now = soft;
                    _ui.Post(() => { if (!_over) s.Draw(soft); });
                }
                catch (CaptureException) { } // the last one stays
                catch (Exception e) { Log.Write($"display lock: {e.GetType().Name}: {e.Message}"); }
            for (var i = 0; i < Every && !_over; i += 50) Thread.Sleep(50);
        }
    }

    static byte[] Picture(DisplayInfo d, int w, int h)
    {
        var o = Capturer.Small(d, w, h);
        Blur.Soften(o, w, h);
        return o;
    }

    public void Raise() { foreach (var s in _sheets) s.Lay(); }

    public void Dispose()
    {
        if (_over) return;
        _over = true;
        foreach (var s in _sheets) { s.Over = true; s.Close(); }
        _sheets.Clear();
    }
}

/// Only keyboard and mouse are locked: says so at the top of the display, and how to get them back.
public sealed class LockSign : FloatingWindow
{
    public LockSign() : base(true)
    {
        Title = "Raptra keyboard and mouse lock";
        SizeToContent = SizeToContent.WidthAndHeight;
        TextBlock Line(string text, double size, byte strength, FontWeight weight) => new() { Text = text, FontSize = size, FontWeight = weight, Foreground = new SolidColorBrush(Color.FromArgb(strength, 255, 255, 255)) };
        Content = new Cut
        {
            Corner = 14, Background = new SolidColorBrush(Color.FromArgb(0xF4, 0x0A, 0x0C, 0x0F)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x38, 255, 255, 255)), Spark = new SolidColorBrush(RaptorMark.Eye(Raptra.Agent.Status.Idle)), Padding = new(18, 10, 24, 12),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = {
                new RaptorMark { Width = 34, Height = 34, Badge = false, Margin = new(0, 0, 15, 0), VerticalAlignment = VerticalAlignment.Center },
                new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Line("Keyboard and mouse are locked", 14, 0xFF, FontWeight.SemiBold), Line("Unlock on the phone. Or here: Control+Command+Q, and sign in to the Mac.", 12.5, 0xD0, FontWeight.Normal) } } } },
        };
        SizeChanged += (_, _) => Place();
    }
    public void Place()
    {
        if (!IsVisible) return;
        var d = Displays.All().FirstOrDefault(x => x.Primary) ?? Displays.All()[0];
        MoveTo(d.Work.X + (d.Work.W - ActualWidth) / 2, d.Work.Y);
    }
}
