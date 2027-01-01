using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.Agent;

/// The user's phone. What comes from there is treated as if it had been said at the PC: the same commands, the same model,
/// the same questions before anything risky. The phone sees what the deck shows.
public sealed partial class AppState
{
    PhoneHost? _phones;
    public PhoneHost Phones => _phones ??= NewPhones();
    volatile string _phoneState = "";
    string _phoneKey = "";
    /// The request that runs came from the phone, so nobody may be at the PC.
    bool _viaPhone, _phoneSpeaks;
    /// The language the phone heard in this request.
    string? _phoneTongue;
    static string? Heard(JsonElement m, string text) => m.Text("lang") is var code && Tongue.Knows(code) && !Quick.Answers(text) ? code : null;
    string? _phoneNote;
    long _phoneLook;

    PhoneHost NewPhones()
    {
        var p = new PhoneHost(Environment.MachineName, () => _phoneState) { About = () => (Startup.On, OnHotspot) };
        p.Wants += (d, said) => { var m = said.Clone(); On(() => FromPhone(d, m)); };
        p.Seen += (d, n, whole) => { if (_views.TryGetValue(d.Id, out var v)) v.Seen(n, whole); };
        p.Heard += PhoneSound;
        p.Filed += (d, said) => { if (S.PhoneOn) Files.Said(d, said); };
        p.Piece += (d, piece) => Files.Got(d, piece);
        var asked = false;
        p.Changed += () => On(() =>
        {
            // Somebody scanned the code: the question is on that page.
            if (p.Pairing == PhoneHost.Pair.Asking && !asked) SettingsWanted?.Invoke("Phone");
            asked = p.Pairing == PhoneHost.Pair.Asking;
            Changed(nameof(Phones), nameof(Indicator)); KeepAwake(); TellPhones(true);
        });
        return p;
    }

    /// The settings changed, or Raptra just started.
    public void UsePhones()
    {
        if (_phones is null && !(S.PhoneOn && S.Phones.Count > 0)) return;
        Phones.Use(S.Phones, S.PhoneOn, S.PhoneRelay);
        KeepAwake();
    }
    void WatchPhones()
    {
        // One new network says so several times, and each time the lines would begin anew.
        var calm = new Timer(_ => { _phones?.Again(); LookAtNetwork(); });
        System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged += (_, _) => calm.Change(600, Timeout.Infinite);
        _ = System.Threading.Tasks.Task.Run(LookAtNetwork);
        StartForPhones();
        UsePhones();
    }

    /// A phone finds only a PC on which Raptra runs. So with the first phone it starts with the PC from now on, once, and says
    /// so; whoever switches it off in the settings is not asked again.
    void StartForPhones()
    {
        if (S.Phones.Count == 0 || S.StartDecided) return;
        S.StartDecided = true;
        S.Save();
        if (Startup.On) return;
        Startup.Set(true);
        if (!Startup.On) { Log.Write("phone: Raptra could not be set to start with the PC"); return; }
        Log.Write("phone: Raptra starts with the PC from now on, so that the phone finds it after a restart");
        Say(Status.Done, Host.Here("Raptra starts with Windows now, so your phone finds this PC. Change it in Settings > Phone"), 8);
    }
    /// The user decided it. Nobody changes it after that.
    public void StartWithPc(bool on) { Startup.Set(on, true); S.StartDecided = true; S.Save(); _phones?.Say(); }

    /// This PC is online through a phone, as it seems.
    public bool OnHotspot { get; private set; }
    void LookAtNetwork()
    {
        var now = Hotspot.Now();
        On(() =>
        {
            if (now == OnHotspot) return;
            OnHotspot = now;
            if (S.Phones.Count > 0) Log.Write(now ? "phone: this PC seems to be online through a phone's hotspot, so it is offline when that phone leaves" : "phone: this PC is not on a phone's hotspot any more");
            _phones?.Say();
            Changed(nameof(OnHotspot), nameof(Phones));
            TellPhones(true);
        });
    }

    public PhoneDevice? AllowPhone(bool yes)
    {
        var d = Phones.Allow(yes);
        Log.Write($"phone: {(d is not null ? "connected a new one" : "not allowed")}");
        if (d is null) return null;
        S.PhoneOn = true;
        S.Phones.Add(d);
        S.Save();
        StartForPhones();
        KeepAwake();
        return d;
    }
    public void RemovePhone(PhoneDevice d)
    {
        Phones.Remove(d);
        S.Phones.RemoveAll(x => x.Id == d.Id);
        _bells?.Forget(d.Id);
        _places.Remove(d.Id);
        KeyVault.Delete($"push-{d.Id}");
        S.Save();
        Log.Write("phone: removed");
        UsePhones();
    }

    void FromPhone(PhoneDevice d, JsonElement m)
    {
        if (!S.PhoneOn || !S.Phones.Any(x => x.Id == d.Id)) return;
        switch (m.Text("t"))
        {
            case "do":
                if (FilesOf(m) is { Count: > 0 } ids) { OrderWithFiles(d, m.Text("text"), m.TryGetProperty("spoken", out var sp) && sp.ValueKind == JsonValueKind.True, Heard(m, m.Text("text")), ids); break; }
                if (!OrderFromPhone(d, m.Text("text"), m.TryGetProperty("spoken", out var s) && s.ValueKind == JsonValueKind.True, Heard(m, m.Text("text")))) return;
                break;
            case "voice": VoiceFromPhone(d, m); break;
            case "answer" when Confirming is { } c && c.Id == m.Text("q"): AnswerConfirm(m.TryGetProperty("yes", out var y) && y.ValueKind == JsonValueKind.True, "you, on the phone"); break;
            case "stop": _waits = null; StopAll("you stopped it on the phone"); break;
            case "clear": if (!IsBusy) DismissAnswer(); _phoneNote = null; break;
            case "screen": _ = ShowPhone(d); break;
            case "live": View(d, m); return;
            case "talk": FromPhoneLive(d, m); break;
            case "reply" when Confirming is { } c && c.Id == m.Text("q"): SaidToQuestion(c, m.Text("text")); break;
            case "agent": AgentFromPhone(m.Text("name")); break;
            case "lock": LockFromPhone(d, m); break;
            case "say": WrittenToLive(d, m); break;
            case "apps": AppsToPhone(d); return;
            case "icons": IconsToPhone(d, m); return;
            case "open":
                if (_views.TryGetValue(d.Id, out var looks)) looks.Awake();
                OpenFromPhone(d, m.Text("app"));
                return;
            case "bellgot": _bells?.Got(d, m.Text("id")); return;
            case "unwatch": Unwatch(m.Text("id")); break;
            case "push": PushFromPhone(d, m); break;
            case "away": if (m.TryGetProperty("on", out var gone) && gone.ValueKind == JsonValueKind.True) _asleep.Add(d.Id); else _asleep.Remove(d.Id); return;
            case "leave": RemovePhone(d); return;
        }
        TellPhones(true);
    }

    /// What was typed, said or written down there. False: there was nothing in it.
    bool OrderFromPhone(PhoneDevice d, string text, bool spoken, string? lang)
    {
        if (text.Length > 4000) text = text[..4000];
        if (text.Trim().Length == 0) return false;
        Log.Write($"phone: asked for something ({text.Length} characters)"); // never the words
        _phoneNote = null;
        if (_views.TryGetValue(d.Id, out var view)) view.Awake();
        if (_locked && !OnlyThePc(text)) { _phoneNote = "The PC is locked. Unlock it first: nobody can click on a locked screen, not even Raptra."; _tongue = lang ?? Tongue.Of(text, _tongue); return true; }
        if (Mode == Mode.Guide) { _phoneNote = "Raptra is a Coach on the PC: it only shows, and never clicks. Switch to Strike or Shadow there."; }
        (_phoneSpeaks, _orderFrom) = (true, d);
        _phoneTongue = lang;
        try { Submit(text, spoken); }
        finally { _phoneSpeaks = false; _phoneTongue = null; }
        return true;
    }

    /// Volume, music, the battery: that works while the screen is locked, too.
    bool OnlyThePc(string text) => Commandable && Quick.Parse(text, Quick_Around()) is { Count: > 0 } all && all.All(q => q.System || q.What is Do.Yes or Do.No or Do.Stop);

    async System.Threading.Tasks.Task ShowPhone(PhoneDevice d)
    {
        void No(string why) => Phones.Post(d, new() { ["t"] = "noscreen", ["why"] = why });
        if (!S.PhoneSees) { No("Showing the screen is switched off on the PC, in Settings > Phone."); return; }
        if (_locked) { No("The PC is locked."); return; }
        if (_session is not { Open: true } s) { No("The brain on the PC is not running yet."); return; }
        try { var jpeg = await System.Threading.Tasks.Task.Run(s.Picture); Log.Write($"phone: looked at the screen ({jpeg.Length / 1024} KB)"); Phones.Picture(d, jpeg); }
        catch (Exception e) when (e is CaptureException or COMException or System.ComponentModel.Win32Exception or UiaException or InvalidOperationException) { No(e is CaptureException ? e.Message : "Windows did not allow a picture right now."); }
    }

    /// The phones that look at the screen right now.
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, LiveView> _views = new();
    public bool Watches(PhoneDevice d) => _views.ContainsKey(d.Id);
    /// Each time a phone starts to look it counts one up. What comes late, or a second time, belongs to an earlier look.
    readonly Dictionary<string, (long Now, long Over)> _looks = [];
    /// How fast the line of each phone was, in bytes a second.
    readonly Dictionary<string, int> _lines = [];
    void View(PhoneDevice d, JsonElement m)
    {
        var look = m.TryGetProperty("look", out var l) && l.ValueKind == JsonValueKind.Number && l.TryGetInt64(out var i) ? i : 0;
        var (current, over) = _looks.GetValueOrDefault(d.Id);
        if (!m.TryGetProperty("on", out var on) || on.ValueKind != JsonValueKind.True)
        {
            if (look > 0) _looks[d.Id] = (current, Math.Max(over, look));
            if (look == 0 || look >= current) EndView(d.Id);
            return;
        }
        if (look > 0 && (look <= over || look < current)) return;
        _looks[d.Id] = (look, over);
        int N(string name, int other) => m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : other;
        var (edge, rate) = (N("edge", 1280), N("rate", 100) * 1000);
        if (_views.TryGetValue(d.Id, out var had) && had.Alive) { had.Keep(edge, rate); if (look != current || m.TryGetProperty("whole", out var w) && w.ValueKind == JsonValueKind.True) had.Again(); return; }
        Session? of = null;
        Func<int, bool, (PixelCanvas?, int, int)>? grab = null;
        var soft = m.TryGetProperty("soft", out var so) && so.ValueKind == JsonValueKind.True;
        _views[d.Id] = new LiveView((size, must) =>
        {
            if (!S.PhoneSees) throw new CaptureException("Showing the screen is switched off on the PC, in Settings > Phone.");
            if (_locked) throw new CaptureException("The PC is locked.");
            if (_session is not { Open: true } s) throw new CaptureException("The brain on the PC is not running yet.");
            if (s != of) (of, grab, must) = (s, s.Live(), true);
            return grab!(size, must);
        }, packet => Phones.Film(d, packet), why => Phones.Post(d, new() { ["t"] = "noscreen", ["why"] = why }), edge, rate, soft, _lines.GetValueOrDefault(d.Id)) { Lost = () => Phones.FilmLost(d) };
        Log.Write("phone: looks at the screen, live");
        // Whoever sits at the PC is told.
        if (!IsBusy && !Talking && Pill is null) Say(Status.Idle, "Your phone sees this screen", 3);
        Changed(nameof(Indicator));
    }
    void EndView(string id)
    {
        if (!_views.TryRemove(id, out var v)) return;
        v.Dispose();
        if (v.Speed > 0) _lines[id] = v.Speed;
        Log.Write($"phone: no longer looks ({v.Pictures} pictures, {v.Bytes / 1024} KB; {(v.FirstSeen < 0 ? "it never showed one" : $"the first after {v.FirstSeen / 1000.0:0.0} s")}, {v.LostOnes} lost, line {v.Speed / 1024} KB/s)");
        Changed(nameof(Indicator));
    }

    /// How long a question waits. Over the phone it has to travel, and the user has to look.
    double Patience(double seconds) => Math.Clamp(Math.Min(seconds, (_viaPhone || _call is not null || _locks.Any) && _phones?.AnyHere == true ? 60 : LiveOn ? Math.Max(S.Countdown, 20) : S.Countdown), 1, 60); // talking about it takes longer than a click

    static string Cut(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";
    static JsonArray Rows(IEnumerable<StepView> steps) => new([.. steps.Select(s => (JsonNode)new JsonObject { ["text"] = Cut(s.Text, 200), ["state"] = s.State, ["time"] = Cut(s.Time, 80) })]);

    /// Called with every tick: the phones hear of a change within a fifth of a second.
    internal void TellPhones(bool now = false)
    {
        if (_phones is not { } p) return;
        if (Environment.TickCount64 - _phoneLook > 1000)
        {
            _phoneLook = Environment.TickCount64;
            p.Look();
            LookAtPower();
            foreach (var (id, v) in _views) if (!v.Alive || !S.PhoneOn || S.Phones.Find(x => x.Id == id) is not { } d || !p.Connected(d)) EndView(id);
        }
        if (!p.AnyHere && _phoneState.Length > 0 && !now) return;
        if (Confirming is null && _phoneNote is (Unclear or TapIt)) _phoneNote = null; // how to answer, and nobody asks any more
        var needs = NeedsConsent ? $"Raptra asks on the PC whether {Disclosure.List(AskedRecipients)} may get your screen. Answer it there once." : !S.Onboarded ? "Finish the first steps of Raptra on the PC." : Link == Link.Problem ? Problem : null;
        var o = new JsonObject
        {
            ["t"] = "state", ["pc"] = Environment.MachineName, ["version"] = Log.AppVersion, ["mode"] = Mode.Title(), ["status"] = Status.ToString().ToLowerInvariant(), ["line"] = Pill ?? StatusText,
            ["busy"] = IsBusy, ["locked"] = _locked, ["ready"] = Link == Link.Connected, ["note"] = (_phoneNote ?? needs) is { } note ? T(note) : null, ["sees"] = S.PhoneSees, ["live"] = true, ["hotspot"] = OnHotspot,
            // The language to speak in, and whether the line says more than the name of a state.
            ["lang"] = _tongue, ["news"] = Pill is not null, ["talk"] = LiveForPhone(), ["lock"] = LocksForPhone(),
            // What this version can do for the phone: a list of its apps, and text for the Live model. Another brain than Raptra's own cannot read text.
            ["apps"] = true, ["writes"] = Missions, ["hears"] = true, ["files"] = FilesMost(),
        };
        // What it keeps watch for, and how a closed page can be woken.
        o["watch"] = new JsonArray([.. Vigils.All.Select(v => (JsonNode)new JsonObject { ["id"] = v.Id, ["what"] = Cut(v.Line, 300), ["seen"] = Cut(v.Seen, 200), ["until"] = new DateTimeOffset(v.Until).ToUnixTimeMilliseconds() })]);
        // A phone shows it like something that is watched, and can call it back the same way.
        if (PackOut && Pack is { } pack) o["watch"]!.AsArray().Insert(0, new JsonObject { ["id"] = "pack", ["what"] = Cut(pack.Order.What, 300), ["seen"] = Cut(pack.Line, 200), ["until"] = new DateTimeOffset(pack.Since.AddDays(1)).ToUnixTimeMilliseconds() });
        if (Alarms.All.Count > 0) o["due"] = new DateTimeOffset(Alarms.All[0].At).ToUnixTimeMilliseconds();
        if (S.Phones.Count > 0) o["push"] = WebPush.Public(PushKey);
        if (_waits is { } waits) o["waits"] = waits.Ids.Count(f => !Files.All(waits.From, [f]));
        if (Task is { } t)
        {
            o["task"] = new JsonObject { ["id"] = t.Id, ["title"] = Cut(t.Title, 600), ["ended"] = t.Ended is not null, ["landed"] = t.Landed, ["problem"] = t.Problem, ["end"] = _end };
            o["steps"] = Rows(Steps.TakeLast(25));
            o["plan"] = Rows(Plan);
        }
        if (Answer is { } a) o["answer"] = Cut(a, 12_000);
        if (Trouble is { } w) o["trouble"] = Cut(w, 1500);
        if (Question is { } q) o["asks"] = Cut(q.Summary, 1500);
        if (Left is { } l) o["left"] = Cut(l.Title, 200);
        if (Confirming is { } c) o["question"] = new JsonObject { ["id"] = c.Id, ["ask"] = Cut(c.Summary, 800), ["why"] = Cut(c.Why, 400), ["hands"] = c.HandsOnly, ["again"] = _unclear };
        var key = o.ToJsonString();
        if (key == _phoneKey && !now) return;
        _phoneKey = key;
        PushNews();
        // What runs on by itself is no news: the phone counts on from here.
        if (Task is { } r) o["task"]!["seconds"] = Math.Round(r.Seconds, 1);
        if (Confirming is not null) o["question"]!["left"] = _confirmFor == Confirming.At ? ConfirmLeft : (int)Confirming.Seconds; // the clock starts with the next tick
        _phoneState = o.ToJsonString();
        p.Tell();
    }

    bool _awake, _system;
    /// On mains power, looked at now and then.
    bool _mains;
    long _mainsAt = -60_000;
    void LookAtPower()
    {
        if (Environment.TickCount64 - _mainsAt < 15_000) return;
        _mainsAt = Environment.TickCount64;
        if (!S.PhoneOn || S.Phones.Count == 0) { KeepAwake(); return; }
        System.Threading.Tasks.Task.Run(() => { var now = Moments.Mains; On(() => { _mains = now; KeepAwake(); }); });
    }
    /// A PC that sleeps hears nothing. Runs on the UI thread: Windows ties the wish to the thread that has it.
    void KeepAwake()
    {
        var on = S.PhoneOn && S.Phones.Count > 0 && (S.PhoneAwake || _call is not null || _locks.Any) || Vigils.All.Count > 0 || PackOut || RowsWork is { Going: true };
        // Plugged in, it does not fall asleep while a phone may look for it. The display may: whoever passes by sees nothing.
        var system = on || S.PhoneOn && S.Phones.Count > 0 && S.PhoneMains && _mains;
        if (on == _awake && system == _system) return;
        if (on != _awake) Log.Write($"phone: the PC {(on ? "stays awake" : "may sleep again")}{(!on && system ? ", but not while it is plugged in" : "")}");
        else Log.Write($"phone: the PC {(system ? "does not fall asleep while it is plugged in" : "may sleep again")}");
        (_awake, _system) = (on, system);
        Moments.Awake(system, on);
    }
}
