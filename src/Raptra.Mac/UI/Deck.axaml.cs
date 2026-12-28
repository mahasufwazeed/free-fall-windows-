using System.ComponentModel;
using Raptra.Agent;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.UI;

/// The command deck on a Mac: how it opens and where it lies. What is on it is in src/Raptra/UI/DeckBody.cs.
public partial class Deck : Window
{
    /// Dragged by the user: it stays there until it opens again.
    bool _moved;
    DisplayInfo? _on;
    DateTime _hidden;
    /// The app that was in front, to give the keyboard back to it.
    int _before;
    protected override int Kind => 1;

    public Deck() : this(null!) { }
    public Deck(AppState app)
    {
        InitializeComponent();
        DataContext = _app = app;
        Build();
        Head.PointerPressed += (_, e) => { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) { _moved = true; BeginMoveDrag(e); } };
        Deactivated += (_, _) => { if (!_pinned) Conceal(false); };
        AddHandler(KeyDownEvent, (_, e) => { if (e.Key == Key.Escape || e is { Key: Key.W, KeyModifiers: KeyModifiers.Meta }) { Conceal(); e.Handled = true; } }, RoutingStrategies.Tunnel);
        Ask.AddHandler(KeyDownEvent, OnAskKey, RoutingStrategies.Tunnel);
        Mic.AddHandler(PointerPressedEvent, (_, e) => { e.Pointer.Capture(Mic); _app.TalkDown(); e.Handled = true; }, RoutingStrategies.Tunnel);
        Mic.AddHandler(PointerReleasedEvent, (_, e) => { e.Pointer.Capture(null); _app.TalkUp(); e.Handled = true; }, RoutingStrategies.Tunnel);
        var held = false;
        Mic.AddHandler(KeyDownEvent, (_, e) => { if (e.Key != Key.Space) return; if (!held) _app.TalkDown(); held = e.Handled = true; }, RoutingStrategies.Tunnel);
        Mic.AddHandler(KeyUpEvent, (_, e) => { if (e.Key != Key.Space) return; held = false; _app.TalkUp(); e.Handled = true; }, RoutingStrategies.Tunnel);
        SizeChanged += (_, _) => Place();
        Sync();
    }

    bool _pinned;
    /// Keeps it open while the user is guided to it.
    public void Pin(bool on) => _pinned = on;

    /// A click on the icon takes the focus from an open deck, which closes it: that click must not open it again.
    public void Toggle(bool keys = false) { if (IsVisible && !IsActive && _quiet is not null) Reveal(); else if (IsVisible || (!keys && (DateTime.UtcNow - _hidden).TotalMilliseconds < 250)) Conceal(); else Reveal(); }

    public void Reveal()
    {
        if (_app.Locks.Any) return;
        Loud();
        _app.GetReady();
        Sync();
        Small(false);
        _moved = false;
        _on = null;
        if (Lib.Front() is var f && f != Environment.ProcessId) _before = f;
        Show();
        Place();
        Activate();
        Lib.Activate(Environment.ProcessId, 0);
        Ask.Focus();
    }
    void Conceal() => Conceal(true);
    void Conceal(bool back)
    {
        Loud();
        if (!IsVisible) return;
        _hidden = DateTime.UtcNow;
        Hide();
        // macOS leaves Raptra in front with no window. What the user asks for is meant for the app they were in.
        if (back && _before != 0 && Lib.Front() == Environment.ProcessId && !Application.Current.Windows.Any(w => w.IsVisible && w is not FloatingWindow)) Lib.Activate(_before, 0);
    }

    void Place()
    {
        if (!IsVisible) return;
        var d = _on ??= Displays.UnderPointer();
        Scroll.MaxHeight = Math.Max(220, d.Work.H * 0.86 - 250);
        if (_moved) return;
        var y = Math.Min(d.Work.Y + d.Work.H * 0.11, d.Work.Bottom - ActualHeight);
        Position = new((int)(d.Work.X + (d.Work.W - ActualWidth) / 2), (int)Math.Max(d.Work.Y, y));
    }
}

/// One step of a task: how it is, what it was, and how long it took.
public sealed class StepRow : DockPanel
{
    readonly Avalonia.Controls.Shapes.Path _ring = new() { Data = Geometry.Parse("M9 1 L17 9 L9 17 L1 9 Z"), StrokeThickness = 1.8 };
    readonly TextBlock _sign = Ui.Text("", "Glyph"), _when = Ui.Text("", "Tiny", new(10, 0, 0, 0)), _what = Ui.Text("");
    INotifyPropertyChanged? _of;

    public StepRow()
    {
        Margin = new(0, 4);
        _sign.FontSize = 11;
        (_when.FontFamily, _when.FontSize, _when.VerticalAlignment) = ((FontFamily)Application.Current.Resources["Mono"]!, 11, VerticalAlignment.Center);
        (_what.TextWrapping, _what.TextTrimming, _what.VerticalAlignment) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis, VerticalAlignment.Center);
        SetDock(_when, Dock.Right);
        Children.AddRange([new Grid { Width = 18, Height = 18, Margin = new(0, 0, 11, 0), Children = { _ring, _sign } }, _when, _what]);
        DataContextChanged += (_, _) => { if (_of is not null) _of.PropertyChanged -= Changed; _of = DataContext as INotifyPropertyChanged; if (_of is not null) _of.PropertyChanged += Changed; Draw(); };
        DetachedFromVisualTree += (_, _) => { if (_of is not null) _of.PropertyChanged -= Changed; };
    }
    void Changed(object? s, PropertyChangedEventArgs e) => Dispatcher.UIThread.Post(Draw);
    void Draw()
    {
        string Of(string name) => DataContext?.GetType().GetProperty(name)?.GetValue(DataContext)?.ToString() ?? "";
        var state = Of("State");
        (_what.Text, _when.Text) = (Of("Text"), Of("Time"));
        var brush = state switch { "done" => "Good", "failed" => "Bad", "waiting" => "Wait", _ => "Pulse" };
        _ring.SetResourceReference(Avalonia.Controls.Shapes.Shape.StrokeProperty, brush);
        _sign.SetResourceReference(TextBlock.ForegroundProperty, brush);
        _sign.Text = state switch { "done" => "\uE73E", "failed" => "\uE711", _ => "" };
        _what.FontWeight = state == "waiting" ? FontWeight.SemiBold : FontWeight.Normal;
    }
}
