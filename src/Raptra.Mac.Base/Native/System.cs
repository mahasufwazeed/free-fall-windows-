using System.Diagnostics;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text.Json;
using Raptra.Core;

namespace Raptra.Native;

/// A Mac has nothing that ends a program with the one that started it. The brain does it by itself: it stops when its input closes.
public static class ChildJob { public static void Add(Process p) { } }

/// API keys and the secrets of the phones, in the Keychain of macOS.
public static class KeyVault
{
    public static readonly string Vault = Environment.GetEnvironmentVariable("RAPTRA_VAULT") is { Length: > 0 } v ? v : "Raptra";
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string?> Known = new();
    static string Id(string name, string? vault) => $"{vault ?? Vault}\n{name}";

    public static bool Save(string name, string value, string? vault = null)
    {
        if (Lib.KeySave(vault ?? Vault, name, value) != 1) return false;
        Known[Id(name, vault)] = value;
        return true;
    }
    /// Asked for often, and macOS may put a question on the screen each time: so it is asked once.
    public static string? Read(string name, string? vault = null) => Known.GetOrAdd(Id(name, vault), _ => Lib.KeyRead(vault ?? Vault, name));
    public static bool Has(string name) => Read(name) is { Length: > 0 };
    public static void Delete(string name, string? vault = null) { Lib.KeyDelete(vault ?? Vault, name); Known[Id(name, vault)] = null; }
    public static List<string> Names(string vault) => [.. Lib.KeyNames(vault)?.EnumerateArray().Select(e => e.GetString() ?? "") ?? []];
}

public static class Startup
{
    public static bool On => Lib.Login(-1) == 1;
    /// A Raptra with a folder of its own is a test, or is carried around: it does not touch what starts with the Mac.
    public static void Set(bool on, bool asked = false) { if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("RAPTRA_DATA"))) Lib.Login(on ? 1 : 0); }
    /// The user has to allow it in System Settings > General > Login Items.
    public static bool Barred => false;
}

public static unsafe class Moments
{
    static Action? _locked, _unlocked, _woke, _sleeps;
    public static event Action? LayoutChanged;
    public static void Watch(Action locked, Action unlocked, Action woke, Action sleeps) { (_locked, _unlocked, _woke, _sleeps) = (locked, unlocked, woke, sleeps); Lib.Watch(&Seen); }
    [UnmanagedCallersOnly]
    static void Seen(int what) { try { (what switch { 1 => _locked, 2 => _unlocked, 3 => _woke, 5 => _sleeps, _ => LayoutChanged })?.Invoke(); } catch (Exception e) { Log.Write($"moments: {e.Message}"); } }
    public static void Awake(bool system, bool display) => Lib.Awake(display ? 1 : 0, system ? 1 : 0);
    /// Plugged in, or a Mac without a battery.
    public static bool Mains
    {
        get
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo("/usr/bin/pmset", ["-g", "ps"]) { UseShellExecute = false, RedirectStandardOutput = true });
                return p?.StandardOutput.ReadToEnd().Contains("Battery Power") == false;
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; }
        }
    }
    public static bool Handles(string scheme) => Lib.Handles(scheme) == 1;
}

/// macOS keeps its secure screens to itself, and has no windows that run with more rights than Raptra.
public static class Desk
{
    public static bool Secure => false;
    public static bool Admins => true;
    public static bool Admin(uint pid) => false;
    public static bool Away(nint window) => false;
    public static bool Touch => false;
}

/// On a Mac Raptra's cover lies above everything, so the colours of the display need no change.
public static class Gamma
{
    public static bool Works => true;
    public static void Restore(string? device = null) { }
    public static void Repair() { }
}

public static class AppIcons
{
    public static byte[]?[] Of(IReadOnlyList<string> paths, int edge) => [.. paths.Select(p => Lib.Icon(p, edge))];
}

/// `open "Notes"`: apps from the Applications folders, the user's own folders, and web addresses. Nothing else.
public static class Opener
{
    static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    static readonly Dictionary<string, string> Folders = new(StringComparer.OrdinalIgnoreCase)
    {
        ["documents"] = "Documents", ["my documents"] = "Documents", ["desktop"] = "Desktop", ["pictures"] = "Pictures", ["photos folder"] = "Pictures", ["music folder"] = "Music", ["movies"] = "Movies", ["videos"] = "Movies", ["home"] = "", ["downloads"] = "Downloads",
    };
    static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["chrome"] = "Google Chrome", ["edge"] = "Microsoft Edge", ["explorer"] = "Finder", ["file explorer"] = "Finder", ["files"] = "Finder", ["vs code"] = "Visual Studio Code", ["vscode"] = "Visual Studio Code", ["code"] = "Visual Studio Code",
        ["settings"] = "System Settings", ["system preferences"] = "System Settings", ["windows settings"] = "System Settings", ["mac settings"] = "System Settings", ["cmd"] = "Terminal", ["command prompt"] = "Terminal", ["powershell"] = "Terminal",
        ["store"] = "App Store", ["calc"] = "Calculator", ["word"] = "Microsoft Word", ["excel"] = "Microsoft Excel", ["powerpoint"] = "Microsoft PowerPoint", ["outlook"] = "Microsoft Outlook", ["notepad"] = "TextEdit", ["task manager"] = "Activity Monitor",
    };
    public static IEnumerable<string> Short => Aliases.Keys.Concat(Folders.Keys);
    static List<(string Name, string Id)>? _apps;
    static DateTime _read;
    static readonly Lock Reading = new();

    public static List<(string Name, string Id)> Apps(double seconds = 300)
    {
        lock (Reading)
        {
            if (_apps is { Count: > 0 } && DateTime.UtcNow - _read < TimeSpan.FromSeconds(seconds)) return _apps;
            if (Lib.Apps()?.EnumerateArray().Select(a => (a.Str("name"), a.Str("path"))).ToList() is { Count: > 0 } all) (_apps, _read) = (all, DateTime.UtcNow);
            return _apps ?? [];
        }
    }

    static string Norm(string s) => string.Concat(s.ToLowerInvariant().Where(c => char.IsLetterOrDigit(c) || c == ' ')).Trim();

    public static (string Name, string Id)? FindApp(string name)
    {
        var n = name.Trim();
        foreach (var end in (string[])[".app", ".exe", " app"]) if (n.EndsWith(end, StringComparison.OrdinalIgnoreCase)) n = n[..^4];
        var want = Norm(Aliases.GetValueOrDefault(n, n));
        if (want.Length == 0) return null;
        var apps = Apps();
        (string, string)? First(Func<string, bool> f) { var h = apps.Where(a => f(Norm(a.Name))).OrderBy(a => a.Name.Length).FirstOrDefault(); return h.Name is null ? null : h; }
        return First(a => a == want) ?? First(a => a.StartsWith(want + " ")) ?? First(a => a.EndsWith(" " + want)) ?? (want.Length >= 4 ? First(a => a.Contains(want)) : null);
    }

    public static string? Known(string name)
    {
        var n = Norm(name);
        if (n.Length < 2) return null;
        if (System.Text.RegularExpressions.Regex.IsMatch(name, @"^(?:[a-z0-9-]+\.)+[a-z]{2,}(?:/\S*)?$")) return "https://" + name;
        if (Folders.ContainsKey(n)) return n;
        var want = Norm(Aliases.GetValueOrDefault(n, n));
        var apps = Apps().Select(a => a.Name).OrderBy(a => a.Length).ToList();
        if (apps.FirstOrDefault(a => Norm(a) == want) is { } exact) return exact;
        if (Quick.Sites.TryGetValue(n, out var url)) return url;
        if (Titled(name, true) is not null || Titled(name, false) is not null) return name;
        return apps.FirstOrDefault(a => Norm(a).StartsWith(want + " ")) ?? apps.FirstOrDefault(a => Norm(a).EndsWith(" " + want));
    }

    static string? Folder(string name)
    {
        var n = name.Trim().TrimEnd('/');
        if (n.EndsWith(" folder", StringComparison.OrdinalIgnoreCase) && !Folders.ContainsKey(n)) n = n[..^7];
        if (n.StartsWith("my ", StringComparison.OrdinalIgnoreCase) && !Folders.ContainsKey(n)) n = n[3..];
        if (Folders.TryGetValue(n, out var f)) return Path.Combine(Home, f);
        var p = name.Trim();
        if (p.StartsWith("~/")) p = Path.Combine(Home, p[2..]);
        // A folder only: never a file, never a program (an app is a folder too), never a network path.
        return p.StartsWith('/') && !p.StartsWith("//") && !p.StartsWith("/Volumes") && Directory.Exists(p) && !Directory.Exists(Path.Combine(p, "Contents")) ? p : null;
    }

    static Uri? Web(string s)
    {
        s = s.Trim();
        if (s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || s.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return Uri.TryCreate(s, UriKind.Absolute, out var u) && u.Host.Length > 0 && u.UserInfo.Length == 0 ? u : throw new LineException("open_invalid_url");
        return s.Contains("://") ? throw new LineException("open_invalid_url") : null;
    }

    public static string Kind(string name) => Web(name) is not null ? "url" : Folder(name) is not null ? "folder" : Titled(name, true) is not null || FindApp(name) is not null || Titled(name, false) is not null ? "app" : throw new LineException("open_not_found");

    public static List<AppEntry> List(double seconds = 300) => AppList.Of(Apps(seconds));
    public static AppEntry? ById(string id) => List().Find(a => a.Id == id);
    public static (string Kind, string What)? OpenApp(string path)
    {
        if (List().Find(a => a.Path == path) is not { } app) return null;
        Shell(app.Path);
        return ("app", app.Name);
    }

    public static (string Kind, string What) Open(string name, Binding? only)
    {
        if (only is { } b)
        {
            var target = Norm(name);
            if (target != Norm(Processes.Exe(b.Pid)) && target != Norm(Processes.Name(b.Pid))) throw new LineException("off_target_app");
            var w = WindowList.All().FirstOrDefault(w => w.Pid == b.Pid && !w.Tool) ?? throw new LineException("open_failed");
            Desktop.Activate(w.Hwnd);
            return ("app", Processes.Name(b.Pid));
        }
        if (Web(name) is { } url) { Shell(url.AbsoluteUri); return ("url", url.Host); }
        if (Folder(name) is { } dir) { Shell(dir); return ("folder", Path.GetFileName(dir)); }
        if (Titled(name, true) is { } exact) { Desktop.Activate(exact); return ("app", name.Trim()); }
        if (FindApp(name) is not { } app)
        {
            if (Titled(name, false) is not { } like) throw new LineException("open_not_found");
            Desktop.Activate(like);
            return ("app", name.Trim());
        }
        Shell(app.Id); // macOS brings a running app to the front by itself
        return ("app", app.Name);
    }

    static nint? Titled(string name, bool whole)
    {
        var want = Norm(name);
        if (want.Length < 3) return null;
        foreach (var w in WindowList.All())
            if (!w.Tool && w.Title.Length > 0 && !WindowList.IsShell(w.Class) && w.Pid != Processes.Self
                && (whole ? Norm(w.Title) == want : w.Title.Split([" - ", " – ", " — ", " | "], StringSplitOptions.None).Any(t => Norm(t) == want))) return w.Hwnd;
        return null;
    }

    public static void Shell(string target) { if (Lib.Open(target) != 1) throw new LineException("open_failed"); }
}

/// Volume, media, windows, power and the rest that needs no app.
public static class SystemControl
{
    static LineException No(string why) => new($"open_failed: {why}");
    /// `RAPTRA_POWER=pretend`: nothing ends the session. `RAPTRA_PC=pretend`: nothing of the Mac is changed at all. For tests.
    static readonly bool Still = Environment.GetEnvironmentVariable("RAPTRA_PC") == "pretend", Pretend = Still || Environment.GetEnvironmentVariable("RAPTRA_POWER") == "pretend";
    public static string? ShotsTo;

    public static int Volume => Lib.Volume(-1) is var v and >= 0 ? v : throw No("this Mac plays no sound right now");
    public static bool Muted => Lib.Mute(-1) == 1;
    static string SetVolume(int v) { v = Math.Clamp(v, 0, 100); if (Lib.Volume(v) < 0) throw No("the volume of this output cannot be set here"); if (v > 0) Lib.Mute(0); return $"Volume {v}%"; }
    static string Mute(bool on) => Lib.Mute(on ? 1 : 0) >= 0 ? on ? "Sound off" : "Sound on" : throw No("the volume of this output cannot be set here");
    public static int? BrightnessNow() => Lib.Brightness(-1) is var b and >= 0 ? b : null;
    static string Brightness(int? to, int by) => BrightnessNow() is { } now && Lib.Brightness(Math.Clamp(to ?? now + by, 1, 100)) is var set and >= 0 ? $"Brightness {set}%" : throw No("macOS cannot set the brightness of this screen");

    static string Window(nint h, Do what)
    {
        if (h == 0 || !Desktop.IsWindow(h)) throw No("no window is open in front");
        var name = Processes.Name(WindowList.OwnerOf(h).Pid);
        bool Until(Func<bool> done) { for (var i = 0; i < 60; i++) { if (done()) return true; Thread.Sleep(15); } return false; }
        LineException Stuck() => No($"{name} did not react");
        var r = WindowList.All().FirstOrDefault(w => w.Hwnd == h)?.Rect ?? default;
        var work = Displays.At(r.X + r.W / 2, r.Y + r.H / 2).Work;
        bool At(RectD to) => Desktop.Do(h, Lib.Move.Frame, to) && Until(() => WindowList.All().FirstOrDefault(w => w.Hwnd == h)?.Rect is { } now && Math.Abs(now.X - to.X) < 6 && Math.Abs(now.Y - to.Y) < 6);
        switch (what)
        {
            case Do.Minimise: return Desktop.Do(h, Lib.Move.Minimise) && Until(() => Desktop.IsIconic(h)) ? $"{name} minimised" : throw Stuck();
            case Do.Maximise: if (!Large.ContainsKey(h)) Large[h] = r; return At(work) ? $"{name} maximised" : throw Stuck();
            case Do.Restore: return Desktop.Do(h, Lib.Move.Restore) && (!Large.Remove(h, out var was) || At(was)) ? $"{name} restored" : throw Stuck();
            case Do.CloseWindow:
                if (!Desktop.Do(h, Lib.Move.Close)) throw Stuck();
                return Until(() => !Desktop.IsWindow(h) || WindowList.All().FirstOrDefault(w => w.Hwnd == h) is not { OnScreen: true }) ? $"{name} closed" : $"{name} was asked to close and is still open. It may be asking about unsaved work";
        }
        return At(new(work.X + (what == Do.SnapRight ? work.W / 2 : 0), work.Y, work.W / 2, work.H)) ? $"{name} on the {(what == Do.SnapRight ? "right" : "left")}" : throw Stuck();
    }
    /// Where windows were before they were made large.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<nint, RectD> Large = new();
    static bool Remove(this System.Collections.Concurrent.ConcurrentDictionary<nint, RectD> d, nint h, out RectD r) => d.TryRemove(h, out r);

    static string Norm(string s) => string.Concat(s.ToLowerInvariant().Where(char.IsLetterOrDigit));
    static List<AppWindow> Open => [.. WindowList.All().Where(w => !w.Tool && !WindowList.IsShell(w.Class) && w.Pid != Processes.Self)];

    /// Quits it the way Command+Q does: an app with unsaved work asks first.
    public static string CloseApp(string app)
    {
        var want = Norm(app);
        var pids = Open.Where(w => want.Length > 0 && (Norm(Processes.Name(w.Pid)) == want || Norm(Processes.Exe(w.Pid)) == want)).Select(w => w.Pid).Distinct().ToList();
        if (pids.Count == 0) throw No($"{app} is not open");
        foreach (var p in pids) if (Processes.Bind(p) is { } b) { Lib.WindowDo((int)b.Pid, 0, Lib.Move.Close, 0, 0, 0, 0); }
        for (var i = 0; i < 100; i++) { if (pids.All(p => Processes.StartTime(p) is null)) return $"{app} closed"; Thread.Sleep(25); }
        return $"{app} was asked to close and is still open. It may be asking about unsaved work";
    }
    public static string? RunningApp(string name)
    {
        var want = Norm(name);
        if (want.Length < 2) return null;
        var names = Open.Select(w => (Name: Processes.Name(w.Pid), Exe: Processes.Exe(w.Pid))).Distinct().ToList();
        var hit = names.FirstOrDefault(n => Norm(n.Name) == want || Norm(n.Exe) == want);
        return hit.Name ?? names.FirstOrDefault(n => n.Name.ToLowerInvariant().Split(' ').Any(w => Norm(w) == want)).Name;
    }

    static readonly Dictionary<string, string> Panes = new()
    {
        ["bluetooth"] = "com.apple.BluetoothSettings", ["wifi"] = "com.apple.wifi-settings-extension", ["network"] = "com.apple.Network-Settings.extension", ["internet"] = "com.apple.Network-Settings.extension", ["display"] = "com.apple.Displays-Settings.extension",
        ["screen"] = "com.apple.Displays-Settings.extension", ["sound"] = "com.apple.Sound-Settings.extension", ["audio"] = "com.apple.Sound-Settings.extension", ["volume"] = "com.apple.Sound-Settings.extension", ["battery"] = "com.apple.Battery-Settings.extension",
        ["power"] = "com.apple.Battery-Settings.extension", ["update"] = "com.apple.Software-Update-Settings.extension", ["windows update"] = "com.apple.Software-Update-Settings.extension", ["privacy"] = "com.apple.settings.PrivacySecurity.extension",
        ["mouse"] = "com.apple.Mouse-Settings.extension", ["touchpad"] = "com.apple.Trackpad-Settings.extension", ["keyboard"] = "com.apple.Keyboard-Settings.extension", ["typing"] = "com.apple.Keyboard-Settings.extension", ["printer"] = "com.apple.Print-Scan-Settings.extension",
        ["storage"] = "com.apple.settings.Storage", ["startup"] = "com.apple.LoginItems-Settings.extension", ["notification"] = "com.apple.Notifications-Settings.extension", ["language"] = "com.apple.Localization-Settings.extension", ["date and time"] = "com.apple.Date-Time-Settings.extension",
        ["background"] = "com.apple.Wallpaper-Settings.extension", ["wallpaper"] = "com.apple.Wallpaper-Settings.extension", ["colour"] = "com.apple.Appearance-Settings.extension", ["color"] = "com.apple.Appearance-Settings.extension", ["theme"] = "com.apple.Appearance-Settings.extension",
        ["taskbar"] = "com.apple.Desktop-Settings.extension", ["account"] = "com.apple.systempreferences.AppleIDSettings", ["microphone"] = "com.apple.settings.PrivacySecurity.extension?Privacy_Microphone", ["camera"] = "com.apple.settings.PrivacySecurity.extension?Privacy_Camera",
        ["vpn"] = "com.apple.NetworkExtensionSettingsUI.NESettingsUIExtension", ["accessibility"] = "com.apple.Accessibility-Settings.extension", ["night light"] = "com.apple.Displays-Settings.extension", ["about"] = "com.apple.SystemProfiler.AboutExtension",
    };

    public static string Run(Quick q, nint front)
    {
        if (Still && q.What is not (Do.Battery or Do.Time or Do.Date or Do.Network or Do.Sum)) { Log.Write($"pretended: {q.What}"); return Host.Here(q.Said); }
        switch (q.What)
        {
            case Do.Volume: return SetVolume(q.N);
            case Do.Louder: return SetVolume(Volume + 10);
            case Do.Quieter: return SetVolume(Volume - 10);
            case Do.Mute: return Mute(true);
            case Do.Unmute: return Mute(false);
            case Do.Brightness: return Brightness(q.N, 0);
            case Do.Brighter: return Brightness(null, 15);
            case Do.Darker: return Brightness(null, -15);
            // A Mac has one key for both: it goes to whatever plays.
            case Do.Play: Lib.Media(16); return "Play";
            case Do.Pause: Lib.Media(16); return "Pause";
            case Do.NextTrack: Lib.Media(17); return "Next track";
            case Do.PreviousTrack: Lib.Media(18); return "Previous track";
            case Do.Minimise or Do.Maximise or Do.Restore or Do.CloseWindow or Do.SnapLeft or Do.SnapRight: return Window(front, q.What);
            case Do.Desktop: Lib.Key(0x67, 1, MacKeys.Function, 0, Arbiter.EventTag); Lib.Key(0x67, 0, MacKeys.Function, 0, Arbiter.EventTag); return "Desktop";
            case Do.Screenshot: return $"Saved as {Path.GetFileName(Capturer.Save(ShotsTo ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pictures", "Screenshots")))} in Pictures › Screenshots";
            case Do.Lock: return Power("Locked", () => Lib.Lock() == 1);
            case Do.Sleep: return Power("Going to sleep", () => Tool("/usr/bin/pmset", "sleepnow"));
            // macOS asks every open app to close first, so that unsaved work is not lost.
            case Do.ShutDown: return Power("Shutting down", () => Events("shut down"));
            case Do.Restart: return Power("Restarting", () => Events("restart"));
            case Do.SignOut: return Power("Signing out", () => Events("log out"));
            case Do.Battery: return Battery();
            case Do.Time: return $"It is {DateTime.Now.ToString("t", CultureInfo.CurrentCulture)}";
            case Do.Date: return $"Today is {DateTime.Now.ToString("dddd d MMMM yyyy", CultureInfo.GetCultureInfo("en-GB"))}";
            case Do.Network: return Network();
            case Do.Sum: return q.Text;
            case Do.Settings: Opener.Shell(Panes.TryGetValue(q.Text, out var pane) ? "x-apple.systempreferences:" + pane : "x-apple.systempreferences:"); return $"{char.ToUpperInvariant(q.Text[0])}{q.Text[1..]} settings";
        }
        throw No("that is not a system command");
    }

    static string Power(string said, Func<bool> act)
    {
        Log.Write($"power: {said.ToLowerInvariant()}{(Pretend ? " (pretended)" : "")}");
        return Pretend || act() ? said : throw No("macOS did not allow it");
    }
    /// Takes Raptra itself off one list of what macOS allows, so that macOS asks for it anew. It can take away only, never give.
    public static bool Forget(string what) => Tool("/usr/bin/tccutil", "reset", what, "app.raptra.mac");
    static bool Events(string what) => Tool("/usr/bin/osascript", "-e", $"tell application \"System Events\" to {what}");
    static bool Tool(string path, params string[] args)
    {
        using var p = Process.Start(new ProcessStartInfo(path, args) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true });
        return p is not null && (!p.WaitForExit(8000) || p.ExitCode == 0);
    }
    static string Battery()
    {
        using var p = Process.Start(new ProcessStartInfo("/usr/bin/pmset", ["-g", "batt"]) { UseShellExecute = false, RedirectStandardOutput = true });
        var s = p?.StandardOutput.ReadToEnd() ?? "";
        var m = System.Text.RegularExpressions.Regex.Match(s, @"(\d+)%; ([a-z ]+);(?: (\d+):(\d+) remaining)?");
        if (!m.Success) return "This Mac has no battery";
        var left = m.Groups[3].Success && m.Groups[2].Value == "discharging" ? $", about {(m.Groups[3].Value != "0" ? m.Groups[3].Value + " h " : "")}{int.Parse(m.Groups[4].Value)} min left" : "";
        return $"Battery {m.Groups[1].Value}%{(m.Groups[2].Value switch { "discharging" => left, "charged" => ", full", _ => ", plugged in" })}";
    }
    static string Network()
    {
        if (!NetworkInterface.GetIsNetworkAvailable()) return "Not connected";
        var up = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.GetIPProperties().GatewayAddresses.Count > 0).ToList();
        return up.Count == 0 ? "Not connected to the internet" : up.Any(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) ? "Connected over Wi-Fi" : "Connected by cable";
    }
}
