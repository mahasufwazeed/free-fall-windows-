using System.Diagnostics;
using System.Runtime.InteropServices;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.Mac.Tests;

static partial class Native
{
    [LibraryImport("raptra", EntryPoint = "raptra_run")] private static partial void Run();
    public static void KeepMainThread() => Run();

    static T? Until<T>(Func<T?> f, int ms = 8000) where T : class { for (var end = Environment.TickCount64 + ms; ; Thread.Sleep(100)) if (f() is { } r) return r; else if (Environment.TickCount64 > end) return null; }
    static bool True(Func<bool> f, int ms = 5000) => Until(() => f() ? "yes" : null, ms) is not null;
    static IEnumerable<UiNode> All(UiNode n) => n.Children.SelectMany(All).Prepend(n);
    static void Shell(string file, params string[] args) { using var p = Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = false }); p?.WaitForExit(15000); }

    public static void Run(Action<string, bool, object?> check, string folder)
    {
        Directory.CreateDirectory(folder);
        var took = Stopwatch.StartNew();
        void Time(string what) { Console.WriteLine($"     {what}: {took.ElapsedMilliseconds} ms"); took.Restart(); }

        // What this Mac allows. On GitHub's Macs most of it is.
        var may = Enum.GetValues<Lib.Right>().ToDictionary(r => r, r => Lib.Allowed(r, 0));
        Console.WriteLine("     allowed: " + string.Join(", ", may.Select(r => $"{r.Key} {r.Value}")));

        // Displays, windows, apps
        var displays = Displays.All();
        check("a display", displays.Count > 0 && displays.Any(d => d.Primary && d.Bounds is { X: 0, Y: 0, W: > 300, H: > 300 }), string.Join(" ", displays));
        check("its work area leaves out the menu bar", displays[0].Work.Y > 0 && displays[0].Work.H < displays[0].Bounds.H, displays[0].Work);
        took.Restart();
        var windows = WindowList.All();
        Time("list of windows");
        check("windows", windows.Count > 0, windows.Count);
        foreach (var w in windows.Where(w => w.OnScreen).Take(12)) Console.WriteLine($"     {Processes.Name(w.Pid)} | {w.Class} | {w.Rect} | tool {w.Tool}");
        check("this program has a start time", Processes.StartTime(Processes.Self) is > 0 && Processes.StartTime(999_999) is null, Processes.StartTime(Processes.Self));
        var apps = Opener.Apps();
        Time($"{apps.Count} apps");
        check("apps are found", apps.Any(a => a.Name == "TextEdit") && apps.Any(a => a.Name == "Finder"), string.Join(", ", apps.Take(12).Select(a => a.Name)));
        check("an app by a short name", Opener.FindApp("settings")?.Name is "System Settings" or "System Preferences" && Opener.FindApp("calc")?.Name == "Calculator", Opener.FindApp("settings"));
        check("what is no app is none", Opener.FindApp("qwertzuiop") is null, null);
        var icon = AppIcons.Of([apps.First(a => a.Name == "TextEdit").Id, "/nowhere.app"], 64);
        check("an icon", icon[0] is { Length: > 200 } png && png[1] == 'P' && icon[1] is null, icon[0]?.Length);
        check("links", Moments.Handles("https") && !Moments.Handles("raptra-nobody"), null);

        // The Keychain
        var saved = KeyVault.Save("one", "sécret “1”") && KeyVault.Save("one", "sécret “2”");
        check("a key is kept", saved && Lib.KeyRead(KeyVault.Vault, "one") == "sécret “2”", saved);
        check("its name is listed", KeyVault.Names(KeyVault.Vault).Contains("one"), string.Join(",", KeyVault.Names(KeyVault.Vault)));
        KeyVault.Delete("one");
        check("and it is gone", Lib.KeyRead(KeyVault.Vault, "one") is null, null);

        // Keys and letters
        check("letters have keys", MacKeys.Code("a").Code == 0 && MacKeys.Code("z").Code == 6 && MacKeys.Code("enter").Code == 0x24, $"{MacKeys.Code("a")} {MacKeys.Code("z")}");

        // Pictures
        if (may[Lib.Right.Screen] == 1)
        {
            var eye = new Capturer(() => Hooks.Now);
            took.Restart();
            var shot = eye.Screen(displays[0]);
            Time("first picture");
            File.WriteAllBytes(Path.Combine(folder, "screen.jpg"), shot.Jpeg);
            check("a picture of the display", shot.Jpeg.Length > 5000 && shot.Width is > 300 and <= 1366 && shot.Hash != 0, $"{shot.Width}×{shot.Height}, {shot.Jpeg.Length}");
            took.Restart();
            for (var i = 0; i < 10; i++) shot = eye.Screen(displays[0]);
            Time("ten more");
            check("a part of it in grey", Capturer.Grey(shot.Jpeg, 0, 0, 32) is { Length: 1024 } grey && grey.Distinct().Any(), null);
            check("a file", File.Exists(Capturer.Save(folder)), null);
        }
        else Console.WriteLine("     pictures left out: not allowed here");

        if (may[Lib.Right.Accessibility] == 1) { Hand(check, folder, may[Lib.Right.Screen] == 1); Often(check, folder); }
        else Console.WriteLine("     windows and controls left out: not allowed here");

        // Sound
        Console.WriteLine($"     microphones: {string.Join(", ", Microphone.Devices())} | volume {Lib.Volume(-1)} | muted {Lib.Mute(-1)} | brightness {Lib.Brightness(-1)}");
        using var ear = new SpeechHelper();
        var (voices, languages) = ear.Info().Result;
        check("voices", voices.Length > 3, voices.Length);
        Console.WriteLine($"     {voices.Length} voices, writes down {languages.Length} languages");
        var over = false;
        ear.Finished += () => over = true;
        var spoke = System.Diagnostics.Stopwatch.StartNew();
        ear.Say("Raptra is ready", "", 0.9);
        // A Mac that has never spoken gets its voice ready first.
        check("it speaks, and says when it is done", True(() => over, 45000), null);
        Console.WriteLine($"     said after {spoke.Elapsed.TotalSeconds:0.0} s");
        Console.WriteLine($"     settings: {SystemControl.Run(new Quick(Do.Battery), 0)} | {SystemControl.Run(new Quick(Do.Network), 0)}");
    }

    /// For the web app in the simulator: a tap as a person makes it, not as a test driver does.
    public static int Finger(double x, double y)
    {
        try
        {
            var win = Until(() => WindowList.All().FirstOrDefault(w => w.OnScreen && !w.Tool && Processes.Name(w.Pid) == "Simulator" && w.Rect is { W: > 150, H: > 300 }), 20000);
            if (win is null) { Console.WriteLine("the simulator has no window: " + string.Join(" | ", WindowList.All().Where(w => w.OnScreen).Select(w => $"{Processes.Name(w.Pid)} {w.Rect}"))); return 1; }
            Desktop.Activate(win.Hwnd);
            Thread.Sleep(400);
            var screen = new Uia().Window(win.Hwnd) is { } root ? All(root).FirstOrDefault(n => n.Class == "iOSContentGroup") : null;
            if (screen is null) { Console.WriteLine($"no screen of an iPhone in {win.Rect}"); return 1; }
            var (px, py) = ((int)Math.Round(screen.Rect.X + screen.Rect.W * x), (int)Math.Round(screen.Rect.Y + screen.Rect.H * y));
            new InputPoster().Drive(Planner.Plan(LineParser.Parse($"click {px} {py}"), new Mapping(new RectD(0, 0, 4000, 4000), 4000, 4000)), (_, _) => true, _ => true);
            Console.WriteLine($"a finger at {px},{py}, on a screen at {screen.Rect}, window {win.Rect}");
            return 0;
        }
        catch (Exception e) { Console.WriteLine(e.Message); return 1; }
    }

    /// The real keyboard, many times: a shortcut, and text right behind it. None of it may get lost.
    static void Often(Action<string, bool, object?> check, string folder)
    {
        var log = Path.Combine(folder, "keys.txt");
        File.WriteAllText(log, "");
        using var p = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Raptra-fixture"), [log, "keys"]) { UseShellExecute = false })!;
        try
        {
            var win = Until(() => WindowList.All().FirstOrDefault(w => w.OnScreen && w.Pid == p.Id && w.Rect.W > 200), 20000);
            if (win is null) { check("the test window opens", false, null); return; }
            Desktop.Activate(win.Hwnd);
            True(() => WindowList.Front()?.Hwnd == win.Hwnd);
            var field = All(new Uia().Window(win.Hwnd)!).First(n => n.IsField);
            var hand = new InputPoster();
            var map = new Mapping(new RectD(0, 0, 2000, 2000), 2000, 2000);
            void Do(string line) => hand.Drive(Planner.Plan(LineParser.Parse(line), map), (_, _) => true, _ => true);
            Do($"click {(int)(field.Rect.X + field.Rect.W / 2)} {(int)(field.Rect.Y + field.Rect.H / 2)}");
            var lost = new List<string>();
            var early = 0; // rounds in which macOS still counted Command as held, although Raptra had let go of it
            for (var i = 0; i < 40; i++)
            {
                var from = File.ReadAllLines(log).Length;
                var held = 0UL;
                try
                {
                    Do($"type \"old {i} \"");
                    Thread.Sleep(i % 4 * 25);
                    Do("press cmd+a");
                    Thread.Sleep(i % 3 * 20);
                    held = Lib.Flags();
                    if (held != 0) early++;
                    Do($"type \"New {i} வண\"");
                }
                catch (LineException e) { lost.Add($"round {i}: refused: {e.Message} (held {held:x}, now {Lib.Flags():x})"); True(() => Lib.Flags() == 0, 1000); Do("press cmd+a"); Thread.Sleep(200); continue; }
                if (!True(() => Uia.ValueOf(field) == $"New {i} வண", 1500)) lost.Add($"round {i}: “{Uia.ValueOf(field)}”, in front {(WindowList.Front() is { } f ? Processes.Name(f.Pid) : "nobody")}, held {held:x}, got\n" + string.Join("\n", File.ReadAllLines(log).Skip(from)));
            }
            Console.WriteLine($"     Command still counted as held in {early} of 40 rounds");
            check("a shortcut and text behind it, 40 times", lost.Count == 0, $"{lost.Count} lost\n{string.Join("\n", lost.Take(3))}");
        }
        finally { p.Kill(); }
    }

    /// TextEdit, by its controls and by hand.
    static void Hand(Action<string, bool, object?> check, string folder, bool see)
    {
        var note = Path.Combine(folder, "note.txt");
        File.WriteAllText(note, "first line\n");
        Shell("/usr/bin/open", "-a", "TextEdit", note);
        var win = Until(() => WindowList.All().FirstOrDefault(w => w.OnScreen && !w.Tool && Processes.Name(w.Pid) == "TextEdit" && w.Rect.W > 200), 20000);
        check("TextEdit has a window", win is not null, string.Join(" | ", WindowList.All().Where(w => w.OnScreen).Select(w => Processes.Name(w.Pid) + ":" + w.Title)));
        if (win is null) return;
        var app = Processes.Bind(win.Pid)!.Value;
        check("it comes to the front", Desktop.Activate(win.Hwnd) && True(() => WindowList.Front()?.Hwnd == win.Hwnd), WindowList.Front());
        var uia = new Uia();
        var watch = Stopwatch.StartNew();
        var root = uia.Window(win.Hwnd);
        Console.WriteLine($"     its controls: {(root is null ? 0 : All(root).Count())} in {watch.ElapsedMilliseconds} ms");
        var field = root is null ? null : All(root).FirstOrDefault(n => n.IsField);
        check("the text is found", field is not null && Uia.ValueOf(field)?.StartsWith("first line") == true, field is null ? "no field" : Uia.ValueOf(field));
        foreach (var n in root is null ? [] : All(root).Take(25)) Console.WriteLine($"     {n.Role} | {n.Name} | {n.Rect}");
        if (field is null) return;

        check("it takes the keyboard", Uia.Focus(field) && True(() => uia.Focused() is { IsField: true }), uia.Focused()?.Role);
        check("text goes in through the control", Uia.SetValue(field, "written “by” control ✓\n") && Uia.ValueOf(field) == "written “by” control ✓\n", Uia.ValueOf(field));
        check("and more at its end", Uia.Append(field, "added") && Uia.ValueOf(field)?.EndsWith("added") == true, Uia.ValueOf(field));

        // By hand: the pointer, the keyboard, the wheel, and Raptra's own watcher that must tell them from the user.
        using var hooks = new Hooks();
        int hands = 0, seen = 0;
        hooks.Input += (_, tag, _, _) => { if (tag == Arbiter.EventTag) Interlocked.Increment(ref seen); else Interlocked.Increment(ref hands); };
        var hand = new InputPoster();
        var map = new Mapping(new RectD(0, 0, 2000, 2000), 2000, 2000);
        void Do(string line) => hand.Drive(Planner.Plan(LineParser.Parse(line), map), (_, _) => true, _ => true);
        // GitHub's Mac has a question of its own in the middle of the screen: below it there is room.
        Desktop.Do(win.Hwnd, Lib.Move.Frame, new(60, 400, 600, 280));
        True(() => WindowList.All().FirstOrDefault(w => w.Hwnd == win.Hwnd)?.Rect is { Y: > 390 and < 410 } r && (win = win with { Rect = r }) is not null);
        var (cx, cy) = ((int)(win.Rect.X + win.Rect.W / 2), (int)(win.Rect.Y + win.Rect.H / 2));
        check("nothing lies above the text", Desktop.WindowFromPoint(new() { X = cx, Y = cy }) == win.Hwnd, string.Join(" | ", WindowList.All().Where(w => w.OnScreen && w.Rect.Contains(cx, cy)).Select(w => $"{Processes.Name(w.Pid)}:{w.Title}:{w.Class}")));
        Do($"click {cx} {cy}");
        Lib.Cursor(out var px, out var py);
        check("the pointer is where the click went", Math.Abs(px - cx) <= 1 && Math.Abs(py - cy) <= 1, $"{px},{py} wanted {cx},{cy}");
        Do("press cmd+a");
        Do("type \"Hand: äöü தமிழ் 😀 a+b Two\"");
        check("typed text arrives whole", True(() => Uia.ValueOf(field) == "Hand: äöü தமிழ் 😀 a+b Two"), Uia.ValueOf(field));
        Do("press cmd+z");
        check("a shortcut works", True(() => Uia.ValueOf(field)?.StartsWith("written") == true), Uia.ValueOf(field));
        Thread.Sleep(200);
        check("Raptra's own hand is not taken for the user's", hands == 0 && seen > 10, $"{hands}, seen {seen}");
        Lib.Mouse(Lib.Hand.Move, cx + 40, cy + 40, 0, 0, 0, 0, 0, 0);
        check("another hand is noticed", True(() => hands > 0), hands);
        hooks.Locked = true;
        Lib.Key(0, 1, 0, 0, 0); Lib.Key(0, 0, 0, 0, 0);
        Thread.Sleep(300);
        check("locked: another hand's keys go nowhere", hooks.Kept >= 2, hooks.Kept);
        hooks.Locked = false;

        // Without the pointer, while another app is in front
        Desktop.Do(win.Hwnd, Lib.Move.Frame, new(80, 80, 620, 420));
        check("a window goes where it is told", True(() => WindowList.All().FirstOrDefault(w => w.Hwnd == win.Hwnd)?.Rect is { } r && Math.Abs(r.X - 80) < 3 && Math.Abs(r.W - 620) < 3), WindowList.All().FirstOrDefault(w => w.Hwnd == win.Hwnd)?.Rect);
        if (see)
        {
            var eye = new Capturer(() => Hooks.Now);
            var one = eye.App(app);
            File.WriteAllBytes(Path.Combine(folder, "textedit.jpg"), one.Jpeg);
            check("a picture of one app", one.Jpeg.Length > 3000 && one.Region.W is > 500 and < 800, one.Region);
        }
        Uia.SetValue(field, "");
        Shell("/usr/bin/open", "-a", "Finder");
        True(() => WindowList.Front()?.Pid != win.Pid);
        InputPoster.BackgroundKeys(Planner.Plan(LineParser.Parse("type \"behind\""), map), win.Hwnd);
        check("keys reach an app behind the others", True(() => Uia.ValueOf(field) == "behind", 3000), Uia.ValueOf(field));
        check("minimised", SystemControl.Run(new Quick(Raptra.Core.Do.Minimise), win.Hwnd).Length > 0 && True(() => Desktop.IsIconic(win.Hwnd)), $"{win.Pid} runs {Processes.StartTime(win.Pid) is not null}, window {win.Hwnd} of {Lib.WindowPid((uint)win.Hwnd)}: " + string.Join(" | ", WindowList.All().Where(w => w.Pid == win.Pid).Select(w => $"{w.Hwnd} {w.Title} {w.Rect.W}x{w.Rect.H} shown {w.OnScreen} iconic {Desktop.IsIconic(w.Hwnd)}")));
        check("and back", SystemControl.Run(new Quick(Raptra.Core.Do.Restore), win.Hwnd).Length > 0 && True(() => !Desktop.IsIconic(win.Hwnd) && WindowList.All().Any(w => w.Hwnd == win.Hwnd && w.OnScreen)), null);
        Uia.SetValue(field, "");
        check("the app closes", SystemControl.CloseApp("TextEdit").Length > 0, null);
    }
}
