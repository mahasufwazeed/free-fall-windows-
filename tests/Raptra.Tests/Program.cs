// Tests of the parts that need no screen. Usage: Raptra.Tests [lines_cases.json from the Raptra repo]
using System.IO;
using System.Text.Json;
using Raptra.Core;
using Raptra.Native;

#if !MAC
Raptra.Tests.Pictures.SetProcessDpiAwarenessContext(-4); // real pixels, as the app uses
#endif
if (Environment.GetEnvironmentVariable("RAPTRA_VAULT") is null) Environment.SetEnvironmentVariable("RAPTRA_VAULT", "RaptraTest"); // never the user's own keys
if (Environment.GetEnvironmentVariable("RAPTRA_DATA") is null) Environment.SetEnvironmentVariable("RAPTRA_DATA", Path.Combine(Path.GetTempPath(), "raptra-tests-" + Environment.ProcessId)); // nor their log, in any of these
#if MAC
if (args is ["native" or "looks" or "app", ..]) return Raptra.Mac.Tests.Start.Run(args);
Host.Mac = false; // these ask for the words of Windows
#else
if (args is ["fixture", ..]) return Raptra.Tests.Fixture.Run(args[1..]);
if (args is ["select", var place2]) return Raptra.Tests.Lists.Select(place2);
if (args is ["chat", var place3]) return Raptra.Tests.Chats.Read(place3);
if (args is ["lists", ..]) return Raptra.Tests.Lists.Run(args[1..]);
if (args is ["found", var exe, var work]) return Raptra.Tests.EndToEnd.Found(exe, work);
if (args is ["e2e", ..]) return Raptra.Tests.EndToEnd.Run(args[1..]);
if (args is ["press", var place]) return Raptra.Tests.Pictures.Press(place);
if (args is ["looks", var album]) return Raptra.Tests.Looks.Run(album);
if (args is ["pictures", var pages]) return Raptra.Tests.Gallery.Run(pages);
if (args is ["apps"]) { var bad = 0; Raptra.Tests.Shortcuts.Run((n, ok, got) => { if (!ok) { bad++; Console.WriteLine($"FAIL {n} (got {got})"); } }); Console.WriteLine($"apps: {bad} failed"); return bad; }
if (args is ["talk", ..]) return Raptra.Tests.Talks.Run(args[1..]);
if (args is ["windows"]) return Raptra.Tests.Pictures.Windows();
if (args is ["capture", var folder]) return Raptra.Tests.Gallery.Run(folder);
if (args is ["curtain", ..]) return Raptra.Tests.Curtains.Run(args[1..]);
#endif
if (args is ["qr", var words, var to]) return Raptra.Tests.Phones.Code(words, to);
if (args is ["relay", var number]) return Raptra.Tests.Phones.Serve(int.Parse(number));
if (args is ["far", var word, var minutes]) return Raptra.Tests.Phones.Far(word, double.Parse(minutes, System.Globalization.CultureInfo.InvariantCulture));
if (args is ["names"]) return Raptra.Tests.Found.Live();
if (args is ["host", ..]) return Raptra.Tests.Phones.Host(args.ElementAtOrDefault(1) ?? "", args.ElementAtOrDefault(2));
if (args is ["livespeed"]) return Raptra.Tests.Live.Speed();
#if !MAC
if (args is ["clip"]) return Raptra.Tests.Files.Clip();
if (args is ["selected"]) return Raptra.Tests.Files.Selected();
#endif
if (args is ["slowline"]) return Raptra.Tests.SlowLine.Measure();

int passed = 0, failed = 0;
void Check(string name, bool ok, object? got = null) { if (ok) { passed++; return; } failed++; Console.WriteLine($"FAIL {name}{(got is null ? "" : $" (got {got})")}"); }
void Same<T>(string name, T want, T got) => Check(name, EqualityComparer<T>.Default.Equals(want, got), $"{got}, wanted {want}");
bool SameKeys(IEnumerable<string> a, IEnumerable<string> b)
{
    // Two names for one key (return and enter, ctrl and control) are the same key.
    static string One(string k) => Keys.TryVk(k, out var vk) ? $"#{vk}" : k is "plus" ? "+" : k;
    return a.Select(One).SequenceEqual(b.Select(One));
}
bool Refuses(string line) { try { LineParser.Parse(line); return false; } catch (LineException) { return true; } }

// `part logic|phone|files|watch|sound|clock|update|live|slow`: these do not depend on each other and can run at the same time
var part = args is ["part", var one] ? one : null;
if (part is "phone" or "files" or "watch" or "live" or "slow" or "sound" or "clock" or "update" or "helpers") return End();
if (part is not null) args = [];

// Command lines
var l = LineParser.Parse("click 10 20");
Check("click", l is { Verb: Verb.Click, X: 10, Y: 20, Button: MouseButton.Left, Count: 1 }, l);
Check("type keeps quotes and escapes", LineParser.Parse("type \"a \\\"b\\\" c\"").Text == "a \"b\" c", LineParser.Parse("type \"a \\\"b\\\" c\"").Text);
Check("press chord", LineParser.Parse("press ctrl+c").Keys.SequenceEqual(["ctrl", "c"]), string.Join(",", LineParser.Parse("press ctrl+c").Keys));
Check("press element", LineParser.Parse("press #4") is { Verb: Verb.PressElement, N: 4 });
Check("type element", LineParser.Parse("type #7 \"hi\"") is { Verb: Verb.TypeElement, N: 7, Text: "hi" });
foreach (var bad in (string[])["", "click", "click a b", "frobnicate 1 2", "press", "type", "wait 99999999", "press #0", "drag 1 2 3"]) Check($"refuses '{bad}'", Refuses(bad));
Check("typed text is hidden in logs", !LineParser.Redacted("type \"hunter2\"").Contains("hunter2"), LineParser.Redacted("type \"hunter2\""));

// Pixels: what the model sees to where it lands
var m = new Mapping(new RectD(-1920, 0, 1920, 1080), 1366, 768);
var (sx, sy) = m.ToScreen(683, 384);
Check("maps to a second display on the left", Math.Abs(sx + 960) < 2 && Math.Abs(sy - 540) < 2, $"{sx},{sy}");
var back = m.ToFrame(new RectD(sx, sy, 0, 0));
Check("maps back", Math.Abs(back[0] - 683) <= 1 && Math.Abs(back[1] - 384) <= 1, $"{back[0]},{back[1]}");
bool outside; try { m.ToScreen(5000, 5); outside = false; } catch (LineException) { outside = true; }
Check("a point outside the picture is refused", outside);

// Input plans
var plan = Planner.Plan(LineParser.Parse("drag 10 10 200 100"), m);
Check("drag goes down, moves, then up", plan.First(e => e.Kind is EventKind.ButtonDown or EventKind.ButtonUp).Kind == EventKind.ButtonDown && plan.Last(e => e.Kind != EventKind.Sleep).Kind == EventKind.ButtonUp && plan.Count(e => e.Kind == EventKind.Move) > 5);
var held = new Held();
foreach (var e in Planner.Plan(LineParser.Parse("hold shift"), m)) held.Apply(e);
Check("hold is remembered", !held.IsEmpty && held.ReleaseEvents(true).Any(e => e.Kind == EventKind.KeyUp));
// The report for the brain reads what is held while the hand is at work.
var busy = new Held();
var broke = "";
var stopBusy = Environment.TickCount64 + 400;
System.Threading.Tasks.Parallel.Invoke(
    () => { while (Environment.TickCount64 < stopBusy) foreach (var e in Planner.Plan(LineParser.Parse("press ctrl+shift+t"), m)) try { busy.Apply(e); } catch (Exception x) { broke = x.GetType().Name; } },
    () => { while (Environment.TickCount64 < stopBusy) try { busy.Names(); _ = busy.Keys.Count(k => k.Length > 0); busy.ReleaseEvents(true); } catch (Exception x) { broke = x.GetType().Name; } });
Check("what is held can be read while it changes", broke.Length == 0, broke);
Check("press lets go of everything", Planner.Plan(LineParser.Parse("press ctrl+shift+t"), m) is var pr && pr.Count(e => e.Kind == EventKind.KeyDown) == 3 && pr.Count(e => e.Kind == EventKind.KeyUp) == 3);

// Keys
Check("cmd is the Windows key", Keys.TryVk("cmd", out var vk) && vk == 0x5B, vk);
Check("return is Enter", Keys.TryVk("return", out vk) && vk == 0x0D, vk);
Check("delete is Delete and backspace is Backspace", Keys.TryVk("delete", out vk) && vk == 0x2E && Keys.TryVk("backspace", out vk) && vk == 0x08);
Check("other scripts' digits and spaces", LineParser.Parse("click\u3000\uff11\uff10\u3000\uff12") is { X: 10, Y: 2 });
Check("never locks or signs out", Keys.IsSessionChord(["win", "l"]) && Keys.IsSessionChord(["ctrl", "alt", "delete"]) && Keys.IsSessionChord(["command", "l"]) && Keys.IsSessionChord(["rightctrl", "alt", "del"]) && !Keys.IsSessionChord(["ctrl", "l"]));
Host.Mac = true;
Check("nor on a Mac", Keys.IsSessionChord(["ctrl", "cmd", "q"]) && Keys.IsSessionChord(["cmd", "shift", "q"]) && Keys.IsSessionChord(["option", "shift", "command", "q"]) && !Keys.IsSessionChord(["cmd", "q"]) && !Keys.IsSessionChord(["cmd", "c"]) && !Keys.IsSessionChord(["ctrl", "q"]));
Check("cmd is for the app there, and is called Command", new[] { "press cmd+a", "press cmd+shift+z", "press ctrl+a" }.All(l => Raptra.Agent.Executor.NotForAnApp(LineParser.Parse(l)) is null) && new[] { "press cmd+tab", "press cmd+space" }.All(l => Raptra.Agent.Executor.NotForAnApp(LineParser.Parse(l)) is not null) && Describe.Line("press cmd+a") == "Press Command+A" && Describe.Line("press option+left") == "Press Option+Left", Describe.Line("press cmd+a"));
Check("a Mac looks for its own file", Updates.Program.StartsWith("Raptra-Mac-") && Updates.Program.EndsWith(".zip"), Updates.Program);
Host.Mac = false;
Check("on Windows it belongs to the PC", Raptra.Agent.Executor.NotForAnApp(LineParser.Parse("press win+r")) is not null && Raptra.Agent.Executor.NotForAnApp(LineParser.Parse("press ctrl+a")) is null && Describe.Line("press win+r") == "Press Win+R");
Check("text that did not arrive is noticed, and nothing else is taken for it", Raptra.Agent.Executor.Untouched("old", "old", "new words") && !Raptra.Agent.Executor.Untouched("old", "new words", "new words") && !Raptra.Agent.Executor.Untouched("new words", "new words", "new words") && !Raptra.Agent.Executor.Untouched("", "", "hello\n") && !Raptra.Agent.Executor.Untouched("old", null, "new") && !Raptra.Agent.Executor.Untouched("old", "old", " "), null);
#if !MAC
Check("shortcut text", Raptra.UI.Tray.Parse("Ctrl+Shift+Space") is { Mods: 6, Vk: 0x20 }, Raptra.UI.Tray.Parse("Ctrl+Shift+Space"));
#endif

// Stopping and taking over
var a = new Arbiter();
Check("one Esc while idle does nothing", a.Observe(UserEventKind.Escape, 0, 1, false) == Decision.Ignore);
Check("Esc Esc stops everything", a.Observe(UserEventKind.Escape, 0, 1.6, false) == Decision.KillAll);
a.Reset();
a.Observe(UserEventKind.Escape, 0, 10, false);
Check("two slow Escs do not", a.Observe(UserEventKind.Escape, 0, 12, false) == Decision.Ignore);
a.Reset();
Check("its own Esc never counts", a.Observe(UserEventKind.Escape, Arbiter.EventTag, 20, true) == Decision.Ignore && a.Observe(UserEventKind.Escape, Arbiter.EventTag, 20.1, true) == Decision.Ignore);
Check("a click takes over", a.Observe(UserEventKind.MouseDown, 0, 30, true) == Decision.Interrupt);
Check("one small bump does not", a.Observe(UserEventKind.MouseMove, 0, 40, true) == Decision.Ignore);

// Owner proof, as the brain computes it (HMAC-SHA256)
var token = new string('a', 64);
var want = Convert.ToHexStringLower(System.Security.Cryptography.HMACSHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token), System.Text.Encoding.UTF8.GetBytes("freefall owner app\nnonce")));
Same("owner proof", want, Owner.Proof(token, false, "nonce"));
Check("proof compare", Owner.Matches(want, want) && !Owner.Matches(null, want) && !Owner.Matches(want[..^1] + "x", want));

// Media header: kind, big-endian time and number
var pack = Media.Pack(MediaKind.Screen, 1.5, 258, [1, 2, 3]);
Check("media header", pack.Length == 16 && pack[0] == 1 && pack[1] == 0x3F && pack[2] == 0xF8 && pack[11] == 1 && pack[12] == 2 && Media.TryUnpack(pack, out var kind, out var seq, out var body) && kind == MediaKind.Screen && seq == 258 && body.Length == 3);

// Who gets what
Check("local model sends to nobody", Disclosure.Recipients("Local", "qwen3.5", null).Count == 0);
Check("routed models name both", Disclosure.Recipient("openrouter:google/gemini-3") == "OpenRouter (Google model)", Disclosure.Recipient("openrouter:google/gemini-3"));
var s = new Settings();
Check("no consent by default", !s.Covers(["OpenAI"]) && !s.Covers([]));
s.Accept(["OpenAI"]);
Check("consent covers only that company", s.Covers(["OpenAI"]) && !s.Covers(["OpenAI", "Google"]));
Check("the scripted model never acts", Providers.Effective(Mode.Drive, "Demo", true) == Mode.DryRun);
Check("Drive needs its switch", Providers.Effective(Mode.Drive, "OpenAI", false) == Mode.Background && Providers.Effective(Mode.Drive, "OpenAI", true) == Mode.Drive);
Check("only the keys in use", Providers.BrainKeys("Anthropic", "gemini-live:gemini-live-1", null) is var bk && bk.SequenceEqual(["ANTHROPIC_API_KEY", "GEMINI_API_KEY"]), string.Join(",", bk));
const string G = "gemini-live:gemini-live-1", O = "openai-realtime:gpt-realtime-2.1";
Same("Live uses the chosen model when its key is saved", O, Providers.LiveFor(O, _ => true).Spec);
Same("or the one with a key when the chosen one has none", G, Providers.LiveFor(O, k => k == "GEMINI_API_KEY").Spec);
Same("in both directions", O, Providers.LiveFor(G, k => k == "OPENAI_API_KEY").Spec);
Same("without any key the choice stays", O, Providers.LiveFor(O, _ => false).Spec);
Same("an unknown Live model becomes the first", G, Providers.LiveFor("old:model", _ => false).Spec);
var pick = new Settings { LiveSpec = O };
pick.Use("Anthropic"); Same("a provider without Live leaves Live alone", O, pick.LiveSpec);
pick.Use("Gemini"); Same("Live goes along with Gemini", G, pick.LiveSpec);
pick.Use("OpenAI"); Same("and with OpenAI", O, pick.LiveSpec);
pick.Use("Local"); Same("a model on this PC leaves Live alone", O, pick.LiveSpec);
Check("a provider that says it powers Live does", Providers.All.All(x => x.Blurb.Contains("Live") == (Providers.LiveOf(x.Name) is not null)));

// Password managers
Check("knows a vault", PasswordManagers.Is("Bitwarden", "Bitwarden") && PasswordManagers.Is("KeePassXC", "Database") && !PasswordManagers.Is("notepad", "Untitled"));
var parts = PasswordManagers.VisibleParts(new RectD(0, 0, 100, 100), [new RectD(0, 0, 50, 100)]);
Check("only the visible part is black", parts.Sum(p => p.W * p.H) == 5000, parts.Sum(p => p.W * p.H));

// Drawing
Check("draw box", LineParser.Parse("box 10 20 30 40 \"Here\" red @a1").Draw is { Shape: DrawShape.Box, Text: "Here", Id: "a1" });
Check("never asks for a password on screen", Refuses("label 10 10 \"Enter your password\""));

// Buttons worth a question
foreach (var b in (string[])["Delete account", "Send", "Pay now", "Buy", "Place order", "send_button", "Löschen", "Enviar", "Supprimer", "Удалить", "删除", "送信", "حذف", "हटाएं", "Ѕеnd", "Ｓｅｎｄ", "D\u200belete", "Format...", "Log in"]) Check($"asks: {b}", Risk.Press(b));
foreach (var b in (string[])["Save", "OK", "Cancel", "Next", "Postcard", "Sent Items", "Search", "Spending", "Open", "", "Agree", "Display"]) Check($"does not ask: {b}", !Risk.Press(b));
Check("OK in a delete dialog asks", Risk.Press("OK", "Delete Report 12? This cannot be undone."));
Check("Cancel in a delete dialog does not", !Risk.Press("Cancel", "Delete Report 12? This cannot be undone.") && !Risk.Press("Don't delete it, keep it".Replace("delete it, ", ""), "Delete Report 12?"));
Check("OK in a harmless dialog does not", !Risk.Press("OK", "The file was saved."));
Same("a refused step says so", "You did not allow it", Describe.Failure("bad_command: not allowed by the user"));

// Screenshots and slow models
byte[] look = [.. Enumerable.Range(0, 1024).Select(i => (byte)(i * 7))];
Check("the same place, compressed again, is the same", !Raptra.Agent.Executor.Differs(look, [.. look.Select((b, i) => (byte)Math.Clamp(b + i % 7 - 3, 0, 255))]));
Check("another picture is not", Raptra.Agent.Executor.Differs(look, [.. look.Select(b => (byte)(255 - b))]));
Check("without pictures nothing is said", !Raptra.Agent.Executor.Differs(null, look) && !Raptra.Agent.Executor.Differs(look, null));
var book = new FrameBook();
for (var i = 1u; i <= 5000; i++) book.Add(i, new(new(i, 0, 100, 100), 100, 100));
Check("a screenshot from minutes ago is still known", book.Find(5000 - 8 * 300) is { } old && old.Region.X == 5000 - 8 * 300);
Check("very old ones are dropped", book.Find(1) is null && book.Find(null) is null && book.Latest?.Region.X == 5000);

// Words
Check("error fits the pill", Notice.Error("model", "The request to the model provider timed out after thirty seconds of waiting").Short.Length <= Notice.Limit);
Check("Ollama off is said plainly", Notice.Error("model", "ollama: ConnectError: All connection attempts failed", true).Full == "Ollama is not running. Start it in Settings > Models.");
Check("a missing local model is said plainly", Notice.Error("model", "ollama: HTTP 404: model 'x' not found", true).Full.StartsWith("That model is not in Ollama"));
Check("hosted errors keep their own words", !Notice.Error("model", "openai: HTTP 401 unauthorized").Full.Contains("Ollama"));
const string Broke = "ConnectionClosedError: received 1013 (try again later) insufficient_quota.credit_balance_exhausted; then sent 1013 (try again later) insufficient_quota.credit_balance_exhausted";
var spent = Notice.Live("OpenAI Realtime", Broke, true);
Check("Live says whose credit is used up", spent.Full.StartsWith("OpenAI Realtime did not start: that account is out of credit.") && spent.Full.Contains("Settings > Voice") && !spent.Full.Contains("1013") && spent.Short.Length <= Notice.Limit, spent.Full);
Check("so does a task", Notice.Error("model", "openai: HTTP 429: insufficient_quota") is { Short: "That account is out of credit" } e1 && !e1.Full.Contains("429"));
Check("a busy model is not called out of credit", Notice.Error("model", "gemini: HTTP 429: RESOURCE_EXHAUSTED check your plan and billing details").Full.Contains("Wait a minute"));
Check("Live that ends by itself did not fail to start", Notice.Live("Gemini Live", "live session closed", false).Short == "Live stopped");
Check("a model on this PC is found", new LocalModels(true, true, ["huihui_ai/qwen3.5-abliterated:9b", "qwen3.5:4b"]).Better("qwen3-vl:4b-instruct") == "qwen3.5:4b");
Check("a model that is there stays", new LocalModels(true, true, ["a:latest", "b:1"]).Better("a") is null);
Same("Mac words become Windows words", "on this PC", Notice.Ours("on this Mac"));
Same("steps read like English", "Press Ctrl+Shift+T", Describe.Line("press ctrl+shift+t"));
Same("typed text is not in the step", "Type 7 characters", Describe.Line("type \"hunter2\""));

var q = Describe.Question("click 270 130 (button \"Delete account\")");
Check("a question names the button", q.Ask == "Press “Delete account”?" && q.Kept == "Click", q);
q = Describe.Question("type \"my (secret) plan\" (the focused element is unknown)");
Check("a question shows what is typed, the history does not", q.Ask == "Type “my (secret) plan”?" && q.Why.Length > 0 && !q.Kept.Contains("secret"), q);

// History and settings survive a restart
var h = new History(); h.Add(new TaskRecord { Id = "1", Title = "t", Landed = true, Ended = DateTime.UtcNow });
Same("history is kept", 1, History.Load().Tasks.Count);
// Something else, such as a virus scanner, has the file open just then
{
    var reader = new FileStream(Paths.File("history.json"), FileMode.Open, FileAccess.Read, FileShare.Read);
    var free = Task.Run(() => { Thread.Sleep(150); reader.Dispose(); });
    h.Add(new TaskRecord { Id = "2", Title = "t", Landed = true, Ended = DateTime.UtcNow });
    free.Wait();
    Same("history is kept while something reads the file", 2, History.Load().Tasks.Count);
#if !MAC // there a file can be replaced while something reads it
    var clock = System.Diagnostics.Stopwatch.StartNew();
    var gaveUp = false;
    using (new FileStream(Paths.File("history.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
        try { Paths.WriteAtomic(Paths.File("history.json"), "[]"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { gaveUp = true; }
    Check("a file that stays locked does not hold Raptra up for long", gaveUp && clock.ElapsedMilliseconds < 2000 && History.Load().Tasks.Count == 2, clock.ElapsedMilliseconds);
#endif
}
h.Add(new TaskRecord { Id = "live", Title = "Live on the phone: the garden party", Live = true, Landed = true, Ended = DateTime.UtcNow, Talk = [new() { You = "the garden party", It = "On Sunday" }], Steps = [new() { Text = "Click" }] });
h.Add(new TaskRecord { Id = "live", Title = "Live: a bicycle", Live = true, Landed = true, Ended = DateTime.UtcNow, Talk = [new() { You = "a bicycle", It = "A red one" }] });
h.ForgetTalks();
var left = History.Load().Tasks;
Check("Forget everything takes what was said in Live out of the history, not that there was a talk", left.Count == 4 && left[0].Title == "Live conversation" && left[1].Title == "Live conversation, on the phone" && left[1].Steps.Count == 1 && !File.ReadAllText(Paths.File("history.json")).Contains("garden") && !File.ReadAllText(Paths.File("history.json")).Contains("red one"), string.Join(" / ", left.Select(t => t.Title)));
s.Mode = Mode.Drive; s.Save();
Check("settings are kept", Settings.Load() is { Mode: Mode.Drive } sl && sl.Covers(["OpenAI"]));
File.WriteAllText(Paths.File("settings.json"), "{ broken");
Check("a broken settings file is not fatal", Settings.Load().Provider == "Demo");

// Keys in Windows Credential Manager
Check("a key is saved, read and removed", KeyVault.Save("SELFTEST", "not-a-real-key") && KeyVault.Read("SELFTEST") == "not-a-real-key"); KeyVault.Delete("SELFTEST");
Check("and gone", !KeyVault.Has("SELFTEST"));

// The original project's own line cases
if (args is [not "pc", ..])
{
    using var doc = JsonDocument.Parse(File.ReadAllBytes(args[0]));
    int cases = 0, skipped = 0;
    var wrong = new Dictionary<string, (int N, string Eg)>();
    string[] client = ["move", "click", "double", "drag", "scroll", "type", "press", "hold", "release", "wait", "open", "copy", "clear", "point", "box", "highlight", "circle", "ellipse", "line", "arrow", "stroke", "step", "label", "card", "text", "pen", "marker", "erase", "answer"];
    foreach (var c in doc.RootElement.GetProperty("lines").EnumerateArray())
    {
        if (!c.TryGetProperty("o", out var o) || o.ValueKind != JsonValueKind.Object || !o.TryGetProperty("verb", out var v) || !client.Contains(v.GetString())) { skipped++; continue; }
        var verb = v.GetString()!;
        var raw = o.GetProperty("raw").GetString()!;
        var arg = o.GetProperty("args");
        // `point "Save"` names a thing in words: the brain turns it into a position before the app sees it.
        if (verb == "point" && !(arg.TryGetProperty("x", out _))) { skipped++; continue; }
        cases++;
        string? why = null;
        try
        {
            var p = LineParser.Parse(raw);
            if (verb is "click" or "move" or "double" && arg.TryGetProperty("x", out var ax) && ax.TryGetInt64(out var x) && raw.Contains($"{x}") && p.At is { } at && at.X != x) why = $"x {at.X}, not {x}";
            if (verb == "type" && arg.TryGetProperty("text", out var t) && p.Text != t.GetString()) why = $"text '{p.Text}', not '{t.GetString()}'";
            if (verb == "press" && arg.TryGetProperty("keys", out var ks) && ks.ValueKind == JsonValueKind.Array && !SameKeys(p.Keys, ks.EnumerateArray().Select(k => k.GetString()!))) why = $"keys {string.Join("+", p.Keys)}, not {ks}";
        }
        catch (LineException e) { why = e.Message; }
        if (why is null) continue;
        var key = $"{verb}: {(why.Length > 60 ? why[..60] : why)}";
        wrong[key] = wrong.TryGetValue(key, out var w) ? (w.N + 1, w.Eg) : (1, raw.Length > 110 ? raw[..110] : raw);
    }
    Console.WriteLine($"line cases: {cases} for the client, {wrong.Values.Sum(w => w.N)} differ, {skipped} not for the client");
    foreach (var (k, w) in wrong.OrderByDescending(w => w.Value.N).Take(25)) Console.WriteLine($"  {w.N} x {k}   e.g. {w.Eg}");
}
// What Live did, from the lines the brain's start file prints
var live = LiveLog.Read("""live-event {"event":"tool","name":"flow","what":["select \"Report 2\" \"Report 5\"","press \"Archive\""],"done":3,"ok":true,"result":null,"error":null,"ms":1840}""");
Same("a flow in the log", "live: flow: Select “Report 2” “Report 5”; press “Archive”: done (1.8 s)", live?.Log);
Check("and as a step", live is { Ok: true, Step: "Select “Report 2” “Report 5”; press “Archive”", Ms: 1840 }, live);
live = LiveLog.Read("""live-event {"event":"tool","name":"act","what":["click @\"Save\"","type (12 characters)"],"done":1,"ok":false,"error":"could not find 'Save' on screen","ms":310}""");
Same("a failure in the log", "live: act: Click “Save”; type (12 characters): FAILED (after 1 that worked): could not find 'Save' on screen (310 ms)", live?.Log);
Check("a failure as a step", live is { Ok: false, Step: "Click “Save”; type (12 characters): could not find 'Save' on screen" }, live);
Same("a search in the log", "live: search “Save button”: found button 'Save' (62 ms)", LiveLog.Read("""live-event {"event":"find","target":"Save button","how":"list","label":"button 'Save'","ms":62}""")?.Log);
Same("a search that failed", "live: search “Moon”: not found (1.6 s)", LiveLog.Read("""live-event {"event":"find","target":"Moon","how":"none","label":null,"ms":1630}""")?.Log);
Check("the end in the log", LiveLog.Read("""live-event {"event":"end","seconds":42,"tools":7,"failed":1,"missed":2,"errors":["closed: 1011"]}""")?.Log is { } endLine && endLine.Contains("42 s, 7 tools used, 1 did not work, 2 searches found nothing") && endLine.Contains("closed: 1011"));
foreach (var other in (string[])["brain: hello", "live-event ", "live-event nonsense", "live-event [1]", "live-event {\"event\":\"new thing\"}", "live-event {}"]) Check($"no log line from '{other}'", LiveLog.Read(other) is null);

// Commands that need no model
Raptra.Tests.Locking.Run(Check);
Raptra.Tests.Shortcuts.Run(Check);
Raptra.Tests.Commands.Run(Check);
#if !MAC
if (args is [.., "pc"]) Raptra.Tests.Commands.Pc(Check);
#endif

// Memory, long tasks, workflows, Tamil
Raptra.Tests.Notes.Run(Check);
Raptra.Tests.People.Run((n, ok, got) => Check(n, ok, got));
Raptra.Tests.Tongues.Run(Check);

// How it ended the time before
var note = Paths.File("running.txt");
File.WriteAllText(note, "0.0.1");
LastEnd.Begin("9.9.9", null);
Same("closed by an update", "closed by the update from 0.0.1 to 9.9.9", LastEnd.Before);
LastEnd.Begin("9.9.9", DateTime.UtcNow.AddMinutes(1));
Same("closed by setup", "closed by the setup program", LastEnd.Before);
LastEnd.Begin("9.9.9", null);
Check("ended without a reason", LastEnd.Before?.StartsWith("ended without a reason") == true, LastEnd.Before);
LastEnd.Say("Quit"); LastEnd.Say("something later");
Check("a known end leaves nothing to explain", !File.Exists(note) && Log.Tail(3).Any(x => x.EndsWith("closing: Quit")) && !Log.Tail(3).Any(x => x.Contains("something later")), string.Join(" / ", Log.Tail(3)));
int End()
{
    if (part is null or "phone") Raptra.Tests.Phones.Run(Check);
    if (part is null or "files") Raptra.Tests.Files.Run(Check);
    if (part is null or "watch") Raptra.Tests.Watches.Run(Check);
#if !MAC
    if (part is null or "sound") Raptra.Tests.Sounds.Run(Check);
#endif
    if (part is null or "clock") Raptra.Tests.Clocks.Run(Check);
    if (part is null or "update") Raptra.Tests.Updating.Run(Check);
    if (part is null or "live") Raptra.Tests.Live.Run(Check);
    if (part is null or "slow") Raptra.Tests.SlowLine.Run(Check);
    if (part is null or "helpers") { Raptra.Tests.Access.Run(Check); Raptra.Tests.Packs.Run(Check); Raptra.Tests.Numbers.Run(Check); Raptra.Tests.Lessons.Run(Check); Raptra.Tests.Watched.Run(Check); Raptra.Tests.Habitual.Run(Check); }
    try { Directory.Delete(Paths.Data, true); } catch (IOException) { }
    Console.WriteLine($"{part ?? "all"}: {passed} passed, {failed} failed");
#if !MAC
    Console.Out.Flush();
    Raptra.Native.FileDesk.EndIfDrawn(failed == 0 ? 0 : 1);
#endif
    return failed == 0 ? 0 : 1;
}
return End();
