using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Raptra.Agent;
using Raptra.Core;

namespace Raptra.UI;

/// The raptor. Its eyes have the colour of what it does, and a small sign says the same for those who do not see colours.
/// The beak is the tip: it points at what Raptra works on.
public sealed class RaptorMark : Drawn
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
            if (t.Length > 150) t *= 150 / t.Length;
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
        var light = Themed && !Skin.Dark;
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
            d.DrawGeometry(Feel.Blend(new(0, 0.5), new(1, 0.5), (Colors.Transparent, x - 0.2), (Colors.White, x), (Colors.Transparent, x + 0.2)), null, Eyes);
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

/// The pack at work: a diamond for every file, dark while it waits, bright while a helper reads it, full when it is read.
/// More than fit: one stands for several, and shows the one that is furthest behind.
public sealed class PackField : Drawn
{
    const double Side = 11, Gap = 3;
    const int MostRows = 5;
    List<string> _states = [];
    public void Show(IEnumerable<PackRow> rows) { _states = [.. rows.Select(r => r.State)]; InvalidateMeasure(); InvalidateVisual(); }
    static int Columns(double width) => Math.Max(1, (int)((width + Gap) / (Side + Gap)));
    /// So many diamonds for so many files.
    public static int Tiles(int files, int columns) => Math.Min(files, columns * MostRows);
    /// What a diamond shows that stands for the files from `from` to `to`.
    public static string Of(IReadOnlyList<string> states, int from, int to)
    {
        var some = states.Skip(from).Take(to - from).ToList();
        return some.Contains("out") ? "out" : some.Contains("wait") ? some.Exists(s => s != "wait") ? "out" : "wait" : some.Contains("failed") ? "failed" : some.Contains("done") ? "done" : "other";
    }
    protected override Size MeasureOverride(Size s)
    {
        var width = double.IsInfinity(s.Width) ? 300 : s.Width;
        var c = Columns(width);
        var rows = (Tiles(_states.Count, c) + c - 1) / c;
        return new(width, rows == 0 ? 0 : rows * (Side + Gap) - Gap);
    }
    protected override void OnRender(DrawingContext d)
    {
        var c = Columns(ActualWidth);
        var n = Tiles(_states.Count, c);
        for (var i = 0; i < n; i++)
        {
            var state = Of(_states, (int)((long)i * _states.Count / n), (int)((long)(i + 1) * _states.Count / n));
            double x = i % c * (Side + Gap) + Side / 2, y = i / c * (Side + Gap) + Side / 2, h = Side / 2 - 0.5;
            var g = new StreamGeometry();
            using (var o = g.Open()) { o.BeginFigure(new(x, y - h), true, true); o.PolyLineTo([new(x + h, y), new(x, y + h), new(x - h, y)], true, false); }
            var (fill, line) = state switch { "done" => ("Good", "Good"), "out" => ("", "Pulse"), "failed" => ("Bad", "Bad"), "other" => ("Ink3", "Ink3"), _ => ("", "Ink3") };
            d.DrawGeometry(fill.Length > 0 ? Skin.Brush(fill) : null, new Pen(Skin.Brush(line), state == "out" ? 2 : 1), g);
        }
    }
}

/// The name, drawn as the logo has it.
public sealed class Wordmark : Drawn
{
    static readonly Geometry Letters = Draw();
    static Geometry Draw()
    {
        const string r = "M0 0 H60 L78 18 V44 L64 58.5 L80 100 H55.5 L41.5 64 H31 L22 73 V100 H0 Z M22 20 V44 H50 L56 38 V26 L50 20 Z", a = "M32 0 H56 L88 100 H64.5 L44 33 L23.5 100 H0 Z",
            p = "M0 0 H60 L78 18 V46 L60 64 H31 L22 73 V100 H0 Z M22 20 V44 H50 L56 38 V26 L50 20 Z", t = "M0 0 H82 L75 20 H52 V91 L41 100 L30 91 V20 H7 Z";
        var g = new GeometryGroup();
        foreach (var (x, d) in ((double, string)[])[(0, r), (85, a), (184, p), (269, t), (360, r), (445, a)]) g.Children.Add(Feel.Moved(d, x));
        g.Freeze();
        return g;
    }
    protected override Size MeasureOverride(Size s) => new(533 * Height / 100, Height);
    protected override void OnRender(DrawingContext d) { d.PushTransform(new ScaleTransform(ActualHeight / 100, ActualHeight / 100)); d.DrawGeometry(Skin.Brush("Ink"), null, Letters); d.Pop(); }
    public Wordmark() => Skin.Changed += InvalidateVisual;
}

/// Small helpers for building screens in code.
static class Ui
{
    public static Style Style(string key) => (Style)Application.Current.Resources[key]!;
    /// The font with the small signs.
    public static FontFamily Signs => (FontFamily)Application.Current.Resources["Icons"]!;
    public static TextBlock Text(string text, string style = "Body", Thickness margin = default) => new() { Text = Host.Here(text), Style = Style(style), Margin = margin };
    /// The name of a part: small, in capitals. Read aloud it is a normal word.
    public static TextBlock Part(string text, Thickness margin = default) { var t = Text(text.ToUpperInvariant(), "Part", margin); AutomationProperties.SetName(t, Host.Here(text)); return t; }
    public static Button Button(string text, Action click, string style = "ButtonBase", Thickness margin = default)
    {
        var b = new Button { Content = Host.Here(text), Style = Style(style), Margin = margin };
        b.Click += (_, _) => click();
        return b;
    }
    public static StackPanel Row(params UIElement[] c) { var p = new StackPanel { Orientation = Orientation.Horizontal }; foreach (var x in c) p.Children.Add(x); return p; }
    public static StackPanel Column(params UIElement[] c) { var p = new StackPanel(); foreach (var x in c) p.Children.Add(x); return p; }
    public static Cut Card(UIElement child, Thickness margin = default) => new() { Style = Style("Card"), Child = child, Margin = margin };
    public static Cut Keycap(string keys, Thickness margin = default) { var t = Text(keys, "Strong"); t.FontSize = 12.5; return new Cut { Style = Style("Keycap"), Child = t, Margin = margin }; }
    public static RaptorMark Raptor(double size, Status state = Status.Idle) { var m = new RaptorMark { Width = size, Height = size, Themed = true, State = state }; Skin.Changed += m.InvalidateVisual; return m; }
    public static string Ago(DateTime t)
    {
        var s = DateTime.UtcNow - t;
        return s.TotalMinutes < 1 ? "just now" : s.TotalMinutes < 60 ? $"{(int)s.TotalMinutes} min ago" : s.TotalHours < 24 ? $"{(int)s.TotalHours} h ago" : t.ToLocalTime().ToString("d MMM");
    }
}
