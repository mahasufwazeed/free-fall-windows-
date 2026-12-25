using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Freefall.Agent;
using Freefall.Core;

namespace Freefall.UI;

/// Small helpers for building panels in code.
static class Ui
{
    public static Style Style(string key) => (Style)Application.Current.Resources[key];
    public static TextBlock Text(string text, string style = "Body", Thickness margin = default) => new() { Text = text, Style = Style(style), Margin = margin };
    public static Button Button(string text, Action click, string style = "ButtonBase", Thickness margin = default)
    {
        var b = new Button { Content = text, Style = Style(style), Margin = margin };
        b.Click += (_, _) => click();
        return b;
    }
    public static StackPanel Row(params UIElement[] c) { var p = new StackPanel { Orientation = Orientation.Horizontal }; foreach (var x in c) p.Children.Add(x); return p; }
    public static StackPanel Column(params UIElement[] c) { var p = new StackPanel(); foreach (var x in c) p.Children.Add(x); return p; }
    public static Border Card(UIElement child, Thickness margin = default) => new() { Style = Style("Card"), Child = child, Margin = margin };
    public static FrameworkElement Drop(double size) => new Viewbox { Width = size, Height = size, Child = new Canvas { Width = 28, Height = 28, Children = { new Path { Data = (Geometry)Application.Current.Resources["DropShape"], Stroke = Brushes.White, StrokeThickness = 3, StrokeLineJoin = PenLineJoin.Round }, new Path { Data = (Geometry)Application.Current.Resources["DropShape"], Fill = (Brush)Application.Current.Resources["DropFill"] } } } };
    public static string Ago(DateTime t)
    {
        var s = DateTime.UtcNow - t;
        return s.TotalMinutes < 1 ? "just now" : s.TotalMinutes < 60 ? $"{(int)s.TotalMinutes} min ago" : s.TotalHours < 24 ? $"{(int)s.TotalHours} h ago" : t.ToLocalTime().ToString("d MMM");
    }
}

public sealed class HistoryWindow : Window
{
    static HistoryWindow? _open;
    readonly AppState _app;
    readonly StackPanel _list = new() { Margin = new(24, 0, 24, 24) };

    public static void Open(AppState app) { _open ??= new(app); _open.Fill(); _open.Show(); _open.Activate(); }

    internal HistoryWindow(AppState app)
    {
        _app = app;
        (Title, Width, Height, MinWidth, MinHeight) = ("Freefall history", 620, 620, 440, 360);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SetResourceReference(BackgroundProperty, "Surface");
        FontFamily = (FontFamily)Application.Current.Resources["Ui"];
        SourceInitialized += (_, _) => Theme.Dress(this);
        var clear = Ui.Button("Clear history", () => { _app.ClearHistory(); Fill(); }, "Ghost");
        clear.HorizontalAlignment = HorizontalAlignment.Right;
        var head = new Grid { Margin = new(24, 20, 16, 14), Children = { Ui.Text("History", "Title"), clear } };
        DockPanel.SetDock(head, Dock.Top);
        Content = new DockPanel { Children = { head, new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false } } };
        IsVisibleChanged += (_, _) => { if (IsVisible) Fill(); };
        Closed += (_, _) => _open = null;
        app.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(AppState.Recent) && IsVisible) Fill(); };
    }

    internal void Fill()
    {
        _list.Children.Clear();
        if (_app.History.Tasks.Count == 0) _list.Children.Add(Ui.Text("Nothing yet. What you ask for shows up here, on this PC only.", "Note"));
        foreach (var t in _app.History.Tasks) _list.Children.Add(Row(_app, t, false));
    }

    public static UIElement Row(AppState app, TaskRecord t, bool compact)
    {
        var mark = new TextBlock { Text = t.Landed ? "\uE73E" : "\uE711", Style = Ui.Style("Glyph"), FontSize = 11, Margin = new(0, 2, 10, 0), VerticalAlignment = VerticalAlignment.Top };
        mark.SetResourceReference(TextBlock.ForegroundProperty, t.Landed ? "Landed" : "Cutaway");
        var again = Ui.Button("\uE72C", () => app.Submit(t.Title, replay: true), "IconButton");
        (again.ToolTip, again.FontSize, again.Width, again.Height, again.MinHeight) = ("Run it again", 12, 28, 28, 28);
        System.Windows.Automation.AutomationProperties.SetName(again, $"Run again: {t.Title}");
        DockPanel.SetDock(mark, Dock.Left);
        DockPanel.SetDock(again, Dock.Right);
        var title = Ui.Text(t.Title);
        if (compact) (title.TextWrapping, title.TextTrimming) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
        var sub = Ui.Text(t.Landed ? $"{Ui.Ago(t.Started)} · {t.Seconds:0} s" : $"{Ui.Ago(t.Started)} · {t.Problem ?? "Did not finish"}", "Tiny");
        (sub.TextTrimming, sub.Margin) = (TextTrimming.CharacterEllipsis, new(0, 1, 0, 0));
        var words = Ui.Column(title, sub);
        words.VerticalAlignment = VerticalAlignment.Center;
        if (t.Live) again.Visibility = Visibility.Collapsed;
        var line = new DockPanel { Children = { mark, again, words } };
        if (compact) return new Border { Padding = new(2, 5, 0, 5), Child = line };

        var body = Ui.Column(line);
        if (t.Answer is { Length: > 0 } a) body.Children.Add(Ui.Text(a, "Body", new(21, 8, 0, 0)));
        if (t.Steps.Count > 0)
        {
            var steps = Ui.Column();
            (steps.Margin, steps.Visibility) = (new(21, 6, 0, 0), Visibility.Collapsed);
            foreach (var s in t.Steps) steps.Children.Add(Ui.Text($"{(s.Status == "done" ? "✓" : "✕")}  {s.Text}{(s.Status == "done" ? $"   {s.Ms / 1000:0.0} s" : "")}", "Note"));
            var n = t.Steps.Count == 1 ? "1 step" : $"{t.Steps.Count} steps";
            Button more = null!;
            more = Ui.Button($"Show {n}", () => { var on = steps.Visibility != Visibility.Visible; steps.Visibility = on ? Visibility.Visible : Visibility.Collapsed; more.Content = $"{(on ? "Hide" : "Show")} {n}"; }, "LinkButton", new(17, 4, 0, 0));
            more.HorizontalAlignment = HorizontalAlignment.Left;
            var links = Ui.Row(more);
            // What worked can be kept as a workflow.
            if (t.Landed && AppState.StepsOf(t) is { Count: > 0 } lines) links.Children.Add(Ui.Button("Make it a workflow", () => SettingsWindow.New(app, t.Title, lines), "LinkButton", new(10, 4, 0, 0)));
            body.Children.Add(links);
            body.Children.Add(steps);
        }
        return Ui.Card(body, new(0, 0, 0, 8));
    }
}
