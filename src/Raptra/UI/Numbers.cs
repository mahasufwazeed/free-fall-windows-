using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.UI;

/// The see-through sheet with the numbers. Clicks go straight through it, and it is in no picture that a model gets.
public sealed class NumberSheet : FloatingWindow
{
    readonly DisplayInfo _d;
    readonly Sheet _sheet;
    List<Numbered.Tag> _tags = [];

    sealed class Sheet(NumberSheet b) : Drawn { protected override void OnRender(DrawingContext d) => b.Paint(d); }

    public NumberSheet(DisplayInfo d) : base(true)
    {
        _d = d;
        Title = "Raptra numbers";
        IsHitTestVisible = false;
        Content = _sheet = new Sheet(this);
        (Left, Top, Width, Height) = (d.Bounds.X / d.Scale, d.Bounds.Y / d.Scale, d.Bounds.W / d.Scale, d.Bounds.H / d.Scale);
    }

    public void Put(List<Numbered.Tag> tags)
    {
        _tags = [.. tags.Select(t => t with { Rect = new((t.Rect.X - _d.Bounds.X) / _d.Scale, (t.Rect.Y - _d.Bounds.Y) / _d.Scale, t.Rect.W / _d.Scale, t.Rect.H / _d.Scale) })];
        if (_tags.Count == 0) { if (IsVisible) Hide(); return; }
        if (!IsVisible) { Show(); Cover(_d.Bounds); }
        _sheet.InvalidateVisual();
    }

    static readonly Brush Plate = Fixed("#0D1013"), Rim = Fixed("#C8FF2E"), Ink = Fixed("#F2FFD0");
    static Brush Fixed(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    FormattedText Text(int n) => new(n.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(FontFamily, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 12, Ink, _d.Scale);

    void Paint(DrawingContext d)
    {
        var words = _tags.ToDictionary(t => t.N, t => Text(t.N));
        var at = Numbered.Labels(_tags, n => (Math.Ceiling(words[n].Width) + 9, 16), new(0, 0, _d.Bounds.W / _d.Scale, _d.Bounds.H / _d.Scale));
        var rim = new Pen(Rim, 1);
        for (var i = 0; i < at.Count; i++)
        {
            var (r, t) = (at[i], words[_tags[i].N]);
            // Raptra's own shape: two corners cut off.
            var g = new StreamGeometry();
            const double cut = 4;
            using (var o = g.Open())
            {
                o.BeginFigure(new(r.X, r.Y), true, true);
                o.PolyLineTo([new(r.Right - cut, r.Y), new(r.Right, r.Y + cut), new(r.Right, r.Bottom), new(r.X + cut, r.Bottom), new(r.X, r.Bottom - cut)], true, false);
            }
            d.DrawGeometry(Plate, rim, g);
            d.DrawText(t, new(r.X + (r.W - t.Width) / 2, r.Y + (r.H - t.Height) / 2));
        }
    }
}
