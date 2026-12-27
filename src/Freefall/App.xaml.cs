using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using Freefall.Agent;
using Freefall.Core;
using Freefall.Native;
using Freefall.UI;

namespace Freefall;

public partial class App : Application
{
    Mutex? _one;
    AppState? _app;
    Tray? _tray;
    Flyout? _flyout;
    OnboardingWindow? _onboarding;
    internal bool Bare { get; init; } // tests: styles only

    /// Setup runs this once: Windows checks every new file the first time it is used, and that wait
    /// belongs there and not in the first real start. It reads and writes no user data.
    static void Warm()
    {
        try
        {
            var text = new System.Windows.Controls.TextBox { Text = "Freefall", Style = (Style)Current.Resources[typeof(System.Windows.Controls.TextBox)] };
            var w = new Window { Content = text, Width = 200, Height = 80, Left = -4000, Top = -4000, ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.ToolWindow };
            w.Show();
            w.UpdateLayout();
            w.Close();
            _ = new System.Net.WebSockets.ClientWebSocket();
            BrainProcess.Warm();
        }
        catch (Exception) { /* only a head start: the real start reports what is wrong */ }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (Bare) return;
        if (e.Args.Contains("--warm")) { Warm(); Shutdown(); return; }
        // One Freefall per user (tests with their own data folder may run beside it).
        _one = new Mutex(true, $"Freefall.Windows.{Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Paths.Data)))[..16]}", out var first);
        if (!first)
        {
            Win32.AllowSetForegroundWindow(uint.MaxValue);
            Win32.PostMessageW(0xFFFF, Tray.ShowMessage, 0, 0);
            Shutdown();
            return;
        }
        DispatcherUnhandledException += (_, x) => { Log.Write($"ui: {x.Exception.GetType().Name}: {x.Exception.Message} {string.Join(" < ", (x.Exception.StackTrace ?? "").Split('\n').Take(5).Select(l => l.Trim()))}"); x.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, x) => { Log.Write($"crash: {x.ExceptionObject}"); LastEnd.Say($"a crash ({x.ExceptionObject.GetType().Name})"); _app?.LeaveLocked(); };
        TaskScheduler.UnobservedTaskException += (_, x) => { Log.Write($"task: {x.Exception.InnerException?.Message}"); x.SetObserved(); };

        LastEnd.Begin(Log.AppVersion, System.IO.File.Exists(System.IO.Path.Combine(AppContext.BaseDirectory, "freefall-files.txt")) ? System.IO.File.GetLastWriteTimeUtc(System.IO.Path.Combine(AppContext.BaseDirectory, "freefall-files.txt")) : null);
        Closing.Watch(this, why => { LastEnd.Say(why); Shutdown(); });
        Gamma.Repair();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Gamma.Restore();
        _app = new AppState();
        Theme.Apply(_app.S.Theme);
        var overlay = new Overlay(_app);
        _tray = new Tray(_app);
        _flyout = new Flyout(_app) { Anchor = _tray.Where };
        _tray.Clicked += OpenPanel;
        _tray.Keyed += () => { if (_app.S.Onboarded) _flyout.Toggle(keys: true); else Onboard(); };
        _tray.MenuWanted += Menu;
        _app.FlyoutWanted += OpenPanel2;
        _app.AnswerWanted += () => { if (_app.S.Onboarded && _onboarding is null) _flyout.RevealQuietly(); };
        _app.SettingsWanted += p => SettingsWindow.Open(_app, p, Onboard);
        _app.Start(overlay);
        overlay.Buddy.Begin();
        Log.Write($"started {Log.AppVersion}");
        System.Threading.Tasks.Task.Run(Updates.Tidy);
        if (!_app.S.Onboarded) Onboard();
        else if (!e.Args.Contains("--tray")) _flyout.Reveal();
    }

    void OpenPanel() { if (_app!.S.Onboarded) _flyout!.Toggle(); else Onboard(); }
    void OpenPanel2() { if (_app!.S.Onboarded && _onboarding is null) _flyout!.Reveal(); }

    void Onboard()
    {
        if (_onboarding is null)
        {
            _onboarding = new OnboardingWindow(_app!, () => { _onboarding = null; _flyout!.Reveal(); });
            _onboarding.Closed += (_, _) => _onboarding = null;
        }
        _onboarding.Show();
        _onboarding.Activate();
    }

    void Menu()
    {
        var a = _app!;
        if (a.Locks.Any) return;
        var m = new ContextMenu { Placement = PlacementMode.MousePoint };
        MenuItem Item(string text, Action click, bool on = false, string keys = "") { var i = new MenuItem { Header = text, IsChecked = on, InputGestureText = keys }; i.Click += (_, _) => click(); m.Items.Add(i); return i; }
        Item("Open Freefall", OpenPanel, keys: a.S.OpenKeys);
        Item("Stop everything", () => a.StopAll(), keys: "Esc Esc").IsEnabled = a.IsBusy || a.LiveOn;
        m.Items.Add(new Separator { Margin = new(4), Opacity = 0.3 });
        foreach (var mode in (Mode[])[Mode.DryRun, Mode.Background, Mode.Drive, Mode.Guide]) Item(mode.Title(), () => a.SetMode(mode), a.S.Mode == mode);
        m.Items.Add(new Separator { Margin = new(4), Opacity = 0.3 });
        Item("Lock display, keyboard and mouse", () => a.LockHere(true, true)).IsEnabled = a.S.Onboarded;
        Item("History", () => HistoryWindow.Open(a));
        Item("Settings", () => a.OpenSettings());
        Item("Quit Freefall", () => { LastEnd.Say("Quit in the tray menu"); Shutdown(); });
        // Without this Windows leaves the menu open when the user clicks elsewhere.
        Win32.SetForegroundWindow(_tray!.Handle);
        m.IsOpen = true;
        if (PresentationSource.FromVisual(m) is HwndSource s) Win32.SetForegroundWindow(s.Handle);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_app is not null) LastEnd.Say("quit");
        _tray?.Dispose();
        _app?.Shutdown();
        if (_app is not null) Log.Write("quit");
        base.OnExit(e);
    }
}
