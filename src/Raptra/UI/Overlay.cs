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
using Raptra.Agent;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.UI;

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
    /// Off: left out of every screenshot and recording, Raptra's own included.
    public void SeenByModel(bool on) { _seen = on; if (Handle != 0) Win32.SetWindowDisplayAffinity(Handle, on ? 0u : 0x11u); }
    protected void MoveTo(double x, double y) => Win32.SetWindowPos(Handle, -1, (int)Math.Round(x), (int)Math.Round(y), 0, 0, 0x0001 | 0x0010 | 0x0200);
    protected double Scale => Handle == 0 ? 1 : Win32.GetDpiForWindow(Handle) / 96.0;
}

/// The companion: the raptor hovers by the pointer, dives at what it acts on, and a tag beside it says what it does.
/// The tip of its beak is the point it means.
public sealed class Companion : FloatingWindow
{
    const double TipX = 450, TipY = 96, W = 900, H = 160, Size = 34, RestX = 37, RestY = 54;
    readonly AppState _app;
    readonly RaptorMark _bird = new() { Width = Size, Height = Size, Outlined = true };
    readonly Cut _tag = new() { Corner = 9, Padding = new(15, 7, 17, 8), MinHeight = 32 };
    readonly TextBlock _text = new() { FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 380, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly Rectangle _bar = new() { Width = 3, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(-15, -7, 0, 1) };
    readonly DispatcherTimer _poll;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    Point _at, _from, _to;
    Vector _v;
    double _last, _flyStart = -1, _flyTime, _holdUntil, _shakeStart = -1;
    bool _running;
    POINT _seen;

    public Companion(AppState app) : base(true)
    {
        _app = app;
        (Width, Height) = (W, H);
        Title = "Raptra companion";
        _tag.Child = new Grid { Children = { _bar, _text } };
        _tag.SetResourceReference(Cut.BackgroundProperty, "Surface");
        _tag.SetResourceReference(Cut.BorderBrushProperty, "Edge");
        _text.SetResourceReference(TextBlock.ForegroundProperty, "Ink");
        Canvas.SetLeft(_bird, TipX - Size / 2);
        Canvas.SetTop(_bird, TipY - Size * 0.98);
        Content = new Canvas { Children = { _bird, _tag } };
        IsHitTestVisible = false;
        _poll = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _poll.Tick += (_, _) => Poll();
        app.PropertyChanged += (_, e) => { if (e.PropertyName is nameof(AppState.Status) or nameof(AppState.Pill) or nameof(AppState.LiveOn) or nameof(AppState.Confirming) or nameof(AppState.Locks) or nameof(AppState.Assist)) Refresh(); if (e.PropertyName == nameof(AppState.Level)) _bird.Level = app.Level; };
        app.SettingsChanged += Refresh;
    }

    public void Begin() { Win32.GetCursorPos(out var p); _at = Rest(p); Refresh(); _poll.Start(); }

    /// Below the pointer and to its right: it never covers what the pointer is on.
    Point Rest(POINT p)
    {
        if (_app.S.FollowCursor || _app.IsBusy || _app.Talking) return new(p.X + RestX * Scale, p.Y + RestY * Scale);
        var d = Displays.At(p.X, p.Y);
        return new(d.Work.Right - 44 * Scale, d.Work.Bottom - 24 * Scale);
    }

    // It lies above everything, so it would tell what the display lock hides.
    bool Wanted => _app.S.Onboarded && !_app.Locks.Display && (_app.S.ShowCompanion || _app.ShowPill) && !(_app.Status == Status.Idle && FullScreenApp);

    void Refresh()
    {
        if (!Wanted) { if (IsVisible) { Hide(); Stop(); } return; }
        if (!IsVisible) { Show(); Move(); }
        if (_app.Status == Status.Error && _bird.State != Status.Error) _shakeStart = _clock.Elapsed.TotalSeconds;
        Look(_app.Status, _app.Pill ?? _app.StatusText);
        // The question itself is in its own window, with buttons.
        _tag.Visibility = _app.ShowPill && _app.Confirming is null && _app.Assist == Assist.Off ? Visibility.Visible : Visibility.Collapsed;
        PlaceTag();
        Go();
    }
    internal void Look(Status s, string says)
    {
        _bird.State = s;
        _bird.InvalidateVisual();
        _bar.Fill = _tag.Spark = new SolidColorBrush(Theme.Dark ? RaptorMark.Eye(s) : Theme.Color(StatusLook.BrushOf(s, _app.Link)));
        _text.Text = says;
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

    /// Rises, dives at a point on the screen and stays there a moment.
    public void FlyTo(double x, double y)
    {
        if (!_app.S.ShowCompanion) return;
        var now = _clock.Elapsed.TotalSeconds;
        var to = new Point(x, y);
        if (_flyStart >= 0 && (_to - to).Length < 2) return;
        if (_flyStart < 0 && (_at - to).Length < 6) { _holdUntil = now + 0.9; Go(); return; }
        (_from, _to, _flyStart) = (_at, to, now);
        var speed = _app.S.CompanionSpeed switch { CompanionSpeed.Slow => 0.65, CompanionSpeed.Fast => 1.7, _ => 1.0 };
        _flyTime = SystemParameters.ClientAreaAnimation ? Math.Clamp((to - _at).Length / 1500, 0.24, 0.66) / speed : 0.01;
        _holdUntil = now + _flyTime + 0.9;
        Go();
    }

    /// Where it is after `t` (0 to 1) of the way. It climbs slowly and falls fast, so it always arrives from above.
    public static Point Dive(Point from, Point to, double t, double scale)
    {
        var over = Math.Min(from.Y, to.Y) - Math.Min(0.28 * (to - from).Length, 130 * scale);
        var top = new Point(from.X + (to.X - from.X) * 0.72, over);
        var k = t * t * (1.9 - 0.9 * t); // slow at first, fastest at the end
        return new((1 - k) * (1 - k) * from.X + 2 * k * (1 - k) * top.X + k * k * to.X, (1 - k) * (1 - k) * from.Y + 2 * k * (1 - k) * top.Y + k * k * to.Y);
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
            _at = Dive(_from, _to, t, Scale);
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
        _bird.Phase = now;
        var speedNow = (_at - before) / dt / Scale;
        _bird.Trail = speedNow.Length > 260 ? speedNow * 0.05 : default;
        // It leans into the flight, and stands straight where it lands.
        var lean = _flyStart >= 0 ? Math.Clamp(-speedNow.X * 0.03, -48, 48) : 0;
        _bird.Turn = Math.Abs(lean - _bird.Turn) < 1 ? lean : _bird.Turn + (lean - _bird.Turn) * 0.35;
        var sh = now - _shakeStart;
        _bird.Shake = _shakeStart >= 0 && sh < 0.4 && SystemParameters.ClientAreaAnimation ? Math.Sin(sh * 48) * 4 * (1 - sh / 0.4) : 0;
        _bird.InvalidateVisual();
        if (_at != before) Move();
        if (!Moving && _at == before && sh > 0.4 && _bird.Turn == 0) Stop();
    }

    void Move() { MoveTo(_at.X - TipX * Scale, _at.Y - TipY * Scale); PlaceTag(); }

    /// Beside its head, on the side where there is room.
    void PlaceTag()
    {
        if (_tag.Visibility != Visibility.Visible) return;
        _tag.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var d = Displays.At(_at.X, _at.Y);
        double w = _tag.DesiredSize.Width, h = _tag.DesiredSize.Height;
        var room = (d.Work.Right - _at.X) / Scale - Size / 2 - 20;
        Canvas.SetLeft(_tag, room >= w ? TipX + Size / 2 + 9 : TipX - Size / 2 - 9 - w);
        Canvas.SetTop(_tag, TipY - Size / 2 - h / 2 - 1);
    }
}

/// The gate: before something that matters, at the top of the screen, with the time that is left. No answer means no.
public sealed class Gate : FloatingWindow
{
    const double Wide = 640;
    readonly AppState _app;
    readonly TextBlock _n = new() { FontSize = 22, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center };
    readonly TextBlock _what = new() { FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _sub = new() { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new(0, 3, 0, 0) };
    readonly RaptorMark _bird = new() { Width = 44, Height = 44, State = Status.Waiting, Badge = false, Themed = true, Margin = new(0, 0, 0, 1) };
    /// Gets shorter as the time runs out.
    readonly Border _left = new() { Height = 4, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom };
    int _of = 8;
    DateTime _shown;
    POINT _rest;

    public Gate(AppState app) : base(false)
    {
        _app = app;
        Title = "Raptra asks";
        SizeToContent = SizeToContent.Height;
        Width = Wide + 44;
        var no = new Button { Content = "Cancel", MinHeight = 40, MinWidth = 88 };
        var yes = new Button { Content = "Do it now", Margin = new(8, 0, 0, 0), MinHeight = 40, MinWidth = 104, Style = (Style)Application.Current.Resources["Primary"] };
        Guard(no, false);
        Guard(yes, true);
        _n.SetResourceReference(TextBlock.ForegroundProperty, "Wait");
        _what.SetResourceReference(TextBlock.ForegroundProperty, "Ink");
        _sub.SetResourceReference(TextBlock.ForegroundProperty, "Ink2");
        _left.SetResourceReference(Border.BackgroundProperty, "Wait");
        var side = new StackPanel { Width = 62, VerticalAlignment = VerticalAlignment.Center, Children = { _bird, _n } };
        var buttons = Ui.Row(no, yes);
        (buttons.VerticalAlignment, buttons.Margin) = (VerticalAlignment.Center, new(20, 0, 0, 0));
        DockPanel.SetDock(side, Dock.Left);
        DockPanel.SetDock(buttons, Dock.Right);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(16, 0, 0, 0), Children = { _what, _sub } };
        Cut Plate() { var c = new Cut { Corner = 22 }; c.SetResourceReference(Cut.BackgroundProperty, "Surface"); return c; }
        var (shadow, plate) = (Plate(), Plate());
        shadow.Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 0, Opacity = 0.5 };
        plate.Line = 1.5;
        plate.SetResourceReference(Cut.BorderBrushProperty, "Wait");
        plate.SetResourceReference(Cut.SparkProperty, "Wait");
        var box = new Grid { Margin = new(22), Children = { shadow, plate, new DockPanel { Margin = new(16, 14, 22, 18), Children = { side, buttons, words } }, _left } };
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
        var why = _app.Confirming is { Why.Length: > 0 } c ? c.Why + "\n" : "";
        Say(_what.Text, why + (_app.ConfirmHeld ? "The clock waits while you decide." : _app.Confirming is { HandsOnly: true } ? "Only a click counts here. No answer means no." : "Click, or say “do it now” or “no”. No answer means no."), _app.ConfirmLeft, Math.Max(_of, _app.ConfirmLeft));
    }
    internal void Say(string what, string sub, int left, int of)
    {
        (_what.Text, _sub.Text, _n.Text, _of) = (what, sub, left.ToString(), Math.Max(1, of));
        // Along the lower edge, from where the corner is cut.
        _left.Margin = new(22, 0, 0, 0);
        _left.Width = Math.Max(0, (Wide - 22) * left / _of);
    }

    void Refresh()
    {
        // While the display is locked the phone asks.
        if (_app.Confirming is not { } c || _app.Locks.Display) { _app.ConfirmHeld = false; Hide(); return; }
        _what.Text = c.Summary;
        _of = _app.ConfirmLeft;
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
        MoveTo(d.Work.X + (d.Work.W - ActualWidth * d.Scale) / 2, d.Work.Y + 4 * d.Scale);
    }
}

/// Puts the pieces together for the agent, from any thread.
public sealed class Overlay : IOverlay
{
    readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    readonly AppState _app;
    public Companion Companion { get; }
    public Gate Confirm { get; }
    public Wings Wings { get; }
    readonly Dictionary<uint, Board> _boards = [];

    public Overlay(AppState app)
    {
        _app = app;
        Companion = new(app);
        Confirm = new(app);
        Wings = new(app);
        app.SettingsChanged += Affinity;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => _ui.BeginInvoke(Again);
        app.EscPressed += () => { if (_boards.Values.Any(b => b.Count > 0)) ClearDrawings(true); };
        Affinity();
    }

    void Affinity()
    {
        Theme.SeenByModel(_app.S.ModelSeesRaptra);
        Companion.SeenByModel(_app.S.ModelSeesRaptra);
        Confirm.SeenByModel(_app.S.ModelSeesRaptra);
        Wings.SeenByModel(_app.S.ModelSeesRaptra);
        foreach (var b in _boards.Values) b.SeenByModel(DrawingsSeen);
    }
    bool DrawingsSeen => _app.S.DrawingsVisible && !_app.S.PrivateMode;

    // Raptra's own windows, when they cover what a step needs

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
        // The deck opens with its shortcut again; anything else comes back by itself.
        if (w is not Deck && !_aside.Contains(w)) _aside.Add(w);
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

    public void FlyTo(double x, double y) => _ui.BeginInvoke(() => Companion.FlyTo(x, y));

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
        Companion.FlyTo(x, y);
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
