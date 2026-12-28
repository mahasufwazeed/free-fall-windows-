// A whole conversation without keys: computer voices say it into the microphone's place, and nothing is shown or played.
// Usage: Raptra.Tests talk <folder> [part of a name]
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Threading;
using Raptra.Agent;
using Raptra.Core;

namespace Raptra.Tests;

static class Talks
{
    const BindingFlags Own = BindingFlags.NonPublic | BindingFlags.Instance;
    public class NoOverlay : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? m, object?[]? a) => m?.ReturnType == typeof(bool) ? false : null;
    }

    static string _dir = "", _voices = "", _clip = "";
    static AppState _app = null!;
    static int _bad, _good;
    static readonly List<string> Seen = [];

    static void Check(string what, bool ok, object? got = null) { if (ok) _good++; else _bad++; Console.WriteLine($"  {(ok ? "ok  " : "FAIL")} {what}{(ok || got is null ? "" : $"\n         got: {got}")}"); }
    static void Wait(int ms)
    {
        var f = new DispatcherFrame();
        var t = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += (_, _) => { t.Stop(); f.Continue = false; };
        t.Start();
        Dispatcher.PushFrame(f);
    }
    static bool Until(Func<bool> f, double seconds) { var w = Stopwatch.StartNew(); while (w.Elapsed.TotalSeconds < seconds) { if (f()) return true; Wait(25); } return f(); }

    static readonly Dictionary<string, byte[]> Voices = [];
    static void Record(params string[] phrases)
    {
        const string make = "param($list,$dir) Add-Type -AssemblyName System.Speech; $f=New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo 24000,'Sixteen','Mono'; $s=New-Object System.Speech.Synthesis.SpeechSynthesizer; $i=0; foreach($t in [IO.File]::ReadAllLines($list)){ $m=New-Object IO.MemoryStream; $s.SetOutputToAudioStream($m,$f); $s.Speak($t); $s.SetOutputToNull(); [IO.File]::WriteAllBytes(\"$dir\\say-$i.pcm\",$m.ToArray()); $i++ }";
        // Said once, and used by every part that runs at the same time.
        var list = Path.Combine(_voices, "say.txt");
        if (!File.Exists(list) || !File.ReadAllLines(list).SequenceEqual(phrases) || !File.Exists(Path.Combine(_voices, $"say-{phrases.Length - 1}.pcm")))
        {
            File.WriteAllLines(list, phrases);
            File.WriteAllText(Path.Combine(_voices, "say.ps1"), make);
            using var p = Process.Start(new ProcessStartInfo("powershell.exe") { UseShellExecute = false, CreateNoWindow = true, ArgumentList = { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(_voices, "say.ps1"), list, _voices } })!;
            p.WaitForExit(60000);
        }
        for (var i = 0; i < phrases.Length; i++) Voices[phrases[i]] = File.ReadAllBytes(Path.Combine(_voices, $"say-{i}.pcm"));
    }
    /// Someone says it. Returns when the last word is over.
    static void Say(string phrase)
    {
        var pcm = Voices[phrase];
        // The silence a computer voice adds at the end does not count as talking.
        var end = pcm.Length / 2;
        while (end > 0 && Math.Abs((int)BitConverter.ToInt16(pcm, (end - 1) * 2)) < 200) end--;
        File.WriteAllBytes(_clip + ".new", pcm);
        File.Move(_clip + ".new", _clip, true);
        Wait((int)(end / 24.0 * 1.13) + 60);
    }
    static string Now => $"{_app.Assist}, heard “{_app.HeardNow}”, answer “{_app.AnswerNow}”, said “{_app.Speech.LastSaid}”; {string.Join(" > ", Seen.TakeLast(14))}";
    static void Fresh() { Until(() => _app.Assist == Assist.Off && _app.Ringing is null, 25); Wait(700); Seen.Clear(); }

    public static int Run(string[] a)
    {
        var only = a.ElementAtOrDefault(1) ?? "";
        _voices = Path.GetFullPath(a[0]);
        _dir = Path.Combine(_voices, only.Length == 0 ? "all" : only.Replace(' ', '-'));
        Directory.CreateDirectory(_dir);
        _clip = Path.Combine(_dir, "mic.pcm");
        File.Delete(_clip);
        var data = Path.Combine(_dir, "data");
        if (Directory.Exists(data)) Directory.Delete(data, true);
        Directory.CreateDirectory(data);
        Environment.SetEnvironmentVariable("RAPTRA_DATA", data);
        Environment.SetEnvironmentVariable("RAPTRA_MICROPHONE", _clip);
        Environment.SetEnvironmentVariable("RAPTRA_SILENT", "1");
        Environment.SetEnvironmentVariable("RAPTRA_POWER", "pretend");
        Environment.SetEnvironmentVariable("RAPTRA_PC", "pretend");
        Environment.SetEnvironmentVariable("FREEFALL_OLLAMA_BASE_URL", "http://localhost:9/v1"); // nobody's model is asked
        var t = new Thread(() => { try { Go(only); } catch (Exception e) { Check("no crash", false, e.ToString()); } finally { _app?.Speech.Dispose(); } });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        Console.WriteLine($"talk: {_good} passed, {_bad} failed");
        Environment.Exit(_bad);
        return _bad;
    }

    static void Go(string only)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        Record("Hey Raptra, what is fifteen times seven?", "Hey Raptra", "what time is it?", "Hey Raptra, set a timer for ten minutes", "and what is twelve times nine?", "thank you", "stop", "Hey Raptra, remind me to call Anna", "in twenty minutes", "never mind",
            "how much time is left?", "Hey Raptra, cancel all timers", "Hey Raptra, never mind", "The raptor dived out of the sky and caught a rabbit.", "snooze", "Hey Raptra, write a poem about the sea", "what is fifteen times seven?", "write a poem about the sea");
        new Settings { Onboarded = true, Provider = only == "an answer" ? "Local" : "Gemini", Accepted = [], HandsFree = true, FastCommands = true }.Save();
        _app = new AppState();
        _app.PropertyChanged += (_, e) => { if (e.PropertyName is nameof(AppState.Assist)) Seen.Add(_app.Assist.ToString()); else if (e.PropertyName == nameof(AppState.AnswerNow) && _app.AnswerNow.Length > 0) Seen.Add($"“{_app.AnswerNow}”"); };
        // Not Start: that would watch the real keyboard and start the brain.
        typeof(AppState).GetField("_overlay", Own)!.SetValue(_app, DispatchProxy.Create<IOverlay, NoOverlay>());
        ((DispatcherTimer)typeof(AppState).GetField("_tick", Own)!.GetValue(_app)!).Start();
        typeof(AppState).GetMethod("ListenAlong", Own)!.Invoke(_app, []);
        Check("the microphone waits for the name", Until(() => _app.HearsName, 20));
        Until(() => File.ReadAllText(Path.Combine(Environment.GetEnvironmentVariable("RAPTRA_DATA")!, "raptra.log")).Contains("own model"), 15);
        Wait(500);

        if (only == "voices") return;
        void Part(string name, Action f) { if (!name.Contains(only)) return; Console.WriteLine(name); Fresh(); f(); }

        Part("a sum in one go", () =>
        {
            Say("Hey Raptra, what is fifteen times seven?");
            var w = Stopwatch.StartNew();
            Check("the answer is on the card", Until(() => _app.AnswerNow.Contains("105"), 5), Now);
            Console.WriteLine($"         {w.ElapsedMilliseconds} ms after the last word");
            Check("and spoken in words", Until(() => _app.Speech.LastSaid == "15 times 7 is 105", 1), _app.Speech.LastSaid);
            Check("then it goes on listening", Until(() => _app.Assist == Assist.Listening, 6), Now);
            Say("and what is twelve times nine?");
            Check("without the name", Until(() => _app.AnswerNow.Contains("108"), 5), Now);
            Until(() => _app.Assist == Assist.Listening, 6);
            Say("thank you");
            Check("“thank you” ends it", Until(() => _app.Assist == Assist.Off, 3), Now);
        });
        Part("the name alone", () =>
        {
            Say("Hey Raptra");
            Check("it listens", Until(() => _app.Assist == Assist.Listening, 2), Now);
            Wait(1500);
            Check("and waits", _app.Assist == Assist.Listening, Now);
            Say("what time is it?");
            Check("the time", Until(() => _app.AnswerNow.Contains($"{DateTime.Now:mm}"), 4), Now);
            Check("nobody goes on, and it is over by itself", Until(() => _app.Assist == Assist.Off, 16), Now);
            Say("Hey Raptra");
            Until(() => _app.Assist == Assist.Listening, 2);
            var w = Stopwatch.StartNew();
            Check("nothing said after the name: it stops", Until(() => _app.Assist == Assist.Off, 14), Now);
            Console.WriteLine($"         after {w.Elapsed.TotalSeconds:0.0} s");
        });
        Part("a timer", () =>
        {
            Say("Hey Raptra, set a timer for ten minutes");
            Check("is set", Until(() => _app.Alarms.All is [{ Kind: "timer", Seconds: 600 }], 5), Now);
            Until(() => _app.Assist == Assist.Off, 15);
            Say("Hey Raptra");
            Until(() => _app.Assist == Assist.Listening, 2);
            Wait(900);
            Say("how much time is left?");
            Check("how much is left", Until(() => _app.AnswerNow.Contains("9 minutes") && _app.AnswerNow.Contains("left"), 5), Now);
            Until(() => _app.Assist == Assist.Off, 16);
            Say("Hey Raptra, cancel all timers");
            Check("cancelled", Until(() => _app.Alarms.All.Count == 0, 5), Now);
        });
        Part("a reminder without a time", () =>
        {
            Say("Hey Raptra, remind me to call Anna");
            Check("it asks when", Until(() => _app.AnswerNow.StartsWith("When should"), 5), Now);
            Check("and listens", Until(() => _app.Assist == Assist.Listening, 7), Now);
            Say("in twenty minutes");
            Check("and knows it", Until(() => _app.Alarms.All is [{ Kind: "reminder" } r] && r.Text.Contains("call") && Math.Abs((r.At - DateTime.Now).TotalMinutes - 20) < 1, 5), string.Join(" | ", _app.Alarms.All.Select(x => x.Line(DateTime.Now))) + " " + Now);
            _app.Alarms.Remove(_ => true);
            Until(() => _app.Assist == Assist.Off, 16);
            Say("Hey Raptra, remind me to call Anna");
            Check("it asks again", Until(() => _app.AnswerNow.StartsWith("When should"), 5) && Until(() => _app.Assist == Assist.Listening, 7), Now);
            Say("never mind");
            Check("never mind: no reminder, and nothing for the model", Until(() => _app.AnswerNow == "No reminder then", 5) && _app.Alarms.All.Count == 0 && !_app.IsBusy, Now);
        });
        Part("it rings", () =>
        {
            _app.Alarms.Add(new() { Kind = "timer", Text = "tea", Seconds = 60, At = DateTime.Now.AddSeconds(1) });
            Check("in time", Until(() => _app.Ringing is not null, 3), Now);
            Check("with its name", _app.AnswerNow.StartsWith("Tea: 1 minute is over"), Now);
            Wait(3500);
            Check("until someone hears it", _app.Ringing is not null, Now);
            Say("stop");
            Check("“stop” is enough", Until(() => _app.Ringing is null, 4), Now);
            Fresh();
            _app.Alarms.Add(new() { Kind = "timer", Text = "tea", Seconds = 60, At = DateTime.Now });
            Until(() => _app.Ringing is not null, 3);
            Wait(3000);
            Say("snooze");
            Check("“snooze”: five minutes more", Until(() => _app.Ringing is null && _app.Alarms.All is [{ Seconds: 300 }], 5), Now);
            _app.Alarms.Remove(_ => true);
        });
        Part("nothing to do", () =>
        {
            Say("Hey Raptra, never mind");
            Check("“never mind” ends it", Until(() => Seen.Contains("Listening") && _app.Assist == Assist.Off, 5), Now);
            Fresh();
            Say("The raptor dived out of the sky and caught a rabbit.");
            Wait(2500);
            Check("a sentence about a raptor is none for it", Seen.Count == 0, Now);
        });
        Part("a question for the model", () =>
        {
            Say("Hey Raptra, write a poem about the sea");
            Check("needs the user's consent first, and says so", Until(() => _app.NeedsConsent && _app.AnswerNow.Contains("look at the deck"), 6), Now);
            Check("the words are right", _app.HeardNow.Contains("poem about the sea", StringComparison.OrdinalIgnoreCase), Now);
        });
        Part("an answer of the model", () =>
        {
            // The brain is played here: only what it reports.
            ISessionHost host = _app;
            typeof(AppState).GetProperty(nameof(AppState.NeedsConsent))!.SetValue(_app, false);
            _app.S.Accepted = [.. _app.AskedRecipients];
            var n = 0; // the third: a written answer, which comes another way than what it says
            foreach (var slow in (bool[])[false, true, true])
            {
                Fresh();
                typeof(AppState).GetProperty(nameof(AppState.Link))!.SetValue(_app, Link.Connecting); // so no brain is started
                Say("Hey Raptra, write a poem about the sea");
                Check("it goes to the model", Until(() => _app.Assist == Assist.Busy && _app.IsBusy, 6) && _app.StatusText.Length > 0, Now);
                var id = $"t{++n}";
                host.Task(id, "active", "a poem", "user", null);
                Wait(200);
                if (n < 3) host.Say("The sea is wide"); else _app.ShowAnswer("The sea is wide");
                if (slow) Wait(1500); // the voice is over long before the task is
                host.Task(id, "done", "a poem", "user", null);
                Check("the answer stays on the card", Until(() => _app.AnswerNow == "The sea is wide" && _app.Assist is Assist.Answering or Assist.Listening, 3), Now);
                Check("then it listens on", Until(() => _app.Assist == Assist.Listening, 6), Now);
                Check("with the answer still there", _app.AnswerNow == "The sea is wide", Now);
            }
            foreach (var (end, want) in new[] { ("A wave comes in and goes out again", true), ("", false) })
            {
                Fresh();
                _app.DismissAnswer(); // a request that reaches the brain does that
                Say("Hey Raptra, write a poem about the sea");
                Until(() => _app.Assist == Assist.Busy && _app.IsBusy, 6);
                host.Task($"t{++n}", "active", "a poem", "user", null);
                Wait(100);
                host.Mission(new() { Goal = "a poem", State = "done", Summary = end, Steps = [new() { Text = "a poem", State = "done" }] }, "");
                host.Task($"t{n}", "done", "a poem", "user", null);
                Check(want ? "an answer that comes only with the end counts, too" : "and without any words it says that it is done", Until(() => _app.AnswerNow == (want ? end : "Done"), 3), Now);
            }
            Fresh();
            Say("Hey Raptra, write a poem about the sea");
            Until(() => _app.Assist == Assist.Busy && _app.IsBusy, 6);
            _app.ShowAnswer(string.Concat(Enumerable.Repeat("The sea is wide and the wind is cold. ", 40)));
            Check("a long answer is read only in part", Until(() => _app.Speech.LastSaid is { Length: > 300 and < 700 } l && l.EndsWith("The rest is on the screen."), 3), $"{_app.Speech.LastSaid?.Length}: {_app.Speech.LastSaid}");
        });
        Part("a voice order from a phone", () => FromAPhone());
        var log = File.ReadAllText(Path.Combine(Environment.GetEnvironmentVariable("RAPTRA_DATA")!, "raptra.log"));
        Check("the log has none of the words", !log.Contains("Anna", StringComparison.OrdinalIgnoreCase) && !log.Contains("poem") && !System.Text.RegularExpressions.Regex.IsMatch(log, @"\btea\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase), log[^Math.Min(900, log.Length)..]);
    }

    /// A phone that cannot write down what it hears: its sound comes through a relay, and the words are found here.
    static void FromAPhone()
    {
        using var relay = new FakeRelay();
        _app.S.PhoneRelay = relay.Address;
        _app.S.Accepted = [.. _app.AskedRecipients];
        typeof(AppState).GetProperty(nameof(AppState.Link))!.SetValue(_app, Link.Connecting); // so no brain is started
        var code = _app.Phones.StartPairing(relay.Address);
        using var first = new CodePhone(relay.Address, PairCode.Bytes(System.Text.RegularExpressions.Regex.Match(code, "s=([^&]+)").Groups[1].Value)!, "Test iPhone");
        Check("the phone finds the PC", first.Join() && Until(() => _app.Phones.Pairing == Native.PhoneHost.Pair.Asking, 5));
        var device = _app.AllowPhone(true);
        Until(() => first.Last("paired") is not null, 5);
        using var phone = new CodePhone(relay.Address, PairCode.Bytes(Text(first.Last("paired"), "secret"))!, "Test iPhone");
        Check("and is let in", phone.Join() && Until(() => phone.Last("state") is { } s && s.GetProperty("hears").GetBoolean(), 5));
        var round = 100L;
        void Speak(string phrase, int leave = 0, bool drop = false)
        {
            var (pcm, n) = (System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(Voices[phrase]).ToArray(), 0u);
            var thin = Enumerable.Range(0, pcm.Length * 2 / 3 - 1).Select(i => (short)((pcm[i * 3 / 2] + pcm[(i * 3 + 1) / 2]) / 2)).ToArray(); // 24 000 a second to 16 000
            lock (phone.Got) phone.Got.RemoveAll(g => g.GetProperty("t").GetString() == "heard");
            phone.Say(new() { ["t"] = "voice", ["id"] = Guid.NewGuid().ToString("N"), ["on"] = true, ["round"] = ++round });
            Wait(100);
            for (var at = 0; at + 3200 <= thin.Length; at += 3200) { n++; if (n != leave) phone.Sound(new((byte)round, SoundKind.Fine, n, Mulaw.Pack(thin.AsSpan(at, 3200)))); }
            phone.Say(new() { ["t"] = "voice", ["id"] = Guid.NewGuid().ToString("N"), ["on"] = false, ["round"] = round, ["n"] = n, ["drop"] = drop });
        }
        string Heard() => Text(phone.Last("heard"), "text");
        string State(string what) => Text(phone.Last("state"), what);
        var w = Stopwatch.StartNew();
        Speak("what is fifteen times seven?");
        Check("a sum: the words and the answer", Until(() => phone.Last("heard") is not null && State("answer").Contains("105"), 15), $"{Heard()} / {State("answer")} / {State("note")}");
        Console.WriteLine($"         “{Heard()}” after {w.ElapsedMilliseconds} ms");
        Speak("what time is it?");
        Check("a command", Until(() => phone.Last("heard") is not null && State("answer").Contains("It is"), 15), $"{Heard()} / {State("answer")}");
        Speak("what time is it?", leave: 2);
        Check("a piece that is lost holds nothing up", Until(() => phone.Last("heard") is not null, 15), State("note"));
        Speak("write a poem about the sea");
        Check("a sentence for the model is written down", Until(() => phone.Last("heard") is not null, 15) && Heard().Contains("poem", StringComparison.OrdinalIgnoreCase), $"{Heard()} / {State("note")}");
        Check("and it is asked", Until(() => _app.IsBusy || _app.Task is not null || _app.Trouble is not null, 5), Now);
        Speak("what time is it?", drop: true);
        Wait(2500);
        Check("“never mind” on the phone: nothing is heard", phone.Last("heard") is null, Heard());
        _app.S.Accepted = [];
        Speak("write a poem about the sea");
        Check("without the consent nothing is written down", Until(() => State("note").Contains("on the PC whether"), 8) && phone.Last("heard") is null, State("note"));
        if (device is not null) _app.RemovePhone(device);
        Until(() => phone.Last("gone") is not null, 3);
    }
    static string Text(System.Text.Json.JsonElement? e, string name) => e is { } x && x.TryGetProperty(name, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString()! : "";
}
