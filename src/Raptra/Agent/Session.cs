using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.Agent;

public sealed record SessionConfig(Mode Mode)
{
    public bool DriveAllowed { get; init; }
    public bool PrivateMode { get; init; }
    public string PrivateExe { get; init; } = "";
    public bool HidePasswordManagers { get; init; } = true;
    public bool DrawingOn { get; init; }
    public bool DrawVisible { get; init; }
    public bool Confirm { get; init; } = true;
    /// Ask before Enter where it most likely sends what was typed.
    public bool AskEnter { get; init; } = true;
    public bool AppNotes { get; init; } = true;
    public int MaxEdge { get; init; } = 1366;
    public string? OwnerToken { get; init; }
    public Uri Url { get; init; } = new("ws://127.0.0.1:8765/v1/session");
}

public sealed record BrainInfo(string? Provider, string? Decider, string? Stt, bool VoiceLocal);

/// What a session tells the rest of the app. Calls arrive on background threads.
public interface ISessionHost
{
    void Label(string label, string? detail);
    void Task(string id, string state, string title, string origin, string? notes);
    void Say(string text);
    /// Where a task with several parts stands, after each of them.
    void Mission(Unfinished m, string note);
    /// Words the brain wrote down for this app to look at first.
    void Heard(string text);
    void Problem(string code, string message, bool speechFallback);
    void Confirm(string id, string summary, double seconds, string? why = null);
    void Withdraw(string id);
    void StepStarted(string cmdId, string line);
    void StepFinished(string cmdId, bool ok, string? error);
    void Aim(double x, double y);
    /// What the model said to a question of the pack, or why not. `busy`: later it may.
    void Packed(string id, JsonObject? said, string? error, bool busy);
    void Live(bool on, string? error);
    void Transcript(string role, string text, bool final);
    /// The Live model asks for something only the app knows or does. Answered with `OwnAnswer`.
    void Own(string id, string what, string name, string text);
    void LiveActivity(string who, bool active);
    void Voice(byte[] pcm);
    void Capture(string? problem);
    /// The model's answer to a look at something the user waits for: yes, no or never, and what it saw.
    void Saw(string id, string word, string text, string? error);
    void Closed(string why);
    void Tookover();
}

/// One conversation with the brain. Commands run one at a time on the session's own
/// thread; a stop is seen by the running command at once, whatever that thread is doing.
public sealed class Session : IDisposable
{
    public const string AnotherRaptra = "Another Raptra is running. Close it first (look for its window or tray icon), then try again.";
    public SessionConfig Cfg { get; }
    readonly ISessionHost _host;
    readonly Connection _ws = new();
    readonly BlockingCollection<Action> _jobs = new();
    /// Questions about what is on the screen are answered on their own thread, so a running step never delays them.
    readonly BlockingCollection<(string Id, string Reveal)> _queries = new();
    readonly AutoResetEvent _stateSoon = new(false);
    readonly CancellationTokenSource _end = new();
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly TaskCompletionSource<BrainInfo> _created = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly AutoResetEvent _capture = new(false);
    readonly Executor _exec;
    readonly Uia _uia;
    string? _id, _expect, _nonce;
    int _generation, _pending;
    /// A request waits for a fresh picture before it goes out, a stop does not. Without this the stop would overtake the
    /// request it was meant for: the old one would run after all, and the new one be refused.
    readonly Lock _order = new();
    int _stops;
    int Stops() { lock (_order) return _stops; }
    void Request(int stops, string type, JsonObject data) { lock (_order) if (stops == _stops) Send(type, data); else Log.Write("a request was stopped before it began"); }
    bool _dropUntilPause;
    uint _frameSeq, _audioSeq;
    volatile bool _open, _planning;
    long _hotUntil;
    string? _afterCmd;
    readonly object _frameSignal = new();
    long _framesSent;

    public double Now => _clock.Elapsed.TotalSeconds;
    public bool Open => _open;
    public Executor Executor => _exec;
    /// The agent is doing or planning something right now.
    public bool Busy => _planning || Volatile.Read(ref _pending) > 0 || !_exec.Poster.Held.IsEmpty;
    /// Only in Drive do the user's own mouse and keys take over; Background works beside them.
    public bool TakesOver => Cfg.Mode == Mode.Drive && Busy;
    public bool LiveOn { get; private set; }

    public Session(SessionConfig cfg, ISessionHost host, IOverlay overlay)
    {
        (Cfg, _host) = (cfg, host);
        _uia = new Uia();
        _exec = new Executor(cfg, _uia, overlay) { AskUser = AskUser, Look = Around };
        _ws.Text += Received;
        _ws.Binary += b => { if (Media.TryUnpack(b, out var k, out _, out var p) && k == MediaKind.VoicePcm) _host.Voice(p.ToArray()); };
        _ws.Closed += why => End(why);
        new Thread(() =>
        {
            try { foreach (var j in _jobs.GetConsumingEnumerable(_end.Token)) try { j(); } catch (Exception e) { Log.Write($"session: {e.GetType().Name}: {e.Message}"); } }
            catch (OperationCanceledException) { }
        }) { IsBackground = true, Name = "raptra-session" }.Start();
        new Thread(() =>
        {
            try { foreach (var q in _queries.GetConsumingEnumerable(_end.Token)) try { Answer(q.Id, q.Reveal); } catch (Exception e) { Log.Write($"controls: {e.GetType().Name}: {e.Message}"); } }
            catch (OperationCanceledException) { }
        }) { IsBackground = true, Name = "raptra-queries" }.Start();
    }

    void Post(Action a) { if (!_jobs.IsAddingCompleted) try { _jobs.Add(a); } catch (InvalidOperationException) { } }

    void Send(string type, JsonObject data) { if (_id is not null || type == "session.create") _ws.Send(Wire.Envelope(type, _id, Now, data)); }

    static JsonObject DisplayJson(DisplayInfo d) => new()
    {
        ["id"] = d.Id, ["width_pt"] = d.Bounds.W, ["height_pt"] = d.Bounds.H, ["scale"] = 1.0,
        ["origin"] = new JsonArray(d.Bounds.X, d.Bounds.Y),
    };

    public async Task<BrainInfo> Start(CancellationToken ct)
    {
        string? target = null;
        if (Cfg.PrivateMode)
        {
            _exec.Target = WindowList.Find(Cfg.PrivateExe) ?? throw new InvalidOperationException("Open the app you want to share first, then choose it in Settings > Privacy.");
            target = Processes.Name(_exec.Target.Value.Pid);
        }
        await _ws.Open(Cfg.Url, ct);
        var caps = new JsonArray("ax.query", "live", "voice.out");
        if (Cfg.PrivateMode) caps.Add("ax.elements");
        else if (Cfg.DrawingOn) { caps.Add("draw"); if (Cfg.DrawVisible) caps.Add("draw.visible"); }
        var here = Displays.UnderPointer().Id;
        var d = new JsonObject
        {
            ["client"] = $"raptra-{Host.Wire}-app/{Log.AppVersion}",
            ["displays"] = new JsonArray([.. Displays.All().OrderBy(x => x.Id != here).Select(DisplayJson)]),
            ["modes"] = Cfg.Mode == Mode.DryRun ? new JsonArray("dry-run") : new JsonArray("dry-run", Cfg.Mode.Wire()),
            ["mode"] = Cfg.Mode.Wire(),
            ["input_backend"] = Cfg.Mode switch { Mode.Drive => Host.Mac ? "cgevent" : "sendinput", Mode.Background => Host.Mac ? "pid-events" : "postmessage", _ => "dry-run" },
            ["capabilities"] = caps, ["platform"] = Host.Wire, ["capture"] = Cfg.PrivateMode ? "app" : "screen",
            ["confirmations"] = Cfg.Confirm, ["app_notes"] = Cfg.AppNotes,
        };
        if (target is not null) d["target_app"] = target;
        if (Cfg.Mode == Mode.Drive) d["drive_consent"] = Cfg.DriveAllowed;
        if (Cfg.OwnerToken is { } token)
        {
            _nonce = Owner.NewToken();
            d["owner_nonce"] = _nonce;
            d["owner_proof"] = Owner.Proof(token, false, _nonce);
            _expect = Owner.Proof(token, true, _nonce);
        }
        Send("session.create", d);
        BrainInfo info;
        try { info = await _created.Task.WaitAsync(TimeSpan.FromSeconds(10), ct); }
        catch (TimeoutException) { throw new TimeoutException("The brain did not answer. Nothing was sent."); }
        _open = true;
        new Thread(CaptureLoop) { IsBackground = true, Name = "raptra-capture" }.Start();
        new Thread(StateLoop) { IsBackground = true, Name = "raptra-state" }.Start();
        return info;
    }

    // From the brain

    void Received(string text)
    {
        JsonElement e;
        try { using var doc = JsonDocument.Parse(text); e = doc.RootElement.Clone(); } catch (JsonException) { return; }
        var type = e.Str("type");
        if (e.Obj("data") is not { } d) return;
        if (_id is null)
        {
            // Nothing else is listened to until the brain has proved it is the one this app started.
            if (type == "error") { _created.TrySetException(new InvalidOperationException(Notice.Ours(d.Str("message")))); return; }
            if (type != "session.created") return;
            if (_expect is not null && !Owner.Matches(d.StrOrNull("owner_proof"), _expect))
            {
                _created.TrySetException(new InvalidOperationException("Another program answered instead of Raptra's brain, so nothing was sent. Restart Raptra."));
                return;
            }
            _id = d.Str("session");
            _created.TrySetResult(new(d.StrOrNull("provider"), d.StrOrNull("decider"), d.StrOrNull("stt"), d.Flag("voice_local")));
            return;
        }
        switch (type)
        {
            case "computer.label.updated":
            {
                var label = d.Str("label");
                if (label is "Paused" or "Listening")
                {
                    Interlocked.Increment(ref _generation); // commands still waiting are dropped
                    _planning = false;
                    Post(() => { _dropUntilPause = false; _exec.LetGo(); _exec.Poster.Release(false); });
                }
                else if (label is not "Idle") { _planning = true; Hot(8); }
                _host.Label(label, d.StrOrNull("detail"));
                break;
            }
            case "computer.commands":
            {
                var gen = Volatile.Read(ref _generation);
                foreach (var c in d.Items("cmds").Select(WireCommand.From).ToList())
                {
                    Interlocked.Increment(ref _pending);
                    Post(() => { try { RunCommand(c, gen); } finally { Interlocked.Decrement(ref _pending); } });
                }
                break;
            }
            case "computer.safety.started":
                if (d.Obj("target") is { } t && t.Num("x") is { } x && t.Num("y") is { } y && _exec.Frame((uint?)d.Num("frame_seq")) is { } m)
                    try { var p = m.ToScreen((long)x, (long)y); _host.Aim(p.X, p.Y); } catch (LineException) { }
                break;
            case "confirm.request":
            {
                var (id, what, left) = (d.Str("confirm_id"), Notice.Ours(d.Str("summary")), d.Num("countdown_s") ?? 30);
                _ = Task.Run(() => _host.Confirm(id, _exec.Named(what), left));
                break;
            }
            case "say": _host.Say(Notice.Ours(d.Str("text"))); break;
            case "task.updated":
            {
                var notes = d.Items("notes").Select(n => n.GetString()).Where(n => n is not null).ToList();
                var state = d.Str("state");
                if (state == "active") { _planning = true; Hot(8); } else if (state is "done" or "stopped") _planning = false;
                _host.Task(d.TryGetProperty("task_id", out var id) ? id.ToString() : "", state, d.Str("title"), d.Str("origin", "user"), notes.Count > 0 ? string.Join("\n", notes) : d.StrOrNull("notes"));
                break;
            }
            case "mission.updated":
                _host.Mission(new()
                {
                    Goal = d.Str("goal"), State = d.Str("state"), Summary = Notice.Ours(d.Str("summary")),
                    Steps = [.. d.Items("steps").Select(x => new PlanStep { Text = x.Str("text"), Say = x.Str("say"), Until = x.Str("until"), State = x.Str("state"), Result = x.Str("result") })],
                    Notes = [.. d.Items("notes").Select(x => x.GetString() ?? "")],
                }, Notice.Ours(d.Str("note")));
                break;
            case "mission.look": _planning = true; Hot(10); break;
            case "speech.heard": _host.Heard(d.Str("text")); break;
            case "error": _host.Problem(d.Str("code"), d.Str("message"), d.Flag("speech_fallback")); break;
            case "ax.query": { var q = (d.Str("query_id"), d.Str("reveal")); try { _queries.Add(q); } catch (InvalidOperationException) { } break; }
            case "live.state": LiveOn = d.Flag("on"); if (LiveOn) Hot(3600); else Volatile.Write(ref _hotUntil, 0); _host.Live(LiveOn, d.StrOrNull("error")); break;
            case "live.transcript": _host.Transcript(d.Str("role"), d.Str("text"), d.Flag("final")); break;
            case "own.ask": _host.Own(d.Str("query_id"), d.Str("what"), d.Str("name"), d.Str("text")); break;
            case "watch.saw": _host.Saw(d.Str("id"), d.Str("word"), d.Str("text"), d.StrOrNull("error")); break;
            case "pack.said": _host.Packed(d.Str("id"), d.Obj("said") is { } got ? JsonNode.Parse(got.GetRawText()) as JsonObject : null, d.StrOrNull("error"), d.Flag("busy")); break;
            case "live.activity": _host.LiveActivity(d.Str("who"), d.Flag("active")); break;
        }
    }

    readonly HashSet<string> _seen = [];

    void RunCommand(WireCommand c, int gen)
    {
        if (gen != Volatile.Read(ref _generation) && !_dropUntilPause) return; // cleared by the brain itself
        if (!_seen.Add(c.Id)) return; // each command acts once, ever
        CommandResult r;
        if (_dropUntilPause || gen != Volatile.Read(ref _generation)) r = new(c.Id, false, Now, "bad_command: stopped by the user", null);
        else
        {
            _host.StepStarted(c.Id, c.Raw);
            Hot(5);
            _exec.Poster.Cancelled = () => gen != Volatile.Read(ref _generation) || _end.IsCancellationRequested;
            try { var o = _exec.Run(c); r = new(c.Id, true, Now, null, o); }
            catch (LineException e) { r = new(c.Id, false, Now, e.Message, null); }
            catch (Exception e) when (e is UiaException or System.Runtime.InteropServices.COMException or InvalidCastException or System.ComponentModel.Win32Exception)
            {
                Log.Write($"command: {e.GetType().Name}: {e.Message}");
                r = new(c.Id, false, Now, "bad_command: that app did not answer", null);
            }
            if (!r.Ok) { _exec.LetGo(); _exec.Poster.Release(true); }
            _host.StepFinished(c.Id, r.Ok, r.Error);
        }
        _afterCmd = c.Id;
        Send("computer.command.results", new() { ["results"] = new JsonArray(r.ToJson()) });
        _stateSoon.Set();
        _capture.Set(); // show the brain what changed
    }

    void Answer(string query, string reveal = "")
    {
        var o = new JsonObject { ["query_id"] = query };
        if (reveal.Length > 0)
        {
            // A list item that is out of sight. Only where the agent may act at all.
            if (_exec.Reveal(reveal) is { } done) o["revealed"] = done;
            Send("ax.result", o);
            return;
        }
        (string? App, JsonArray Rows, List<long[]> Windows, Mapping Map, bool Failed)? e = null;
        try { e = _exec.Elements(); } catch (Exception x) when (x is UiaException or System.Runtime.InteropServices.COMException or InvalidCastException) { Log.Write($"elements: {x.Message}"); o["failed"] = true; }
        if (e is { Failed: true }) o["failed"] = true;
        o["elements"] = e?.Rows ?? [];
        if (e is { } v)
        {
            o["app"] = v.App;
            o["windows"] = new JsonArray([.. v.Windows.Select(w => (JsonNode)new JsonArray([.. w.Select(n => (JsonNode)n)]))]);
            o["frame"] = new JsonArray(v.Map.Width, v.Map.Height);
        }
        Send("ax.result", o);
    }

    // To the brain

    static JsonObject Pointer() { Win32.GetCursorPos(out var p); return new() { ["x"] = p.X, ["y"] = p.Y }; }

    /// Screenshots flow only while something is going on, and stop a few seconds after.
    public void Hot(double seconds)
    {
        var until = Environment.TickCount64 + (long)(seconds * 1000);
        if (until > Volatile.Read(ref _hotUntil)) Volatile.Write(ref _hotUntil, until);
        _capture.Set();
    }
    public bool Sending => _open && Environment.TickCount64 < Volatile.Read(ref _hotUntil);

    /// Waits until the brain has a screenshot taken after this call.
    void FreshFrame(int ms)
    {
        var before = Interlocked.Read(ref _framesSent);
        Hot(8);
        var end = Environment.TickCount64 + ms;
        lock (_frameSignal) while (Interlocked.Read(ref _framesSent) == before && Environment.TickCount64 < end && _open) Monitor.Wait(_frameSignal, 50);
    }

    public void Ask(string text, bool spoken = false, bool replay = false) { var stops = Stops(); Post(() =>
    {
        if (stops != Stops()) return;
        _dropUntilPause = false;
        _exec.NewTask();
        FreshFrame(2000);
        SendState(true);
        var d = new JsonObject { ["text"] = text };
        if (spoken) d["spoken"] = true;
        if (replay) d["replay"] = true;
        Request(stops, "input.text.append", d);
    }); }

    /// Goes on with a task, or does the steps the user wrote down.
    public void Resume(Unfinished m, string? answer = null) { var stops = Stops(); Post(() =>
    {
        if (stops != Stops()) return;
        _dropUntilPause = false;
        _exec.NewTask();
        FreshFrame(2000);
        SendState(true);
        var d = new JsonObject
        {
            ["goal"] = m.Goal, ["fresh"] = m.Fresh, ["notes"] = new JsonArray([.. m.Notes.Select(n => (JsonNode)n)]),
            ["steps"] = new JsonArray([.. m.Steps.Select(x => (JsonNode)new JsonObject { ["text"] = x.Text, ["say"] = x.Say, ["until"] = x.Until, ["state"] = x.State, ["result"] = x.Result })]),
        };
        if (answer is not null) (d["question"], d["answer"]) = (m.Summary, answer);
        Request(stops, "mission.resume", d);
    }); }

    /// Does one of the user's direct commands here, without the brain. Null: the model should do it.
    public Task<string?> Direct(Quick q, bool first)
    {
        var o = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Increment(ref _pending);
        Post(() =>
        {
            var gen = Volatile.Read(ref _generation);
            try
            {
                if (first) _exec.NewTask();
                _exec.Poster.Cancelled = () => gen != Volatile.Read(ref _generation) || _end.IsCancellationRequested;
                o.TrySetResult(_exec.Direct(q));
            }
            catch (LineException e) { _exec.LetGo(); _exec.Poster.Release(true); o.TrySetException(e); }
            catch (Exception e) when (e is UiaException or System.Runtime.InteropServices.COMException or InvalidCastException or System.ComponentModel.Win32Exception)
            {
                Log.Write($"direct: {e.GetType().Name}: {e.Message}");
                o.TrySetException(new LineException("bad_command: that app did not answer"));
            }
            finally { Interlocked.Decrement(ref _pending); _stateSoon.Set(); }
        });
        return o.Task;
    }
    /// The names of what can be pressed in the window in front, for the recogniser.
    public Task<List<string>> Names() => Task.Run(_exec.Names);
    public Task<List<Numbered.Tag>> Tags() => Task.Run(_exec.Tags);
    public List<UiNode> Scene() => _exec.Scene();
    public nint Worked() => _exec.Worked();
    public bool Asleep => _exec.Asleep;

    public void Audio(byte[] pcm) { if (_open) _ws.Send(Media.Pack(MediaKind.MicPcm, Now, ++_audioSeq, pcm)); }
    /// `onlyText`: the words come back as `Heard`, and this app decides what they mean. No screenshot goes along then.
    public void AudioEnd(bool onlyText)
    {
        // Not in the queue: a command there may be waiting for just this answer.
        if (onlyText) { Send("input.audio.end", new() { ["text_only"] = true }); return; }
        Post(() =>
        {
            _dropUntilPause = false;
            _exec.NewTask();
            FreshFrame(1500);
            SendState(true);
            Send("input.audio.end", new());
        });
    }
    // Questions this app asks itself. The brain never hears of them; it waits up to 30 seconds for a step, the one of this app 60:
    // on a phone the question is read out first, the answer spoken, and sometimes said twice.
    int AskSeconds => Cfg.OwnerToken is null ? 22 : 50;
    public const string Own = "own-";
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, TaskCompletionSource<bool>> _questions = new();
    int _asked;
    bool AskUser(string line, string? why)
    {
        var id = $"{Own}{++_asked}";
        var answer = _questions[id] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            _host.Confirm(id, line, AskSeconds, why);
            for (var end = Environment.TickCount64 + (AskSeconds + 4) * 1000; !answer.Task.Wait(40);)
                if (_exec.Poster.Cancelled() || Environment.TickCount64 > end) { _host.Withdraw(id); return false; }
            return answer.Task.Result;
        }
        finally { _questions.TryRemove(id, out _); }
    }

    public void Reply(string confirmId, bool yes)
    {
        if (confirmId.StartsWith(Own)) { if (_questions.TryGetValue(confirmId, out var q)) q.TrySetResult(yes); }
        else ReplyToBrain(confirmId, yes);
    }
    void ReplyToBrain(string confirmId, bool yes) => Send("confirm.reply", new() { ["confirm_id"] = confirmId, ["approved"] = yes });
    public void OwnAnswer(string id, bool ok, string said) => Send("own.answer", new() { ["query_id"] = id, ["ok"] = ok, ["said"] = said });
    public void Remember(string text) => Send("memory.set", new() { ["text"] = text });
    /// The language the user wants to be answered in. Only for the brain this app started: another one does not know this.
    public void Speak(string tongue) => Send("tongue.set", new() { ["code"] = tongue, ["name"] = Tongue.Name(tongue) });
    /// The files from the phone that the next request may be about. Only for the brain this app started.
    public void Files(JsonArray files) => Send("files.set", new() { ["files"] = files });
    public void Insert(string text) => Post(() => { _dropUntilPause = false; FreshFrame(1500); Send("answer.insert", new() { ["text"] = text.Length > 2000 ? text[..2000] : text }); });
    public void DrawEvent(string kind, IEnumerable<string>? ids = null)
    {
        if (Cfg.PrivateMode || !Cfg.DrawingOn) return;
        var d = new JsonObject { ["kind"] = kind, ["by"] = kind == "moved" ? "client" : "user" };
        if (ids?.ToList() is { Count: > 0 } l) d["ids"] = new JsonArray([.. l.Select(i => (JsonNode)i)]);
        Send("draw.event", d);
    }
    public void StartLive(string spec, bool speak) => Post(() => { FreshFrame(1500); Send("live.start", new() { ["provider"] = spec, ["speak"] = speak }); });
    public void StopLive() => Send("live.stop", new());
    /// Text instead of speech. Only for the brain this app started. `stop`: what is being done ends first.
    public void WriteLive(string text, bool stop, bool files = false) => Send("live.text", new() { ["text"] = text, ["stop"] = stop, ["files"] = files });

    /// Stops at once: the running line ends, held keys and buttons go up, the brain is told.
    public void Stop(string scope)
    {
        Interlocked.Increment(ref _generation);
        _planning = false;
        lock (_order) { _stops++; Send("computer.input.nack", new() { ["scope"] = scope, ["cmd_ids"] = new JsonArray(), ["released"] = new JsonArray() }); }
        Post(() =>
        {
            _dropUntilPause = true;
            var up = _exec.Poster.Release(true);
            if (up.Count > 0) Log.Write($"released {string.Join(", ", up)}");
        });
    }

    // Screenshots

    ulong _lastHash;
    double _lastSent = -10;
    string? _problem;
    List<ElementRow>? _table;
    string _tableId = "";
    int _tables;
    (int, int) _tableFrame;

    void CaptureLoop()
    {
        var uia = new Uia();
        var secrets = new SecretFields(uia);
        var cap = new Capturer(() => Now)
        {
            MaxEdge = Cfg.MaxEdge, HidePasswordManagers = Cfg.HidePasswordManagers,
            Secrets = () => secrets.Look(Cfg.PrivateMode ? _exec.Target?.Pid : null),
        };
        while (!_end.IsCancellationRequested)
        {
            if (!Sending) { _lastHash = 0; _capture.WaitOne(250); if (!Sending) continue; }
            var began = Now;
            try
            {
                var f = Cfg.PrivateMode ? cap.App(_exec.Target!.Value) : cap.Screen(Displays.UnderPointer());
                if (_problem is not null) { _problem = null; _host.Capture(null); }
                // Changed pixels go at once; an unchanged screen is confirmed every half second.
                if (f.Hash != _lastHash || Now - _lastSent > 0.45) SendFrame(f, uia);
            }
            catch (CaptureException e)
            {
                if (_problem != e.Message) { _problem = e.Message; _host.Capture(e.Message); }
                if (e.Fatal) { End(e.Message); return; }
            }
            catch (Exception e) { Log.Write($"capture: {e.GetType().Name}: {e.Message}"); }
            var gap = (Busy || LiveOn ? 0.12 : 0.35) - (Now - began);
            _capture.WaitOne(TimeSpan.FromSeconds(Math.Max(0.03, gap)));
        }
    }

    /// For the user's own phone: smaller, with the same things left out as for the model.
    public byte[] Picture()
    {
        var secrets = new SecretFields(new Uia());
        var cap = new Capturer(() => Now) { MaxEdge = 1280, Quality = 55, Secrets = () => secrets.Look(Cfg.PrivateMode ? _exec.Target?.Pid : null) };
        if (!Cfg.PrivateMode) return cap.Screen(Displays.UnderPointer()).Jpeg;
        return cap.App(_exec.Target ?? throw new CaptureException("Private mode is on, and no app is shared yet.")).Jpeg;
    }

    /// For a look at something the user waits for: the screen, and the window it is about when something else lies over it.
    /// Large enough to read small letters, with the same things left out as always.
    public List<byte[]> Pictures(nint window)
    {
        var secrets = new SecretFields(new Uia());
        var cap = new Capturer(() => Now) { MaxEdge = 1568, Quality = 62, HidePasswordManagers = Cfg.HidePasswordManagers, Secrets = () => secrets.Look(Cfg.PrivateMode ? _exec.Target?.Pid : null) };
        if (Cfg.PrivateMode) return [cap.App(_exec.Target ?? throw new CaptureException("Private mode is on, and no app is shared yet.")).Jpeg];
        var o = new List<byte[]> { cap.Screen(Displays.UnderPointer()).Jpeg };
        var pid = window == 0 ? 0 : WindowList.OwnerOf(window).Pid;
        if (pid != 0 && pid != (WindowList.Front()?.Pid ?? 0) && Processes.Bind(pid) is { } b)
            try { o.Add(cap.App(b).Jpeg); } catch (CaptureException) { } // it was closed, or lies minimised
        return o;
    }
    public void Pack(string id, string what, JsonObject about) => Send("pack.ask", new() { ["id"] = id, ["what"] = what, ["about"] = about });
    public void EndPack() => Send("pack.stop", new());
    public void Look(string id, string what, string seen, List<byte[]> pictures) => Send("watch.look", new() { ["id"] = id, ["what"] = what, ["seen"] = seen, ["pictures"] = new JsonArray([.. pictures.Select(p => (JsonNode)Convert.ToBase64String(p))]) });

    /// The same, again and again, for a phone that looks on. To be called on one thread only.
    internal Func<int, bool, (PixelCanvas?, int, int)> Live()
    {
        Capturer? cap = null;
        return (edge, must) =>
        {
            if (cap is null)
            {
                var secrets = new SecretFields(new Uia());
                cap = new Capturer(() => Now) { HidePasswordManagers = Cfg.HidePasswordManagers, Secrets = () => secrets.Look(Cfg.PrivateMode ? _exec.Target?.Pid : null) };
            }
            cap.MaxEdge = edge;
            return !Cfg.PrivateMode ? cap.Live(Displays.UnderPointer(), null, must) : cap.Live(null, _exec.Target ?? throw new CaptureException("Private mode is on, and no app is shared yet."), must);
        };
    }

    volatile CapturedFrame? _lastFrame;
    /// 32 by 32 grey points of the last picture around a place on the screen.
    byte[]? Around(double x, double y)
    {
        const int n = 32;
        if (_lastFrame is not { } f || f.Width < n || f.Height < n) return null;
        int px = (int)((x - f.Region.X) * f.Width / f.Region.W), py = (int)((y - f.Region.Y) * f.Height / f.Region.H);
        if (px < 0 || py < 0 || px >= f.Width || py >= f.Height) return null;
        return Capturer.Grey(f.Jpeg, Math.Clamp(px - n / 2, 0, f.Width - n), Math.Clamp(py - n / 2, 0, f.Height - n), n);
    }

    void SendFrame(CapturedFrame f, Uia uia)
    {
        if (_end.IsCancellationRequested) return;
        var seq = ++_frameSeq;
        var map = new Mapping(f.Region, f.Width, f.Height);
        _exec.AddFrame(seq, map);
        _lastFrame = f;
        _ws.Send(Media.Pack(MediaKind.Screen, Now, seq, f.Jpeg));
        var meta = new JsonObject
        {
            ["seq"] = seq, ["width"] = f.Width, ["height"] = f.Height, ["display"] = f.Display, ["scale"] = f.Width / f.Region.W, ["captured"] = f.CapturedAt,
            ["region"] = new JsonArray(f.Region.X, f.Region.Y, f.Region.W, f.Region.H),
        };
        if (f.Windows is { } n) meta["windows"] = n;
        Send("media.frame.meta", meta);
        (_lastHash, _lastSent) = (f.Hash, Now);
        _latest = new(seq, map);
        if (Cfg.PrivateMode && _exec.Target is { } t)
        {
            // The controls normally follow their picture at once. An app that is slow to list them does not hold up the next one.
            if (_listing is null or { IsCompleted: true }) _listing = Task.Run(() => SendTable(t, uia));
            _listing.Wait(350);
        }
        Interlocked.Increment(ref _framesSent);
        lock (_frameSignal) Monitor.PulseAll(_frameSignal);
    }

    sealed record Shot(uint Seq, Mapping Map);
    volatile Shot? _latest;
    Task? _listing;

    void SendTable(Binding t, Uia uia)
    {
        List<UiNode> tree;
        try { tree = uia.Tree(WindowList.All().Where(w => w.Pid == t.Pid && w.OnScreen && !WindowList.IsShell(w.Class))); }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or UiaException) { Log.Write($"controls: {e.Message}"); return; }
        if (_end.IsCancellationRequested || _latest is not { } shot) return;
        var (seq, map) = (shot.Seq, shot.Map);
        var (rows, cut) = Uia.Table(tree, t.Pid, map);
        var o = new JsonObject { ["frame_seq"] = seq, ["frame"] = new JsonArray(map.Width, map.Height) };
        var same = _table is not null && _tableFrame == (map.Width, map.Height) && _table.Count == rows.Count
            && _table.Zip(rows).All(p => p.First.Same(p.Second) && p.First.Value == p.Second.Value && p.First.Enabled == p.Second.Enabled && p.First.Dialog == p.Second.Dialog);
        if (same) o["unchanged"] = true;
        else
        {
            _tableId = $"t{++_tables}";
            o["elements"] = new JsonArray([.. rows.Select(r => (JsonNode)r.ToJson())]);
            if (cut) o["truncated"] = true;
            (_table, _tableFrame) = (rows, (map.Width, map.Height));
            _exec.AddTable(_tableId, rows, map);
        }
        o["table"] = _tableId;
        Send("ax.elements", o);
    }

    // What is in front, held and focused

    string _stateSent = "";
    readonly Lock _stateGate = new();

    void StateLoop()
    {
        while (!_end.IsCancellationRequested)
        {
            // Sent even when nothing changed: the brain trusts what has the keyboard only from a report
            // that is clearly newer than the last click.
            // Whatever goes wrong here, the next report comes in half a second. It must not end the whole app.
            if (Sending) try { SendState(true); } catch (Exception e) { Log.Write($"state: {e.GetType().Name}: {e.Message}"); }
            // After a step it is read again once the app had a moment to move the focus.
            if (WaitHandle.WaitAny([_end.Token.WaitHandle, _stateSoon], 500) == 1) _end.Token.WaitHandle.WaitOne(320);
        }
    }

    void SendState(bool force)
    {
        var after = _afterCmd;
        var held = new JsonArray([.. _exec.Poster.Held.Names().Select(n => (JsonNode)n), .. _exec.CtrlHeld ? (JsonNode[])["ctrl"] : []]);
        var d = new JsonObject { ["held"] = held, ["pointer"] = Pointer() };
        var front = WindowList.Front();
        if (front is { } f0 && f0.Pid != Processes.Self) _exec.LastFront = f0;
        else if (front is not null && !(_exec.LastFront is { } l0 && Win32.IsWindow(l0.Hwnd))) _exec.LastFront = WindowList.Behind();
        var app = front is { } f && f.Pid != Processes.Self ? f : _exec.LastFront;
        var mine = Cfg.PrivateMode ? app is { } a && a.Pid == _exec.Target?.Pid : app is not null;
        d["frontmost_app"] = mine ? Processes.Name(app!.Value.Pid) : null;
        if (mine && front?.Pid == app!.Value.Pid && _uia.Focused() is { } n && n.Pid == app.Value.Pid)
        {
            var o = new JsonObject { ["role"] = n.Role, ["title"] = n.Name.Length > 200 ? n.Name[..200] : n.Name };
            if (after is not null) o["after_cmd"] = after;
            d["ax_focus"] = o;
        }
        else if (_exec.TypesInto is { } field)
        {
            // Working behind another window: this is where typed text goes.
            var o = new JsonObject { ["role"] = field.Role, ["title"] = field.Name.Length > 200 ? field.Name[..200] : field.Name };
            if (after is not null) o["after_cmd"] = after;
            d["ax_focus"] = o;
        }
        if (Cfg.Mode == Mode.Drive) d["drive_consent"] = Cfg.DriveAllowed;
        lock (_stateGate)
        {
            var s = d.ToJsonString();
            if (s == _stateSent && !force) return;
            _stateSent = s;
            Send("client.state", d);
        }
    }

    int _ended;
    void End(string why)
    {
        if (Interlocked.Exchange(ref _ended, 1) != 0) return;
        var wasOpen = _open;
        _open = false;
        Interlocked.Increment(ref _generation);
        try { _exec.Poster.Release(true); } catch (LineException) { }
        if (why.Contains("serves only the app that started it")) why = AnotherRaptra;
        if (!_created.Task.IsCompleted) _created.TrySetException(new InvalidOperationException(why.Length > 0 ? Notice.Ours(why) : "The brain closed the connection."));
        else if (wasOpen) _host.Closed(why);
        _end.Cancel();
        _capture.Set();
        _jobs.CompleteAdding();
        _ws.Dispose();
    }

    public void Dispose() { _open = false; End(""); }
}
