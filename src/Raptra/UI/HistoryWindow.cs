using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Raptra.Agent;
using Raptra.Core;

namespace Raptra.UI;

/// What was asked for, as a line through the days: the newest at the top.
public sealed class HistoryWindow : Hull
{
    static HistoryWindow? _open;
    readonly AppState _app;
    readonly StackPanel _list = new() { Margin = new(30, 4, 24, 28) };
    readonly TextBlock _sum = Ui.Text("", "Note", new(0, 2, 0, 0));

    public static void Open(AppState app) { _open ??= new(app); _open.Fill(); _open.Show(); _open.Activate(); }

    internal HistoryWindow(AppState app) : base("Raptra history", "History", 760, 680)
    {
        _app = app;
        (MinWidth, MinHeight) = (520, 380);
        var clear = Ui.Button("Clear history", () => { _app.ClearHistory(); Fill(); });
        clear.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(clear, Dock.Right);
        var head = new DockPanel { Margin = new(30, 22, 28, 10), Children = { clear, Ui.Column(Ui.Text("History", "Title"), _sum) } };
        DockPanel.SetDock(head, Dock.Top);
        Body = new DockPanel { Children = { head, new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false } } };
        IsVisibleChanged += (_, _) => { if (IsVisible) Fill(); };
        Closed += (_, _) => _open = null;
        app.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(AppState.Recent) && IsVisible) Fill(); };
    }

    internal void Fill()
    {
        _list.Children.Clear();
        var all = _app.History.Tasks;
        _sum.Text = Host.Here(all.Count == 0 ? "Nothing yet. What you ask for shows up here, on this PC only." : $"{(all.Count == 1 ? "1 thing" : $"{all.Count} things")} you asked for, {all.Count(t => t.Landed)} done. Kept on this PC only.");
        DateTime? day = null;
        foreach (var t in all)
        {
            var d = t.Started.ToLocalTime().Date;
            if (d != day)
            {
                day = d;
                _list.Children.Add(Ui.Part(d == DateTime.Today ? "Today" : d == DateTime.Today.AddDays(-1) ? "Yesterday" : d.ToString(d.Year == DateTime.Today.Year ? "dddd, d MMMM" : "d MMMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("en-GB")), new(0, _list.Children.Count > 0 ? 14 : 0, 0, 8)));
            }
            _list.Children.Add(Row(_app, t, false));
        }
    }

    static Path Node(bool good, double margin)
    {
        var p = new Path { Data = Geometry.Parse("M6 0 L12 6 L6 12 L0 6 Z"), Width = 12, Height = 12, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, margin, 0, 0), StrokeThickness = 2 };
        p.SetResourceReference(good ? Shape.FillProperty : Shape.StrokeProperty, good ? "Good" : "Bad");
        return p;
    }

    public static UIElement Row(AppState app, TaskRecord t, bool compact)
    {
        var again = Ui.Button("\uE72C", () => app.Submit(t.Title, replay: true), "IconButton");
        (again.ToolTip, again.FontSize, again.Width, again.Height, again.MinHeight, again.VerticalAlignment) = ("Run it again", 12, 30, 30, 30, compact ? VerticalAlignment.Center : VerticalAlignment.Top);
        AutomationProperties.SetName(again, $"Run again: {t.Title}");
        if (t.Live) again.Visibility = Visibility.Collapsed;
        DockPanel.SetDock(again, Dock.Right);
        var title = Ui.Text(t.Title, compact ? "Body" : "Strong");
        if (compact) (title.TextWrapping, title.TextTrimming) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
        var node = Node(t.Landed, compact ? 4 : 17);
        AutomationProperties.SetName(node, t.Landed ? "Done" : "Not done");
        if (compact)
        {
            var sub = Ui.Text(t.Landed ? $"{Ui.Ago(t.Started)} · {t.Seconds:0} s" : $"{Ui.Ago(t.Started)} · {t.Problem ?? "Did not finish"}", "Tiny");
            (sub.TextTrimming, sub.Margin) = (TextTrimming.CharacterEllipsis, new(0, 1, 0, 0));
            node.Margin = new(4, 4, 12, 0);
            return new Border { Padding = new(0, 5, 0, 5), Child = new DockPanel { Children = { node, again, Ui.Column(title, sub) } } };
        }

        var body = Ui.Column(title, Ui.Text(t.Live && t.Landed ? $"Talked for {(t.Seconds < 90 ? $"{t.Seconds:0} s" : $"{t.Seconds / 60:0} min")}{(t.Problem is { } end ? $" · {end}" : "")}" : t.Landed ? $"Done in {t.Seconds:0} s" : t.Problem ?? "Did not finish", "Tiny", new(0, 2, 0, 0)));
        if (t.Answer is { Length: > 0 } a) body.Children.Add(Ui.Text(a, "Body", new(0, 8, 0, 0)));
        if (t.Steps.Count > 0)
        {
            var steps = Ui.Column();
            (steps.Margin, steps.Visibility) = (new(0, 6, 0, 0), Visibility.Collapsed);
            foreach (var s in t.Steps) steps.Children.Add(Ui.Text($"{(s.Status == "done" ? "✓" : "✕")}  {s.Text}{(s.Status == "done" ? $"   {s.Ms / 1000:0.0} s" : "")}", "Note"));
            var n = t.Steps.Count == 1 ? "1 step" : $"{t.Steps.Count} steps";
            Button more = null!;
            more = Ui.Button($"Show {n}", () => { var on = steps.Visibility != Visibility.Visible; steps.Visibility = on ? Visibility.Visible : Visibility.Collapsed; more.Content = $"{(on ? "Hide" : "Show")} {n}"; }, "LinkButton", new(-4, 5, 0, 0));
            var links = Ui.Row(more);
            // What worked can be kept as a workflow.
            if (t.Landed && AppState.StepsOf(t) is { Count: > 0 } lines) links.Children.Add(Ui.Button("Make it a workflow", () => SettingsWindow.New(app, t.Title, lines), "LinkButton", new(12, 5, 0, 0)));
            body.Children.Add(links);
            body.Children.Add(steps);
        }
        if (t.Talk is { Count: > 0 } talk)
        {
            var words = Ui.Column();
            (words.Margin, words.Visibility) = (new(0, 6, 0, 0), Visibility.Collapsed);
            foreach (var x in talk)
            {
                if (x.You.Length > 0) words.Children.Add(Ui.Text(x.You, "Strong", new(0, 8, 0, 0)));
                if (x.It.Length > 0) words.Children.Add(Ui.Text(x.It, "Note", new(0, 2, 0, 0)));
            }
            Button read = null!;
            read = Ui.Button("Read what was said", () => { var on = words.Visibility != Visibility.Visible; words.Visibility = on ? Visibility.Visible : Visibility.Collapsed; read.Content = on ? "Hide what was said" : "Read what was said"; }, "LinkButton", new(-4, 5, 0, 0));
            body.Children.Add(read);
            body.Children.Add(words);
        }
        // The time, the line through the day with a mark on it, and what it was.
        var time = Ui.Text(t.Started.ToLocalTime().ToString("HH:mm"), "Tiny", new(0, 17, 0, 0));
        time.FontFamily = (FontFamily)Application.Current.Resources["Mono"];
        var line = new Border { Width = 2, HorizontalAlignment = HorizontalAlignment.Center };
        line.SetResourceReference(Border.BackgroundProperty, "Edge");
        node.HorizontalAlignment = HorizontalAlignment.Center;
        var card = Ui.Card(new DockPanel { Children = { again, body } }, new(12, 0, 0, 10));
        var g = new Grid { ColumnDefinitions = { new() { Width = new(50) }, new() { Width = new(16) }, new() } };
        Grid.SetColumn(line, 1);
        Grid.SetColumn(node, 1);
        Grid.SetColumn(card, 2);
        foreach (var x in (UIElement[])[time, line, node, card]) g.Children.Add(x);
        return g;
    }
}
