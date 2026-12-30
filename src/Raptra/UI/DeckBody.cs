using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Raptra.Agent;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.UI;

/// What the deck shows and does. How it opens and where it lies is the business of each system.
public partial class Deck
{
    readonly AppState _app;
    readonly Dictionary<Mode, RadioButton> _modes = [];
    /// For someone who has not asked for anything yet. They need no model.
    static readonly string[] Tries = ["Open Calculator", "What is 15 percent of 240?", "Set a timer for 5 minutes", "Volume 30"];

    void Build()
    {
        foreach (var m in (Mode[])[Mode.DryRun, Mode.Background, Mode.Drive, Mode.Guide])
        {
            var sign = new TextBlock { Text = m switch { Mode.DryRun => "\uE7B3", Mode.Background => "\uED1A", Mode.Drive => "\uE945", _ => "\uE7BE" }, FontFamily = Ui.Signs, FontSize = 15, Margin = new(0, 0, 0, 3), HorizontalAlignment = HorizontalAlignment.Left };
            var b = new RadioButton { Content = Ui.Column(sign, new TextBlock { Text = m.Title() }), Style = Ui.Style("Stance"), GroupName = "mode", ToolTip = m.Note() };
            AutomationProperties.SetName(b, m.Title());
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
        Skin.Changed += Sync;
        _app.PropertyChanged += Changed;
        _app.SettingsChanged += Sync;
        _app.FlowsChanged += Sync;
        // Nobody could close it, and on the phone it would cover what is behind it.
        _app.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(AppState.Locks) && _app.Locks.Any) Conceal(); };
        _app.HeardUnsure += t => { Reveal(); Ask.Text = t; Ask.SelectAll(); };
    }

    DispatcherTimer? _quiet;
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

    void Changed(object? s, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppState.Pack)) SyncPack();
        if (e.PropertyName == nameof(AppState.Habit)) SyncHabit();
        if (e.PropertyName is nameof(AppState.Lesson) or nameof(AppState.RowsWork)) SyncLesson();
        if (e.PropertyName is nameof(AppState.StatusText) or nameof(AppState.Mode) or nameof(AppState.Recent) or nameof(AppState.LiveOn) or nameof(AppState.LiveStarting) or nameof(AppState.NeedsConsent) or nameof(AppState.HearsName) or nameof(AppState.Task) or nameof(AppState.IsBusy) or nameof(AppState.Question) or nameof(AppState.Left) or nameof(AppState.Memory) or nameof(AppState.Workflows)) Sync();
    }

    void Sync()
    {
        Dot.Fill = Skin.Brush(StatusLook.BrushOf(_app.Status, _app.Link));
        Face.State = _app.Status;
        Face.InvalidateVisual();
        foreach (var (m, b) in _modes) b.IsChecked = m == _app.S.Mode;
        KeysNote.Text = _app.HearsName ? $"Say “Hey Raptra” and what you want, or hold {Host.Keys(_app.S.TalkKeys)} and talk." : $"Hold {Host.Keys(_app.S.TalkKeys)} to talk from any app.";
        Live.IsChecked = _app.LiveOn || _app.LiveStarting;
        LiveNote.Text = _app.LiveStarting ? "Starting…" : _app.PhoneTalks ? "Your phone is talking. Switch off to end it." : _app.LiveOn ? "Listening. Just talk." : $"Back and forth, with {_app.LiveName}";
        LockNote.Text = _app.HasPhone ? "It works on from your phone, and only from there." : Host.Here(AppState.Unlocking);
        ConsentText.Text = Disclosure.FirstRun(_app.AskedRecipients, _app.S.VoiceLocal, _app.S.MemoryOn);
        StopBtn.Visibility = _app.Task is { Ended: null } ? Visibility.Visible : Visibility.Collapsed;
        InsertBtn.IsEnabled = _app.Mode is Mode.Background or Mode.Drive;
        Hint.Text = _app.Question is null ? "What should Raptra do?" : "Answer the question";
        var left = _app.Left;
        LeftCard.Visibility = left is null ? Visibility.Collapsed : Visibility.Visible;
        if (left is not null) LeftText.Text = $"{(left.Title.Length > 140 ? left.Title[..140] + "…" : left.Title)}\n{(left.Steps.Count > 1 ? $"{left.Done} of {left.Steps.Count + left.Then.Count} parts done. " : "")}{left.Summary}";
        WatchCard.Visibility = _app.Vigils.All.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        WatchList.Children.Clear();
        foreach (var v in _app.Vigils.All)
        {
            var end = Ui.Button("End", () => _app.Unwatch(v.Id), "Ghost");
            AutomationProperties.SetName(end, $"Stop keeping watch: {v.Line}");
            var row = SettingsWindow.Row(v.Line, v.Seen.Length > 0 ? v.Seen : null, end);
            row.Margin = new(0, 6, 0, 0);
            WatchList.Children.Add(row);
        }
        SyncPack();
        SyncLesson();
        SyncHabit();
        MemoryCard.Visibility = _app.OffersMemory && !_app.IsBusy && !_app.NeedsConsent ? Visibility.Visible : Visibility.Collapsed;
        FlowPanel.Visibility = _app.Workflows.All.Count > 0 && !_app.IsBusy ? Visibility.Visible : Visibility.Collapsed;
        FlowList.Children.Clear();
        foreach (var w in _app.Workflows.All.Take(6))
        {
            var b = Ui.Button(w.Name, () => { if (_app.Mode is Mode.Background or Mode.Drive) Conceal(); _app.Run(w); }, "ButtonBase", new(0, 0, 6, 6));
            b.ToolTip = string.Join("\n", w.Steps);
            AutomationProperties.SetName(b, $"Run {w.Name}");
            FlowList.Children.Add(b);
        }
        var recent = _app.Recent;
        TryPanel.Visibility = recent.Count == 0 && !_app.IsBusy && _app.Task is null && _app.Answer is null && _app.Workflows.All.Count == 0 && !_app.NeedsConsent ? Visibility.Visible : Visibility.Collapsed;
        RecentPanel.Visibility = recent.Count > 0 && !_app.IsBusy ? Visibility.Visible : Visibility.Collapsed;
        RecentList.Items.Clear();
        foreach (var t in recent) RecentList.Items.Add(HistoryWindow.Row(_app, t, compact: true));
    }

    /// The pack while it is out, and what it brought back until the user puts it away.
    void SyncPack()
    {
        PackCard.Visibility = _app.Pack is null ? Visibility.Collapsed : Visibility.Visible;
        if (_app.Pack is not { } p) return;
        PackTitle.Text = p.Title.Length > 0 ? $"The pack: {p.Title}" : "The pack";
        PackLine.Text = _app.PackOut ? p.Line : p.Table is { } t ? $"{p.Line}\n{System.IO.Path.GetFileName(t)}" : p.Answer;
        PackOpen.Visibility = !_app.PackOut && p.Table is not null ? Visibility.Visible : Visibility.Collapsed;
        PackEnd.Content = _app.PackOut ? "Call it back" : "Close";
        PackDots.Show(p.Rows);
        AutomationProperties.SetName(PackDots, p.Line);
    }
    /// While Raptra watches, what it has learned, and the rows of a table that are left.
    void SyncLesson()
    {
        var (watching, lesson, work) = (_app.Learning, _app.Lesson, _app.RowsWork);
        LessonCard.Visibility = watching || lesson is not null || work is not null ? Visibility.Visible : Visibility.Collapsed;
        var stuck = work is { Going: false, Trouble: not null };
        LessonTitle.Text = watching ? "Watching what you do" : work is not null ? $"The rows of “{work.Table}”" : "What you showed me";
        LessonLines.Text = watching ? _app.LessonSteps == 0 ? "Do it once, in any app. What you type into a password field stays with you." : $"{_app.LessonSteps} {(_app.LessonSteps == 1 ? "step" : "steps")} so far."
            : work is not null ? work.Said + "." : lesson is null ? "" : string.Join("\n", lesson.Lines.Select((l, i) => $"{i + 1}.  {char.ToUpperInvariant(l[0])}{l[1..]}"));
        var left = watching || work is not null || lesson is null ? [] : lesson.Left;
        LessonLeft.Text = watching || work is not null ? "" : (left.Count > 0 ? "Left out: " + string.Join(". ", left) + ".\n" : "") + "Say “do that for every row in …” with the name of a table, or “call it …” to keep it.";
        LessonLeft.Visibility = LessonLeft.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        LessonYes.Content = watching ? "Done" : stuck ? $"Go on with row {work!.Line}" : "Do it again";
        LessonYes.Visibility = work is { Going: true } ? Visibility.Collapsed : Visibility.Visible;
        LessonSkip.Visibility = stuck ? Visibility.Visible : Visibility.Collapsed;
        LessonNo.Content = watching ? "Stop" : work is { Going: true } ? "Stop" : work is not null ? "Close" : "Forget it";
    }
    void SyncHabit()
    {
        HabitCard.Visibility = _app.Habit is null ? Visibility.Collapsed : Visibility.Visible;
        if (_app.Habit is not { } h) return;
        HabitText.Text = $"You asked for this on {h.Seen} days, always at about the same time: {h.What}. From now on: {char.ToLowerInvariant(h.When[0])}{h.When[1..]}, while Raptra is on. You can change it in Settings > Workflows.";
    }
    void OnHabitYes(object s, RoutedEventArgs e) => _app.TakeHabit();
    void OnHabitNo(object s, RoutedEventArgs e) => _app.LeaveHabit();

    void OnLessonYes(object s, RoutedEventArgs e) { if (_app.Learning) _app.LessonDone(); else if (_app.RowsWork is { Going: false, Trouble: not null }) _app.GoOnWithRows(false); else _app.LessonAgain(); }
    void OnLessonSkip(object s, RoutedEventArgs e) => _app.GoOnWithRows(true);
    void OnLessonNo(object s, RoutedEventArgs e) { if (_app.RowsWork is { Going: true }) _app.StopAll("a click"); else if (_app.RowsWork is not null) _app.PutRowsAway(); else _app.ForgetLesson(); }

    void OnPackOpen(object s, RoutedEventArgs e) => _app.OpenPackTable();
    void OnPackEnd(object s, RoutedEventArgs e) { if (_app.PackOut) _app.StopPack(); else _app.PutPackAway(); }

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
        b.Content = Feel.Copy(text) ? "Copied" : "Try again";
        await System.Threading.Tasks.Task.Delay(1400);
        b.Content = was;
    }
}
