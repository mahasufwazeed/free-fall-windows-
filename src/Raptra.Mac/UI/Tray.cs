using System.ComponentModel;
using Raptra.Agent;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.UI;

/// The raptor in the menu bar, plus the shortcuts that work from any app.
public sealed class Tray : IDisposable
{
    readonly AppState _app;
    readonly TrayIcon _icon = new() { IsVisible = true };
    readonly Dictionary<string, WindowIcon> _icons = [];
    readonly DispatcherTimer _again;
    public event Action? Clicked, Keyed;
    /// Shortcuts that cannot be used. macOS does not say when another program uses them too.
    public static readonly HashSet<string> Taken = [];

    public Tray(AppState app)
    {
        _app = app;
        _icon.Menu = new NativeMenu();
        _icon.Menu.NeedsUpdate += (_, _) => Fill();
        _icon.Clicked += (_, _) => Clicked?.Invoke();
        app.PropertyChanged += (_, e) => { if (e.PropertyName is nameof(AppState.StatusText) or nameof(AppState.Indicator)) Look(); if (e.PropertyName is nameof(AppState.Mode) or nameof(AppState.IsBusy) or nameof(AppState.LiveOn) or nameof(AppState.Locks)) Fill(); };
        app.SettingsChanged += () => { Shortcuts(); Fill(); };
        Fill();
        Look();
        TrayIcon.SetIcons(Avalonia.Application.Current!, [_icon]);
        Shortcuts();
        // macOS lets Raptra see the keys only once the user has allowed it, and that can be at any time.
        _again = new() { Interval = TimeSpan.FromSeconds(2) };
        _again.Tick += (_, _) => Listen();
        _again.Start();
        Listen();
    }

    /// The menu bar draws it in its own colour, light or dark. Beside the raptor stands a sign when it needs a look.
    void Look()
    {
        var look = _app.Status != Status.Idle ? _app.Status : _app.Link == Link.Problem ? Status.Error : _app.LiveOn ? Status.Listening : Status.Idle;
        var name = look is Status.Waiting or Status.Paused or Status.Error ? "look" : look is Status.Idle or Status.Done ? "rest" : "work";
        if (!_icons.TryGetValue(name, out var have)) _icons[name] = have = Draw(name);
        _icon.Icon = have;
        MacOSProperties.SetIsTemplateIcon(_icon, true);
        _icon.ToolTipText = $"Raptra: {_app.StatusText}\n{Disclosure.TrayTitle(_app.S.PrivateMode, _app.PrivateAppName, _app.Recipients, _app.IsBusy || _app.LiveOn)}";
    }
    static WindowIcon Draw(string name)
    {
        const int n = 44;
        var bmp = new Avalonia.Media.Imaging.RenderTargetBitmap(new(n, n));
        using (var d = bmp.CreateDrawingContext())
        using (d.PushTransform(new ScaleTransform(n / 100.0, n / 100.0).Value * new TranslateTransform(0, -2).Value))
        {
            d.DrawGeometry(Brushes.Black, null, RaptorMark.SmallWing);
            if (name != "rest") d.DrawGeometry(Brushes.Black, null, RaptorMark.SmallEyes);
            if (name == "look") d.DrawGeometry(Brushes.Black, null, Geometry.Parse("M80 72 H94 L91 92 H83 Z M82 95 H92 V104 H82 Z"));
        }
        using var ms = new System.IO.MemoryStream();
        bmp.Save(ms, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        ms.Position = 0;
        return new(ms);
    }

    void Fill()
    {
        var m = _icon.Menu!;
        m.Items.Clear();
        if (_app.Locks.Any) { m.Items.Add(new NativeMenuItem(_app.Locks.Say()) { IsEnabled = false }); return; }
        void Item(string text, Action click, bool on = false, bool can = true)
        {
            var i = new NativeMenuItem(Host.Here(text)) { IsEnabled = can };
            if (on) (i.ToggleType, i.IsChecked) = (MenuItemToggleType.CheckBox, true);
            i.Click += (_, _) => click();
            m.Items.Add(i);
        }
        Item("Open Raptra", () => Clicked?.Invoke());
        Item("Stop everything (Esc Esc)", () => _app.StopAll(), can: _app.IsBusy || _app.LiveOn);
        m.Items.Add(new NativeMenuItemSeparator());
        foreach (var mode in (Mode[])[Mode.DryRun, Mode.Background, Mode.Drive, Mode.Guide]) Item(mode.Title(), () => _app.SetMode(mode), _app.S.Mode == mode);
        m.Items.Add(new NativeMenuItemSeparator());
        Item("Lock display, keyboard and mouse", () => _app.LockHere(true, true), can: _app.S.Onboarded);
        Item("History", () => HistoryWindow.Open(_app));
        Item("Settings", () => _app.OpenSettings());
        Item("Quit Raptra", () => { LastEnd.Say("Quit in the menu"); Application.Current.Shutdown(); });
    }

    // Shortcuts. The watcher that sees Esc Esc sees them, too, and keeps them from the app in front.

    readonly record struct Combo(ushort Code, ulong Flags);
    const ulong All = MacKeys.Shift | MacKeys.Control | MacKeys.Option | MacKeys.Command;
    Combo? _talk, _open, _stop;
    Hooks? _on;

    static Combo? Parse(string keys)
    {
        ulong flags = 0;
        ushort? code = null;
        foreach (var p in keys.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            switch (p.ToLowerInvariant())
            {
                case "ctrl": flags |= MacKeys.Control; break;
                case "alt": flags |= MacKeys.Option; break;
                case "shift": flags |= MacKeys.Shift; break;
                case "win" or "cmd": flags |= MacKeys.Command; break;
                case var k: try { code = MacKeys.Code(k).Code; } catch (LineException) { return null; } break;
            }
        return code is { } c ? new(c, flags) : null;
    }
    void Shortcuts()
    {
        Taken.Clear();
        Combo? Of(string keys) { if (keys.Length == 0) return null; var c = Parse(keys); if (c is null) { Taken.Add(keys); Log.Write($"shortcut {keys} is not on this keyboard"); } return c; }
        (_talk, _open, _stop) = (Of(_app.S.TalkKeys), Of(_app.S.OpenKeys), Of(_app.S.StopKeys));
    }
    void Listen()
    {
        if (_on is not null || Lib.Allowed(Lib.Right.Accessibility, 0) != 1 || !_app.WatchHands()) return;
        _on = _app.Hooks;
        _on!.Mine = Pressed;
        _again.Stop();
    }
    /// On the watcher's thread: says at once whether the key is Raptra's, and does the rest later.
    bool Pressed(ushort code, ulong flags, bool down)
    {
        var k = new Combo(code, flags & All);
        if (!down) { if (code == _talk?.Code) Dispatcher.UIThread.Post(_app.TalkUp); return true; }
        Action? then = k == _talk ? _app.TalkDown : k == _open ? () => Keyed?.Invoke() : k == _stop ? () => _app.StopAll() : null;
        if (then is null) return false;
        if (_held != code || Environment.TickCount64 - _at > 700) Dispatcher.UIThread.Post(then); // not again while it is held
        (_held, _at) = (code, Environment.TickCount64);
        return true;
    }
    int _held = -1;
    long _at;

    public void Dispose() { _again.Stop(); if (_on is not null) _on.Mine = null; _icon.IsVisible = false; _icon.Dispose(); }
}
