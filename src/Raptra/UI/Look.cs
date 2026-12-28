using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shell;
using Raptra.Agent;
using Raptra.Core;

namespace Raptra.UI;

/// The shape of everything in Raptra: a plate with two opposite corners cut off.
public sealed class Cut : Decorator
{
    static DependencyProperty P<T>(string name, T first, bool measures = false) => DependencyProperty.Register(name, typeof(T), typeof(Cut),
        new FrameworkPropertyMetadata(first, FrameworkPropertyMetadataOptions.AffectsRender | (measures ? FrameworkPropertyMetadataOptions.AffectsMeasure : 0)));
    public static readonly DependencyProperty BackgroundProperty = P<Brush?>(nameof(Background), null), BorderBrushProperty = P<Brush?>(nameof(BorderBrush), null), LineProperty = P(nameof(Line), 1.0), CornerProperty = P(nameof(Corner), 12.0), PaddingProperty = P(nameof(Padding), new Thickness(), true);
    public static readonly DependencyProperty SparkProperty = P<Brush?>(nameof(Spark), null);
    /// A strong line along the cut at the top right.
    public Brush? Spark { get => (Brush?)GetValue(SparkProperty); set => SetValue(SparkProperty, value); }
    public Brush? Background { get => (Brush?)GetValue(BackgroundProperty); set => SetValue(BackgroundProperty, value); }
    public Brush? BorderBrush { get => (Brush?)GetValue(BorderBrushProperty); set => SetValue(BorderBrushProperty, value); }
    /// How thick the line around it is.
    public double Line { get => (double)GetValue(LineProperty); set => SetValue(LineProperty, value); }
    public double Corner { get => (double)GetValue(CornerProperty); set => SetValue(CornerProperty, value); }
    public Thickness Padding { get => (Thickness)GetValue(PaddingProperty); set => SetValue(PaddingProperty, value); }

    protected override Size MeasureOverride(Size s)
    {
        var p = Padding;
        double w = p.Left + p.Right, h = p.Top + p.Bottom;
        if (Child is null) return new(w, h);
        Child.Measure(new(Math.Max(0, s.Width - w), Math.Max(0, s.Height - h)));
        return new(Child.DesiredSize.Width + w, Child.DesiredSize.Height + h);
    }
    protected override Size ArrangeOverride(Size s)
    {
        var p = Padding;
        Child?.Arrange(new(p.Left, p.Top, Math.Max(0, s.Width - p.Left - p.Right), Math.Max(0, s.Height - p.Top - p.Bottom)));
        return s;
    }
    protected override void OnRender(DrawingContext d)
    {
        var line = BorderBrush is null ? 0 : Line;
        var r = new Rect(line / 2, line / 2, Math.Max(0, ActualWidth - line), Math.Max(0, ActualHeight - line));
        if (r.Width <= 0 || r.Height <= 0) return;
        d.DrawGeometry(Background, line > 0 ? new Pen(BorderBrush, line) { LineJoin = PenLineJoin.Miter } : null, Shape(r, Corner));
        if (Spark is null) return;
        var c = Math.Min(Corner, Math.Min(r.Width, r.Height) / 2);
        d.DrawLine(new Pen(Spark, 3), new(r.Right - c - 1, r.Top + 0.5), new(r.Right - 0.5, r.Top + c + 1));
    }

    public static Geometry Shape(Rect r, double corner)
    {
        var c = Math.Min(corner, Math.Min(r.Width, r.Height) / 2);
        var g = new StreamGeometry();
        using (var x = g.Open())
        {
            x.BeginFigure(r.TopLeft, true, true);
            x.PolyLineTo([new(r.Right - c, r.Top), new(r.Right, r.Top + c), r.BottomRight, new(r.Left + c, r.Bottom), new(r.Left, r.Bottom - c)], true, false);
        }
        g.Freeze();
        return g;
    }
}

/// The raptor. Its eyes have the colour of what it does, and a small sign says the same for those who do not see colours.
/// The beak is the tip: it points at what Raptra works on.
public sealed class RaptorMark : FrameworkElement
{
    public Status State;
    /// Not at work, but not alone either: Live is on.
    public double Level, Phase, Shake;
    /// 0: upright. Turned around the beak, in degrees.
    public double Turn;
    public Vector Trail;
    /// Dark around it, so that it can be seen on any background.
    public bool Outlined { get; set; }
    /// Follows the theme: a dark bird on a light window.
    public bool Themed { get; set; }
    public bool Badge { get; set; } = true;

    static Geometry G(string s) { var g = Geometry.Parse(s); g.Freeze(); return g; }
    public static readonly Geometry Wing = G("M0 15 L30 22 L45 35 L50 32.5 L55 35 L70 22 L100 15 L88 36 L70 42 L54.5 50.5 L59 62 L56 80 L50 98 L44 80 L41 62 L45.5 50.5 L30 42 L12 36 Z"),
        Eyes = G("M14.5 40 L30 46 L41.5 52 L38 58.5 L25.5 56 Z M85.5 40 L70 46 L58.5 52 L62 58.5 L74.5 56 Z"),
        Cheeks = G("M17 49.5 L25 60 L37.5 63 L40 79 L27 68 Z M83 49.5 L75 60 L62.5 63 L60 79 L73 68 Z"),
        Shade = G("M50 32.5 L55 35 L70 22 L100 15 L88 36 L70 42 L54.5 50.5 L59 62 L56 80 L50 98 Z M83 49.5 L75 60 L62.5 63 L60 79 L73 68 Z"),
        /// For very small pictures.
        SmallWing = G("M0 12 L31 20 L45 34 L50 31 L55 34 L69 20 L100 12 L87 36 L70 42 L56 51 L61 66 L50 99 L39 66 L44 51 L30 42 L13 36 Z"), SmallEyes = G("M12 42 L30 48 L41 55 L36 68 L22 62 Z M88 42 L70 48 L59 55 L64 68 L78 62 Z"),
        Whole = G("M0 15 L30 22 L45 35 L50 32.5 L55 35 L70 22 L100 15 L88 36 L83 49 L73 68 L60 79 L56 80 L50 98 L44 80 L40 79 L27 68 L17 49 L12 36 Z");
    public static Color C(string s) => (Color)ColorConverter.ConvertFromString(s);
    static Brush B(string s, byte a = 255) { var c = C(s); var b = new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B)); b.Freeze(); return b; }
    static readonly Brush Bone = B("#F2F5EC"), BoneShade = B("#B9C0B2"), Dark = B("#0A0C0F"), DarkShade = B("#2C333A");
    static readonly Pen Around = Line(Dark, 9);
    static Pen Line(Brush b, double w) { var p = new Pen(b, w) { LineJoin = PenLineJoin.Miter }; p.Freeze(); return p; }

    /// The colour of its eyes.
    public static Color Eye(Status s) => C(s switch
    {
        Status.Listening => "#4FD8FF", Status.Thinking => "#A98BFF", Status.Waiting or Status.Paused => "#FFC233", Status.Error => "#FF4D5E", Status.Done => "#3EF0A0", _ => "#C8FF2E",
    });

    protected override void OnRender(DrawingContext d)
    {
        var k = ActualWidth / 100;
        if (k <= 0) return;
        var eye = Eye(State);
        d.PushTransform(new ScaleTransform(k, k));
        if (Trail.Length > 4)
        {
            var t = Trail / k;
            if (t.Length > 150) { t.Normalize(); t *= 150; }
            for (var i = 4; i >= 1; i--)
            {
                d.PushTransform(new TranslateTransform(-t.X * i / 4, -t.Y * i / 4));
                d.PushTransform(new RotateTransform(Turn, 50, 98));
                d.DrawGeometry(new SolidColorBrush(Color.FromArgb((byte)(96 - i * 20), eye.R, eye.G, eye.B)), null, Wing);
                d.Pop();
                d.Pop();
            }
        }
        if (Shake != 0) d.PushTransform(new TranslateTransform(Shake / k, 0));
        d.PushTransform(new RotateTransform(Turn, 50, 98));
        if (State == Status.Listening) // sound comes in: two chevrons that open with the voice
            for (var i = 0; i < 2; i++)
            {
                var o = 16 + i * 15 + Level * (14 + i * 16);
                var g = new StreamGeometry();
                using (var x = g.Open()) { x.BeginFigure(new(-6 - o * 0.6, 28 - o * 0.5), false, false); x.PolyLineTo([new(50, 112 + o)], true, false); x.LineTo(new(106 + o * 0.6, 28 - o * 0.5), true, false); }
                d.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)(190 - i * 90), eye.R, eye.G, eye.B)), 5), g);
            }
        var light = Themed && !Theme.Dark;
        if (Outlined) d.DrawGeometry(Dark, Around, Whole);
        var (head, shade) = light ? (Dark, DarkShade) : (Bone, BoneShade);
        d.DrawGeometry(head, null, Wing);
        d.DrawGeometry(head, null, Cheeks);
        d.DrawGeometry(shade, null, Shade);
        // The eyes glow, stronger while it works.
        var strong = State == Status.Working ? 0.55 + 0.35 * Math.Sin(Phase * 7) : State == Status.Idle ? 0.22 : 0.42;
        for (var i = 3; i >= 1; i--) d.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)(strong * 90), eye.R, eye.G, eye.B)), i * 5) { LineJoin = PenLineJoin.Round }, Eyes);
        d.DrawGeometry(light && State == Status.Idle ? B("#7DB300") : new SolidColorBrush(eye), null, Eyes);
        if (State == Status.Thinking)
        {
            var x = -0.3 + Phase % 1.1 / 1.1 * 1.6;
            d.DrawGeometry(new LinearGradientBrush([new(Colors.Transparent, x - 0.2), new(Colors.White, x), new(Colors.Transparent, x + 0.2)], new Point(0, 0.5), new Point(1, 0.5)), null, Eyes);
        }
        d.Pop();
        if (Shake != 0) d.Pop();
        var sign = !Badge ? null : State switch { Status.Waiting => "M43 30 V27 L52 21 H61 L68 28 V38 L56 47 V56 M56 66 V74", Status.Paused => "M46 24 V72 M66 24 V72", Status.Error => "M56 20 V54 M56 66 V74", Status.Done => "M38 48 L52 64 L76 30", _ => null };
        if (sign is not null && Turn == 0)
        {
            d.PushTransform(new TranslateTransform(62, 52));
            d.PushTransform(new ScaleTransform(0.46, 0.46));
            d.DrawGeometry(new SolidColorBrush(eye), Line(Dark, 8), Cut.Shape(new(6, 0, 100, 96), 26));
            d.DrawGeometry(null, new Pen(Dark, 13) { LineJoin = PenLineJoin.Miter }, G(sign));
            d.Pop();
            d.Pop();
        }
        d.Pop();
    }
}

/// The name, drawn as the logo has it.
public sealed class Wordmark : FrameworkElement
{
    static readonly Geometry Letters = Draw();
    static Geometry Draw()
    {
        const string r = "M0 0 H60 L78 18 V44 L64 58.5 L80 100 H55.5 L41.5 64 H31 L22 73 V100 H0 Z M22 20 V44 H50 L56 38 V26 L50 20 Z", a = "M32 0 H56 L88 100 H64.5 L44 33 L23.5 100 H0 Z",
            p = "M0 0 H60 L78 18 V46 L60 64 H31 L22 73 V100 H0 Z M22 20 V44 H50 L56 38 V26 L50 20 Z", t = "M0 0 H82 L75 20 H52 V91 L41 100 L30 91 V20 H7 Z";
        var g = new GeometryGroup();
        foreach (var (x, d) in ((double, string)[])[(0, r), (85, a), (184, p), (269, t), (360, r), (445, a)]) g.Children.Add(new PathGeometry(PathGeometry.CreateFromGeometry(Geometry.Parse(d)).Figures, FillRule.EvenOdd, new TranslateTransform(x, 0)));
        g.Freeze();
        return g;
    }
    protected override Size MeasureOverride(Size s) => new(533 * Height / 100, Height);
    protected override void OnRender(DrawingContext d) { d.PushTransform(new ScaleTransform(ActualHeight / 100, ActualHeight / 100)); d.DrawGeometry(Theme.Brush("Ink"), null, Letters); d.Pop(); }
    public Wordmark() => Theme.Changed += InvalidateVisual;
}

/// Small helpers for building screens in code.
static class Ui
{
    public static Style Style(string key) => (Style)Application.Current.Resources[key];
    public static TextBlock Text(string text, string style = "Body", Thickness margin = default) => new() { Text = text, Style = Style(style), Margin = margin };
    /// The name of a part: small, in capitals. Read aloud it is a normal word.
    public static TextBlock Part(string text, Thickness margin = default) { var t = Text(text.ToUpperInvariant(), "Part", margin); AutomationProperties.SetName(t, text); return t; }
    public static Button Button(string text, Action click, string style = "ButtonBase", Thickness margin = default)
    {
        var b = new Button { Content = text, Style = Style(style), Margin = margin };
        b.Click += (_, _) => click();
        return b;
    }
    public static StackPanel Row(params UIElement[] c) { var p = new StackPanel { Orientation = Orientation.Horizontal }; foreach (var x in c) p.Children.Add(x); return p; }
    public static StackPanel Column(params UIElement[] c) { var p = new StackPanel(); foreach (var x in c) p.Children.Add(x); return p; }
    public static Cut Card(UIElement child, Thickness margin = default) => new() { Style = Style("Card"), Child = child, Margin = margin };
    public static Cut Keycap(string keys, Thickness margin = default) { var t = Text(keys, "Strong"); t.FontSize = 12.5; return new Cut { Style = Style("Keycap"), Child = t, Margin = margin }; }
    public static RaptorMark Raptor(double size, Status state = Status.Idle) { var m = new RaptorMark { Width = size, Height = size, Themed = true, State = state }; Theme.Changed += m.InvalidateVisual; return m; }
    public static string Ago(DateTime t)
    {
        var s = DateTime.UtcNow - t;
        return s.TotalMinutes < 1 ? "just now" : s.TotalMinutes < 60 ? $"{(int)s.TotalMinutes} min ago" : s.TotalHours < 24 ? $"{(int)s.TotalHours} h ago" : t.ToLocalTime().ToString("d MMM");
    }
}

/// A window of Raptra's own: no title bar of Windows, but a head with the raptor, what the window is, and three buttons.
/// It can still be moved, snapped and closed like any other.
public class Hull : Window
{
    readonly Grid _all = new();
    readonly ContentPresenter _body = new();
    protected readonly DockPanel Head = new() { Height = 50, LastChildFill = true };

    protected Hull(string title, string name, double width, double height, bool fixedSize = false)
    {
        (Title, Width, Height) = (title, width, height);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = fixedSize ? ResizeMode.CanMinimize : ResizeMode.CanResize;
        FontFamily = (FontFamily)Application.Current.Resources["Ui"];
        UseLayoutRounding = true;
        SetResourceReference(BackgroundProperty, "Surface");
        SetResourceReference(ForegroundProperty, "Ink");
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 48, CornerRadius = new(0), GlassFrameThickness = new(0, 0, 0, 1), ResizeBorderThickness = new(fixedSize ? 0 : 6), UseAeroCaptionButtons = false });
        Button Own(string glyph, string what, Action click)
        {
            var b = Ui.Button(glyph, click, "IconButton", new(0, 0, 4, 0));
            (b.FontSize, b.ToolTip, b.VerticalAlignment) = (10, what, VerticalAlignment.Center);
            AutomationProperties.SetName(b, what);
            WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            return b;
        }
        var close = Own("\uE8BB", "Close", Close);
        var size = Own("\uE922", "Maximize", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
        var buttons = Ui.Row(Own("\uE921", "Minimize", () => WindowState = WindowState.Minimized));
        if (!fixedSize) buttons.Children.Add(size);
        buttons.Children.Add(close);
        buttons.Margin = new(0, 0, 6, 0);
        DockPanel.SetDock(buttons, Dock.Right);
        var mark = Ui.Raptor(24);
        mark.Margin = new(18, 0, 10, 0);
        var part = Ui.Part(name, new(14, 1, 0, 0));
        part.VerticalAlignment = VerticalAlignment.Center;
        var bar = new Border { Width = 1, Height = 16, Margin = new(14, 0, 0, 0) };
        bar.SetResourceReference(Border.BackgroundProperty, "Edge");
        Head.Children.Add(buttons);
        Head.Children.Add(Ui.Row(mark, new Wordmark { Height = 12, VerticalAlignment = VerticalAlignment.Center }, bar, part));
        var line = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Bottom };
        line.SetResourceReference(Border.BackgroundProperty, "Edge");
        _all.RowDefinitions.Add(new() { Height = GridLength.Auto });
        _all.RowDefinitions.Add(new());
        var top = new Grid { Children = { Head, line } };
        _all.Children.Add(top);
        Grid.SetRow(_body, 1);
        _all.Children.Add(_body);
        base.Content = _all;
        SourceInitialized += (_, _) => Theme.Dress(this);
        // A window that fills the screen is a little larger than it.
        StateChanged += (_, _) => { var max = WindowState == WindowState.Maximized; _all.Margin = new(max ? 8 : 0); size.Content = max ? "\uE923" : "\uE922"; AutomationProperties.SetName(size, max ? "Restore" : "Maximize"); };
    }

    protected UIElement Body { set => _body.Content = value; }
}
