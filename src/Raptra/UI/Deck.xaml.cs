using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Raptra.Agent;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.UI;

/// The command deck: one line to say what to do, on the left how Raptra works, on the right what happens. It opens in the
/// middle of the screen, a little below the top, on the display that is in use.
public partial class Deck : Window
{
    readonly AppState _app;
    readonly Dictionary<Mode, RadioButton> _modes = [];
    /// For someone who has not asked for anything yet. They need no model.
    static readonly string[] Tries = ["Open Calculator", "What is 15 percent of 240?", "Set a timer for 5 minutes", "Volume 30"];
    /// Dragged by the user: it stays there until it opens again.
    bool _moved;
    /// The display it opened on: the one with the pointer.
    DisplayInfo? _on;
    DateTime _hidden;

    public Deck(AppState app)
    {
        InitializeComponent();
        DataContext = _app = app;
        foreach (var m in (Mode[])[Mode.DryRun, Mode.Background, Mode.Drive, Mode.Guide])
        {
            var sign = new TextBlock { Text = m switch { Mode.DryRun => "\uE7B3", Mode.Background => "\uED1A", Mode.Drive => "\uE945", _ => "\uE7BE" }, FontFamily = (System.Windows.Media.FontFamily)FindResource("Icons"), FontSize = 15, Margin = new(0, 0, 0, 3), HorizontalAlignment = HorizontalAlignment.Left };
            var b = new RadioButton { Content = Ui.Column(sign, new TextBlock { Text = m.Title() }), Style = (Style)FindResource("Stance"), GroupName = "mode", ToolTip = m.Note() };
            System.Windows.Automation.AutomationProperties.SetName(b, m.Title());
            b.Click += (_, _) => { _app.SetMode(m); Sync(); };
            _modes[m] = b;
            Modes.Children.Add(b);
        }
        foreach (var t in Tries)
        {
            var b = Ui.Button(t, () => { Ask.Text = t; Ask.CaretIndex = t.Length; Ask.Focus(); }, margin: new(0, 0, 0, 6));
            b.HorizontalContentAlignment = HorizontalAlignment.Left;
            TryList.Children.Add(b);
        }
        Head.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) { _moved = true; DragMove(); } };
        Theme.Changed += Sync;
        app.PropertyChanged += Changed;
        app.SettingsChanged += Sync;
        app.FlowsChanged += Sync;
        // Nobody could close it, and on the phone it would cover what is behind it.
        app.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(AppState.Locks) && app.Locks.Any) Conceal(); };
        app.HeardUnsure += t => { Reveal(); Ask.Text = t; Ask.SelectAll(); };
        Deactivated += (_, _) => { if (!_pinned) Conceal(); };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { Conceal(); e.Handled = true; } };
        Mic.PreviewMouseLeftButtonDown += (_, e) => { Mic.CaptureMouse(); _app.TalkDown(); e.Handled = true; };
        Mic.PreviewMouseLeftButtonUp += (_, e) => { Mic.ReleaseMouseCapture(); _app.TalkUp(); e.Handled = true; };
        Mic.PreviewKeyDown += (_, e) => { if (e.Key == Key.Space && !e.IsRepeat) _app.TalkDown(); if (e.Key == Key.Space) e.Handled = true; };
        Mic.PreviewKeyUp += (_, e) => { if (e.Key == Key.Space) { _app.TalkUp(); e.Handled = true; } };
        SizeChanged += (_, _) => Place();
        SourceInitialized += (_, _) =>
        {
            Theme.Dress(this);
            // Never a taskbar or Alt+Tab entry.
            var h = new WindowInteropHelper(this).Handle;
            Win32.SetWindowLongPtrW(h, -20, Win32.GetWindowLongPtrW(h, -20) | 0x80);
        };
        Sync();
    }

    bool _pinned;
    /// Keeps it open while the user is guided to it.
    public void Pin(bool on) => _pinned = on;

    /// A click on the icon takes the focus from an open panel, which closes it: that click must not open it again.
    public void Toggle(bool keys = false) { if (IsVisible && !IsActive && _quiet is not null) Reveal(); else if (IsVisible || (!keys && (DateTime.UtcNow - _hidden).TotalMilliseconds < 250)) Conceal(); else Reveal(); }

    System.Windows.Threading.DispatcherTimer? _quiet;
    /// Shows an answer or a question without taking the keyboard from the app the user is in. It goes away by itself
    /// unless the pointer is on it.
    public void RevealQuietly()
    {
        if (IsVisible || _app.Locks.Any) return;
        Sync();
        Small(true);
        _on = null;
        ShowActivated = false;
        Show();
        ShowActivated = true;
        Place();
        var until = DateTime.UtcNow.AddSeconds(_app.Question is null ? 15 : 90);
        _quiet = new() { Interval = TimeSpan.FromMilliseconds(500), IsEnabled = true };
        _quiet.Tick += (_, _) => { if (IsActive || !IsVisible) Loud(); else if (IsMouseOver) until = DateTime.UtcNow.AddSeconds(5); else if (DateTime.UtcNow > until || (_app.Question is null && _app.Answer is null)) Conceal(); };
    }
    void Loud() { _quiet?.Stop(); _quiet = null; Small(false); }
    /// By itself it shows only what there is to say.
    void Small(bool on)
    {
        Rail.Visibility = Foot.Visibility = KeysNote.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        Width = on ? 580 : 812;
        Scroll.Margin = new(24, 16, 14, on ? 24 : 0);
    }
    public void Reveal()
    {
        if (_app.Locks.Any) return;
        Loud();
        _app.GetReady();
        Sync();
        Small(false);
        _moved = false;
        _on = null;
        Show();
        Place();
        Activate();
        Win32.SetForegroundWindow(new WindowInteropHelper(this).Handle);
        Ask.Focus();
    }
    void Conceal() { Loud(); if (!IsVisible) return; _hidden = DateTime.UtcNow; Hide(); }

    void Place()
    {
        var h = new WindowInteropHelper(this).Handle;
        if (h == 0 || !IsVisible) return;
        var d = _on ??= Displays.UnderPointer();
        var k = d.Scale;
        double w = ActualWidth * k, t = ActualHeight * k;
        Scroll.MaxHeight = Math.Max(220, d.Work.H / k * 0.86 - 250);
        if (_moved) return;
        var y = Math.Min(d.Work.Y + d.Work.H * 0.11, d.Work.Bottom - t);
        Win32.SetWindowPos(h, 0, (int)(d.Work.X + (d.Work.W - w) / 2), (int)Math.Max(d.Work.Y, y), 0, 0, 0x0001 | 0x0004 | 0x0010);
    }

    void Changed(object? s, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AppState.StatusText) or nameof(AppState.Mode) or nameof(AppState.Recent) or nameof(AppState.LiveOn) or nameof(AppState.LiveStarting) or nameof(AppState.NeedsConsent) or nameof(AppState.HearsName) or nameof(AppState.Task) or nameof(AppState.IsBusy) or nameof(AppState.Question) or nameof(AppState.Left) or nameof(AppState.Memory) or nameof(AppState.Workflows)) Sync();
    }

    void Sync()
    {
        Dot.Fill = Theme.Brush(StatusLook.BrushOf(_app.Status, _app.Link));
        Face.State = _app.Status;
        Face.InvalidateVisual();
        foreach (var (m, b) in _modes) b.IsChecked = m == _app.S.Mode;
        KeysNote.Text = _app.HearsName ? $"Say “Hey Raptra” and what you want, or hold {_app.S.TalkKeys} and talk." : $"Hold {_app.S.TalkKeys} to talk from any app.";
        Live.IsChecked = _app.LiveOn || _app.LiveStarting;
        LiveNote.Text = _app.LiveStarting ? "Starting…" : _app.PhoneTalks ? "Your phone is talking. Switch off to end it." : _app.LiveOn ? "Listening. Just talk." : $"Back and forth, with {_app.LiveName}";
        LockNote.Text = _app.HasPhone ? "It works on from your phone, and only from there." : AppState.Unlocking;
        ConsentText.Text = Disclosure.FirstRun(_app.AskedRecipients, _app.S.VoiceLocal, _app.S.MemoryOn);
        StopBtn.Visibility = _app.Task is { Ended: null } ? Visibility.Visible : Visibility.Collapsed;
        InsertBtn.IsEnabled = _app.Mode is Mode.Background or Mode.Drive;
        Hint.Text = _app.Question is null ? "What should Raptra do?" : "Answer the question";
        var left = _app.Left;
        LeftCard.Visibility = left is null ? Visibility.Collapsed : Visibility.Visible;
        if (left is not null) LeftText.Text = $"{(left.Title.Length > 140 ? left.Title[..140] + "…" : left.Title)}\n{(left.Steps.Count > 1 ? $"{left.Done} of {left.Steps.Count + left.Then.Count} parts done. " : "")}{left.Summary}";
        MemoryCard.Visibility = _app.OffersMemory && !_app.IsBusy && !_app.NeedsConsent ? Visibility.Visible : Visibility.Collapsed;
        FlowPanel.Visibility = _app.Workflows.All.Count > 0 && !_app.IsBusy ? Visibility.Visible : Visibility.Collapsed;
        FlowList.Children.Clear();
        foreach (var w in _app.Workflows.All.Take(6))
        {
            var b = Ui.Button(w.Name, () => { if (_app.Mode is Mode.Background or Mode.Drive) Conceal(); _app.Run(w); }, "ButtonBase", new(0, 0, 6, 6));
            b.ToolTip = string.Join("\n", w.Steps);
            System.Windows.Automation.AutomationProperties.SetName(b, $"Run {w.Name}");
            FlowList.Children.Add(b);
        }
        var recent = _app.Recent;
        TryPanel.Visibility = recent.Count == 0 && !_app.IsBusy && _app.Task is null && _app.Answer is null && _app.Workflows.All.Count == 0 && !_app.NeedsConsent ? Visibility.Visible : Visibility.Collapsed;
        RecentPanel.Visibility = recent.Count > 0 && !_app.IsBusy ? Visibility.Visible : Visibility.Collapsed;
        RecentList.Items.Clear();
        foreach (var t in recent) RecentList.Items.Add(HistoryWindow.Row(_app, t, compact: true));
    }

    void OnAskChanged(object s, TextChangedEventArgs e)
    {
        Hint.Visibility = Ask.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Send.Visibility = Ask.Text.Trim().Length > 0 ? Visibility.Visible : Visibility.Hidden;
    }
    void OnAskKey(object s, KeyEventArgs e) { if (e.Key == Key.Enter) { OnSend(s, e); e.Handled = true; } }
    void OnSend(object s, RoutedEventArgs e)
    {
        var t = Ask.Text;
        if (t.Trim().Length == 0) return;
        Ask.Clear();
        // The deck steps aside first, so the request acts on the app behind it.
        if (_app.S.Covers(_app.Recipients) && _app.Mode is Mode.Background or Mode.Drive) Conceal();
        _app.Submit(t);
    }
    void OnClose(object s, RoutedEventArgs e) => Conceal();
    void OnSettings(object s, RoutedEventArgs e) { Conceal(); _app.OpenSettings(); }
    void OnModels(object s, RoutedEventArgs e) { Conceal(); _app.OpenSettings("Models"); }
    void OnFlows(object s, RoutedEventArgs e) { Conceal(); _app.OpenSettings("Workflows"); }
    void OnGoOn(object s, RoutedEventArgs e) { if (_app.Left is not { } u) return; if (_app.Mode is Mode.Background or Mode.Drive) Conceal(); _app.GoOn(u); }
    void OnDropLeft(object s, RoutedEventArgs e) => _app.ForgetLeft();
    void OnMemoryYes(object s, RoutedEventArgs e) { _app.S.MemoryOn = true; _app.MemorySwitched(); _app.Save(); }
    void OnMemoryNo(object s, RoutedEventArgs e) { _app.MemorySwitched(); _app.Save(); }
    void OnHistory(object s, RoutedEventArgs e) { Conceal(); HistoryWindow.Open(_app); }
    void OnQuit(object s, RoutedEventArgs e) { LastEnd.Say("Quit in the deck"); Application.Current.Shutdown(); }
    void OnRetry(object s, RoutedEventArgs e) => _app.Reconnect(false);
    void OnConsent(object s, RoutedEventArgs e) => _app.Consent();
    void OnLive(object s, RoutedEventArgs e) { _app.ToggleLive(); Sync(); }
    void OnLockBoth(object s, RoutedEventArgs e) => LockPc(true, true);
    void OnLockDisplay(object s, RoutedEventArgs e) => LockPc(true, false);
    void OnLockInput(object s, RoutedEventArgs e) => LockPc(false, true);
    void LockPc(bool display, bool input) { if (_app.LockHere(display, input) is { } why) LockNote.Text = why; }
    void OnStop(object s, RoutedEventArgs e) => _app.StopAll();
    void OnDismiss(object s, RoutedEventArgs e) => _app.DismissAnswer();
    void OnInsert(object s, RoutedEventArgs e) { Conceal(); _app.InsertAnswer(); }
    void OnCopy(object s, RoutedEventArgs e) => Copied(CopyBtn, _app.Answer ?? "");
    void OnReport(object s, RoutedEventArgs e) => Copied(ReportBtn, _app.Report());

    public static async void Copied(Button b, string text)
    {
        var was = b.Content;
        try { Clipboard.SetDataObject(text, true); b.Content = "Copied"; } catch (System.Runtime.InteropServices.COMException) { b.Content = "Try again"; }
        await System.Threading.Tasks.Task.Delay(1400);
        b.Content = was;
    }
}
