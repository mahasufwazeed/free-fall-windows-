using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Freefall.Agent;
using Freefall.Core;
using Freefall.Native;

namespace Freefall.UI;

/// The panel above the tray icon.
public partial class Flyout : Window
{
    readonly AppState _app;
    readonly Dictionary<Mode, RadioButton> _modes = [];
    /// Where the tray icon is, in screen pixels.
    public Func<RectD?> Anchor = () => null;
    DateTime _hidden;

    public Flyout(AppState app)
    {
        InitializeComponent();
        DataContext = _app = app;
        foreach (var m in (Mode[])[Mode.DryRun, Mode.Background, Mode.Drive, Mode.Guide])
        {
            var b = new RadioButton { Content = m.Title(), Style = (Style)FindResource("Segment"), GroupName = "mode", ToolTip = m.Note() };
            b.Click += (_, _) => { _app.SetMode(m); Sync(); };
            _modes[m] = b;
            Modes.Children.Add(b);
        }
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
        ShowActivated = false;
        Show();
        ShowActivated = true;
        Place();
        var until = DateTime.UtcNow.AddSeconds(_app.Question is null ? 15 : 90);
        _quiet = new() { Interval = TimeSpan.FromMilliseconds(500), IsEnabled = true };
        _quiet.Tick += (_, _) => { if (IsActive || !IsVisible) Loud(); else if (IsMouseOver) until = DateTime.UtcNow.AddSeconds(5); else if (DateTime.UtcNow > until || (_app.Question is null && _app.Answer is null)) Conceal(); };
    }
    void Loud() { _quiet?.Stop(); _quiet = null; }
    public void Reveal()
    {
        if (_app.Locks.Any) return;
        Loud();
        _app.GetReady();
        Sync();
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
        var a = Anchor();
        var d = a is { } r ? Displays.At(r.X + r.W / 2, r.Y + r.H / 2) : Displays.All().First(x => x.Primary);
        var k = d.Scale;
        double w = ActualWidth * k, t = ActualHeight * k, gap = 12 * k;
        var x = a is { } i ? i.X + i.W / 2 - w / 2 : d.Work.Right - w - gap;
        x = Math.Clamp(x, d.Work.X + gap, Math.Max(d.Work.X + gap, d.Work.Right - w - gap));
        // Next to the taskbar, whichever edge it sits on.
        var y = a is { } j && j.Y < d.Bounds.Y + d.Bounds.H / 2 && d.Work.Y > d.Bounds.Y ? d.Work.Y + gap : d.Work.Bottom - t - gap;
        Win32.SetWindowPos(h, 0, (int)x, (int)Math.Max(d.Work.Y + gap, y), 0, 0, 0x0001 | 0x0004 | 0x0010);
        Scroll.MaxHeight = Math.Max(240, d.Work.H / k - 130);
    }

    void Changed(object? s, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AppState.StatusText) or nameof(AppState.Mode) or nameof(AppState.Recent) or nameof(AppState.LiveOn) or nameof(AppState.LiveStarting) or nameof(AppState.NeedsConsent) or nameof(AppState.HearsName) or nameof(AppState.Task) or nameof(AppState.IsBusy) or nameof(AppState.Question) or nameof(AppState.Left) or nameof(AppState.Memory) or nameof(AppState.Workflows)) Sync();
    }

    void Sync()
    {
        Dot.Fill = Theme.Brush(StatusLook.BrushOf(_app.Status, _app.Link));
        foreach (var (m, b) in _modes) b.IsChecked = m == _app.S.Mode;
        KeysNote.Text = _app.HearsName ? $"Say “Hey Freefall, scroll down”, or hold {_app.S.TalkKeys} and talk." : $"Hold {_app.S.TalkKeys} to talk from any app. Try “scroll down”.";
        Live.IsChecked = _app.LiveOn || _app.LiveStarting;
        LiveNote.Text = _app.LiveStarting ? "Starting…" : _app.PhoneTalks ? "Your phone is talking. Switch off to end it." : _app.LiveOn ? "Listening. Just talk." : $"Talk hands free, with {_app.LiveName}";
        LockNote.Text = _app.HasPhone ? "It works on from your phone, and only from there." : AppState.Unlocking;
        ConsentText.Text = Disclosure.FirstRun(_app.AskedRecipients, _app.S.VoiceLocal, _app.S.MemoryOn);
        StopBtn.Visibility = _app.Task is { Ended: null } ? Visibility.Visible : Visibility.Collapsed;
        InsertBtn.IsEnabled = _app.Mode is Mode.Background or Mode.Drive;
        Hint.Text = _app.Question is null ? "Ask Freefall to do something" : "Answer the question";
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
        RecentPanel.Visibility = recent.Count > 0 && !_app.IsBusy ? Visibility.Visible : Visibility.Collapsed;
        RecentList.Items.Clear();
        foreach (var t in recent) RecentList.Items.Add(HistoryWindow.Row(_app, t, compact: true));
    }

    void OnAskChanged(object s, TextChangedEventArgs e)
    {
        Hint.Visibility = Ask.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Send.Visibility = Ask.Text.Trim().Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
    void OnAskKey(object s, KeyEventArgs e) { if (e.Key == Key.Enter) { OnSend(s, e); e.Handled = true; } }
    void OnSend(object s, RoutedEventArgs e)
    {
        var t = Ask.Text;
        if (t.Trim().Length == 0) return;
        Ask.Clear();
        // The panel steps aside first, so the request acts on the app behind it.
        if (_app.S.Covers(_app.Recipients) && _app.Mode is Mode.Background or Mode.Drive) Conceal();
        _app.Submit(t);
    }
    void OnSettings(object s, RoutedEventArgs e) { Conceal(); _app.OpenSettings(); }
    void OnModels(object s, RoutedEventArgs e) { Conceal(); _app.OpenSettings("Models"); }
    void OnFlows(object s, RoutedEventArgs e) { Conceal(); _app.OpenSettings("Workflows"); }
    void OnGoOn(object s, RoutedEventArgs e) { if (_app.Left is not { } u) return; if (_app.Mode is Mode.Background or Mode.Drive) Conceal(); _app.GoOn(u); }
    void OnDropLeft(object s, RoutedEventArgs e) => _app.ForgetLeft();
    void OnMemoryYes(object s, RoutedEventArgs e) { _app.S.MemoryOn = true; _app.MemorySwitched(); _app.Save(); }
    void OnMemoryNo(object s, RoutedEventArgs e) { _app.MemorySwitched(); _app.Save(); }
    void OnHistory(object s, RoutedEventArgs e) { Conceal(); HistoryWindow.Open(_app); }
    void OnQuit(object s, RoutedEventArgs e) { LastEnd.Say("Quit in the panel"); Application.Current.Shutdown(); }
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
