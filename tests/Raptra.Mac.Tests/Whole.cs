using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Raptra.Agent;
using Raptra.Core;
using Raptra.Native;
using Raptra.Tests;

namespace Raptra.Mac.Tests;

/// The finished app on a real Mac: its brain, its windows pressed as a screen reader would, and a phone made of code that
/// is connected the way a person does it. A script answers in place of a model.
static class Whole
{
    const string Vault = "RaptraTest";
    static string _data = "", _app = "";
    static Process? _p;
    static readonly Uia Eyes = new();

    static bool Until(Func<bool> f, double seconds = 8) => CodePhone.Until(f, seconds);
    static string Log(int n = 8) { try { using var f = new FileStream(Path.Combine(_data, "raptra.log"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite); return "\n" + string.Join("\n", new StreamReader(f).ReadToEnd().Split('\n').TakeLast(n)); } catch (IOException e) { return e.Message; } }
    static string Shell(string exe, params string[] args) { using var p = Process.Start(new ProcessStartInfo(exe, args) { RedirectStandardOutput = true })!; var o = p.StandardOutput.ReadToEnd(); p.WaitForExit(); return o; }

    static IEnumerable<UiNode> All(UiNode n) { yield return n; foreach (var c in n.Children) foreach (var x in All(c)) yield return x; }
    static List<UiNode> Parts() => [.. WindowList.All().Where(w => w.Pid == (uint)_p!.Id && w.OnScreen).Select(w => Eyes.Window(w.Hwnd)).OfType<UiNode>().SelectMany(All)];
    static string Words() => string.Join(" | ", Parts().Where(n => n.Name.Length > 0).Select(n => $"{n.Role}:{n.Name}").Distinct().Take(70));
    static string Like(string name) => string.Join(" ", Parts().Where(n => n.Name == name).Select(n => $"[{n.Role} {string.Join(",", n.Does)} {n.Can} {n.Rect}]"));
    /// Presses a button of Raptra once it is there, or chooses the row.
    static bool Push(string name, double seconds = 6)
    {
        UiNode? n = null;
        return Until(() => (n = Parts().FirstOrDefault(x => x.Name == name && (x.Does.Contains("AXPress") || x.Role == "row"))) is not null, seconds) && Eyes.Press(n!) is not null;
    }

    static double Start(bool deck, object settings)
    {
        Directory.CreateDirectory(Path.Combine(_data, "places"));
        File.WriteAllText(Path.Combine(_data, "settings.json"), JsonSerializer.Serialize(settings));
        return Again(deck);
    }
    static double Again(bool deck)
    {
        var i = new ProcessStartInfo(Path.Combine(_app, "Contents", "MacOS", "Raptra")) { UseShellExecute = false };
        if (!deck) i.ArgumentList.Add("--tray");
        foreach (var (k, v) in new[] { ("RAPTRA_DATA", _data), ("RAPTRA_VAULT", Vault), ("RAPTRA_PLACES", Path.Combine(_data, "places")), ("RAPTRA_POWER", "pretend"), ("RAPTRA_SILENT", "1"), ("RAPTRA_MICROPHONE", Path.Combine(_data, "say.pcm")), ("FREEFALL_OLLAMA_BASE_URL", $"http://localhost:{ModelServer.Port}/v1") }) i.Environment[k] = v;
        var had = Log(9000).Split("brain listening").Length;
        var t = Stopwatch.StartNew();
        _p = Process.Start(i)!;
        return Until(() => Log(9000).Split("brain listening").Length > had || _p.HasExited, 60) && !_p.HasExited ? t.Elapsed.TotalSeconds : -1;
    }
    static bool Stop()
    {
        if (_p is null || _p.HasExited) return true;
        // As macOS asks every app when it shuts down, and as Quit in the Dock does
        Lib.WindowDo(_p.Id, 0, Lib.Move.Close, 0, 0, 0, 0);
        var ok = _p.WaitForExit(8000);
        if (!ok) _p.Kill(true);
        return ok;
    }

    public static void Run(Action<string, bool, object?> check, string app, string folder)
    {
        (_app, _data) = (Path.GetFullPath(app), Path.Combine(Path.GetTempPath(), $"raptra-whole-{Environment.ProcessId}"));
        Directory.CreateDirectory(folder);
        var see = Lib.Allowed(Lib.Right.Screen, 0) == 1;
        void Look(string name) { if (see) Shell("/usr/sbin/screencapture", "-x", Path.Combine(folder, name + ".png")); }

        var log = Path.Combine(folder, "fixture.log");
        File.WriteAllText(log, "");
        using var fixture = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Raptra-fixture"), [Path.GetFullPath(log)]))!;
        string[] Lines() { using var f = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); return new StreamReader(f).ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries); }
        var mark = 0;
        string[] New() => [.. Lines().Skip(mark)];
        bool Saw(string what) => New().Any(l => l == what);
        AppWindow? target = null;
        check("the window to try it on is there", Until(() => Lines().Length > 0 && (target = WindowList.All().FirstOrDefault(w => w.Pid == (uint)fixture.Id && w.OnScreen && w.Rect.H > 100)) is not null, 15), null);
        if (target is null) return;
        void Front() { Desktop.Activate(target.Hwnd); Until(() => WindowList.Front()?.Pid == target.Pid, 3); mark = Lines().Length; }

        using var model = new ModelServer();
        using var relay = new FakeRelay();
        try
        {
            var took = Start(true, new
            {
                Onboarded = true, OpenKeys = "Ctrl+Alt+Shift+F11", TalkKeys = "Ctrl+Alt+Shift+F12", Mode = "Background", DriveAllowed = true, Provider = "Local", Models = new Dictionary<string, string> { ["Local"] = "scripted" },
                ModelSeesRaptra = true, Accepted = Array.Empty<string>(), Countdown = 5, ShowCompanion = true, PhoneRelay = relay.Address, Theme = "Dark",
            });
            check("the app starts, and its brain", took > 0, Log(20));
            if (took <= 0) return;
            Console.WriteLine($"     ready after {took:0.0} s");
            check("its panel is there", Until(() => Parts().Any(n => n.Name == "Settings"), 8), Words());
            Look("app-panel");
            Console.WriteLine($"     the panel says: {Words()}");

            // A phone, connected as a person does it
            check("the settings open", Push("Settings") && Until(() => Parts().Any(n => n.Name == "Phone"), 6), Words());
            check("the page for the phone", Push("Phone") && Until(() => Parts().Any(n => n.Name == "Connect a phone" && n.Does.Contains("AXPress")), 5), Like("Phone") + Like("Connect a phone") + Words() + Log());
            check("it makes a code", Push("Connect a phone") && Until(() => Parts().Any(n => n.Name == "Copy the code"), 5), Like("Connect a phone") + Words());
            Look("app-code");
            var code = "";
            check("the code can be copied", Push("Copy the code") && Until(() => (code = Shell("/usr/bin/pbpaste")).StartsWith("raptra://pair?s="), 4), code.Length);
            if (code.IndexOf("&n=") < 0) return;
            var secret = PairCode.Bytes(code[(code.IndexOf("s=") + 2)..code.IndexOf("&n=")]);
            if (secret is null) return;
            using var guest = new CodePhone(relay.Address, secret, "Test iPhone");
            var joined = Task.Run(() => guest.Join(25));
            check("the Mac asks before it lets a phone in", Until(() => Parts().Any(n => n.Name.Contains("Let “Test iPhone” control this Mac?")), 10), Words());
            Look("app-asks");
            check("Allow lets it in", Push("Allow") && joined.Wait(26_000) && joined.Result && Until(() => guest.Last("paired") is not null, 6), Log());
            // From now on with a secret of its own, as the app does it
            if (guest.Last("paired") is not { } paired || PairCode.Bytes(paired.Text("secret")) is not { } own) return;
            using var ph = new CodePhone(relay.Address, own, "Test iPhone");
            check("it comes back with a secret of its own", ph.Join(8), Log());

            JsonElement S() { ph.Ping(); return ph.Last("state") ?? default; }
            string Line(string part, string name) => S() is { ValueKind: JsonValueKind.Object } st && st.TryGetProperty(part, out var x) && x.ValueKind == JsonValueKind.Object ? x.Text(name) : "";
            bool Ended() => S() is { ValueKind: JsonValueKind.Object } st && !st.GetProperty("busy").GetBoolean() && Line("task", "title").Length > 0 && st.GetProperty("task").GetProperty("ended").GetBoolean();
            void Say(string t, params (string, JsonNode?)[] more) { var o = new JsonObject { ["t"] = t, ["id"] = Guid.NewGuid().ToString("N") }; foreach (var (k, v) in more) o[k] = v; ph.Say(o); }
            check("the phone sees the Mac, and that it is ready", Until(() => S() is { ValueKind: JsonValueKind.Object } st && st.Text("pc").Length > 0 && st.GetProperty("ready").GetBoolean() && st.Text("mode") == "Shadow", 10), S().ToString());

            // Shown once with real clicks and keys, then done again for the rows of a table; and the numbers.
            void Shown(string mode)
            {
                UiNode Of(string name) => All(Eyes.Window(target.Hwnd)!).First(n => n.Name == name && n.Role is ("button" or "field"));
                void Hand(string name)
                {
                    var r = Of(name).Rect;
                    double x = r.X + r.W / 2, y = r.Y + r.H / 2;
                    Lib.Mouse(Lib.Hand.Move, x, y, 0, 0, 0, 0, 0, 0); Thread.Sleep(150);
                    Lib.Mouse(Lib.Hand.Down, x, y, 0, 1, 0, 0, 0, 0); Thread.Sleep(80);
                    Lib.Mouse(Lib.Hand.Up, x, y, 0, 1, 0, 0, 0, 0); Thread.Sleep(500);
                }
                void Key(ushort code, ulong flags = 0) { Lib.Key(code, 1, flags, 0, 0); Thread.Sleep(25); Lib.Key(code, 0, flags, 0, 0); Thread.Sleep(25); }
                void Write(string text)
                {
                    const ulong command = 0x100008;
                    Lib.Key(0x37, 1, command, 0, 0); Key(0, command); Lib.Key(0x37, 0, 0, 0, 0); Thread.Sleep(120);
                    foreach (var c in text) Key(c switch { 'a' => 0, 'n' => 45, 'b' => 11, 'e' => 14, 'r' => 15, 'g' => 5, _ => 49 });
                    Thread.Sleep(200);
                }
                File.WriteAllText(Path.Combine(_data, "places", "Members.csv"), "Who,Paid\nben ode,1\nanna berg,2\nzoe lang,3\n");
                model.Play("done \"model\"\n"); Front();
                ph.Do("watch me");
                check($"{mode}: “watch me”", Until(() => Log(12).Contains("watching the user: started"), 8), Log());
                Front(); Thread.Sleep(1300);
                Hand("Name"); Write("anna berg"); Hand("Save");
                check($"{mode}: what is shown reaches the window", Until(() => Saw("name anna berg") && Saw("click save"), 4), string.Join(" / ", New()));
                ph.Do("done");
                check($"{mode}: it has learned it", Until(() => Log(12).Contains("watching the user: ended by you"), 8) && Until(() => Parts().Any(n => n.Name.Contains("Fill “Name” with “anna berg”") && n.Name.Contains("Click “Save”")), 6), Words() + Log());
                Look($"app-{mode}-lesson");
                Until(Ended, 4);
                Front();
                ph.Do("do that for every row in Members");
                check($"{mode}: it asks once, with the number of rows", Until(() => Line("question", "ask").Contains("2 rows"), 10) && New().Length == 0, S().ToString() + Log());
                Say("answer", ("q", Line("question", "id")), ("yes", true));
                var done = Until(() => Log(6).Contains("shown: done, 2 of 2 rows"), 40);
                var rows = string.Join(",", New().Where(l => l is "click save" or "name ben ode" or "name zoe lang"));
                check($"{mode}: and does each of the other rows", done && rows == "name ben ode,click save,name zoe lang,click save" && model.Requests.Count == 0, string.Join(" / ", New()) + Log(14));
                Until(Ended, 4);

                Front();
                ph.Do("show numbers");
                var shows = Until(() => Log(6).Contains("command: Show the numbers: done"), 8);
                Look($"app-{mode}-numbers");
                // Counted from the window itself: whoever looks from outside sees Raptra's bird on the button and not the button.
                var pressed = All(Eyes.Window(target.Hwnd)!).Where(n => n.Role is "button" or "field" or "checkbox" && n.Enabled).ToList();
                var save = Numbered.Of([.. pressed.Select(n => (n.Rect, n.Role, n.Name))]).Find(t => t.Tag.Name == "Save").Tag?.N ?? 0;
                Until(Ended, 4);
                ph.Do($"{save}");
                check($"{mode}: the number of a button presses it", shows && save > 0 && Until(() => Saw("click save"), 8) && model.Requests.Count == 0, $"{save} " + string.Join(" / ", New()) + Log());
                Until(Ended, 4);
                ph.Do("hide numbers");
                check($"{mode}: and they go", Until(() => Log(6).Contains("command: Hide the numbers: done"), 6), Log());
                Until(Ended, 4);
            }

            // Where things are, in the pixels of the model's picture
            model.Play("done \"looked\"\n"); Front();
            ph.Do("tell me what you see in this window please");
            check("a request goes to the model", Until(() => model.Pictures().Count > 0 && Ended(), 20), S().ToString() + Log());
            using (var seen = model.Pictures() is { Count: > 0 } all ? SkiaSharp.SKBitmap.Decode(all[^1]) : null)
            {
                if (seen is null) return;
                File.WriteAllBytes(Path.Combine(folder, "app-model-sees.jpg"), model.Pictures()[^1]);
                var display = Displays.At(target.Rect.X, target.Rect.Y).Bounds;
                var k = seen.Width / display.W;
                string At(string name) => All(Eyes.Window(target.Hwnd)!).First(n => n.Name == name && n.Role is "button" or "field" or "checkbox").Rect is var r ? $"{Math.Round((r.X + r.W / 2 - display.X) * k)} {Math.Round((r.Y + r.H / 2 - display.Y) * k)}" : "";
                string Where(string at) { var p = at.Split(' ').Select(double.Parse).ToArray(); var (x, y) = (display.X + p[0] / k, display.Y + p[1] / k); var h = Desktop.WindowFromPoint(new() { X = (int)x, Y = (int)y }); return $"{x:0},{y:0} is window {h} of {Processes.Name(Desktop.PidOf(h))}, {Eyes.At(x, y)?.Role ?? "nothing readable"}"; }
                foreach (var mode in (string[])["Shadow", "Strike"])
                {
                    if (mode == "Strike")
                    {
                        // Closed and started again, with the mouse this time
                        check("it ends when it is asked to", Stop(), Log());
                        string Left() { lock (ph.Got) return ph.Notes.Count > 0 ? ph.Notes[^1].GetRawText() : "nothing"; }
                        check("the phone reads that it was closed or shut down", Until(() => Left().Contains("\"why\":\"end\""), 4), Left() + Log());
                        check("its brain ends with it", Until(() => !Shell("/bin/ps", "ax", "-o", "command").Contains("Raptra.app/Contents/Resources/brain"), 6), null);
                        var path = Path.Combine(_data, "settings.json");
                        var s = JsonNode.Parse(File.ReadAllText(path))!;
                        s["Mode"] = "Drive";
                        File.WriteAllText(path, s.ToJsonString());
                        check("it starts again", Again(false) > 0, Log(20));
                        check("the phone finds it again by itself", Until(() => { if (S() is { ValueKind: JsonValueKind.Object } st && st.Text("mode") == "Strike") return true; Thread.Sleep(400); ph.Again(); return false; }, 25), S().ToString() + Log());
                    }
                    model.Play("done \"model\"\n"); Front();
                    ph.Do("click save");
                    check($"{mode}: “click save” on the phone clicks it, without a model", Until(() => Saw("click save"), 8) && model.Requests.Count == 0, string.Join(" / ", New()) + Log());

                    Until(Ended, 4);
                    // The pointer rests on the very field: where macOS draws it as a window, it lay above everything there.
                    if (mode == "Shadow") { var p = At("Name").Split(' ').Select(double.Parse).ToArray(); new InputPoster().Drive(Planner.Plan(LineParser.Parse($"move {Math.Round(display.X + p[0] / k)} {Math.Round(display.Y + p[1] / k)}"), new Mapping(new RectD(0, 0, 4000, 4000), 4000, 4000)), (_, _) => true, _ => true); Thread.Sleep(300); Console.WriteLine($"     at the field: {Native.Above(display.X + p[0] / k, display.Y + p[1] / k)}"); }
                    for (var round = 1; round <= 3; round++)
                    {
                        model.Play($"click {At("Name")}\ntype \"old words \"\npress cmd+a\ntype \"From the phone {round}, வணக்கம்\"\n---\nsay \"The name is in\"\ndone \"ok\"\n"); Front();
                        ph.Do("write something into the name field for me please");
                        check($"{mode}: the model writes into a field, round {round}", Until(() => Saw($"name From the phone {round}, வணக்கம்"), 20), string.Join(" / ", New()) + "\nthe model heard: " + (model.Requests.LastOrDefault() is { } last ? last[Math.Max(0, last.Length - 2500)..] : "nothing") + Log(14));
                        check($"{mode}: and the phone hears the answer, round {round}", Until(() => Ended() && S().ToString().Contains("The name is in"), 12), S().ToString());
                        // A task that hangs in a question must not answer for the next one.
                        if (!Until(Ended, 4)) { Look($"app-{mode}-{round}"); Console.WriteLine($"     in front: {WindowList.Front()}, at the field: {Where(At("Name"))}"); Say("stop"); Until(Ended, 6); }
                    }

                    foreach (var yes in (bool[])[false, true])
                    {
                        model.Play($"click {At("Delete account")}\ndone \"over\"\n"); Front();
                        ph.Do("tidy up this window please");
                        check($"{mode}: before something risky the phone is asked", Until(() => Line("question", "ask").Contains("Delete account"), 15) && !Saw("click delete account"), S().ToString() + Log());
                        if (yes && mode == "Shadow") Look("app-question");
                        Say("answer", ("q", Line("question", "id")), ("yes", yes));
                        Until(Ended, 12);
                        check($"{mode}: a {(yes ? "yes does it, once" : "no leaves it alone")}", New().Count(l => l == "click delete account") == (yes ? 1 : 0), string.Join(" / ", New()) + Log());
                    }

                    model.Play("wait 9000\ndone \"late\"\n"); Front();
                    ph.Do("wait here for a while please");
                    check($"{mode}: it is busy", Until(() => S().GetProperty("busy").GetBoolean() && Line("task", "title").StartsWith("wait here"), 8), S().ToString());
                    Say("stop");
                    check($"{mode}: stopped from the phone", Until(Ended, 4), S().ToString());
                    Shown(mode);
                }
            }

            // What the first page of the phone shows
            Say("apps");
            var listed = Until(() => ph.Last("apps") is not null, 15);
            var apps = listed ? ph.Last("apps")!.Value.GetProperty("apps").EnumerateArray().Select(a => (Id: a[0].GetString()!, Name: a[1].GetString()!)).ToList() : [];
            check("the phone gets the apps of this Mac", apps.Count > 10 && apps.Any(a => a.Name == "Calculator"), string.Join(", ", apps.Select(a => a.Name)));
            Say("icons", ("of", new JsonArray([.. apps.Take(8).Select(a => (JsonNode)a.Id)])), ("edge", 48));
            check("and their pictures", Until(() => ph.Last("icons") is { } i && i.GetProperty("icons").EnumerateObject().Count(p => p.Value.GetString()!.StartsWith("iVBOR")) >= 7, 10), null);
            if (apps.FirstOrDefault(a => a.Name == "Calculator").Id is { } calculator)
            {
                Say("open", ("app", calculator));
                check("a tap on the phone opens one", Until(() => ph.Last("opened") is { } o && o.GetProperty("ok").GetBoolean(), 15) && Until(() => WindowList.All().Any(w => w.OnScreen && Processes.Name(w.Pid) == "Calculator"), 8), ph.Last("opened")?.ToString() + Log());
                Look("app-calculator");
                Shell("/usr/bin/killall", "Calculator");
            }

            // The screen on the phone
            Say("screen");
            check("a picture of the screen", Until(() => ph.Pictures.Count > 0, 10), ph.Last("noscreen")?.ToString() + Log());
            if (ph.Pictures.Count > 0) File.WriteAllBytes(Path.Combine(folder, "phone-picture.jpg"), ph.Pictures[0]);
            Say("live", ("on", true), ("soft", true), ("edge", 1280), ("rate", 200), ("whole", true));
            var eye = new Live.Viewer { Soft = true };
            check("the live picture arrives", Until(() => ph.Film.Count > 0, 10), Log());
            Front();
            var clock = Stopwatch.StartNew();
            var had = ph.Film.Count;
            for (var i = 0; i < 12; i++) { Desktop.Do(target.Hwnd, Lib.Move.Frame, new(60 + i * 30, 400, target.Rect.W, target.Rect.H)); Thread.Sleep(120); }
            lock (ph.Got) foreach (var (packet, _) in ph.Film) eye.Show(packet);
            check("and goes on while something moves", ph.Film.Count - had >= 3 && eye.W > 600, $"{ph.Film.Count - had} in {clock.Elapsed.TotalSeconds:0.0} s, {eye.W}x{eye.H}");
            lock (ph.Got) Console.WriteLine($"     {ph.Film.Count - had} pictures in {clock.Elapsed.TotalSeconds:0.0} s, {ph.Film.Sum(f => f.Packet.Length) / 1024} KB");
            Say("live", ("on", false));

            // Both locks
            (bool Display, bool Input) Locks() => S().TryGetProperty("lock", out var l) ? (l.GetProperty("display").GetBoolean(), l.GetProperty("input").GetBoolean()) : default;
            Say("lock", ("display", true), ("input", true), ("n", 1));
            check("one tap on the phone locks display, keyboard and mouse", Until(() => Locks() == (true, true), 6), S().ToString() + Log());
            Thread.Sleep(600);
            Look("app-locked");
            model.Play("done \"model\"\n"); Until(() => WindowList.Front()?.Pid == target.Pid, 2); mark = Lines().Length;
            ph.Do("click save");
            check("the phone works on while it is locked", Until(() => Saw("click save"), 8), string.Join(" / ", New()) + Log());
            Say("lock", ("display", false), ("input", false), ("n", 2));
            check("and opens it again", Until(() => Locks() == (false, false), 6), S().ToString() + Log());

            Front();
            model.Play("done \"It is a test window\"\n");
            ph.Do("இந்த விண்டோல என்ன இருக்குன்னு சொல்லு");
            check("in Tamil from the phone", Until(() => S().Text("lang") == "ta" && model.Requests.Any(r => r.Contains("Tell the user everything in Tamil")), 12), S().ToString());
            Until(Ended, 10);

            check("nothing of it could be read at the relay", !relay.Seen.Any(x => System.Text.Encoding.Latin1.GetString(x.Body) is var b && (b.Contains("name field") || b.Contains("Delete account") || b.Contains("Calculator"))), null);
            check("no window failed", !Log(9000).Contains(" ui: ") && !Log(9000).Contains(" crash: "), string.Join("\n", Log(9000).Split('\n').Where(l => l.Contains(" ui: ") || l.Contains(" crash: "))));
            Console.WriteLine($"     memory: {Shell("/bin/ps", "-o", "rss=", "-p", $"{_p!.Id}").Trim()} KB");
            Say("leave");
            check("the phone leaves, and the Mac closes its line", Until(() => relay.Clients == 2, 6), relay.Clients); // the two of the phone itself
            check("it ends", Stop(), Log());
        }
        finally
        {
            Stop();
            try { fixture.Kill(); } catch (InvalidOperationException) { }
            if (File.Exists(Path.Combine(_data, "raptra.log"))) File.Copy(Path.Combine(_data, "raptra.log"), Path.Combine(folder, "raptra-log.txt"), true);
            Directory.Delete(_data, true);
        }
    }
}
