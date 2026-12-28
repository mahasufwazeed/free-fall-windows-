using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.UI;

/// The see-through sheet Raptra draws on: boxes, arrows, steps, notes and answers.
/// Clicks go straight through it. Esc clears it.
public sealed class Board : FloatingWindow
{
    sealed class Item
    {
        public required DrawSpec Spec;
        public required Rect Box;               // where it sits, for erasing
        public List<Point> Ink = [];
        public required Color Color;
        public double Born, Grow = 0.35, Life = double.PositiveInfinity;
        public Point Tip;                       // arrow head
    }

    readonly DisplayInfo _d;
    readonly Sheet _sheet;
    readonly List<Item> _items = [];
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly DispatcherTimer _timer;
    (nint Hwnd, RectD Rect)? _under;
    /// The window beneath moved and the drawings went with it.
    public event Action<List<string>>? Shifted;
    public int Count => _items.Count;

    sealed class Sheet(Board b) : FrameworkElement { protected override void OnRender(DrawingContext d) => b.Paint(d); }

    public Board(DisplayInfo d) : base(true)
    {
        _d = d;
        Title = "Raptra drawings";
        IsHitTestVisible = false;
        Content = _sheet = new Sheet(this);
        (Left, Top, Width, Height) = (d.Bounds.X / d.Scale, d.Bounds.Y / d.Scale, d.Bounds.W / d.Scale, d.Bounds.H / d.Scale);
        _timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        _timer.Tick += (_, _) => Tick();
    }

    double Now => _clock.Elapsed.TotalSeconds;
    Point P((double X, double Y) p) => new((p.X - _d.Bounds.X) / _d.Scale, (p.Y - _d.Bounds.Y) / _d.Scale);
    Rect R(RectD r) => new((r.X - _d.Bounds.X) / _d.Scale, (r.Y - _d.Bounds.Y) / _d.Scale, r.W / _d.Scale, r.H / _d.Scale);

    public string? Add(DrawSpec s, Mapping m, RectD? element)
    {
        var n = s.Nums;
        if (s.Shape == DrawShape.Erase)
        {
            if (s.Id is { } id) _items.RemoveAll(i => i.Spec.Id == id);
            else { var area = R(m.RectToScreen(n[0], n[1], n[2], n[3])); _items.RemoveAll(i => i.Box.IntersectsWith(area)); }
            Redraw();
            return null;
        }
        if (s.Id is { } same) _items.RemoveAll(i => i.Spec.Id == same); // the same id replaces
        if (_items.Count >= DrawLimits.MaxOnScreen || (s.Keep && _items.Count(i => i.Spec.Keep) >= DrawLimits.MaxKept)) return "draw_limit";

        var def = s.Shape is DrawShape.Highlight or DrawShape.Marker ? "#FFD23F" : "#C8FF2E";
        var hex = s.Color ?? def;
        // #RRGGBBAA to WPF's #AARRGGBB
        var color = (Color)ColorConverter.ConvertFromString(hex.Length == 9 ? "#" + hex[7..9] + hex[1..7] : hex);
        Rect box;
        List<Point> ink = [];
        var tip = new Point();
        Point At(int i) => P(m.PointToScreen(n[i], n[i + 1]));
        if (element is { } e)
        {
            box = R(e);
            if (s.Shape == DrawShape.Arrow)
            {
                // Comes in from the roomier side.
                var right = box.Right + 130 < Width;
                tip = new(right ? box.Right + 4 : box.Left - 4, box.Top + box.Height / 2);
                ink = [new(tip.X + (right ? 110 : -110), Math.Max(20, tip.Y - 60)), tip];
                box = new Rect(ink[0], tip);
            }
            else if (s.Shape is DrawShape.Label or DrawShape.Card or DrawShape.Answer) box = new Rect(box.Left, box.Bottom + 8, 0, 0);
            else if (s.Shape == DrawShape.Step) box = new Rect(box.Left - 6, box.Top - 6, 0, 0);
        }
        else switch (s.Shape)
        {
            case DrawShape.Box or DrawShape.Highlight or DrawShape.Ellipse: box = R(m.RectToScreen(n[0], n[1], n[2], n[3])); break;
            case DrawShape.Circle: box = R(m.RectToScreen(n[0] - n[2], n[1] - n[2], n[2] * 2, n[2] * 2)); break;
            case DrawShape.Line or DrawShape.Arrow: ink = [At(0), At(2)]; tip = ink[1]; box = new Rect(ink[0], ink[1]); break;
            case DrawShape.Stroke: for (var i = 0; i < n.Length; i += 2) ink.Add(At(i)); box = Around(ink); break;
            case DrawShape.Pen or DrawShape.Marker:
            {
                int x = n[0], y = n[1];
                ink.Add(P(m.PointToScreen(x, y)));
                for (var i = 2; i < n.Length; i += 2) { x += n[i]; y += n[i + 1]; ink.Add(P(m.PointToScreen(x, y))); }
                box = Around(ink);
                break;
            }
            case DrawShape.Answer when n.Length == 0: box = new Rect(Width - 440, Height - 60, 0, 0); break;
            default: box = new Rect(At(0), new Size(0, 0)); break;
        }
        var item = new Item { Spec = s, Box = box, Ink = ink, Color = color, Born = Now, Tip = tip };
        if (s.Shape is DrawShape.Pen or DrawShape.Marker or DrawShape.Stroke)
        {
            var len = ink.Zip(ink.Skip(1)).Sum(p => (p.Second - p.First).Length);
            item.Grow = Math.Clamp(len / (s.Speed ?? 700), 0.15, 8);
        }
        if (!s.Keep && s.Shape != DrawShape.Answer) item.Life = item.Grow + DrawLimits.LifeSeconds + (s.Text?.Length ?? 0) * 0.04;
        _items.Add(item);
        if (!IsVisible) { Show(); Win32.SetWindowPos(Handle, -1, (int)_d.Bounds.X, (int)_d.Bounds.Y, (int)_d.Bounds.W, (int)_d.Bounds.H, 0x0010); }
        _under ??= Beneath();
        Redraw();
        return null;
    }

    static Rect Around(List<Point> p) { var r = new Rect(p[0], p[0]); foreach (var q in p) r.Union(q); return r; }
    static (nint, RectD)? Beneath()
    {
        if (WindowList.Front() is not { } f || f.Pid == Processes.Self) return null;
        return Win32.GetWindowRect(f.Hwnd, out var r) ? (f.Hwnd, r.ToRectD()) : null;
    }

    public bool Wipe() { var any = _items.Count > 0; _items.Clear(); Redraw(); return any; }

    void Redraw()
    {
        _sheet.InvalidateVisual();
        if (_items.Count > 0) { _timer.Start(); return; }
        _timer.Stop();
        _under = null;
        if (IsVisible) Hide();
    }

    double _checked;
    void Tick()
    {
        var now = Now;
        var gone = _items.RemoveAll(i => now - i.Born > i.Life);
        if (_items.Count == 0) { Redraw(); return; }
        if (now - _checked > 0.15 && _under is { } u)
        {
            _checked = now;
            if (!Win32.IsWindow(u.Hwnd) || Win32.IsIconic(u.Hwnd)) { Wipe(); return; }
            if (Win32.GetWindowRect(u.Hwnd, out var r) && r.ToRectD() is var q && (q.X != u.Rect.X || q.Y != u.Rect.Y))
            {
                var by = new Vector((q.X - u.Rect.X) / _d.Scale, (q.Y - u.Rect.Y) / _d.Scale);
                foreach (var i in _items.Where(i => i.Spec.Shape != DrawShape.Answer))
                {
                    i.Box = Rect.Offset(i.Box, by);
                    i.Tip += by;
                    i.Ink = [.. i.Ink.Select(p => p + by)];
                }
                _under = (u.Hwnd, q);
                _sheet.InvalidateVisual();
                Shifted?.Invoke([.. _items.Where(i => i.Spec.Id is not null).Select(i => i.Spec.Id!)]);
            }
        }
        if (gone > 0 || _items.Any(i => now - i.Born < i.Grow + 0.1 || i.Life - (now - i.Born) < 0.4)) _sheet.InvalidateVisual();
    }

    void Paint(DrawingContext d)
    {
        var now = Now;
        foreach (var i in _items)
        {
            var age = now - i.Born;
            var fade = Math.Clamp((i.Life - age) / 0.35, 0, 1) * Math.Clamp(age / 0.12, 0, 1);
            var k = SystemParameters.ClientAreaAnimation ? Math.Clamp(age / i.Grow, 0, 1) : 1;
            d.PushOpacity(double.IsNaN(fade) ? 1 : fade);
            One(d, i, k);
            d.Pop();
        }
    }

    static Pen Pen(Color c, double w) => new(new SolidColorBrush(c), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };

    void One(DrawingContext d, Item i, double k)
    {
        var s = i.Spec;
        var w = (double)(s.Width ?? (s.Shape == DrawShape.Marker ? 14 : 3));
        var pen = Pen(i.Color, w);
        // A dark edge under every line keeps it readable on any background.
        var under = Pen(Color.FromArgb(0x66, 0, 0, 0), w + 2.5);
        var ease = 1 - Math.Pow(1 - k, 3);
        switch (s.Shape)
        {
            case DrawShape.Box:
            {
                var r = Rect.Inflate(i.Box, 3 + (1 - ease) * 10, 3 + (1 - ease) * 10);
                // A target: strong corners, and a thin line that shows how far it goes.
                d.DrawRectangle(null, Pen(Color.FromArgb(0x60, 0, 0, 0), 2.5), r);
                d.DrawRectangle(null, Pen(Color.FromArgb(0x90, i.Color.R, i.Color.G, i.Color.B), 1), r);
                var arm = Math.Min(30, Math.Min(r.Width, r.Height) * 0.34);
                var g = new StreamGeometry();
                using (var x = g.Open())
                    foreach (var (p, h, v) in ((Point, int, int)[])[(r.TopLeft, 1, 1), (r.TopRight, -1, 1), (r.BottomRight, -1, -1), (r.BottomLeft, 1, -1)]) { x.BeginFigure(new(p.X + h * arm, p.Y), false, false); x.PolyLineTo([p, new(p.X, p.Y + v * arm)], true, false); }
                foreach (var (c, width) in ((Color, double)[])[(Color.FromArgb(0x90, 0, 0, 0), w + 3.5), (i.Color, w + 1)]) d.DrawGeometry(null, new Pen(new SolidColorBrush(c), width) { LineJoin = PenLineJoin.Miter, StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat }, g);
                Chip(d, s.Text, new(r.Left, r.Top - 8), i.Color, above: true);
                break;
            }
            case DrawShape.Highlight:
            {
                var r = i.Box;
                r.Width *= ease;
                d.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0x58, i.Color.R, i.Color.G, i.Color.B)), null, r, 0, 0);
                Chip(d, s.Text, new(i.Box.Left, i.Box.Top - 8), i.Color, above: true);
                break;
            }
            case DrawShape.Circle or DrawShape.Ellipse:
            {
                var c = new Point(i.Box.X + i.Box.Width / 2, i.Box.Y + i.Box.Height / 2);
                double g = s.Element is null ? 0 : 8, rx = i.Box.Width / 2 + g, ry = i.Box.Height / 2 + g;
                var arc = new StreamGeometry();
                using (var x = arc.Open())
                {
                    x.BeginFigure(new(c.X, c.Y - ry), false, k >= 1);
                    var steps = Math.Max(2, (int)(64 * ease));
                    for (var a = 1; a <= steps; a++) { var t = a / 64.0 * 2 * Math.PI; x.LineTo(new(c.X + rx * Math.Sin(t), c.Y - ry * Math.Cos(t)), true, true); }
                }
                d.DrawGeometry(null, under, arc);
                d.DrawGeometry(null, pen, arc);
                Chip(d, s.Text, new(c.X + rx * 0.7, c.Y - ry * 0.7 - 8), i.Color, above: true);
                break;
            }
            case DrawShape.Line: Path(d, i.Ink, ease, under, pen); break;
            case DrawShape.Arrow:
            {
                Point a = i.Ink[0], b = i.Tip;
                var v = b - a;
                var bend = s.Straight ? new Vector() : new Vector(-v.Y, v.X) * 0.14;
                var pts = new List<Point>();
                for (var t = 0.0; t <= 1.0001; t += 0.05) { var q = 1 - t; var m = a + v / 2 + bend; pts.Add(new(q * q * a.X + 2 * q * t * m.X + t * t * b.X, q * q * a.Y + 2 * q * t * m.Y + t * t * b.Y)); }
                Path(d, pts, ease, under, pen);
                if (ease > 0.92)
                {
                    var u = pts[^1] - pts[^3];
                    u.Normalize();
                    var side = new Vector(-u.Y, u.X);
                    var len = 9 + w * 2;
                    foreach (var pn in (Pen[])[under, pen]) { d.DrawLine(pn, b, b - u * len + side * len * 0.55); d.DrawLine(pn, b, b - u * len - side * len * 0.55); }
                }
                Chip(d, s.Text, new(a.X - 10, a.Y - 6), i.Color, above: true);
                break;
            }
            case DrawShape.Stroke or DrawShape.Pen: Path(d, i.Ink, k, under, pen); break;
            case DrawShape.Marker: Path(d, i.Ink, k, null, Pen(Color.FromArgb(0x70, i.Color.R, i.Color.G, i.Color.B), w)); break;
            case DrawShape.Step:
            {
                var c = i.Box.TopLeft;
                var r = 18 * (0.6 + 0.4 * ease);
                var g = new StreamGeometry();
                using (var x = g.Open()) { x.BeginFigure(new(c.X, c.Y - r), true, true); x.PolyLineTo([new(c.X + r, c.Y), new(c.X, c.Y + r), new(c.X - r, c.Y)], true, false); }
                d.DrawGeometry(new SolidColorBrush(i.Color), new Pen(new SolidColorBrush(Color.FromRgb(0x0A, 0x0C, 0x0F)), 2.5) { LineJoin = PenLineJoin.Miter }, g);
                var t = Words(s.Step.ToString()!, 14, new SolidColorBrush(On(i.Color)), 60, true);
                d.DrawText(t, new(c.X - t.Width / 2, c.Y - t.Height / 2));
                Chip(d, s.Text, new(c.X + 24, c.Y), i.Color, middle: true);
                break;
            }
            case DrawShape.Label: Chip(d, s.Text, i.Box.TopLeft, i.Color); break;
            case DrawShape.Card: Panel(d, i, 300, 13); break;
            case DrawShape.Answer: Panel(d, i, 400, 14); break;
            case DrawShape.Text:
            {
                var t = Words(s.Text!, 22, new SolidColorBrush(i.Color), 600, true);
                var g = t.BuildGeometry(i.Box.TopLeft);
                d.DrawGeometry(null, Pen(Color.FromArgb(0xD0, 0, 0, 0), 4), g);
                d.DrawGeometry(new SolidColorBrush(i.Color), null, g);
                break;
            }
        }
    }

    static void Path(DrawingContext d, List<Point> pts, double k, Pen? under, Pen pen)
    {
        if (pts.Count < 2) return;
        var total = pts.Zip(pts.Skip(1)).Sum(p => (p.Second - p.First).Length) * k;
        var g = new StreamGeometry();
        using (var x = g.Open())
        {
            x.BeginFigure(pts[0], false, false);
            for (var i = 1; i < pts.Count && total > 0; i++)
            {
                var v = pts[i] - pts[i - 1];
                x.LineTo(v.Length <= total ? pts[i] : pts[i - 1] + v * (total / v.Length), true, true);
                total -= v.Length;
            }
        }
        if (under is not null) d.DrawGeometry(null, under, g);
        d.DrawGeometry(null, pen, g);
    }

    static Color On(Color c) => 0.299 * c.R + 0.587 * c.G + 0.114 * c.B > 165 ? Color.FromRgb(0x0A, 0x0C, 0x0F) : Colors.White;

    FormattedText Words(string s, double size, Brush b, double max, bool bold = false)
    {
        var family = (FontFamily)Application.Current.Resources["Ui"];
        var t = new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(family, FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, b, _d.Scale) { MaxTextWidth = max, Trimming = TextTrimming.WordEllipsis };
        t.LineHeight = size * 1.4;
        return t;
    }

    void Chip(DrawingContext d, string? text, Point at, Color c, bool above = false, bool middle = false)
    {
        if (text is null) return;
        var t = Words(text, 13, new SolidColorBrush(On(c)), 320, true);
        double w = Math.Min(t.WidthIncludingTrailingWhitespace, 320) + 24, h = t.Height + 8;
        var x = Math.Clamp(at.X, 6, Math.Max(6, Width - w - 6));
        var y = Math.Clamp(above ? at.Y - h : middle ? at.Y - h / 2 : at.Y, 6, Math.Max(6, Height - h - 6));
        d.DrawGeometry(new SolidColorBrush(Color.FromArgb(0xF6, c.R, c.G, c.B)), Pen(Color.FromArgb(0x70, 0, 0, 0), 1), Cut.Shape(new(x, y, w, h), 8));
        d.DrawText(t, new(x + 12, y + 4));
    }

    void Panel(DrawingContext d, Item i, double max, double size)
    {
        // **bold** and "- " bullets are the only formatting a note needs.
        var plain = i.Spec.Text!.Replace("\r", "");
        plain = string.Join("\n", plain.Split('\n').Select(l => l.StartsWith("- ") || l.StartsWith("* ") ? "•  " + l[2..] : l.TrimStart('#').TrimStart()));
        var spans = new List<(int, int)>();
        var o = new System.Text.StringBuilder();
        for (int p = 0, open = -1; p < plain.Length; p++)
        {
            if (p + 1 < plain.Length && plain[p] == '*' && plain[p + 1] == '*') { if (open < 0) open = o.Length; else { spans.Add((open, o.Length - open)); open = -1; } p++; continue; }
            o.Append(plain[p]);
        }
        var t = Words(o.ToString(), size, Theme.Brush("Ink"), max);
        foreach (var (a, n) in spans) if (n > 0) t.SetFontWeight(FontWeights.SemiBold, a, n);
        t.MaxTextHeight = Math.Max(60, Height * 0.7);
        double w = Math.Min(max, t.WidthIncludingTrailingWhitespace) + 32, h = t.Height + 26;
        var x = Math.Clamp(i.Box.X, 10, Math.Max(10, Width - w - 10));
        var y = Math.Clamp(i.Spec.Shape == DrawShape.Answer && i.Spec.Nums.Length == 0 && i.Spec.Element is null ? Height - h - 64 : i.Box.Y, 10, Math.Max(10, Height - h - 10));
        for (var k = 3; k >= 1; k--) d.DrawGeometry(new SolidColorBrush(Color.FromArgb(0x16, 0, 0, 0)), null, Cut.Shape(new(x - k * 2, y - k, w + k * 4, h + k * 4), 18 + k));
        d.DrawGeometry(Theme.Brush("Surface"), new Pen(Theme.Brush("Edge"), 1), Cut.Shape(new(x, y, w, h), 18));
        d.DrawLine(new Pen(new SolidColorBrush(i.Color), 3), new(x + w - 19, y), new(x + w, y + 19));
        d.DrawRectangle(new SolidColorBrush(i.Color), null, new Rect(x, y, 4, h - 18));
        d.DrawText(t, new(x + 22, y + 13));
    }
}
