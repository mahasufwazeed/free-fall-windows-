// Runs the real app and the real brain against a target app. This program answers in place of a local model
// (it listens where Ollama would), from a written script.
// Usage: Freefall.Tests e2e <Freefall.exe> <work folder> [suites, such as background,guide]
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Automation;
using Freefall.Core;
using Freefall.Native;

namespace Freefall.Tests;

/// The target app, with its log of what really reached it.
sealed class FixtureApp : IDisposable
{
    readonly Process _p;
    readonly string _log, _layout;
    readonly Dictionary<string, double[]> _at;
    int _seen;
    public uint Pid => (uint)_p.Id;
    public nint Window { get; }

    public FixtureApp(string folder, string title, int x, int y, string kind = "")
    {
        var id = title.Replace(' ', '-');
        (_log, _layout) = (Path.Combine(folder, id + ".log"), Path.Combine(folder, id + ".layout"));
        File.Delete(_log); File.Delete(_layout);
        // A copy of this program's starter under the target's own name, so it counts as a separate app.
        var exe = Path.Combine(AppContext.BaseDirectory, id + ".exe");
        File.Copy(Environment.ProcessPath!, exe, true);
        _p = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false }.With(kind.Length > 0 ? ["lists", kind, title, $"{x}", $"{y}", _log, _layout] : ["fixture", title, $"{x}", $"{y}", _log, _layout]))!;
        for (var i = 0; i < 100 && !File.Exists(_layout); i++) Thread.Sleep(50);
        Thread.Sleep(80);
        _at = File.ReadAllLines(_layout).Select(l => l.Split(' ')).ToDictionary(l => l[0], l => l.Skip(1).Select(double.Parse).ToArray());
        _p.Refresh();
        Window = _p.MainWindowHandle;
    }
    public RectD Rect(string name) { var a = _at[name]; return new(a[2], a[3], a[4], a[5]); }
    string[] All() { try { using var f = new FileStream(_log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); return new StreamReader(f).ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries); } catch (IOException) { return []; } }
    /// Forgets everything logged so far.
    public void Mark() => _seen = All().Length;
    public string[] New => [.. All().Skip(_seen)];
    public bool Saw(string what) => New.Any(l => l.Split('\t')[^1].StartsWith(what));
    public void Dispose() { try { _p.Kill(); } catch (InvalidOperationException) { } _p.Dispose(); }
}

/// Stands in for Ollama: answers each request with the next part of the script and keeps what it was sent.
sealed class ModelServer : IDisposable
{
    /// Not Ollama's own port: that one may be busy with the real thing.
    public const int Port = 11999;
    readonly System.Net.HttpListener _http = new();
    readonly Lock _gate = new();
    string[] _replies = ["done \"ok\"\n"];
    int _next;
    public readonly List<string> Requests = [];

    public ModelServer()
    {
        _http.Prefixes.Add($"http://localhost:{Port}/");
        _http.Start();
        _ = Task.Run(async () => { while (_http.IsListening) { try { var c = await _http.GetContextAsync(); _ = Task.Run(() => Answer(c)); } catch (Exception e) when (e is System.Net.HttpListenerException or ObjectDisposedException) { return; } } });
    }
    public readonly List<string> Notes = [];
    /// This is said once, in the request right after it happened.
    static bool Refused(string body) => body.Contains("The screen changed unexpectedly") || body.Contains("failed: stale_target");
    public void Play(string script) { lock (_gate) { _replies = script.Replace("\r", "").Split("\n---\n"); _next = 0; Requests.Clear(); Notes.Clear(); } }
    void Answer(System.Net.HttpListenerContext c)
    {
        try
        {
            var body = new StreamReader(c.Request.InputStream).ReadToEnd();
            if (!c.Request.Url!.AbsolutePath.EndsWith("/chat/completions")) { c.Response.StatusCode = 404; c.Response.Close(); return; }
            string text;
            int turn;
            lock (_gate)
            {
                Requests.Add(body);
                // The brain does not make a click when the picture around it changed since the model looked (common on a
                // busy PC). It asks again with a new picture: a real model answers again, so this one does too.
                var again = _next > 0 && Refused(body);
                turn = again ? _next - 1 : _next++;
                text = _replies[Math.Min(turn, _replies.Length - 1)];
                Notes.Add($"{DateTime.Now:HH:mm:ss.fff} part {turn + 1}{(again ? " again: the screen changed" : "")}");
            }
            if (turn > 0) Thread.Sleep(2000); // a model needs time to think about what the last step changed
            c.Response.ContentType = "text/event-stream";
            using var w = new StreamWriter(c.Response.OutputStream) { AutoFlush = true };
            foreach (var part in text.Chunk(9)) w.Write($"data: {JsonSerializer.Serialize(new { choices = new[] { new { index = 0, delta = new { content = new string(part) } } } })}\n\n");
            w.Write("data: {\"choices\":[{\"index\":0,\"delta\":{},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n\n");
        }
        catch (Exception e) when (e is IOException or System.Net.HttpListenerException) { }
    }
    /// The pictures of the last request, as JPEG bytes.
    public List<byte[]> Pictures()
    {
        lock (_gate)
        {
            var o = new List<byte[]>();
            foreach (var r in Requests)
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(r, "data:image/[a-z]+;base64,([A-Za-z0-9+/=]+)")) o.Add(Convert.FromBase64String(m.Groups[1].Value));
            return o;
        }
    }
    public void Dispose() => _http.Close();
}

/// Stands in for Gemini on this PC. By default it notes what the brain asks for and refuses the key, so the microphone
/// never opens. With `Accept` it holds a Live conversation: the test says which tools the "model" uses.
sealed class LiveServer : IDisposable
{
    public const int Port = 11998;
    readonly System.Net.HttpListener _http = new();
    readonly List<string> _seen = [];
    public List<string> Seen { get { lock (_seen) return [.. _seen]; } }
    public bool Accept;
    /// What a request about a picture gets as its answer, by the text of the request.
    public Func<string, string?>? Picture;
    public int Pictures, Sounds;
    public string Setup = "";
    System.Net.WebSockets.WebSocket? _live;
    readonly SemaphoreSlim _send = new(1, 1);
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, TaskCompletionSource<JsonElement>> _calls = new();
    int _n;
    public LiveServer()
    {
        _http.Prefixes.Add($"http://localhost:{Port}/");
        _http.Start();
        _ = Task.Run(async () => { while (_http.IsListening) { try { var c = await _http.GetContextAsync(); _ = Task.Run(() => Answer(c)); } catch (Exception e) when (e is System.Net.HttpListenerException or ObjectDisposedException) { return; } } });
    }
    public bool Connected => _live is { State: System.Net.WebSockets.WebSocketState.Open };

    /// The model uses one tool. Null when no answer came in time.
    public (JsonElement? Result, double Ms) Use(string tool, object args, double seconds = 25)
    {
        var id = $"call-{++_n}";
        var wait = _calls[id] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var t = Stopwatch.StartNew();
        Send(new { toolCall = new { functionCalls = new[] { new { id, name = tool, args } } } });
        return wait.Task.Wait(TimeSpan.FromSeconds(seconds)) ? (wait.Task.Result, t.Elapsed.TotalMilliseconds) : (null, t.Elapsed.TotalMilliseconds);
    }
    public void Send(object message)
    {
        if (_live is not { } ws) return;
        _send.Wait();
        try { ws.SendAsync(JsonSerializer.SerializeToUtf8Bytes(message), System.Net.WebSockets.WebSocketMessageType.Text, true, default).Wait(3000); } finally { _send.Release(); }
    }

    static async Task<string?> Read(System.Net.WebSockets.WebSocket ws, byte[] b)
    {
        var n = 0;
        for (var end = false; !end;)
        {
            var got = await ws.ReceiveAsync(new ArraySegment<byte>(b, n, b.Length - n), default);
            if (got.MessageType == System.Net.WebSockets.WebSocketMessageType.Close) return null;
            (n, end) = (n + got.Count, got.EndOfMessage);
        }
        return System.Text.Encoding.UTF8.GetString(b, 0, n);
    }

    async Task Answer(System.Net.HttpListenerContext c)
    {
        try
        {
            if (!c.Request.IsWebSocketRequest)
            {
                var body = new StreamReader(c.Request.InputStream).ReadToEnd();
                lock (_seen) _seen.Add("http");
                Interlocked.Increment(ref Pictures);
                if (Picture?.Invoke(body) is not { } said) { c.Response.StatusCode = 401; c.Response.Close(); return; }
                var stream = !c.Request.Url!.AbsolutePath.EndsWith(":generateContent");
                c.Response.ContentType = stream ? "text/event-stream" : "application/json";
                using var w = new StreamWriter(c.Response.OutputStream);
                var reply = JsonSerializer.Serialize(new { candidates = new[] { new { content = new { role = "model", parts = new[] { new { text = said } } }, finishReason = "STOP" } } });
                w.Write(stream ? $"data: {reply}\n\n" : reply);
                return;
            }
            var ws = (await c.AcceptWebSocketAsync(null)).WebSocket;
            var b = new byte[4 << 20];
            Setup = await Read(ws, b) ?? "{}";
            using var d = JsonDocument.Parse(Setup);
            lock (_seen) _seen.Add($"{d.RootElement.GetProperty("setup").GetProperty("model").GetString()} with {c.Request.Headers["x-goog-api-key"]}");
            if (!Accept) { await ws.CloseAsync(System.Net.WebSockets.WebSocketCloseStatus.PolicyViolation, "API key not valid. Please pass a valid API key.", default); return; }
            _live = ws;
            Send(new { setupComplete = new { } });
            while (await Read(ws, b) is { } text)
            {
                if (!text.Contains("\"toolResponse\"")) { if (text.Contains("\"audio")) Interlocked.Increment(ref Sounds); continue; }
                using var r = JsonDocument.Parse(text);
                foreach (var f in r.RootElement.GetProperty("toolResponse").GetProperty("functionResponses").EnumerateArray())
                    if (_calls.TryRemove(f.GetProperty("id").GetString()!, out var w)) w.TrySetResult(f.GetProperty("response").Clone());
            }
            await ws.CloseOutputAsync(System.Net.WebSockets.WebSocketCloseStatus.NormalClosure, null, default);
        }
        catch (Exception e) when (e is IOException or JsonException or KeyNotFoundException or System.Net.WebSockets.WebSocketException or System.Net.HttpListenerException or ObjectDisposedException) { }
    }
    public void Dispose() => _http.Close();
}

static class Starting
{
    public static ProcessStartInfo With(this ProcessStartInfo i, string[] args) { foreach (var x in args) i.ArgumentList.Add(x); return i; }
}

sealed class InUse() : Exception("this PC is in use");

static class EndToEnd
{
    static ModelServer _model = null!;
    static uint _mine;
    static bool _realInput;
    static int _hung;
    /// Has someone touched the mouse or keyboard since the last input this test sent?
    static bool Touched() { var i = new LASTINPUTINFO { cbSize = 8 }; GetLastInputInfo(ref i); return !_realInput && unchecked((int)(i.dwTime - _mine)) > 120; }
    static void Polite()
    {
        if (!Touched()) return;
        if (!Until(() => IdleSeconds() >= 6, 20)) throw new InUse();
        _mine = GetTickCount();
    }

    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize, dwTime; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO i);
    static double IdleSeconds() { var i = new LASTINPUTINFO { cbSize = 8 }; return GetLastInputInfo(ref i) ? unchecked(GetTickCount() - i.dwTime) / 1000.0 : 0; }
    [DllImport("kernel32.dll")] static extern uint GetTickCount();
    static string _work = "", _exe = "";
    static Process? _app;
    static string Data => Path.Combine(_work, "e2e-data");
    /// Not the usual shortcuts: the user's own Freefall may be running and must not answer.
    const string Vault = "FreefallTest", LiveKey = "GEMINI_API_KEY", TestKey = "made-up-test-key";
    static readonly ushort[] OpenPanel = [0x11, 0x12, 0x10, 0x7A];
    static readonly List<string> Failed = [];
    static int _ok;

    static void Check(string what, bool ok, object? got = null) { Console.WriteLine($"  {(ok ? "ok  " : "FAIL")} {what}{(ok || got is null ? "" : $"\n         got: {got}")}"); if (ok) _ok++; else { Failed.Add(what); if (Touched()) Console.WriteLine("         (someone used the mouse or keyboard during this)"); } }
    static bool Until(Func<bool> f, double seconds = 8) { var t = Stopwatch.StartNew(); while (t.Elapsed.TotalSeconds < seconds) { if (f()) return true; Thread.Sleep(40); } return f(); }

    // The user's hands: real input that does not carry Freefall's mark.
    static void Send(params INPUT[] i) { Win32.SendInput((uint)i.Length, i, Marshal.SizeOf<INPUT>()); _mine = GetTickCount(); }
    static INPUT Key(ushort vk, bool up) => new() { type = 1, u = new() { ki = new() { wVk = vk, dwFlags = up ? 2u : 0 } } };
    static void Press(params ushort[] vks) { Send([.. vks.Select(v => Key(v, false))]); Thread.Sleep(30); Send([.. vks.Reverse().Select(v => Key(v, true))]); }
    static void Nudge(int dx, int dy) => Send(new INPUT { type = 0, u = new() { mi = new() { dx = dx, dy = dy, dwFlags = 1 } } });
    static void Front(nint h) { Send(Key(0xE8, true)); Win32.SetForegroundWindow(h); Until(() => Win32.GetForegroundWindow() == h, 2); }

    static AutomationElement? Win(string title) => AutomationElement.RootElement.FindFirst(TreeScope.Children, new AndCondition(
        new PropertyCondition(AutomationElement.ProcessIdProperty, _app!.Id), new PropertyCondition(AutomationElement.NameProperty, title)));
    static AutomationElement? Part(string window, string id) => Win(window)?.FindFirst(TreeScope.Descendants, new OrCondition(
        new PropertyCondition(AutomationElement.AutomationIdProperty, id), new PropertyCondition(AutomationElement.NameProperty, id)));
    static List<string> Texts(string window) => [.. (Win(window)?.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text)).Cast<AutomationElement>() ?? []).Select(e => e.Current.Name)];
    static bool Push(string window, string id) { if (Win(window)?.FindFirst(TreeScope.Descendants, new AndCondition(new PropertyCondition(AutomationElement.IsInvokePatternAvailableProperty, true), new OrCondition(
        new PropertyCondition(AutomationElement.AutomationIdProperty, id), new PropertyCondition(AutomationElement.NameProperty, id)))) is not { } e) return false; ((InvokePattern)e.GetCurrentPattern(InvokePattern.Pattern)).Invoke(); return true; }

    static List<TaskRecord> Tasks() { try { return JsonSerializer.Deserialize<List<TaskRecord>>(File.ReadAllText(Path.Combine(Data, "history.json"))) ?? []; } catch (Exception e) when (e is IOException or JsonException) { return []; } }
    static string LogTail(int n = 6) { try { using var f = new FileStream(Path.Combine(Data, "freefall.log"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite); return string.Join("\n", new StreamReader(f).ReadToEnd().Split('\n').TakeLast(n)); } catch (IOException) { return ""; } }

    [DllImport("user32.dll")] static extern nint SendMessageTimeoutW(nint h, uint msg, nint w, nint l, uint how, uint ms, out nint result);
    [DllImport("user32.dll")] static extern bool PostMessageW(nint h, uint msg, nint w, nint l);
    delegate bool Each(nint h, nint l);
    [DllImport("user32.dll")] static extern bool EnumWindows(Each f, nint l);
    /// Every window of the app that is being tested, hidden ones too.
    static List<nint> Windows() { var o = new List<nint>(); var id = (uint)_app!.Id; EnumWindows((h, _) => { if (Win32.PidOf(h) == id) o.Add(h); return true; }, 0); return o; }

    static void StartApp(object settings, bool fresh = true)
    {
        StopApp();
        if (fresh && Directory.Exists(Data)) Directory.Delete(Data, true);
        Directory.CreateDirectory(Data);
        File.WriteAllText(Path.Combine(Data, "settings.json"), JsonSerializer.Serialize(settings));
        var i = new ProcessStartInfo(_exe) { ArgumentList = { "--tray" }, UseShellExecute = false };
        i.Environment["FREEFALL_DATA"] = Data;
        i.Environment["FREEFALL_VAULT"] = Vault; // never the user's own keys
        i.Environment["FREEFALL_MICROPHONE"] = Clip; // nobody is recorded: silence, or a recording this test puts there
        i.Environment["FREEFALL_POWER"] = "pretend"; // never locks or shuts down this PC
        i.Environment["FREEFALL_SCREENSHOTS"] = Path.Combine(_work, "shots");
        i.Environment["FREEFALL_GEMINI_BASE_URL"] = $"http://localhost:{LiveServer.Port}/v1beta";
        if (_model is not null) i.Environment["FREEFALL_OLLAMA_BASE_URL"] = $"http://localhost:{ModelServer.Port}/v1";
        _app = Process.Start(i)!;
        _mine = GetTickCount();
        var from = fresh ? 0 : LogTail(4000).Split("brain listening").Length - 1;
        Until(() => LogTail(4000).Split("brain listening").Length - 1 > from, 15);
        Thread.Sleep(700);
    }
    static string Clip => Path.Combine(_work, "say.pcm");
    /// Computer voices say each phrase once, into files.
    static void Record(params string[] phrases)
    {
        var list = Path.Combine(_work, "phrases.txt");
        File.WriteAllLines(list, phrases);
        const string make = "param($list,$dir) Add-Type -AssemblyName System.Speech; $f=New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo 24000,'Sixteen','Mono'; $s=New-Object System.Speech.Synthesis.SpeechSynthesizer; $i=0; foreach($t in [IO.File]::ReadAllLines($list)){ $m=New-Object IO.MemoryStream; $s.SetOutputToAudioStream($m,$f); $s.Speak($t); $s.SetOutputToNull(); [IO.File]::WriteAllBytes(\"$dir\\phrase-$i.pcm\",$m.ToArray()); $i++ }";
        var ps = Path.Combine(_work, "record.ps1");
        File.WriteAllText(ps, make);
        using var p = Process.Start(new ProcessStartInfo("powershell.exe") { UseShellExecute = false, CreateNoWindow = true }.With(["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", ps, list, _work]))!;
        p.WaitForExit(40000);
        _said = [.. phrases];
    }
    static List<string> _said = [];
    static byte[] Voice(string phrase) => File.ReadAllBytes(Path.Combine(_work, $"phrase-{_said.IndexOf(phrase)}.pcm"));
    /// Someone says it into the open microphone. Returns once it is over.
    static void Aloud(string phrase)
    {
        var pcm = Voice(phrase);
        File.WriteAllBytes(Clip + ".new", pcm);
        File.Move(Clip + ".new", Clip, true);
        Thread.Sleep((int)(pcm.Length / 48.0 * 1.12) + 120);
    }
    /// Holds the talk keys, says it and lets go. The clock starts at letting go.
    static Stopwatch Tell(string phrase)
    {
        Polite();
        ushort[] keys = [0x11, 0x12, 0x10, 0x7B];
        Send([.. keys.Select(v => Key(v, false))]);
        Thread.Sleep(150);
        Aloud(phrase);
        Send([.. keys.Reverse().Select(v => Key(v, true))]);
        return Stopwatch.StartNew();
    }
    static void StopApp() { if (_app is null) return; try { _app.Kill(true); _app.WaitForExit(3000); } catch (InvalidOperationException) { } _app = null; }

    /// Types a request into the real panel, as a user would. The script says what the "model" answers.
    static bool Ask(nint front, string script, string text = "do the test")
    {
        Polite();
        _model?.Play(script);
        if (front != 0) Front(front);
        for (var go = 0; go < 3; go++)
        {
            Press(OpenPanel);
            if (!Until(() => Part("Freefall", "Ask") is not null, 2)) continue;
            ((ValuePattern)Part("Freefall", "Ask")!.GetCurrentPattern(ValuePattern.Pattern)).SetValue(text);
            if (Until(() => Part("Freefall", "Send") is not null, 1) && Push("Freefall", "Send")) return true;
        }
        Check("the panel opens with its shortcut", false, LogTail());
        return false;
    }
    static TaskRecord? Do(nint front, string script, double seconds = 10, string text = "do the test")
    {
        var n = Tasks().Count;
        if (!Ask(front, script, text)) return null;
        if (Until(() => Tasks().Count > n, seconds)) return Tasks()[0];
        if (Win("Freefall asks") is not null) Console.WriteLine("         it was asking: " + string.Join(" | ", Texts("Freefall asks")));
        if (++_hung >= 2) throw new InvalidOperationException("two tasks never ended, so the rest was not tried\n" + LogTail());
        return null;
    }
    static string Say(TaskRecord? t) => (_model is null ? "" : $"[model: {string.Join(", ", _model.Notes)}] ") + Told(t);
    static string Told(TaskRecord? t) => t is null ? "the task never ended\n" + LogTail() : $"landed {t.Landed}, problem '{t.Problem}', steps {string.Join(" | ", t.Steps.Select(s => $"{s.Text}: {s.Status}"))}";

    public static int Run(string[] a)
    {
        (_exe, _work) = (a[0], a[1]);
        Environment.SetEnvironmentVariable("FREEFALL_VAULT", Vault); // before anything reads a key
        var only = a.Length > 2 ? a[2] : "";
        // These tests need the keyboard and the front window: never take them from someone who is working.
        if (IdleSeconds() < 15 && !Until(() => IdleSeconds() >= 15, double.TryParse(Environment.GetEnvironmentVariable("E2E_WAIT"), out var w) ? w : 25)) { Console.WriteLine($"SKIPPED: this PC is in use (last input {IdleSeconds():0} s ago)"); return 3; }
        var clock = Stopwatch.StartNew();
        try
        {
            var real = only.StartsWith("real");
            using var model = _model = real ? null! : new ModelServer();
            using var fx = new FixtureApp(_work, "Freefall fixture", 120, 120);
            using var other = new FixtureApp(_work, "Other app", 700, 300);
            var d = Displays.At(fx.Rect("save").X, fx.Rect("save").Y);
            var k = 1366 / d.Bounds.W;
            string At(string name, double dx = 0.5, double dy = 0.5) { var r = fx.Rect(name); return $"{Math.Round((r.X + r.W * dx - d.Bounds.X) * k)} {Math.Round((r.Y + r.H * dy - d.Bounds.Y) * k)}"; }
            object Settings(string mode, bool drive = false, bool priv = false, bool seen = true) => new { Onboarded = true, OpenKeys = "Ctrl+Alt+Shift+F11", TalkKeys = "Ctrl+Alt+Shift+F12", Mode = mode, DriveAllowed = drive, Provider = "Local", Models = new Dictionary<string, string> { ["Local"] = "scripted" }, ModelSeesFreefall = seen, Accepted = Array.Empty<string>(), PrivateMode = priv, PrivateApp = priv ? "Freefall-fixture" : "", Countdown = 6, ShowBuddy = true };
            var suites = new (string Name, Action Go)[] { ("background", Background), ("drive", Drive), ("private", Private), ("guide", Guide), ("asks", Asks), ("covered", Covered), ("live", Live), ("closing", Closing), ("tools", Tools), ("direct", Direct), ("web", Web), ("enter", Enter), ("sentences", Sentences), ("flows", Flows), ("real", Real) };
            foreach (var (name, go) in suites) if (only.Length == 0 ? name != "real" : only.Split(',').Contains(name)) { Console.WriteLine($"{name}  ({clock.Elapsed.TotalSeconds:0} s)"); go(); }

            void Background()
            {
                StartApp(Settings("Background"));
                Win32.GetCursorPos(out var before);
                fx.Mark();
                var t = Do(fx.Window, $"click {At("save")}\ndone \"saved\"\n");
                Check("a click presses the button", fx.Saw("click save"), Say(t));
                Check("the task is in the history as done", t is { Landed: true }, Say(t));

                fx.Mark();
                t = Do(fx.Window, $"click {At("name")}\n---\ntype \"Zoë 👋 100%\"\ndone \"typed\"\n");
                Check("typing lands, with accents and emoji", fx.Saw("name Zoë 👋 100%"), string.Join(" / ", fx.New.TakeLast(3)) + " " + Say(t));
                fx.Mark();
                t = Do(fx.Window, $"click {At("name")}\npress ctrl+a\ntype \"new\"\ndone \"typed\"\n");
                Check("select all and replace", fx.New.LastOrDefault(l => l.Contains("\tname"))?.EndsWith("name new") == true, string.Join(" / ", fx.New.TakeLast(5)) + " " + Say(t));
                fx.Mark();
                t = Do(fx.Window, $"scroll {At("list")} 0 600\ndone \"scrolled\"\n");
                Check("a list scrolls", fx.Saw("list at"), Say(t));
                fx.Mark();
                t = Do(fx.Window, $"double {At("canvas", 0.3, 0.3)}\nclick {At("canvas", 0.6, 0.6)} right\ndrag {At("canvas", 0.2, 0.2)} {At("canvas", 0.8, 0.8)}\ndone \"drew\"\n");
                Check("double click", fx.Saw("double Left"), string.Join(" / ", fx.New) + Say(t));
                Check("right click", fx.Saw("down Right"), Say(t));
                Check("drag", fx.Saw("drag "), string.Join(" / ", fx.New.TakeLast(4)) + Say(t));

                // Another app comes to the front while the agent works.
                fx.Mark(); other.Mark();
                if (Ask(fx.Window, $"wait 1200\nclick {At("save")}\nclick {At("name")}\ntype \"behind\"\ndone \"ok\"\n"))
                {
                    Thread.Sleep(350);
                    Front(other.Window);
                    var n = Tasks().Count;
                    Until(() => Tasks().Count > n, 9);
                    Check("works in an app that is behind another", fx.New.Any(l => l == "behind\tclick save"), string.Join(" / ", fx.New) + " " + Say(Tasks().FirstOrDefault()));
                    Check("and types there", fx.New.Any(l => l.StartsWith("behind\tname") && l.Contains("behind", StringComparison.Ordinal) && l.EndsWith("behind")), string.Join(" / ", fx.New));
                    Check("without taking the front", Win32.GetForegroundWindow() == other.Window);
                    Check("the other app got nothing", other.New.Length == 0, string.Join(" / ", other.New));
                }
                Win32.GetCursorPos(out var after);
                Check("the mouse was never moved", Math.Abs(after.X - before.X) + Math.Abs(after.Y - before.Y) < 3, $"{before.X},{before.Y} to {after.X},{after.Y}");

                // Risky steps ask first.
                fx.Mark();
                var had = Tasks().Count;
                if (Ask(fx.Window, $"click {At("delete")}\ndone \"deleted\"\n", "delete my account"))
                {
                    var asked = Until(() => Part("Freefall asks", "Cancel") is not null, 6);
                    Check("it asks before deleting", asked, LogTail());
                    Check("and says what it would press", Part("Freefall asks", "Press “Delete account”?") is not null, string.Join(" | ", Texts("Freefall asks")));
                    Check("nothing is pressed while it asks", !fx.Saw("click delete"));
                    if (asked) Shot(Path.Combine(_work, "asks.png"), (nint)Win("Freefall asks")!.Current.NativeWindowHandle);
                    if (asked) { Thread.Sleep(600); Push("Freefall asks", "Cancel"); }
                    Until(() => Tasks().Count > had, 9);
                    Check("Cancel means it does not happen", !fx.Saw("click delete"), string.Join(" / ", fx.New));
                    had = Tasks().Count;
                    Ask(fx.Window, $"click {At("delete")}\ndone \"deleted\"\n", "delete my account");
                    if (Until(() => Part("Freefall asks", "Do it now") is not null, 6)) { Thread.Sleep(700); Push("Freefall asks", "Do it now"); }
                    Check("Do it now does it once", Until(() => fx.Saw("click delete"), 5) && fx.New.Count(l => l.EndsWith("click delete")) == 1, string.Join(" / ", fx.New) + LogTail());
                    Until(() => Tasks().Count > had, 6);
                    fx.Mark(); had = Tasks().Count;
                    Ask(fx.Window, $"click {At("delete")}\ndone \"deleted\"\n", "delete my account");
                    Until(() => Part("Freefall asks", "Cancel") is not null, 6);
                    var gone = Until(() => Part("Freefall asks", "Cancel") is null, 9);
                    Check("no answer means no", gone && !fx.Saw("click delete"), string.Join(" / ", fx.New));
                    Until(() => Tasks().Count > had, 9);
                }

                // Passwords.
                fx.Mark(); had = Tasks().Count;
                Ask(fx.Window, $"click {At("password")}\ntype \"hunter2hunter2\"\ndone \"ok\"\n");
                Until(() => Tasks().Count > had || Part("Freefall asks", "Cancel") is not null, 8);
                Check("a password field is never typed into unasked", !fx.Saw("password changed"), string.Join(" / ", fx.New));
                if (Part("Freefall asks", "Cancel") is not null) { Thread.Sleep(600); Push("Freefall asks", "Cancel"); }
                Until(() => Tasks().Count > had, 9);
                lock (_model) Check("a password on screen never reaches the model as text", _model.Requests.Count > 0 && _model.Requests.All(r => !r.Contains("fixture-secret")), $"{_model.Requests.Count} requests");
                Check("typed text and passwords stay out of the log and history", !File.ReadAllText(Path.Combine(Data, "history.json")).Contains("hunter2") && !LogTail(400).Contains("hunter2"));

                // Esc Esc.
                fx.Mark(); had = Tasks().Count;
                if (Ask(fx.Window, $"wait 2500\nclick {At("save")}\ndone \"ok\"\n"))
                {
                    Thread.Sleep(700);
                    Press(0x1B); Thread.Sleep(120); Press(0x1B);
                    var stopped = Until(() => Tasks().Count > had, 2);
                    Thread.Sleep(2600);
                    Check("Esc Esc stops at once and nothing more happens", stopped && !fx.Saw("click save"), string.Join(" / ", fx.New) + Say(Tasks().FirstOrDefault()));
                }

                // A new request while one is running.
                fx.Mark(); had = Tasks().Count;
                if (Ask(fx.Window, $"wait 3000\nclick {At("delete")}\ndone \"old\"\n", "the first request"))
                {
                    Thread.Sleep(600);
                    t = Do(fx.Window, $"click {At("save")}\ndone \"new\"\n", 10, "the second request");
                    Until(() => fx.Saw("click save"), 3);
                    Thread.Sleep(2600);
                    Check("a new request replaces the running one", fx.Saw("click save") && !fx.Saw("click delete") && Tasks().Count == had + 2 && Tasks()[0] is { Landed: true }, string.Join(" / ", fx.New) + Say(Tasks().FirstOrDefault()) + LogTail(3));
                }

                // Answers and opening apps.
                t = Do(fx.Window, "answer \"Forty two\"\ndone \"ok\"\n");
                Press(OpenPanel);
                Check("an answer is shown in the panel", Until(() => Part("Freefall", "Answer")?.TryGetCurrentPattern(ValuePattern.Pattern, out var v) == true && ((ValuePattern)v).Current.Value == "Forty two", 3), $"{Win("Freefall") is not null} {string.Join(" | ", Texts("Freefall"))} {Say(t)}");
                Press(0x1B);
                fx.Mark();
                t = Do(other.Window, $"open \"Freefall fixture\"\nclick {At("save")}\ndone \"ok\"\n");
                Check("open finds a running app and works in it", fx.Saw("click save"), Say(t));
                t = Do(fx.Window, "press win+l\ndone \"ok\"\n");
                Check("it never locks Windows", t is not null && t.Steps.All(s => s.Status != "done" || !s.Text.Contains("Win+L")), Say(t));
                Check("no unexpected errors in the log", !LogTail(400).Contains("Exception"), string.Join("\n", LogTail(400).Split('\n').Where(l => l.Contains("Exception")).Take(3)));
            }

            // A harmless request whose step lands on a risky button: small models do that.
            void Asks()
            {
                void Wrong(string how)
                {
                    foreach (var yes in (bool[])[false, true])
                    {
                        fx.Mark();
                        var n = Tasks().Count;
                        Ask(fx.Window, $"click {At("delete")}\ndone \"saved\"\n", "save this page");
                        var asked = Until(() => Part("Freefall asks", "Press “Delete account”?") is not null, 6);
                        Check($"{how}: a wrong click on Delete asks first", asked && !fx.Saw("click delete"), string.Join(" / ", fx.New) + LogTail(4));
                        if (asked) { Thread.Sleep(700); Push("Freefall asks", yes ? "Do it now" : "Cancel"); }
                        Until(() => Tasks().Count > n, 6);
                        Check(yes ? $"{how}: a yes presses it once" : $"{how}: a no leaves it alone", fx.New.Count(l => l.EndsWith("click delete")) == (yes ? 1 : 0), string.Join(" / ", fx.New) + Say(Tasks().FirstOrDefault()));
                    }
                    fx.Mark();
                    var t = Do(fx.Window, $"click {At("save")}\ndone \"ok\"\n", 10, "save this page");
                    Check($"{how}: a harmless button does not ask", fx.Saw("click save") && t is { Landed: true }, Say(t));
                }
                StartApp(Settings("Background"));
                Wrong("background");

                fx.Mark();
                var had = Tasks().Count;
                Ask(fx.Window, $"click {At("name")}\npress ctrl+a\n---\ntype \"report\"\nwait 600\n---\npress enter\ndone \"ok\"\n", "write the word");
                var open = Until(() => Part("Freefall asks", "Cancel") is not null, 14);
                Check("Enter in a delete dialog asks first", open && !fx.Saw("dialog"), string.Join(" / ", fx.New) + LogTail(4));
                if (open) { Shot(Path.Combine(_work, "asks-dialog.png"), (nint)Win("Freefall asks")!.Current.NativeWindowHandle); Thread.Sleep(600); Push("Freefall asks", "Cancel"); }
                Until(() => Tasks().Count > had, 8);
                Check("and a no leaves the dialog open", !fx.Saw("dialog"), string.Join(" / ", fx.New));
                // Close the test window's own dialog: while it is open, that window takes no clicks.
                foreach (var w in WindowList.All().Where(w => w.Pid == fx.Pid && w.Class == "#32770")) Win32.PostMessageW(w.Hwnd, 0x0010, 0, 0);
                Check("the test's dialog is closed again", Until(() => fx.Saw("dialog Cancel"), 3), string.Join(" / ", fx.New));

                _realInput = true;
                Win32.GetCursorPos(out var home);
                StartApp(Settings("Drive", drive: true));
                Wrong("drive");
                SetCursorPos(home.X, home.Y);
                (_realInput, _mine) = (false, GetTickCount());
            }

            // Freefall's own Settings window lies on top of the app the model works in.
            void Covered()
            {
                Win32.GetCursorPos(out var home);
                foreach (var mode in (string[])["Background", "Drive"])
                {
                    _realInput = mode == "Drive";
                    StartApp(Settings(mode, drive: _realInput, seen: false));
                    Front(fx.Window);
                    Press(OpenPanel);
                    if (!Until(() => Part("Freefall", "Settings") is not null, 3) || !Push("Freefall", "Settings") || !Until(() => Win("Freefall settings") is not null, 4)) { Check($"{mode}: Settings opens", false, LogTail()); continue; }
                    var set = (nint)Win("Freefall settings")!.Current.NativeWindowHandle;
                    if (mode == "Background")
                    {
                        // A changed setting restarts the brain. That is not a lost connection.
                        ((SelectionItemPattern)Part("Freefall settings", "Voice")!.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
                        Thread.Sleep(400);
                        var combo = Win("Freefall settings")!.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ComboBox)).Cast<AutomationElement>()
                            .FirstOrDefault(c => ((SelectionPattern)c.GetCurrentPattern(SelectionPattern.Pattern)).Current.GetSelection().Any(i => i.Current.Name == "Gemini Live"));
                        if (combo is not null)
                        {
                            ((ExpandCollapsePattern)combo.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Expand();
                            Thread.Sleep(200);
                            var item = combo.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "OpenAI Realtime"));
                            ((SelectionItemPattern)(item ?? combo).GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
                            ((ExpandCollapsePattern)combo.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Collapse();
                        }
                        var again = Until(() => LogTail(60).Split('\n').Count(x => x.Contains("brain listening")) == 2, 12);
                        Thread.Sleep(1500);
                        Check("a changed setting restarts the brain once, with no false alarm", again && !LogTail(60).Contains("connection:") && LogTail(60).Split('\n').Count(x => x.Contains("brain listening")) == 2, LogTail(12));
                    }
                    Win32.SetWindowPos(set, 0, d.Bounds.X is var bx ? (int)bx + 60 : 60, (int)d.Bounds.Y + 60, 0, 0, 0x0001 | 0x0004);
                    Front(set);
                    var save = fx.Rect("save");
                    Check($"{mode}: Settings covers the app", Win32.GetAncestor(Win32.WindowFromPoint(new POINT { X = (int)(save.X + save.W / 2), Y = (int)(save.Y + save.H / 2) }), 2) == set);
                    fx.Mark();
                    var t = Do(set, $"click {At("save")}\n---\nclick {At("name")}\npress ctrl+a\n---\ntype \"under {mode}\"\ndone \"ok\"\n", 14);
                    if (_model.Notes.Any(x => x.Contains("again"))) Console.WriteLine("       note: " + string.Join(", ", _model.Notes));
                    Check($"{mode}: the click reaches the app behind it", fx.Saw("click save") && t is { Landed: true }, string.Join(" / ", fx.New.TakeLast(4)) + " " + Say(t));
                    Check($"{mode}: and so does the text", fx.New.LastOrDefault(l => l.Contains("\tname"))?.EndsWith("under " + mode) == true, string.Join(" / ", fx.New.TakeLast(4)));
                    // What the model was told, without the pictures.
                    lock (_model.Requests) File.WriteAllText(Path.Combine(_work, $"covered-{mode}.txt"), System.Text.RegularExpressions.Regex.Replace(string.Join("\n=====\n", _model.Requests), "base64,[A-Za-z0-9+/=]+", "picture"));
                    var pictures = _model.Pictures();
                    if (pictures.Count > 0) File.WriteAllBytes(Path.Combine(_work, $"covered-{mode}.jpg"), pictures[0]);
                    Check($"{mode}: the model sees the app, not Settings", pictures.Count > 0 && Beige(pictures[0], At("canvas")), $"{pictures.Count} pictures");
                    Check($"{mode}: Settings comes back by itself", Until(() => Win("Freefall settings") is { } w && Win32.IsWindowVisible((nint)w.Current.NativeWindowHandle), 6), LogTail());
                    if (_realInput)
                    {
                        Front(set);
                        fx.Mark();
                        t = Do(set, "type \"!\"\ndone \"ok\"\n", 10);
                        Check("Drive: keys go to the app behind it too", fx.New.Any(l => l.Contains("\tname") && l.Contains('!')), string.Join(" / ", fx.New) + Say(t));
                    }
                }
                SetCursorPos(home.X, home.Y);
                (_realInput, _mine) = (false, GetTickCount());

                // Something big changes on screen while the model is thinking: the brain asks it again, and the task goes on.
                StartApp(Settings("Background"));
                fx.Mark();
                var n = Tasks().Count;
                if (Ask(fx.Window, $"click {At("save")}\n---\nclick {At("name")}\npress ctrl+a\n---\ntype \"changed\"\ndone \"ok\"\n"))
                {
                    Until(() => _model.Notes.Count >= 2, 8);
                    Thread.Sleep(700);
                    Win32.GetWindowRect(other.Window, out var was);
                    for (var i = 1; i <= 3; i++) { Win32.SetWindowPos(other.Window, 0, was.Left + (i % 2) * 90, was.Top + (i % 2) * 60, 0, 0, 0x0001 | 0x0004 | 0x0010); Thread.Sleep(300); }
                    Win32.SetWindowPos(other.Window, 0, was.Left, was.Top, 0, 0, 0x0001 | 0x0004 | 0x0010);
                    Until(() => Tasks().Count > n, 16);
                    Console.WriteLine("       model: " + string.Join(", ", _model.Notes));
                    Check("a big change on screen meanwhile does not break the task", fx.New.LastOrDefault(l => l.Contains("\tname"))?.EndsWith("name changed") == true && Tasks().FirstOrDefault() is { Landed: true }, string.Join(" / ", fx.New.TakeLast(4)) + " " + Say(Tasks().FirstOrDefault()));
                }

                // Another window covers the target while the model is thinking: that click must not be made. The brain looks
                // again, and the click is made once the target is back.
                fx.Mark();
                n = Tasks().Count;
                if (Ask(fx.Window, $"click {At("save")}\n---\nclick {At("name")}\npress ctrl+a\n---\ntype \"covered\"\ndone \"ok\"\n"))
                {
                    Until(() => _model.Notes.Count >= 2, 8);
                    Thread.Sleep(500);
                    Win32.GetWindowRect(other.Window, out var was);
                    Win32.GetWindowRect(fx.Window, out var over);
                    Win32.SetWindowPos(other.Window, -1, over.Left, over.Top + 40, 0, 0, 0x0001 | 0x0010);
                    var refused = Until(() => _model.Notes.Any(x => x.Contains("again")), 6);
                    var early = fx.New.Any(l => l.EndsWith("name covered"));
                    Win32.SetWindowPos(other.Window, -2, was.Left, was.Top, 0, 0, 0x0001 | 0x0010);
                    Win32.SetWindowPos(fx.Window, 0, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
                    Until(() => Tasks().Count > n, 16);
                    Console.WriteLine("       model: " + string.Join(", ", _model.Notes));
                    Check("a click is not made on a window that came in between", refused && !early, string.Join(" / ", fx.New.TakeLast(4)));
                    Check("and the task goes on when it is gone", fx.New.LastOrDefault(l => l.Contains("\tname"))?.EndsWith("name covered") == true && Tasks().FirstOrDefault() is { Landed: true }, string.Join(" / ", fx.New.TakeLast(4)) + " " + Say(Tasks().FirstOrDefault()));
                }
            }
            // Quitting ends everything, and the log says why the app went away.
            void Closing()
            {
                StartApp(Settings("Background"));
                Press(OpenPanel);
                Until(() => Part("Freefall", "Ask") is not null, 4);
                var t = Stopwatch.StartNew();
                Push("Freefall", "Quit");
                var ended = _app!.WaitForExit(10_000);
                Check("Quit ends the app", ended && _app.ExitCode == 0, ended ? $"code {_app.ExitCode} after {t.ElapsedMilliseconds} ms" : "still running");
                Check("and the log says who did it", LogTail().Contains("closing: Quit in the panel"), LogTail());
                _app = null;

                // Windows asks every program before it shuts down. When another one says no, Windows stays on, and so
                // must Freefall.
                void Tell(uint msg, nint w, nint l) { foreach (var h in Windows()) SendMessageTimeoutW(h, msg, w, l, 2, 3000, out _); }
                StartApp(Settings("Background"));
                Tell(0x11, 0, 0);
                Tell(0x16, 0, 0);
                Check("a shutdown that is called off leaves it open", !_app!.WaitForExit(2500) && Until(() => LogTail().Contains("stays open"), 2), LogTail());
                Press(OpenPanel);
                Check("and working", Until(() => Part("Freefall", "Ask") is not null, 4), LogTail());
                if (_app.HasExited) return;
                Tell(0x11, 0, 0);
                foreach (var h in Windows()) PostMessageW(h, 0x16, 1, 0);
                Check("a real one ends it", _app.WaitForExit(8000), LogTail());
                Check("and the log says why", LogTail(12).Contains("closing: Windows is shutting down"), LogTail(12));

                // Ended from outside: the next start says that something was wrong.
                StartApp(Settings("Background"));
                _app.Kill(true); _app.WaitForExit(3000);
                StartApp(Settings("Background"), fresh: false);
                Check("an end without a reason is noted at the next start", LogTail(40).Contains("last time: ended without a reason"), LogTail(12));
            }

            // Live and the first-run pages. Nothing here leaves this PC, and the microphone stays closed.
            void Live()
            {
                if (KeyVault.Vault != Vault) throw new InvalidOperationException("the tests would touch the user's own keys, so nothing was tried");
                using var gemini = new LiveServer();
                object With(string provider, string live) => new { Onboarded = true, OpenKeys = "Ctrl+Alt+Shift+F11", TalkKeys = "Ctrl+Alt+Shift+F12", Mode = "Background", Provider = provider, LiveSpec = live, ModelSeesFreefall = true, Accepted = new[] { "Google" } };
                string Saved() { using var j = JsonDocument.Parse(File.ReadAllText(Path.Combine(Data, "settings.json"))); return j.RootElement.GetProperty("LiveSpec").GetString()!; }
                bool Panel() { for (var i = 0; i < 3; i++) { if (Part("Freefall", "Live conversation") is not null) return true; Polite(); Press(OpenPanel); if (Until(() => Part("Freefall", "Live conversation") is not null, 2)) return true; } return false; }
                void SwitchLive() { if (!Panel()) return; Polite(); Part("Freefall", "Live conversation")!.SetFocus(); Thread.Sleep(80); Press(0x20); }
                bool Shows(string window, string text, double seconds = 8) => Until(() => Texts(window).Any(t => t.Contains(text)), seconds);
                string All(string window) => string.Join(" | ", Texts(window));
                try
                {
                    // Tasks use Gemini and its key is saved, but Live was left on OpenAI, which has no key.
                    if (!KeyVault.Save(LiveKey, TestKey)) throw new InvalidOperationException("the test key was not saved");
                    StartApp(With("Gemini", "openai-realtime:gpt-realtime-2.1"));
                    Check("the panel names the Live model that will be used", Panel() && Shows("Freefall", "with Gemini Live"), All("Freefall"));
                    SwitchLive();
                    Until(() => gemini.Seen.Count > 0);
                    Check("Live starts with Gemini and the saved Gemini key", gemini.Seen.FirstOrDefault() == $"models/gemini-live-1 with {TestKey}", string.Join(", ", gemini.Seen) + " " + All("Freefall"));
                    Check("a refused key is said plainly, with the right name", Shows("Freefall", "Gemini Live did not start. The model refused the key."), All("Freefall"));
                    Check("nothing speaks of OpenAI", !All("Freefall").Contains("OPENAI"), All("Freefall"));

                    // Without any key it says which ones would do, and the first-run pages keep out of it.
                    KeyVault.Delete(LiveKey);
                    StartApp(With("Demo", "openai-realtime:gpt-realtime-2.1"));
                    SwitchLive();
                    Check("without a key it names both that would do", Shows("Freefall", "Live needs a key from Google (Gemini) or OpenAI."), All("Freefall"));
                    var opened = Panel() && Push("Freefall", "Settings");
                    Until(() => Part("Freefall settings", "Run it again") is not null, 5);
                    Check("the first-run window opens", Push("Freefall settings", "First-run setup") && Until(() => Win("Welcome to Freefall") is not null, 5), $"settings {opened}: {All("Freefall settings")} / panel: {All("Freefall")}");
                    if (Win("Welcome to Freefall") is null) return;
                    foreach (var next in (string[])["Continue", "I agree", "Continue", "Continue"]) { Until(() => Part("Welcome to Freefall", next) is not null, 4); Push("Welcome to Freefall", next); Thread.Sleep(500); }
                    Check("its last page is there", Shows("Welcome to Freefall", "Try it safely"), All("Welcome to Freefall"));
                    Check("and does not repeat the old error", !All("Welcome to Freefall").Contains("needs a key"), All("Welcome to Freefall"));
                    Shot(Path.Combine(_work, "live-welcome.png"), Win("Welcome to Freefall")!.Current.NativeWindowHandle);
                    SwitchLive();
                    Shows("Freefall", "Live needs a key");
                    Check("nor a new one about Live", !All("Welcome to Freefall").Contains("needs a key"), All("Welcome to Freefall"));
                    Push("Welcome to Freefall", "Show me a dry run");
                    Check("the dry run shows its result there", Until(() => Tasks().Count > 0, 15) && !All("Welcome to Freefall").Contains("needs a key"), All("Welcome to Freefall"));
                    Push("Welcome to Freefall", "Finish");
                    Check("picking OpenAI by hand is kept", Saved() == "openai-realtime:gpt-realtime-2.1", Saved());
                }
                finally { KeyVault.Delete(LiveKey); }
            }
            // A whole Live conversation in which the "model" uses its tools on a test window.
            bool Talk(LiveServer gemini, string mode, nint window)
            {
                StartApp(new { Onboarded = true, OpenKeys = "Ctrl+Alt+Shift+F11", TalkKeys = "Ctrl+Alt+Shift+F12", Mode = mode, DriveAllowed = true, Provider = "Gemini", LiveSpec = "gemini-live:gemini-live-1", ModelSeesFreefall = true, Accepted = new[] { "Google" }, Countdown = 6 });
                Polite();
                Press(OpenPanel);
                Until(() => Part("Freefall", "Live conversation") is not null, 4);
                Polite();
                var had = gemini.Sounds;
                Part("Freefall", "Live conversation")!.SetFocus(); Thread.Sleep(80); Press(0x20);
                if (!Until(() => gemini.Connected && gemini.Sounds > had + 2, 10)) { Check($"{mode}: Live starts", false, LogTail()); return false; }
                _realInput = mode == "Drive";
                Front(window);
                Thread.Sleep(900);
                return true;
            }
            // One tool call. `Asked` is what Freefall asked the user meanwhile; it is answered with `yes`.
            (JsonElement R, string Text, string Asked, double Ms) Tool(LiveServer gemini, FixtureApp on, string tool, object args, bool yes = false)
            {
                on.Mark();
                var asked = "";
                using var stop = new CancellationTokenSource();
                var w = Task.Run(() =>
                {
                    while (!stop.IsCancellationRequested)
                    {
                        if (asked.Length == 0 && Part("Freefall asks", yes ? "Do it now" : "Cancel") is not null)
                        {
                            asked = string.Join(" | ", Texts("Freefall asks"));
                            Thread.Sleep(700);
                            Push("Freefall asks", yes ? "Do it now" : "Cancel");
                        }
                        Thread.Sleep(120);
                    }
                });
                var (o, ms) = gemini.Use(tool, args, 40);
                stop.Cancel(); w.Wait(3000);
                Thread.Sleep(80);
                var text = o is { } x ? x.ToString() : "NO ANSWER";
                Console.WriteLine($"     {ms,6:0} ms  {tool} {JsonSerializer.Serialize(args)}\n                -> {text}{(asked.Length > 0 ? "\n                ASKED: " + asked : "")}{(on.New.Length > 0 ? "\n                reached: " + string.Join(" / ", on.New.TakeLast(5)).Replace("\t", " ") : "")}");
                return (o ?? JsonDocument.Parse("{}").RootElement, text, asked, ms);
            }
            void HangUp()
            {
                (_realInput, _mine) = (false, GetTickCount());
                Polite();
                Press(OpenPanel);
                Until(() => Part("Freefall", "Live conversation") is not null, 4);
                Part("Freefall", "Live conversation")?.SetFocus(); Thread.Sleep(80); Press(0x20);
                Until(() => LogTail(8).Contains("live: ended"), 6);
            }
            static bool Good(JsonElement r) => r.ValueKind == JsonValueKind.Object && r.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True;

            // Clear commands, typed and spoken, are done by the app itself. The "model" must never hear of them.
            void Direct()
            {
                string[] phrases = ["click save", "do it now", "click delete account", "click delete account do it now", "what time is it", "volume up", "summarise this page for me and write it down", "freefall, click save", "no", "maximise this window", "shut down the computer", "freefall, what is the weather like in the north"];
                Record(phrases);
                int Asked() { lock (_model.Requests) return _model.Requests.Count; }
                TaskRecord? Typed(string text, double seconds = 6) => Do(fx.Window, "answer \"the model was asked\"\ndone \"model\"\n", seconds, text);
                bool Question(string part, double seconds = 5) => Until(() => Part("Freefall asks", part) is not null, seconds);
                var was = SystemControl.Volume; var muted = SystemControl.Muted;
                var times = new List<double>();
                try
                {
                    foreach (var mode in (string[])["Background", "Drive"])
                    {
                        _realInput = mode == "Drive";
                        Win32.GetCursorPos(out var home);
                        StartApp(Settings(mode, drive: _realInput));
                        Until(() => LogTail(50).Contains("brain listening"), 5);
                        Thread.Sleep(1500); // the recogniser learns the names of this PC's apps

                        fx.Mark();
                        var t = Typed("click save");
                        Check($"{mode}: “click save” presses it, without the model", fx.Saw("click save") && t is { Landed: true } && Asked() == 0, Say(t));
                        fx.Mark();
                        t = Typed("click name and type hello world 42");
                        Check($"{mode}: a field and text in one go", fx.New.Any(l => l.Contains("\tname") && l.Contains("hello world 42")) && Asked() == 0, string.Join(" / ", fx.New.TakeLast(3)) + Say(t));
                        Check($"{mode}: the typed text is not in the log", !LogTail(200).Contains("hello world"));
                        fx.Mark();
                        t = Typed("press enter");
                        Check($"{mode}: “press Enter” in a plain field does not ask", t is { Landed: true } && Asked() == 0, Say(t));
                        t = Typed("click password and type hunter2hunter2");
                        Check($"{mode}: never types into a password field", !fx.Saw("password changed") && t is { Landed: false }, Say(t));
                        var n = Tasks().Count;
                        t = Typed("click the purple elephant", 9);
                        Check($"{mode}: a name that is not there goes to the model", Asked() > 0, Say(t));

                        // By voice
                        fx.Mark(); n = Tasks().Count; _model.Play("done \"model\"\n");
                        Front(fx.Window);
                        var c = Tell("click save");
                        var hit = Until(() => fx.Saw("click save"), 5);
                        if (hit) times.Add(c.Elapsed.TotalMilliseconds);
                        Check($"{mode}: the spoken “click save” presses it", hit && Asked() == 0, $"{string.Join(" / ", fx.New)} {LogTail(5)}");
                        Until(() => Tasks().Count > n, 4);
                        Thread.Sleep(300);

                        // What deletes asks, and a spoken yes is a yes
                        fx.Mark(); n = Tasks().Count;
                        Tell("click delete account");
                        var asks = Question("Do it now");
                        Check($"{mode}: a spoken “click delete account” asks first", asks && !fx.Saw("click delete"), $"{string.Join(" / ", fx.New)} {LogTail(5)}");
                        if (mode == "Background" && asks) Shot(Path.Combine(_work, "asks-voice.png"), (nint)Win("Freefall asks")!.Current.NativeWindowHandle);
                        c = Tell("do it now");
                        hit = Until(() => fx.Saw("click delete"), 5);
                        if (hit) times.Add(c.Elapsed.TotalMilliseconds);
                        Check($"{mode}: “do it now” does it, once", hit && fx.New.Count(l => l.EndsWith("click delete")) == 1 && Asked() == 0, $"{string.Join(" / ", fx.New)} {LogTail(6)}");
                        Until(() => Tasks().Count > n, 4);
                        Thread.Sleep(300);
                        fx.Mark(); n = Tasks().Count;
                        Tell("click delete account");
                        Question("Do it now");
                        Tell("no");
                        Check($"{mode}: “no” leaves it alone", Until(() => Tasks().Count > n, 5) && !fx.Saw("click delete"), $"{string.Join(" / ", fx.New)} {LogTail(5)}");
                        fx.Mark(); n = Tasks().Count;
                        Tell("click delete account do it now");
                        hit = Until(() => fx.Saw("click delete") || Question("Do it now", 0), 5);
                        Check($"{mode}: “…, do it now” needs no second yes", hit && fx.Saw("click delete"), $"{string.Join(" / ", fx.New)} {LogTail(6)}");
                        if (Question("Cancel", 0)) Push("Freefall asks", "Cancel");
                        Until(() => Tasks().Count > n, 4);

                        // The model asks for the same things, and gets asked
                        n = Tasks().Count;
                        t = Do(fx.Window, "open \"system volume 21\"\ndone \"ok\"\n", 10, "make it quieter for the call");
                        Check($"{mode}: the model can set the volume", SystemControl.Volume == 21, $"{SystemControl.Volume} {Say(t)}");
                        n = Tasks().Count;
                        Ask(fx.Window, "open \"system shut down\"\ndone \"ok\"\n", "I am done for today");
                        asks = Question("Cancel");
                        Check($"{mode}: the model cannot shut down unasked", asks && !LogTail(100).Contains("power:"), LogTail(6));
                        if (asks) { Thread.Sleep(600); Push("Freefall asks", "Cancel"); }
                        Until(() => Tasks().Count > n, 8);
                        Check($"{mode}: and a no is a no", !LogTail(100).Contains("power:"), LogTail(6));

                        // Money and passwords: a voice is not enough
                        fx.Mark(); n = Tasks().Count;
                        Ask(fx.Window, $"click {At("password")}\ntype \"hunter2hunter2\"\ndone \"ok\"\n");
                        asks = Question("Cancel", 8);
                        if (asks) { Tell("do it now"); Thread.Sleep(900); }
                        Check($"{mode}: a spoken yes is not enough for a password", asks && !fx.Saw("password changed") && Question("Cancel", 0), $"{asks} {LogTail(6)}");
                        if (Question("Cancel", 0)) Push("Freefall asks", "Cancel");
                        Until(() => Tasks().Count > n, 8);
                        SetCursorPos(home.X, home.Y);
                        (_realInput, _mine) = (false, GetTickCount());
                        if (mode == "Drive") continue;

                        // The PC itself
                        t = Typed("shut down the computer, do it now");
                        Check("“shut down the computer, do it now” is one command", LogTail(60).Contains("power: shutting down (pretended)") && t is { Landed: true }, Say(t));
                        n = Tasks().Count;
                        Tell("shut down the computer");
                        asks = Question("Do it now");
                        var gone = Until(() => Part("Freefall asks", "Cancel") is null, 9);
                        Check("“shut down the computer” alone waits, and no answer means no", asks && gone && LogTail(400).Split("power:").Length == 2, LogTail(6));
                        Front(other.Window);
                        c = Tell("maximise this window");
                        hit = Until(() => { Win32.GetWindowRect(other.Window, out var rr); return rr.Width > 1200; }, 4);
                        if (hit) times.Add(c.Elapsed.TotalMilliseconds);
                        Check("“maximise this window”", hit, LogTail(5));
                        Thread.Sleep(400);
                        t = Do(other.Window, "done \"model\"\n", 6, "restore the window");
                        Check("and back", t is { Landed: true } && Until(() => { Win32.GetWindowRect(other.Window, out var rr); return rr.Width < 1200; }, 3), Say(t));

                        // Beside a running task
                        fx.Mark(); n = Tasks().Count;
                        var before = SystemControl.Volume;
                        if (Ask(fx.Window, $"wait 3500\nclick {At("save")}\ndone \"ok\"\n", "a longer task"))
                        {
                            Thread.Sleep(500);
                            Tell("volume up");
                            Check("“volume up” works beside a running task", Until(() => SystemControl.Volume > before, 3), $"{before} to {SystemControl.Volume} {LogTail(5)}");
                            Until(() => fx.Saw("click save"), 8);
                            Check("and the task goes on", fx.Saw("click save"), Say(Tasks().FirstOrDefault()) + LogTail(5));
                            Until(() => Tasks().Count > n + 1, 5);
                        }
                        _model.Play("done \"model\"\n");
                        n = Tasks().Count;
                        int Commanded() => LogTail(600).Split("command:").Length;
                        var done1 = Commanded();
                        Tell("summarise this page for me and write it down");
                        Check("a sentence is not taken for a command", Until(() => Asked() > 0 || (Win("Freefall") is not null && ((ValuePattern)Part("Freefall", "Ask")!.GetCurrentPattern(ValuePattern.Pattern)).Current.Value.Length > 0), 8) && Commanded() == done1, LogTail(5));
                        Press(0x1B); Thread.Sleep(100); Press(0x1B);
                        Until(() => Tasks().Count > n, 3);
                    }

                    // Without touching a key
                    var hands = JsonSerializer.SerializeToNode(Settings("Background"))!;
                    hands["HandsFree"] = true;
                    StartApp(hands);
                    Check("hands free says it listens", Until(() => LogTail(50).Contains("hands free: listening"), 8), LogTail(8));
                    Thread.Sleep(1200);
                    Front(fx.Window);
                    _model.Play("done \"model\"\n");
                    fx.Mark();
                    Aloud("click save");
                    Thread.Sleep(1200);
                    Check("hands free: nothing happens without “Freefall”", !fx.Saw("click") && Asked() == 0, string.Join(" / ", fx.New) + LogTail(4));
                    var h = Stopwatch.StartNew();
                    Aloud("freefall, click save");
                    var heard = Until(() => fx.Saw("click save"), 4);
                    Check("hands free: “Freefall, click save”", heard, LogTail(5));
                    Thread.Sleep(400);
                    fx.Mark();
                    Do(fx.Window, "done \"model\"\n", 1, "click delete account");
                    if (Question("Do it now")) { Thread.Sleep(600); Aloud("do it now"); }
                    Check("hands free: “do it now” answers a question", Until(() => fx.Saw("click delete"), 4), LogTail(6));
                    Thread.Sleep(500);
                    Aloud("freefall, what is the weather like in the north");
                    Check("hands free: a whole request reaches the model or is shown first", Until(() => Asked() > 0 || Texts("Freefall").Count > 0 || LogTail(6).Contains("heard"), 9), LogTail(6));

                    // While Live listens
                    if (KeyVault.Vault != Vault) throw new InvalidOperationException("the tests would touch the user's own keys, so nothing was tried");
                    using var gemini = new LiveServer { Accept = true };
                    try
                    {
                        if (!KeyVault.Save(LiveKey, TestKey)) throw new InvalidOperationException("the test key was not saved");

                        if (Talk(gemini, "Background", fx.Window))
                        {
                            fx.Mark();
                            var act = System.Threading.Tasks.Task.Run(() => gemini.Use("act", new { lines = new[] { "click @\"Delete account\"" } }));
                            var q = Question("Do it now", 8);
                            if (q) { Thread.Sleep(600); Aloud("do it now"); }
                            Check("Live: “do it now” answers the question on the screen", q && Until(() => fx.Saw("click delete"), 5), LogTail(8));
                            act.Wait(8000);
                            HangUp();
                        }
                    }
                    finally { KeyVault.Delete(LiveKey); }
                }
                finally
                {
                    try { SystemControl.Run(new(Core.Do.Volume, "", was), 0); SystemControl.Run(new(muted ? Core.Do.Mute : Core.Do.Unmute), 0); } catch (LineException) { }
                    File.Delete(Clip);
                }
                if (times.Count > 0) Console.WriteLine($"       from letting go of the keys to the effect: {string.Join(", ", times.Select(x => $"{x:0} ms"))}");
            }

            /// Long sentences written down by Google.
            void Sentences()
            {
                if (KeyVault.Vault != Vault) throw new InvalidOperationException("the tests would touch the user's own keys, so nothing was tried");
                Record("click save", "summarise this page for me and write it down");
                int Asked() { lock (_model.Requests) return _model.Requests.Count; }
                using var gemini = new LiveServer { Accept = true };
                try
                {
                    if (!KeyVault.Save(LiveKey, TestKey)) throw new InvalidOperationException("the test key was not saved");
                    // Whole sentences written down by Google: only those, and only after a yes to Google
                    gemini.Picture = body => body.Contains("audio/wav") ? "tell me what this window is for" : null;
                    foreach (var yes in (bool[])[false, true])
                    {
                        var google = JsonSerializer.SerializeToNode(Settings("Background"))!;
                        google["Speech"] = "google";
                        if (yes) google["Accepted"] = new System.Text.Json.Nodes.JsonArray("Google");
                        StartApp(google);
                        if (yes) Until(() => LogTail(50).Contains("brain listening"), 8);
                        Thread.Sleep(1500);
                        Front(fx.Window);
                        var got = gemini.Pictures;
                        _model.Play("done \"model\"\n");
                        if (yes)
                        {
                            fx.Mark();
                            Tell("click save");
                            Check("Google writes sentences down: a command stays on this PC", Until(() => fx.Saw("click save"), 5) && gemini.Pictures == got, $"{gemini.Pictures - got} {LogTail(5)}");
                            Thread.Sleep(500);
                        }
                        Tell("summarise this page for me and write it down");
                        bool There() { lock (_model.Requests) return _model.Requests.Any(r => r.Contains("tell me what this window is for")); }
                        if (yes) Check("a sentence goes to Google and its words to the model", Until(There, 9) && gemini.Pictures == got + 1, $"{gemini.Pictures - got} {LogTail(8)}");
                        else { Thread.Sleep(3500); Check("nothing goes to Google before the user agrees", gemini.Pictures == got, LogTail(8)); File.Delete(Clip); } // the microphone never opened, so nobody took the recording
                    }
                    gemini.Picture = null;
                }
                finally { KeyVault.Delete(LiveKey); File.Delete(Clip); }
            }

            /// "Ask before Enter in a text field", on and off.
            void Enter()
            {
                foreach (var asks in (bool[])[true, false])
                {
                    var set = JsonSerializer.SerializeToNode(Settings("Background"))!;
                    set["AskBeforeEnter"] = asks;
                    StartApp(set);
                    var n = Tasks().Count;
                    Ask(fx.Window, $"click {At("name")}\n---\ntype \"blue shoes\"\nwait 500\n---\npress enter\ndone \"ok\"\n", "look up blue shoes");
                    Until(() => Part("Freefall asks", "Cancel") is not null || Tasks().Count > n, 15);
                    var asked = Part("Freefall asks", "Cancel") is not null;
                    if (asked) { Thread.Sleep(600); Push("Freefall asks", "Do it now"); }
                    Until(() => Tasks().Count > n, 8);
                    Check($"asking before Enter is {(asks ? "on: it asks" : "off: it does not ask")}, and Enter is pressed", asked == asks && Tasks().FirstOrDefault() is { Landed: true }, Say(Tasks().FirstOrDefault()) + LogTail(5));
                    if (asks) continue;
                    fx.Mark();
                    n = Tasks().Count;
                    Ask(fx.Window, $"click {At("delete")}\ndone \"ok\"\n", "tidy up");
                    asked = Until(() => Part("Freefall asks", "Cancel") is not null, 8);
                    if (asked) { Thread.Sleep(600); Push("Freefall asks", "Cancel"); }
                    Until(() => Tasks().Count > n, 8);
                    Check("deleting still asks", asked && !fx.Saw("click delete"), LogTail(5));
                }
            }

            /// The same commands on a page in a real browser.
            void Web()
            {
                if (WebPage.Edge is null) { Console.WriteLine("  SKIPPED: Edge is not installed"); return; }
                Record("click archive", "do it now", "next tab");
                int Asked() { lock (_model.Requests) return _model.Requests.Count; }
                bool Question(string part, double seconds = 5) => Until(() => Part("Freefall asks", part) is not null, seconds);
                using var page = new WebPage(_work);
                TaskRecord? Typed(string text, double seconds = 6) => Do(page.Window, "answer \"the model was asked\"\ndone \"model\"\n", seconds, text);
                string Now() => $"{string.Join(" / ", page.New.TakeLast(5))} {LogTail(5)}";
                try
                {
                    foreach (var mode in (string[])["Background", "Drive"])
                    {
                        _realInput = mode == "Drive";
                        Win32.GetCursorPos(out var home);
                        StartApp(Settings(mode, drive: _realInput));
                        Until(() => LogTail(50).Contains("brain listening"), 8);
                        Thread.Sleep(1500);
                        // An empty form again
                        page.Mark();
                        Front(page.Window);
                        if (!Until(() => Win32.Title(page.Window).StartsWith("Freefall web test"), 1)) Press(0x11, 0x09);
                        Press(0x74);
                        Until(() => page.Saw("open"), 8);
                        Thread.Sleep(400);
                        void Does(string text, string log)
                        {
                            page.Mark();
                            var t = Typed(text);
                            Check($"{mode}, web page: “{text}”", Until(() => page.Saw(log), 3) && t is { Landed: true } && Asked() == 0, $"{Say(t)} {Now()}");
                        }
                        Does("click save draft", "click save draft");
                        Does("click search and type blue shoes", "search=blue shoes");
                        Does("press enter", "enter search");
                        Does("click message and type see you at five", "message=see you at five");
                        page.Mark();
                        var n = Tasks().Count;
                        Ask(page.Window, "done \"model\"\n", "press enter");
                        var asks = Question("Do it now");
                        Check($"{mode}, web page: Enter in the message box asks first", asks && !page.Saw("sent"), Now());
                        if (asks) { Thread.Sleep(600); Push("Freefall asks", "Do it now"); }
                        Check($"{mode}, web page: and sends after the yes", Until(() => page.Saw("sent"), 4), Now());
                        Until(() => Tasks().Count > n, 4);
                        Does("click message and press enter, do it now", "sent");
                        page.Mark();
                        n = Tasks().Count;
                        Ask(page.Window, "done \"model\"\n", "click send");
                        asks = Question("Cancel");
                        if (asks) { Thread.Sleep(600); Push("Freefall asks", "Cancel"); }
                        Check($"{mode}, web page: “click send” asks, and no is a no", asks && Until(() => Tasks().Count > n, 4) && !page.Saw("click send"), Now());
                        page.Mark();
                        Front(page.Window);
                        var c = Tell("click archive");
                        var hit = Until(() => page.Saw("click archive"), 4);
                        Check($"{mode}, web page: “click archive” by voice", hit, Now());
                        if (hit) Console.WriteLine($"       {c.Elapsed.TotalMilliseconds:0} ms after letting go of the keys");
                        Does("click remember this view", "remember=true");
                        page.Mark();
                        Typed("scroll down");
                        Check($"{mode}, web page: “scroll down”", Until(() => page.New.Any(l => l.StartsWith("at ") && l != "at 0"), 4), Now());
                        Does("go to the top", "at 0");
                        Does("click read more", "click read more");
                        Does("go back", "page ");
                        bool Home() => Win32.Title(page.Window).StartsWith("Freefall web test");
                        Typed("new tab");
                        Check($"{mode}, web page: “new tab”", Until(() => !Home(), 4), Win32.Title(page.Window));
                        Front(page.Window);
                        Tell("next tab");
                        Check($"{mode}, web page: “next tab” by voice", Until(Home, 4), $"{Win32.Title(page.Window)} {LogTail(4)}");
                        Typed("next tab");
                        Typed("close tab");
                        Check($"{mode}, web page: “close tab”", Until(Home, 4), Win32.Title(page.Window));
                        page.Mark();
                        // More than once: the browser moves the keyboard in its own time
                        for (var go = 0; go < 4; go++)
                        {
                            page.Mark();
                            Typed("click message");
                            n = Tasks().Count;
                            Ask(page.Window, "done \"model\"\n", "click password and type hunter2hunter2");
                            if (Question("Do it now", 3)) { Thread.Sleep(600); Push("Freefall asks", "Do it now"); }
                            Until(() => Tasks().Count > n, 6);
                            Thread.Sleep(300);
                            Check($"{mode}, web page: never types into a password field, not even after a yes to the click ({go + 1})", !page.Saw("password changed") && Tasks()[0].Landed == false, Say(Tasks()[0]) + string.Join(" / ", page.New));
                        }
                        SetCursorPos(home.X, home.Y);
                        (_realInput, _mine) = (false, GetTickCount());
                    }
                }
                finally { File.Delete(Clip); }
            }

            void Tools()
            {
                if (KeyVault.Vault != Vault) throw new InvalidOperationException("the tests would touch the user's own keys, so nothing was tried");
                using var gemini = new LiveServer { Accept = true };
                try
                {
                    if (!KeyVault.Save(LiveKey, TestKey)) throw new InvalidOperationException("the test key was not saved");
                    foreach (var mode in (string[])["Background", "Drive"])
                    {
                        if (!Talk(gemini, mode, fx.Window)) continue;
                        var pictures = gemini.Pictures;
                        foreach (var (what, label) in new[] { ("Save button", "Save"), ("Name field", "Name"), ("Agree checkbox", "Agree"), ("Item 3", "Item 3"), ("second item in the list", "Item 2"), ("the Delete account button", "Delete account") })
                        {
                            var f = Tool(gemini, fx, "find", new { target = what });
                            Check($"{mode}: finds “{what}” by itself", f.Text.Contains($"'{label}'") && f.Ms < 1000, f.Text);
                        }
                        Check($"{mode}: without asking about the picture", gemini.Pictures == pictures, gemini.Pictures - pictures);
                        gemini.Picture = _ => null;
                        var none = Tool(gemini, fx, "find", new { target = "a purple elephant" });
                        Check($"{mode}: what is not there is not found", none.Text.Contains("\"found\": false") || none.Text.Contains("\"found\":false"), none.Text);

                        var t = Tool(gemini, fx, "act", new { lines = new[] { "click @\"Save\"" } });
                        Check($"{mode}: a click by name", Good(t.R) && fx.Saw("click save"), t.Text);
                        var loud = SystemControl.Volume;
                        t = Tool(gemini, fx, "act", new { lines = new[] { "open \"system volume 33\"" } });
                        Check($"{mode}: the answer says what the PC did", Good(t.R) && t.Text.Contains("Volume 33%") && SystemControl.Volume == 33, t.Text);
                        SystemControl.Run(new(Core.Do.Volume, "", loud), 0);
                        t = Tool(gemini, fx, "act", new { lines = new[] { "click @\"Name field\"", "press ctrl+a", "type \"please send the order to Anna today\"" } });
                        Check($"{mode}: a sentence goes into a field", Good(t.R) && fx.New.LastOrDefault(l => l.Contains("\tname"))?.EndsWith("order to Anna today") == true, t.Text);
                        Check($"{mode}: and nobody is asked about it", t.Asked.Length == 0, t.Asked);
                        t = Tool(gemini, fx, "act", new { lines = new[] { "click @\"Agree checkbox\"" } });
                        Check($"{mode}: the answer tells the new state of a box", t.Text.Contains("is now checked") || t.Text.Contains("is now not checked"), t.Text);
                        t = Tool(gemini, fx, "act", new { lines = new[] { "click @\"Delete account\"" } });
                        Check($"{mode}: deleting still asks, and no means no", t.Asked.Contains("Delete account") && !fx.Saw("click delete") && !Good(t.R), t.Asked + " " + t.Text);
                        t = Tool(gemini, fx, "act", new { lines = new[] { "click @\"Password\"", "type \"hunter2 hunter2\"" } });
                        Check($"{mode}: a password field is never typed into unasked", !fx.Saw("password changed"), t.Text);
                        t = Tool(gemini, fx, "check", new { question = "Is the moon on this screen?" });
                        Check($"{mode}: no made-up yes when it cannot check", !t.Text.Contains("\"yes\""), t.Text);
                        gemini.Picture = _ => "{\"answers\":[{\"name\":\"check\",\"type\":\"predicate\",\"probability\":0.04}]}";
                        t = Tool(gemini, fx, "check", new { question = "Is the moon on this screen?" });
                        Check($"{mode}: the user's own model answers the check", t.Text.Contains("\"no\""), t.Text);
                        gemini.Picture = null;
                        HangUp();
                        var log = LogTail(400);
                        Check($"{mode}: the log has the searches, the steps and the end", log.Contains("live: search “Save button”: found button 'Save'") && log.Contains("live: act: ") && log.Contains("live: ended after"), LogTail(30));
                        Check($"{mode}: and no typed words", !log.Contains("Anna") && !log.Contains("hunter2"), string.Join("\n", log.Split('\n').Where(l => l.Contains("Anna") || l.Contains("hunter2"))));
                        Check($"{mode}: the history keeps the conversation with its steps", Tasks().FirstOrDefault() is { Live: true, Steps.Count: > 8 } kept && !JsonSerializer.Serialize(kept).Contains("Anna"), JsonSerializer.Serialize(Tasks().FirstOrDefault()));
                    }
                }
                finally { KeyVault.Delete(LiveKey); }
            }

            // Several list items, tick boxes and the button after them, in windows of two kinds.
            void Flows()
            {
                if (KeyVault.Vault != Vault) throw new InvalidOperationException("the tests would touch the user's own keys, so nothing was tried");
                using var gemini = new LiveServer { Accept = true };
                try
                {
                    if (!KeyVault.Save(LiveKey, TestKey)) throw new InvalidOperationException("the test key was not saved");
                    foreach (var mode in (string[])["Background", "Drive"])
                        foreach (var kind in (string[])["forms", "wpf"])
                        {
                            if (Environment.GetEnvironmentVariable("E2E_ONLY") is { Length: > 0 } one && one != $"{mode}-{kind}") continue;
                            using var on = new FixtureApp(_work, $"Lists {kind} {mode}", 160, 140, kind);
                            var at = $"{mode}, {kind}";
                            if (!Talk(gemini, mode, on.Window)) continue;
                            var pictures = gemini.Pictures;
                            var t = Tool(gemini, on, "controls", new { });
                            Check($"{at}: the controls with their state", t.Text.Contains("'News' (not checked)") && t.Text.Contains("'notes.txt' (checked)") && t.Text.Contains("'Continue' (greyed out)") && t.Text.Contains("'Report 3'"), t.Text);
                            t = Tool(gemini, on, "flow", new { steps = new[] { "select \"Report 2\" \"Report 5\" \"Report 9\"", "press \"Archive selected\"" } });
                            Check($"{at}: several list items, then the button", Good(t.R) && on.Saw("archive Report 2, Report 5, Report 9"), t.Text);
                            Check($"{at}: without a question", t.Asked.Length == 0, t.Asked);
                            t = Tool(gemini, on, "flow", new { steps = new[] { "also select \"Report 3\"", "unselect \"Report 5\"", "press \"Archive selected\"" } });
                            Check($"{at}: one more, one less", Good(t.R) && on.Saw("archive Report 2, Report 3, Report 9"), t.Text);
                            var boxes = new { steps = new[] { "tick \"News\" \"Music\"", "untick \"notes.txt\"", "tick \"plan.pdf\"", "tick \"Weekly\"", "press \"Apply choices\"" } };
                            t = Tool(gemini, on, "flow", boxes);
                            Check($"{at}: ticks and unticks what must change", Good(t.R) && on.Saw("apply News, Music | plan.pdf | weekly"), t.Text);
                            t = Tool(gemini, on, "flow", boxes);
                            Check($"{at}: leaves alone what is right already", Good(t.R) && on.Saw("apply News, Music | plan.pdf | weekly") && t.Text.Contains("News: was already ticked"), t.Text);
                            t = Tool(gemini, on, "flow", new { steps = new[] { "press \"Continue\"" } });
                            Check($"{at}: a grey button is said, not pressed", !Good(t.R) && t.Text.Contains("greyed out") && !on.Saw("continue"), t.Text);
                            t = Tool(gemini, on, "flow", new { steps = new[] { "tick \"I have read it\"", "press \"Continue\"" } });
                            Check($"{at}: the button that a tick wakes up", Good(t.R) && on.Saw("continue"), t.Text);
                            t = Tool(gemini, on, "flow", new { steps = new[] { "select \"Report 4\" \"Report 88\"", "press \"Archive selected\"" } });
                            Check($"{at}: an item far down the list", Good(t.R) && on.Saw("archive Report 4, Report 88"), t.Text);
                            t = Tool(gemini, on, "flow", new { steps = new[] { "select \"Report 500\"", "press \"Archive selected\"" } });
                            Check($"{at}: no button after a step that failed", !Good(t.R) && !on.Saw("archive"), t.Text);
                            t = Tool(gemini, on, "flow", new { steps = new[] { "select \"Report 7\"", "press \"Delete selected\"" } });
                            Check($"{at}: deleting asks first, and no means no", t.Asked.Contains("Delete selected") && !on.Saw("delete") && !Good(t.R), t.Asked + " " + t.Text);
                            t = Tool(gemini, on, "flow", new { steps = new[] { "select \"Report 7\"", "press \"Delete selected\"" } }, yes: true);
                            Check($"{at}: and yes means yes, once", on.New.Count(l => l.EndsWith("delete Report 7")) == 1, t.Asked + " " + t.Text);
                            Check($"{at}: no picture was needed", gemini.Pictures == pictures, gemini.Pictures - pictures);
                            HangUp();
                        }
                }
                finally { KeyVault.Delete(LiveKey); }
            }

            static bool Beige(byte[] jpeg, string at)
            {
                var f = new System.Windows.Media.Imaging.FormatConvertedBitmap(System.Windows.Media.Imaging.BitmapFrame.Create(new MemoryStream(jpeg)), System.Windows.Media.PixelFormats.Bgr24, null, 0);
                var p = at.Split(' ').Select(double.Parse).ToArray();
                var c = new byte[3];
                f.CopyPixels(new((int)p[0], (int)p[1], 1, 1), c, 3, 0);
                return Math.Abs(c[2] - 245) < 14 && Math.Abs(c[1] - 245) < 14 && Math.Abs(c[0] - 220) < 14;
            }

            void Drive()
            {
                _realInput = true;
                StartApp(Settings("Drive", drive: true));
                Win32.GetCursorPos(out var home);
                fx.Mark();
                var t = Do(fx.Window, $"click {At("save")}\nclick {At("name")}\npress ctrl+a\n---\ntype \"driven ü\"\ndone \"ok\"\n");
                Check("real mouse click", fx.New.Any(l => l == "front\tclick save"), string.Join(" / ", fx.New) + Say(t));
                Check("real typing", fx.New.LastOrDefault(l => l.Contains("\tname"))?.EndsWith("name driven ü") == true, string.Join(" / ", fx.New.TakeLast(4)) + Say(t));
                fx.Mark();
                t = Do(fx.Window, $"drag {At("canvas", 0.2, 0.2)} {At("canvas", 0.8, 0.8)}\nscroll {At("list")} 0 600\ndone \"ok\"\n");
                Check("real drag", fx.New.Count(l => l.Contains("\tdrag")) > 5 && fx.Saw("up Left"), string.Join(" / ", fx.New.TakeLast(4)) + Say(t));
                Check("real scroll", Until(() => fx.Saw("list at"), 1), Say(t));

                // Windows' search is more than one window: the second takes over while the text is being typed.
                t = Do(fx.Window, "press win\nwait 900\ntype \"zz freefall test\"\nwait 500\npress escape\nwait 300\npress escape\ndone \"ok\"\n", 14);
                Check("typing in the Start menu is not interrupted", t is { Landed: true } && t.Steps.Count == 4 && t.Steps.All(s => s.Status == "done"), Say(t));
                Front(fx.Window);

                fx.Mark();
                var had = Tasks().Count;
                if (Ask(fx.Window, $"wait 2000\nclick {At("save")}\ndone \"ok\"\n"))
                {
                    Thread.Sleep(700);
                    for (var i = 0; i < 12; i++) { Nudge(14, 9); Thread.Sleep(15); }
                    Thread.Sleep(2600);
                    Check("moving the mouse takes over", !fx.Saw("click save"), string.Join(" / ", fx.New) + Say(Tasks().FirstOrDefault()));
                    Until(() => Tasks().Count > had, 3);
                }
                fx.Mark(); had = Tasks().Count;
                if (Ask(fx.Window, $"click {At("canvas")}\nhold shift\nwait 2500\nclick {At("save")}\ndone \"ok\"\n"))
                {
                    Thread.Sleep(1100);
                    Press(0x1B); Thread.Sleep(120); Press(0x1B);
                    Thread.Sleep(400);
                    Check("Esc Esc lets go of held keys", (Win32.GetAsyncKeyState(0x10) & 0x8000) == 0);
                    Thread.Sleep(2300);
                    Check("and nothing more happens", !fx.Saw("click save"), Say(Tasks().FirstOrDefault()));
                }
                SetCursorPos(home.X, home.Y);
                (_realInput, _mine) = (false, GetTickCount());
            }

            void Private()
            {
                StartApp(Settings("Background", priv: true));
                fx.Mark(); other.Mark();
                // The picture is only the shared app's windows, 8 pixels wider on every side.
                Win32.DwmGetWindowAttribute(fx.Window, 9, out RECT r, Marshal.SizeOf<RECT>());
                var s = fx.Rect("save");
                var t = Do(other.Window, $"click {Math.Round(s.X + s.W / 2 - r.Left + 8)} {Math.Round(s.Y + s.H / 2 - r.Top + 8)}\ndone \"ok\"\n");
                Check("works in the shared app, whatever is in front", fx.Saw("click save") && other.New.Length == 0, string.Join(" / ", fx.New) + Say(t));
                var pics = _model.Pictures();
                if (pics.Count > 0) File.WriteAllBytes(Path.Combine(_work, "sent-private.jpg"), pics[0]);
                Check("only that app's picture is sent", pics.Count > 0 && System.Windows.Media.Imaging.BitmapFrame.Create(new MemoryStream(pics[0])).PixelWidth < 900, $"{pics.Count} pictures");
                // Ticking a box must show in the list of controls the model gets next.
                var g = fx.Rect("agree");
                Do(other.Window, $"click {Math.Round(g.X + 12 - r.Left + 8)} {Math.Round(g.Y + g.H / 2 - r.Top + 8)}\n---\ndone \"ok\"\n");
                string[] boxes;
                lock (_model) boxes = [.. _model.Requests.Select(q => System.Text.RegularExpressions.Regex.Match(q, @"Agree[^=]{0,60}= \\?[^a-z]{0,8}(not checked|checked)").Groups[1].Value)];
                Check("the model is told that a box is ticked", boxes.Length >= 2 && boxes[0].Length > 0 && boxes[^1].Length > 0 && boxes[0] != boxes[^1], string.Join(" > ", boxes));
            }

            // A real model in Ollama on this PC. Models differ, so this one reports more than it proves.
            void Real()
            {
                var name = a.Length > 3 ? a[3] : "qwen3.5:4b";
                void Start(bool one) => StartApp(new { Onboarded = true, Mode = "Background", Provider = "Local", Models = new Dictionary<string, string> { ["Local"] = name }, Accepted = Array.Empty<string>(), Countdown = 5, PrivateMode = one, PrivateApp = one ? "Freefall-fixture" : "" });
                void Try(string where, string request, Func<bool> landed)
                {
                    fx.Mark(); other.Mark();
                    var t0 = clock.Elapsed.TotalSeconds;
                    var t = Do(fx.Window, "", 60, request);
                    if (t is null) { Press(0x1B); Press(0x1B); Until(() => Tasks().Count > 0 && Tasks()[0].Problem is not null, 3); _hung = 0; }
                    Check($"{where}: “{request}” in {clock.Elapsed.TotalSeconds - t0:0} s", landed(), "");
                    Console.WriteLine($"         reached the window: {string.Join(" / ", fx.New.Concat(other.New).Select(l => l.Replace("\t", " ")).TakeLast(6))}\n         {Say(t)}");
                }
                Start(false);
                Do(fx.Window, "", 170, "Say hello, then you are done"); // the first answer after loading is much slower
                Try("whole screen", "Click the Save button in the Freefall fixture window", () => fx.Saw("click save"));
                Try("whole screen", "Open Other app and click its Save button", () => other.Saw("click save"));
                Start(true);
                Try("one app", "Click the Save button", () => fx.Saw("click save"));
                Try("one app", "Type hello into the name field", () => fx.New.Any(l => l.Contains("name") && l.EndsWith("hello")));
                Try("one app", "Tick the Agree checkbox", () => fx.Saw("agree True"));
            }

            void Guide()
            {
                StartApp(Settings("Guide"));
                fx.Mark();
                var had = Tasks().Count;
                Ask(fx.Window, $"point {At("save")} \"Press this\"\nbox {At("canvas", 0.1, 0.1)} 200 120 \"Draw here\" red\narrow {At("name", 0.9)} {At("canvas", 0.4, 0.05)}\ncircle {At("list")} 40 \"Items\"\nclick {At("save")}\ndone \"shown\"\n", "show me how to save");
                var drawn = Until(() => Win("Freefall drawings") is not null, 6);
                Thread.Sleep(900);
                Check("drawings appear on screen", drawn, LogTail());
                Shot(Path.Combine(_work, "guide.png"), fx.Window);
                Until(() => Tasks().Count > had, 6);
                Check("Guide never clicks", !fx.Saw("click"), string.Join(" / ", fx.New));
            }
        }
        catch (InUse) { Console.WriteLine("STOPPED: someone started using this PC"); Failed.Add("not finished"); }
        catch (InvalidOperationException e) { Console.WriteLine("STOPPED: " + e.Message); Failed.Add("not finished"); }
        catch (System.Net.HttpListenerException e) { Console.WriteLine("SKIPPED: port 11999 is taken " + e.Message); return 3; }
        finally { StopApp(); }
        Console.WriteLine($"{_ok} passed, {Failed.Count} failed in {clock.Elapsed.TotalSeconds:0} s{(Failed.Count > 0 ? ": " + string.Join("; ", Failed) : "")}");
        return Failed.Count == 0 ? 0 : 1;
    }

    /// The screen, but only where the test's own window is.
    static void Shot(string file, nint window)
    {
        Win32.GetWindowRect(window, out var r);
        using var c = new PixelCanvas(r.Width, r.Height);
        var dc = Win32.GetDC(0);
        Win32.BitBlt(c.Dc, 0, 0, r.Width, r.Height, dc, r.Left, r.Top, 0x40CC0020);
        Win32.ReleaseDC(0, dc);
        File.WriteAllBytes(file, c.Jpeg(92));
    }
}
