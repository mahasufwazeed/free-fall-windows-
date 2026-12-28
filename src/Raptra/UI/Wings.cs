using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Raptra.Agent;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.UI;

/// Two wings of light along the lower edge, feather by feather, left and right of the raptor. They open with the voice, and
/// a beat runs through them from the middle outwards.
public sealed class Feathers : FrameworkElement
{
    public double Phase, Level;
    public Assist State;
    public Color Light = RaptorMark.Eye(Status.Listening);
    const int Count = 15;

    protected override void OnRender(DrawingContext d)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 10 || h < 10) return;
        var volt = RaptorMark.Eye(Status.Idle);
        // On a light window behind it the light alone would hardly be seen.
        var edge = new Pen(new SolidColorBrush(Color.FromArgb(0x46, 0, 0, 0)), 1.2);
        for (var i = 0; i < Count; i++)
        {
            var u = i / (double)(Count - 1);
            // Longest near the head, then shorter and shorter; the beat travels outwards.
            var beat = State switch
            {
                Assist.Listening => 0.24 + Level * 0.78 * (0.7 + 0.3 * Math.Sin(Phase * 11 - i * 0.75)),
                Assist.Busy => 0.24 + 0.36 * Math.Pow(Math.Max(0, Math.Sin(Phase * 4.2 - i * 0.42)), 3),
                Assist.Answering => 0.42 + 0.2 * Math.Sin(Phase * 5 - i * 0.6),
                _ => 0,
            };
            var tall = h * 0.92 * beat * Math.Pow(1 - u, 0.62) * (0.9 + 0.1 * Math.Sin(i * 2.1)) + 3;
            double x = 44 + i * 19.5, lean = 9 + tall * 0.42, wide = 11 - 3.5 * u;
            Color C(double a) { var m = Math.Min(1, u * 1.15); return Color.FromArgb((byte)(255 * a * (1 - 0.72 * u)), (byte)(Light.R + (volt.R - Light.R) * m), (byte)(Light.G + (volt.G - Light.G) * m), (byte)(Light.B + (volt.B - Light.B) * m)); }
            var fill = new LinearGradientBrush(C(0.18), C(0.95), new Point(0, 1), new Point(0, 0));
            foreach (var side in (int[])[-1, 1])
            {
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(new(w / 2 + side * x, h), true, true);
                    c.PolyLineTo([new(w / 2 + side * (x + wide), h), new(w / 2 + side * (x + wide + lean), h - tall), new(w / 2 + side * (x + lean * 0.86), h - tall * 0.8)], false, false);
                }
                g.Freeze();
                d.DrawGeometry(fill, edge, g);
            }
        }
    }
}

/// What a conversation without keys looks like: the raptor at the lower edge spreads its wings, and above it are the words.
/// Nothing on it takes a click, and it is left out of every picture that is taken.
public sealed class Wings : FloatingWindow
{
    const double W = 760, H = 330;
    readonly AppState _app;
    readonly Feathers _wings = new() { Height = 104, VerticalAlignment = VerticalAlignment.Bottom };
    readonly RaptorMark _bird = new() { Width = 62, Height = 62, Outlined = true, Badge = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 10) };
    readonly TextBlock _heard = new() { FontSize = 14, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 42, TextAlignment = TextAlignment.Center };
    readonly TextBlock _answer = new() { FontSize = 18, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 124, LineHeight = 24, TextAlignment = TextAlignment.Center };
    readonly TextBlock _hint = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
    readonly Cut _card = new() { Corner = 18, Padding = new(30, 14, 30, 16), MinWidth = 240, MaxWidth = 600, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(24, 20, 24, 88) };
    readonly Stopwatch _clock = Stopwatch.StartNew();
    double _last, _level, _shown;
    bool _running, _going;

    public Wings(AppState app) : base(true)
    {
        _app = app;
        (Width, Height, Opacity) = (W, H, 0);
        Title = "Raptra listens";
        IsHitTestVisible = false;
        _card.Child = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _heard, _answer, _hint } };
        _card.SetResourceReference(Cut.BackgroundProperty, "Surface");
        _card.SetResourceReference(Cut.BorderBrushProperty, "Edge");
        _heard.SetResourceReference(TextBlock.ForegroundProperty, "Ink2");
        _answer.SetResourceReference(TextBlock.ForegroundProperty, "Ink");
        _hint.SetResourceReference(TextBlock.ForegroundProperty, "Ink3");
        AutomationProperties.SetLiveSetting(_answer, AutomationLiveSetting.Polite);
        Content = new Grid { Children = { _wings, _card, _bird } };
        app.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(AppState.Assist) or nameof(AppState.HeardNow) or nameof(AppState.AnswerNow) or nameof(AppState.Confirming) or nameof(AppState.Locks) or nameof(AppState.Status) or nameof(AppState.Pill) or nameof(AppState.Ringing)) Refresh();
        };
    }

    /// The question has a window of its own. Behind the display lock there is nothing to read.
    bool Wanted => _app.S.Onboarded && _app.Assist != Assist.Off && _app.Confirming is null && !_app.Locks.Display;

    void Refresh()
    {
        if (!Wanted) { _going = true; return; }
        _going = false;
        var state = _app.Assist;
        _bird.State = state switch { Assist.Listening => Status.Listening, Assist.Busy => Status.Thinking, _ => _app.Status == Status.Error ? Status.Error : _app.Ringing is not null ? Status.Waiting : Status.Done };
        _card.Spark = new SolidColorBrush(_wings.Light = RaptorMark.Eye(_bird.State));
        _heard.Text = _app.HeardNow.Length > 0 ? $"“{_app.HeardNow}”" : "";
        _answer.Text = state == Assist.Listening && _app.HeardNow.Length > 0 ? "" : state == Assist.Busy ? _app.StatusText : _app.AnswerNow;
        _hint.Text = _app.Ringing is not null ? "Say “stop” or “snooze”, or press Esc" : state != Assist.Listening || _app.HeardNow.Length > 0 ? "" : _app.AnswerNow.Length > 0 ? "Still listening" : "Listening";
        foreach (var t in new[] { _heard, _answer, _hint }) t.Visibility = t.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _answer.Margin = new(0, _heard.Text.Length > 0 ? 3 : 0, 0, 0);
        _hint.Margin = new(0, _answer.Text.Length > 0 ? 5 : 0, 0, 0);
        _hint.FontSize = _answer.Text.Length > 0 || _heard.Text.Length > 0 ? 12 : 16;
        if (!IsVisible) { Show(); Place(); }
        if (!_running) { _running = true; _last = _clock.Elapsed.TotalSeconds; CompositionTarget.Rendering += Frame; }
    }

    void Place()
    {
        if (Application.Current is App { Bare: true }) { MoveTo(-20000, 0); return; } // a picture for the tests, not for the screen
        var d = Displays.UnderPointer();
        MoveTo(d.Work.X + (d.Work.W - W * d.Scale) / 2, d.Work.Bottom - H * d.Scale);
    }

    void Frame(object? s, EventArgs e)
    {
        var now = _clock.Elapsed.TotalSeconds;
        var dt = now - _last;
        if (dt < 0.03) return; // thirty times a second is smooth enough for light
        _last = now;
        dt = Math.Min(dt, 0.1);
        var still = !SystemParameters.ClientAreaAnimation;
        // In quickly, out a little slower.
        _shown = still ? (_going ? 0 : 1) : Math.Clamp(_shown + dt / (_going ? -0.24 : 0.14), 0, 1);
        Opacity = _shown;
        var to = _app.Assist == Assist.Listening ? Math.Min(1, _app.Level * 1.7) : 0;
        _level += (to - _level) * (to > _level ? 0.5 : 0.18);
        (_wings.Phase, _wings.Level, _wings.State) = (still ? 1 : now, _level, _app.Assist == Assist.Off ? _wings.State : _app.Assist);
        _wings.InvalidateVisual();
        (_bird.Phase, _bird.Level) = (now, _level * 0.4);
        _bird.InvalidateVisual();
        if (_going && _shown <= 0) { _running = false; CompositionTarget.Rendering -= Frame; Hide(); }
    }
}
