using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Freefall.Agent;
using Freefall.Core;
using Freefall.Native;

namespace Freefall.UI;

/// Windows that float over everything without taking clicks or the keyboard.
public abstract class FloatingWindow : Window
{
    protected nint Handle { get; private set; }
    readonly bool _clickThrough;
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    /// A game, a film or a presentation is running full screen.
    public static bool FullScreenApp => SHQueryUserNotificationState(out var s) == 0 && s is 2 or 3 or 4;

    protected FloatingWindow(bool clickThrough)
    {
        _clickThrough = clickThrough;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        Focusable = false;
        FontFamily = (FontFamily)Application.Current.Resources["Ui"];
        UseLayoutRounding = true;
        SourceInitialized += (_, _) =>
        {
            Handle = new WindowInteropHelper(this).Handle;
            Win32.SetWindowLongPtrW(Handle, -20, Win32.GetWindowLongPtrW(Handle, -20) | 0x80 | 0x08000000 | (clickThrough ? 0x20 : 0));
            SeenByModel(_seen);
        };
    }

    bool _seen;
    /// Off: left out of every screenshot and recording, Freefall's own included.
    public void SeenByModel(bool on) { _seen = on; if (Handle != 0) Win32.SetWindowDisplayAffinity(Handle, on ? 0u : 0x11u); }
    protected void MoveTo(double x, double y) => Win32.SetWindowPos(Handle, -1, (int)Math.Round(x), (int)Math.Round(y), 0, 0, 0x0001 | 0x0010 | 0x0200);
    protected double Scale => Handle == 0 ? 1 : Win32.GetDpiForWindow(Handle) / 96.0;
}

/// The drop itself, drawn for each state.
public sealed class DropMark : FrameworkElement
{
    public Status State;
    public double Level, Phase, Shake, Opacity01 = 1;
    public Vector Trail;
    static readonly Geometry Shape = Freeze(Geometry.Parse("M 3,3 L 18.43,7.34 A 9,9 0 1 1 7.34,18.43 Z"));
    static readonly Geometry Check = Freeze(Geometry.Parse("M 12,16.4 L 15,19.4 L 20.2,13.4"));
    static Geometry Freeze(Geometry g) { g.Freeze(); return g; }
    static Brush Fill(string a, string b, string c)
    {
        var g = new LinearGradientBrush([new(C(a), 0), new(C(b), 0.5), new(C(c), 1)], new Point(0, 0), new Point(1, 1));
        g.Freeze();
        return g;
    }
    static Color C(string s) => (Color)ColorConverter.ConvertFromString(s);
    static readonly Brush Orange = Fill("#FF8F61", "#FF6233", "#E34A1C"), Amber = Fill("#FFD166", "#FFBB2E", "#E09A00"), Red = Fill("#FF7E9A", "#F04468", "#C4264A"), Green = Fill("#6BDDAA", "#2DB87F", "#168A5B");

    protected override void OnRender(DrawingContext d)
    {
        var glow = State switch { Status.Waiting or Status.Paused => C("#FFBB2E"), Status.Error => C("#E3365A"), Status.Done => C("#2DB87F"), _ => C("#FF6233") };
        var halo = new RadialGradientBrush(Color.FromArgb(State == Status.Working ? (byte)0x70 : (byte)0x48, glow.R, glow.G, glow.B), Color.FromArgb(0, glow.R, glow.G, glow.B));
        d.DrawEllipse(halo, null, new(16, 18), 20, 20);
        if (State == Status.Listening)
            for (var i = 0; i < 2; i++)
            {
                var r = 15 + i * 6 + Level * (6 + i * 6);
                d.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)(170 - i * 90), 0xFF, 0x62, 0x33)), 2.2), new(14, 14), r, r);
            }
        if (Trail.Length > 4)
        {
            var t = Trail;
            if (t.Length > 46) { t.Normalize(); t *= 46; }
            for (var i = 6; i >= 1; i--)
                d.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(90 - i * 13), 0xFF, 0x72, 0x46)), null, new Point(15, 15) - t * (i / 6.0), 7 - i * 0.8, 7 - i * 0.8);
        }
        if (Shake != 0) d.PushTransform(new TranslateTransform(Shake, 0));
        var fill = State switch { Status.Waiting or Status.Paused => Amber, Status.Error => Red, Status.Done => Green, _ => Orange };
        d.DrawGeometry(null, new Pen(Brushes.White, 3.2) { LineJoin = PenLineJoin.Round }, Shape);
        d.DrawGeometry(fill, null, Shape);
        if (State == Status.Thinking)
        {
            var x = -0.3 + Phase % 1.2 / 1.2 * 1.6;
            var sheen = new LinearGradientBrush([new(Colors.Transparent, x - 0.22), new(Color.FromArgb(0xC8, 255, 255, 255), x), new(Colors.Transparent, x + 0.22)], new Point(0, 0), new Point(1, 1));
            d.DrawGeometry(sheen, null, Shape);
        }
        d.PushTransform(new RotateTransform(-45, 12.5, 12.5));
        d.DrawEllipse(new SolidColorBrush(Color.FromArgb(0x66, 255, 255, 255)), null, new(12.5, 12.5), 4.5, 3);
        d.Pop();
        var white = new Pen(Brushes.White, 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        if (State is Status.Waiting or Status.Paused) { d.DrawLine(white, new(14, 13), new(14, 19)); d.DrawLine(white, new(18.4, 13), new(18.4, 19)); }
        if (State == Status.Error) { d.DrawLine(white, new(16, 11.5), new(16, 16.8)); d.DrawEllipse(Brushes.White, null, new(16, 20.4), 1.4, 1.4); }
        if (State == Status.Done) d.DrawGeometry(null, white, Check);
        if (Shake != 0) d.Pop();
    }
}

/// The buddy: rests by the pointer, flies to what it acts on, and says what it is doing.
public sealed class Buddy : FloatingWindow
{
    const double TipX = 300, TipY = 84, W = 620, H = 190, RestX = 24, RestY = 20;
    readonly AppState _app;
    readonly DropMark _drop = new() { Width = 28, Height = 28 };
    readonly Border _pill;
    readonly TextBlock _text = new() { FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    readonly Ellipse _dot = new() { Width = 7, Height = 7, Margin = new(0, 1, 8, 0), VerticalAlignment = VerticalAlignment.Center };
    readonly Canvas _root = new();
    readonly DispatcherTimer _poll;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    Point _at, _from, _to;
    Vector _v;
    double _last, _flyStart = -1, _flyTime, _holdUntil, _shakeStart = -1;
    bool _running;
    POINT _seen;

    public Buddy(AppState app) : base(true)
    {
        _app = app;
        (Width, Height) = (W, H);
        Title = "Freefall buddy";
        _pill = new Border
        {
            CornerRadius = new(15), BorderThickness = new(1), Padding = new(12, 6, 13, 7), MinHeight = 30,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _dot, _text } },
            Effect = new DropShadowEffect { BlurRadius = 12, ShadowDepth = 2, Opacity = 0.3, Direction = 270 },
        };
        _pill.SetResourceReference(Border.BackgroundProperty, "Surface");
        _pill.SetResourceReference(Border.BorderBrushProperty, "Edge");
        _text.SetResourceReference(TextBlock.ForegroundProperty, "Ink");
        Canvas.SetLeft(_drop, TipX - 3);
        Canvas.SetTop(_drop, TipY - 3);
        _root.Children.Add(_drop);
        _root.Children.Add(_pill);
        Content = _root;
        IsHitTestVisible = false;
        _poll = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _poll.Tick += (_, _) => Poll();
        app.PropertyChanged += (_, e) => { if (e.PropertyName is nameof(AppState.Status) or nameof(AppState.Pill) or nameof(AppState.LiveOn) or nameof(AppState.Confirming) or nameof(AppState.Locks) or nameof(AppState.Assist)) Refresh(); if (e.PropertyName == nameof(AppState.Level)) _drop.Level = app.Level; };
        app.SettingsChanged += Refresh;
    }

    public void Begin() { Win32.GetCursorPos(out var p); _at = Rest(p); Refresh(); _poll.Start(); }

    Point Rest(POINT p)
    {
        if (_app.S.FollowCursor || _app.IsBusy || _app.Talking) return new(p.X + RestX * Scale, p.Y + RestY * Scale);
        var d = Displays.At(p.X, p.Y);
        return new(d.Work.Right - 64 * Scale, d.Work.Bottom - 64 * Scale);
    }

    // It lies above everything, so it would tell what the display lock hides.
    bool Wanted => _app.S.Onboarded && !_app.Locks.Display && (_app.S.ShowBuddy || _app.ShowPill) && !(_app.Status == Status.Idle && FullScreenApp);

    void Refresh()
    {
        if (!Wanted) { if (IsVisible) { Hide(); Stop(); } return; }
        if (!IsVisible) { Show(); Move(); }
        if (_app.Status == Status.Error && _drop.State != Status.Error) _shakeStart = _clock.Elapsed.TotalSeconds;
        _drop.State = _app.Status;
        _dot.Fill = Theme.Brush(StatusLook.BrushOf(_app.Status, _app.Link));
        _text.Text = _app.Pill ?? _app.StatusText;
        // The question itself is in its own window, with buttons.
        _pill.Visibility = _app.ShowPill && _app.Confirming is null && _app.Assist == Assist.Off ? Visibility.Visible : Visibility.Collapsed;
        _drop.InvalidateVisual();
        PlacePill();
        Go();
    }

    void Poll()
    {
        if (Wanted != IsVisible) Refresh();
        if (!IsVisible || _running) return;
        Win32.GetCursorPos(out var p);
        if (p.X != _seen.X || p.Y != _seen.Y || Moving) Go();
    }

    bool Moving => _app.Status is Status.Listening or Status.Thinking or Status.Working || _flyStart >= 0 || _clock.Elapsed.TotalSeconds < _holdUntil;
    void Go() { if (_running || !IsVisible) return; _running = true; _last = _clock.Elapsed.TotalSeconds; CompositionTarget.Rendering += Frame; }
    void Stop() { if (!_running) return; _running = false; CompositionTarget.Rendering -= Frame; }

    /// Flies to a point on the screen along an arc and stays there a moment.
    public void FlyTo(double x, double y)
    {
        if (!_app.S.ShowBuddy) return;
        var now = _clock.Elapsed.TotalSeconds;
        var to = new Point(x, y);
        if (_flyStart >= 0 && (_to - to).Length < 2) return;
        if (_flyStart < 0 && (_at - to).Length < 6) { _holdUntil = now + 0.9; Go(); return; }
        (_from, _to, _flyStart) = (_at, to, now);
        var speed = _app.S.BuddySpeed switch { BuddySpeed.Slow => 0.65, BuddySpeed.Fast => 1.7, _ => 1.0 };
        _flyTime = SystemParameters.ClientAreaAnimation ? Math.Clamp((to - _at).Length / 1400, 0.22, 0.7) / speed : 0.01;
        _holdUntil = now + _flyTime + 0.9;
        Go();
    }

    void Frame(object? s, EventArgs e)
    {
        var now = _clock.Elapsed.TotalSeconds;
        var dt = Math.Min(0.05, now - _last);
        if (dt <= 0) return;
        _last = now;
        var before = _at;
        Win32.GetCursorPos(out _seen);
        if (_flyStart >= 0)
        {
            var t = Math.Min(1, (now - _flyStart) / _flyTime);
            var k = t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
            var d = _to - _from;
            var lift = Math.Min(0.22 * d.Length, 110 * Scale) * Math.Sin(Math.PI * k);
            _at = _from + d * k - new Vector(0, lift);
            if (t >= 1) { _flyStart = -1; _at = _to; _v = default; }
        }
        else if (now >= _holdUntil && _app.Confirming is null) // while it asks, it stays on what it asks about
        {
            // A soft spring back to the pointer.
            const double stiff = 120, damp = 2 * 0.72 * 10.954;
            var goal = Rest(_seen);
            _v += ((goal - _at) * stiff - _v * damp) * dt;
            _at += _v * dt;
            if ((goal - _at).Length < 0.6 && _v.Length < 4) { _at = goal; _v = default; }
        }
        _drop.Phase = now;
        var speedNow = (_at - before) / dt / Scale;
        _drop.Trail = speedNow.Length > 260 ? speedNow * 0.05 : default;
        var sh = now - _shakeStart;
        _drop.Shake = _shakeStart >= 0 && sh < 0.4 && SystemParameters.ClientAreaAnimation ? Math.Sin(sh * 48) * 4 * (1 - sh / 0.4) : 0;
        _drop.InvalidateVisual();
        if (_at != before) Move();
        if (!Moving && _at == before && sh > 0.4) Stop();
    }

    void Move() { MoveTo(_at.X - TipX * Scale, _at.Y - TipY * Scale); PlacePill(); }

    void PlacePill()
    {
        if (_pill.Visibility != Visibility.Visible) return;
        _pill.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var d = Displays.At(_at.X, _at.Y);
        double w = _pill.DesiredSize.Width, h = _pill.DesiredSize.Height;
        var right = (d.Work.Right - _at.X) / Scale - 8;
        var x = Math.Max(8, TipX + Math.Min(2, right - w));
        var below = (d.Work.Bottom - _at.Y) / Scale > 36 + h;
        Canvas.SetLeft(_pill, x);
        Canvas.SetTop(_pill, below ? TipY + 34 : TipY - h - 12);
    }
}

/// "Press Enter in 8 s" with Cancel and Now. No answer means no.
public sealed class ConfirmPill : FloatingWindow
{
    readonly AppState _app;
    readonly TextBlock _n = new() { FontSize = 15, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _what = new() { FontSize = 13.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, MaxWidth = 330 };
    readonly TextBlock _sub = new() { FontSize = 12, Margin = new(0, 1, 0, 0) };
    DateTime _shown;
    POINT _rest;

    public ConfirmPill(AppState app) : base(false)
    {
        _app = app;
        Title = "Freefall asks";
        SizeToContent = SizeToContent.WidthAndHeight;
        var no = new Button { Content = "Cancel", Margin = new(18, 0, 0, 0) };
        var yes = new Button { Content = "Do it now", Margin = new(6, 0, 0, 0), Style = (Style)Application.Current.Resources["Primary"] };
        Guard(no, false);
        Guard(yes, true);
        var ring = new Grid { Width = 36, Height = 36, Margin = new(0, 0, 14, 0), Children = { new Ellipse { StrokeThickness = 2.5 }, _n } };
        ((Ellipse)ring.Children[0]).SetResourceReference(Shape.StrokeProperty, "Hold");
        _n.SetResourceReference(TextBlock.ForegroundProperty, "Ink");
        _what.SetResourceReference(TextBlock.ForegroundProperty, "Ink");
        _sub.SetResourceReference(TextBlock.ForegroundProperty, "Ink2");
        var box = new Border
        {
            CornerRadius = new(14), BorderThickness = new(1), Padding = new(16, 13, 16, 13), Margin = new(22),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { ring, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _what, _sub } }, no, yes } },
            Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 4, Opacity = 0.35, Direction = 270 },
        };
        box.SetResourceReference(Border.BackgroundProperty, "Surface");
        box.SetResourceReference(Border.BorderBrushProperty, "Edge");
        Content = box;
        // Moving onto it pauses the countdown. A pointer that was already resting there does not.
        box.MouseMove += (_, _) => { Win32.GetCursorPos(out var p); if (_app.ConfirmHeld || Math.Abs(p.X - _rest.X) + Math.Abs(p.Y - _rest.Y) < 4) return; _app.ConfirmHeld = true; Words(); };
        box.MouseLeave += (_, _) => { _app.ConfirmHeld = false; Words(); };
        SizeChanged += (_, _) => Place();
        app.ConfirmChanged += Refresh;
        app.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(AppState.ConfirmLeft)) Words(); if (e.PropertyName == nameof(AppState.Locks)) Refresh(); };
        app.EscPressed += () => { if (IsVisible && (DateTime.UtcNow - _shown).TotalSeconds > 0.3) _app.AnswerConfirm(false); };
    }

    void Guard(Button b, bool yes) => b.Click += (_, _) =>
    {
        // Only the user's own click counts: never the agent's, and never one already on its way when this appeared.
        if (Win32.GetMessageExtraInfo() == Arbiter.EventTag || (yes && (DateTime.UtcNow - _shown).TotalSeconds < 0.5)) return;
        _app.AnswerConfirm(yes);
    };

    void Words()
    {
        _n.Text = _app.ConfirmLeft.ToString();
        var why = _app.Confirming is { Why.Length: > 0 } c ? c.Why + "\n" : "";
        _sub.Text = why + (_app.ConfirmHeld ? "Paused while you decide" : _app.Confirming is { HandsOnly: true } ? "Needs your click. Skipped if you do not answer." : "Click, or say “do it now” or “no”. Skipped if you do not answer.");
    }

    void Refresh()
    {
        // While the display is locked the phone asks.
        if (_app.Confirming is not { } c || _app.Locks.Display) { _app.ConfirmHeld = false; Hide(); return; }
        _what.Text = c.Summary;
        _shown = DateTime.UtcNow;
        Win32.GetCursorPos(out _rest);
        Words();
        Show();
        Place();
    }

    void Place()
    {
        if (Handle == 0 || !IsVisible) return;
        var d = Displays.UnderPointer();
        MoveTo(d.Work.X + (d.Work.W - ActualWidth * d.Scale) / 2, d.Work.Bottom - (ActualHeight + 10) * d.Scale);
    }
}

/// Puts the pieces together for the agent, from any thread.
public sealed class Overlay : IOverlay
{
    readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    readonly AppState _app;
    public Buddy Buddy { get; }
    public ConfirmPill Confirm { get; }
    public Glow Glow { get; }
    readonly Dictionary<uint, Board> _boards = [];

    public Overlay(AppState app)
    {
        _app = app;
        Buddy = new(app);
        Confirm = new(app);
        Glow = new(app);
        app.SettingsChanged += Affinity;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => _ui.BeginInvoke(Again);
        app.EscPressed += () => { if (_boards.Values.Any(b => b.Count > 0)) ClearDrawings(true); };
        Affinity();
    }

    void Affinity()
    {
        Theme.SeenByModel(_app.S.ModelSeesFreefall);
        Buddy.SeenByModel(_app.S.ModelSeesFreefall);
        Confirm.SeenByModel(_app.S.ModelSeesFreefall);
        Glow.SeenByModel(_app.S.ModelSeesFreefall);
        foreach (var b in _boards.Values) b.SeenByModel(DrawingsSeen);
    }
    bool DrawingsSeen => _app.S.DrawingsVisible && !_app.S.PrivateMode;

    // Freefall's own windows, when they cover what a step needs

    readonly List<Window> _aside = [];
    DispatcherTimer? _back;
    int _quiet;

    public bool StepAside(nint window) => _ui.Invoke(() =>
    {
        // An open list belongs to the window it dropped down from.
        var owner = Win32.GetAncestor(window, 3);
        var all = Application.Current.Windows.Cast<Window>().Where(w => w is not FloatingWindow && w.IsVisible).ToList();
        Window? By(nint h) => all.FirstOrDefault(w => new WindowInteropHelper(w).Handle == h);
        if ((By(window) ?? By(owner)) is not { } w) return false;
        w.Hide();
        // The panel opens with its shortcut again; anything else comes back by itself.
        if (w is not Flyout && !_aside.Contains(w)) _aside.Add(w);
        if (_back is null) { _back = new() { Interval = TimeSpan.FromMilliseconds(400) }; _back.Tick += (_, _) => ComeBack(); }
        _quiet = 0;
        _back.Start();
        return true;
    });

    void ComeBack()
    {
        _quiet = _app.IsBusy ? 0 : _quiet + 1;
        if (_quiet < 3) return;
        _back!.Stop();
        foreach (var w in _aside.Where(w => !w.IsVisible))
        {
            // Without taking the keyboard. Windows cannot do that for a maximized one.
            w.ShowActivated = w.WindowState == WindowState.Maximized;
            w.Show();
            w.ShowActivated = true;
        }
        _aside.Clear();
    }

    // The locks

    Curtain? _curtain;
    LockSign? _sign;
    Locks _shade;
    public string? Shade(Locks now)
    {
        var (title, how) = now.Words();
        if (now.Display && _curtain is null)
        {
            _curtain = Curtain.Draw(title, how, out var problem);
            if (_curtain is null) return problem;
        }
        else if (now.Display) _curtain!.Say(title, how);
        else { _curtain?.Dispose(); _curtain = null; }
        // Nobody should think that the PC hangs.
        if (now is { Input: true, Display: false }) { if (_sign is null) { _sign = new(); _sign.Show(); _sign.Place(); } } else { _sign?.Close(); _sign = null; }
        _shade = now;
        return null;
    }
    /// A display came, went or has another size. The new sheets hang before the old ones go.
    void Again()
    {
        _sign?.Place();
        if (_curtain is not { } old) return;
        var (title, how) = _shade.Words();
        if (Curtain.Draw(title, how, out var problem) is { } next) { _curtain = next; old.Dispose(); Log.Write("display lock: drawn again, the displays changed"); }
        else Log.Write($"display lock: not drawn again: {problem}");
    }

    public void FlyTo(double x, double y) => _ui.BeginInvoke(() => Buddy.FlyTo(x, y));

    public string? Draw(DrawSpec spec, Mapping map, RectD? element) => _ui.Invoke(() =>
    {
        var c = element is { } e ? (X: e.X + e.W / 2, Y: e.Y + e.H / 2) : (X: map.Region.X + map.Region.W / 2, Y: map.Region.Y + map.Region.H / 2);
        var d = Displays.At(c.X, c.Y);
        if (!_boards.TryGetValue(d.Id, out var b))
        {
            _boards[d.Id] = b = new Board(d);
            b.SeenByModel(DrawingsSeen);
            b.Shifted += ids => _app.Drawings("moved", ids);
        }
        if (spec.Shape == DrawShape.Answer) _app.ShowAnswer(spec.Text!);
        var why = b.Add(spec, map, element);
        _curtain?.Raise();
        return why;
    });

    public void Point(double x, double y, string label) => _ui.BeginInvoke(() =>
    {
        Buddy.FlyTo(x, y);
        if (label.Length > 0) Draw(new DrawSpec(DrawShape.Label) { Text = label, Nums = [0, 0] }, new Mapping(new(x + 26, y + 26, 100, 100), 100, 100), null);
    });

    public void ClearDrawings(bool byUser) => _ui.BeginInvoke(() =>
    {
        var any = false;
        foreach (var b in _boards.Values) any |= b.Wipe();
        if (any && byUser) _app.Drawings("cleared");
    });

    public void Copied(byte[] png) => _ui.Invoke(() =>
    {
        var img = new BitmapImage();
        img.BeginInit();
        img.StreamSource = new System.IO.MemoryStream(png);
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.EndInit();
        try { Clipboard.SetImage(img); } catch (COMException) { throw new LineException("another app is using the clipboard"); }
    });
}
