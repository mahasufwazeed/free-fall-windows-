using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Freefall.Agent;
using Freefall.Core;
using Freefall.Native;

namespace Freefall.UI;

/// The light along the lower edge: three soft waves in Freefall's own colours. They rise with the voice.
public sealed class Waves : FrameworkElement
{
    public double Phase, Level;
    public Assist State;
    static readonly (double Speed, double Size, double Shift, byte Strong)[] All = [(1.0, 1.0, 0, 0x5C), (1.45, 0.78, 2.1, 0x78), (0.75, 0.52, 4.0, 0xB0)];
    // The colours lie side by side from left to right, so they never mix to grey. Towards the top they fade.
    static readonly Brush[] Fills = [.. All.Select(a =>
    {
        var b = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 0), MappingMode = BrushMappingMode.RelativeToBoundingBox };
        foreach (var (color, at) in new[] { ("#FF6233", 0.0), ("#FF6233", 0.22), ("#FFBB2E", 0.46), ("#FF7A6B", 0.64), ("#2F6FE0", 0.86), ("#2F6FE0", 1.0) }) { var c = (Color)ColorConverter.ConvertFromString(color); b.GradientStops.Add(new(Color.FromArgb(a.Strong, c.R, c.G, c.B), at)); }
        b.Freeze();
        return (Brush)b;
    })];
    public Waves() => OpacityMask = new LinearGradientBrush([new(Color.FromArgb(0x50, 0, 0, 0), 0), new(Colors.Black, 0.8), new(Colors.Black, 1)], new Point(0.5, 0), new Point(0.5, 1));

    protected override void OnRender(DrawingContext d)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 10 || h < 10) return;
        var rise = State switch { Assist.Listening => 0.42 + 0.56 * Level, Assist.Busy => 0.46 + 0.08 * Math.Sin(Phase * 3), Assist.Answering => 0.52 + 0.14 * Math.Sin(Phase * 5), _ => 0 };
        for (var i = 0; i < All.Length; i++)
        {
            var (speed, size, shift, _) = All[i];
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new(0, h), true, true);
                for (var x = 0.0; x <= w; x += 12)
                {
                    var u = x / w;
                    // Highest in the middle, nothing at the sides.
                    var hill = Math.Pow(Math.Sin(Math.PI * u), 1.6);
                    var y = h * rise * size * hill * (0.72 + 0.28 * Math.Sin(u * 7 + Phase * speed * 2 + shift));
                    c.LineTo(new(x, h - y), false, true);
                }
                c.LineTo(new(w, h), false, false);
            }
            g.Freeze();
            d.DrawGeometry(Fills[i], null, g);
        }
    }
}

/// What a conversation without keys looks like: the light, and above it a card with the words. Nothing on it takes a click,
/// and it is left out of every picture that is taken.
public sealed class Glow : FloatingWindow
{
    const double W = 720, H = 300;
    readonly AppState _app;
    readonly Waves _waves = new() { Height = 130, VerticalAlignment = VerticalAlignment.Bottom };
    readonly DropMark _drop = new() { Width = 28, Height = 28, Margin = new(8, 2, 26, 0), VerticalAlignment = VerticalAlignment.Top };
    readonly TextBlock _heard = new() { FontSize = 14, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 42 };
    readonly TextBlock _answer = new() { FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 134, LineHeight = 22 };
    readonly TextBlock _hint = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap };
    readonly Border _card;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    double _last, _level, _shown;
    bool _running, _going;

    public Glow(AppState app) : base(true)
    {
        _app = app;
        (Width, Height, Opacity) = (W, H, 0);
        Title = "Freefall listens";
        IsHitTestVisible = false;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _heard, _answer, _hint } };
        _card = new Border
        {
            CornerRadius = new(20), BorderThickness = new(1), Padding = new(18, 15, 24, 16), Margin = new(24, 24, 24, 74), MinWidth = 260, MaxWidth = 560,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Child = new DockPanel { Children = { _drop, words } },
            Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 4, Opacity = 0.35, Direction = 270 },
        };
        _card.SetResourceReference(Border.BackgroundProperty, "Surface");
        _card.SetResourceReference(Border.BorderBrushProperty, "Edge");
        _heard.SetResourceReference(TextBlock.ForegroundProperty, "Ink2");
        _answer.SetResourceReference(TextBlock.ForegroundProperty, "Ink");
        _hint.SetResourceReference(TextBlock.ForegroundProperty, "Ink3");
        AutomationProperties.SetLiveSetting(_answer, AutomationLiveSetting.Polite);
        Content = new Grid { Children = { _waves, _card } };
        app.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(AppState.Assist) or nameof(AppState.HeardNow) or nameof(AppState.AnswerNow) or nameof(AppState.Confirming) or nameof(AppState.Locks) or nameof(AppState.Status) or nameof(AppState.Pill) or nameof(AppState.Ringing)) Refresh();
        };
    }

    /// The question has a window of its own in the same place. Behind the display lock there is nothing to read.
    bool Wanted => _app.S.Onboarded && _app.Assist != Assist.Off && _app.Confirming is null && !_app.Locks.Display;

    void Refresh()
    {
        if (!Wanted) { _going = true; return; }
        _going = false;
        var state = _app.Assist;
        _drop.State = state switch { Assist.Listening => Status.Listening, Assist.Busy => Status.Thinking, _ => _app.Status == Status.Error ? Status.Error : _app.Ringing is not null ? Status.Waiting : Status.Done };
        _heard.Text = _app.HeardNow.Length > 0 ? $"“{_app.HeardNow}”" : "";
        _answer.Text = state == Assist.Listening && _app.HeardNow.Length > 0 ? "" : state == Assist.Busy ? _app.StatusText : _app.AnswerNow;
        _hint.Text = _app.Ringing is not null ? "Say “stop” or “snooze”, or press Esc" : state != Assist.Listening || _app.HeardNow.Length > 0 ? "" : _app.AnswerNow.Length > 0 ? "I am still listening" : "I am listening";
        foreach (var t in new[] { _heard, _answer, _hint }) t.Visibility = t.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _answer.Margin = new(0, _heard.Text.Length > 0 ? 3 : 0, 0, 0);
        _hint.Margin = new(0, _answer.Text.Length > 0 ? 5 : 0, 0, 0);
        _hint.FontSize = _answer.Text.Length > 0 || _heard.Text.Length > 0 ? 12 : 15;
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
        (_waves.Phase, _waves.Level, _waves.State) = (still ? 1 : now, _level, _app.Assist == Assist.Off ? _waves.State : _app.Assist);
        _waves.InvalidateVisual();
        (_drop.Phase, _drop.Level) = (now, _level);
        _drop.InvalidateVisual();
        if (_going && _shown <= 0) { _running = false; CompositionTarget.Rendering -= Frame; Hide(); }
    }
}
