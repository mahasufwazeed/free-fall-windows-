using System.IO;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Raptra.Agent;
using Raptra.Core;
using Raptra.Native;
using Raptra.UI;

namespace Raptra;

public partial class App : Avalonia.Application
{
    AppState? _app;
    Tray? _tray;
    Deck? _deck;
    OnboardingWindow? _onboarding;
    /// Tests: the look only.
    internal static bool Bare;

    public override void Initialize() { UI.Names.HideSigns(); AvaloniaXamlLoader.Load(this); }

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        if (Bare || ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime life) return;
        life.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        TheApp.End = () => life.Shutdown();
        Dispatcher.UIThread.UnhandledException += (_, x) => { Log.Write($"ui: {x.Exception.GetType().Name}: {x.Exception.Message} {string.Join(" < ", (x.Exception.StackTrace ?? "").Split('\n').Take(5).Select(l => l.Trim()))}"); x.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, x) => { Log.Write($"crash: {x.ExceptionObject}"); LastEnd.Say($"a crash ({x.ExceptionObject.GetType().Name})"); _app?.LeaveLocked(); };
        TaskScheduler.UnobservedTaskException += (_, x) => { Log.Write($"task: {Log.Fault(x.Exception.InnerException ?? x.Exception)}"); x.SetObserved(); };

        Log.Write($"accessibility: {Lib.AxOwn()}");
        LastEnd.Begin(Log.AppVersion, null);
        _app = new AppState();
        Skin.Apply(_app.S.Theme);
        PlatformSettings!.ColorValuesChanged += (_, _) => { if (_app.S.Theme == "System") Skin.Apply("System"); };
        var overlay = new Overlay(_app);
        _tray = new Tray(_app);
        _deck = new Deck(_app);
        _tray.Clicked += () => { if (_app.S.Onboarded) _deck.Reveal(); else Onboard(); };
        _tray.Keyed += () => { if (_app.S.Onboarded) _deck.Toggle(keys: true); else Onboard(); };
        // A click on the raptor in the Dock, or a second start.
        if (this.TryGetFeature<IActivatableLifetime>() is { } active) active.Activated += (_, e) => { if (e.Kind == ActivationKind.Reopen) _app.ShowDeck(); };
        _app.DeckWanted += () => { if (_app.S.Onboarded && _onboarding is null) _deck.Reveal(); };
        _app.AnswerWanted += () => { if (_app.S.Onboarded && _onboarding is null) _deck.RevealQuietly(); };
        _app.SettingsWanted += p => SettingsWindow.Open(_app, p, Onboard);
        _app.Start(overlay);
        overlay.Companion.Begin();
        Log.Write($"started {Log.AppVersion} on macOS {Environment.OSVersion.Version}");
        System.Threading.Tasks.Task.Run(Updates.Tidy);
        life.ShutdownRequested += (_, _) => Leave("macOS shuts down, or Quit");
        life.Exit += (_, _) => Leave("quit");
        Renew(_app.S);
        // Without its hands and eyes it can do nothing, so that comes first, also after an update.
        if (!_app.S.Onboarded) Onboard();
        else if (!_app.S.FewerRights && (Lib.Allowed(Lib.Right.Accessibility, 0) != 1 || Lib.Allowed(Lib.Right.Screen, 0) != 1)) Onboard(only: true);
        else if (life.Args?.Contains("--tray") != true) _deck.Reveal();
    }

    bool _left;
    void Leave(string why)
    {
        if (_left) return;
        _left = true;
        LastEnd.Say(why);
        _tray?.Dispose();
        _app?.Shutdown();
        Log.Write("quit");
    }

    /// macOS allows things to one build of a program that is not registered with Apple. After an update its settings still show
    /// the switch as on, yet it counts for nothing, and switching it off and on is the only way out. So what does not count any more is
    /// taken off the list once for each build, and macOS asks as if for the first time. It never opens anything.
    static void Renew(Settings s)
    {
        if (Environment.ProcessPath is not { } me || !me.EndsWith(".app/Contents/MacOS/Raptra")) return;
        var build = $"{Log.AppVersion} {File.GetLastWriteTimeUtc(me):yyyyMMddHHmmss}";
        if (s.AllowedBuild == build) return;
        if (s.Onboarded || s.AllowedBuild.Length > 0)
            foreach (var (right, name) in new[] { (Lib.Right.Accessibility, "Accessibility"), (Lib.Right.Screen, "ScreenCapture"), (Lib.Right.Microphone, "Microphone"), (Lib.Right.Speech, "SpeechRecognition") })
                if (Lib.Allowed(right, 0) == 0) Log.Write($"macOS will ask for {name} again: {SystemControl.Forget(name)}");
        (s.AllowedBuild, s.FewerRights) = (build, false);
        s.Save();
    }

    void Onboard() => Onboard(false);
    void Onboard(bool only)
    {
        if (_onboarding is null)
        {
            _onboarding = new OnboardingWindow(_app!, () => { _onboarding = null; _deck!.Reveal(); }, only);
            _onboarding.Closed += (_, _) => _onboarding = null;
        }
        _onboarding.Show();
        _onboarding.Activate();
    }
}
