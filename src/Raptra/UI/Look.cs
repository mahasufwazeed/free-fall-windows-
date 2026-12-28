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

/// Something that draws itself.
public abstract class Drawn : FrameworkElement;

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
        SourceInitialized += (_, _) => Skin.Dress(this);
        // A window that fills the screen is a little larger than it.
        StateChanged += (_, _) => { var max = WindowState == WindowState.Maximized; _all.Margin = new(max ? 8 : 0); size.Content = max ? "\uE923" : "\uE922"; AutomationProperties.SetName(size, max ? "Restore" : "Maximize"); };
    }

    protected UIElement Body { set => _body.Content = value; }
}
