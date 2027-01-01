using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
#if !MAC
using System.Windows.Threading;
#endif
using Raptra.Core;
using Raptra.Native;

namespace Raptra.Agent;

public enum Status { Idle, Listening, Thinking, Working, Waiting, Paused, Error, Done }
public enum Link { Off, Connecting, Connected, Problem }

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Set<T>(ref T field, T value, [CallerMemberName] string name = "")
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Changed(name);
    }
    protected void Changed(params string[] names) { foreach (var n in names) PropertyChanged?.Invoke(this, new(n)); }
}

public sealed class StepView : Observable
{
    string _text = "", _state = "active", _time = "";
    public string Text { get => _text; set => Set(ref _text, value); }
    /// active, waiting, done, failed
    public string State { get => _state; set => Set(ref _state, value); }
    public string Time { get => _time; set => Set(ref _time, value); }
    public StepRecord Record { get; init; } = new();
}

public sealed record Confirmation(string Id, string Summary, string Why, double Seconds, DateTime At)
{
    /// Passwords, signing in, signatures and payments: a yes that was only heard is not enough.
    public bool HandsOnly { get; init; }
}

/// Everything the windows show, and everything they can ask for. Lives on the UI thread.
public sealed partial class AppState : Observable, ISessionHost
{
    public Settings S { get; } = Settings.Load();
    public History History { get; } = History.Load();
    public Memory Memory { get; } = Memory.Load();
    public Hooks? Hooks { get; private set; }
    public SpeechHelper Speech { get; } = new();
    readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    readonly BrainProcess _brain = new();
    readonly Microphone _mic = new();
    readonly VoicePlayer _player = new();
    readonly Arbiter _arbiter = new();
    readonly DispatcherTimer _tick;
    IOverlay _overlay = null!;
    Session? _session;
    CancellationTokenSource? _connecting;
    int _attempt;
    BrainInfo? _info;

    public ObservableCollection<StepView> Steps { get; } = [];
    /// There is something to read or to answer: the deck shows it, without taking the keyboard.
    public event Action? AnswerWanted;
    public event Action? DeckWanted, SettingsChanged, ConfirmChanged;
    public event Action<string?>? SettingsWanted;
    public event Action<string>? HeardUnsure;

    // What the windows bind to

    Status _status;
    public Status Status { get => _status; private set { if (_status == value) return; Set(ref _status, value); Changed(nameof(StatusText), nameof(IsBusy), nameof(ShowPill)); } }
    string? _pill;
    /// The companion's line: at most 40 characters.
    public string? Pill { get => _pill; private set { Set(ref _pill, value); Changed(nameof(StatusText), nameof(ShowPill)); } }
    public bool ShowPill => Status != Status.Idle || !string.IsNullOrEmpty(Pill);
    public string StatusText => T(Status switch
    {
        Status.Listening => "Listening", Status.Thinking => "Thinking", Status.Working => "Working", Status.Waiting => "Waiting for you",
        Status.Paused => "Paused", Status.Error => "Needs a look", Status.Done => "Done",
        _ => Link switch { Link.Connecting => "Starting", Link.Problem => "Not connected", Link.Off => "Off", _ => !LiveOn ? "Ready" : _call is null ? "Live" : "Live on your phone" },
    });
    /// The language of the last request. Whatever Raptra says about it is in that language.
    string _tongue = "en";
    readonly HashSet<string> _voiceless = [];
    public string InTongue => _tongue;
    string T(string s) => Host.Here(Tongue.Put(s, _tongue));
    string Fit(string s) => Notice.Fit(T(s));
    public bool IsBusy => Status is Status.Thinking or Status.Working or Status.Waiting;
    Link _link;
    public Link Link { get => _link; private set { Set(ref _link, value); Changed(nameof(StatusText)); } }
    string? _problem;
    public string? Problem { get => _problem; private set => Set(ref _problem, value); }
    TaskRecord? _task;
    public TaskRecord? Task { get => _task; private set { Set(ref _task, value); Changed(nameof(HasTask), nameof(TaskTitle)); } }
    public bool HasTask => _task is not null;
    public string TaskTitle => _task?.Title ?? "";
    string _elapsed = "";
    public string Elapsed { get => _elapsed; private set => Set(ref _elapsed, value); }
    string? _answer;
    public string? Answer { get => _answer; private set => Set(ref _answer, value); }
    string? _trouble;
    /// What went wrong with the last request, in full.
    public string? Trouble { get => _trouble; private set { _aboutLive = false; Set(ref _trouble, value is null ? null : T(value)); } }
    bool _aboutLive;
    /// The same, unless it is about Live: the first-run pages have nothing to do with that.
    public string? TaskTrouble => _aboutLive ? null : _trouble;
    void LiveTrouble(string full, string brief, double seconds) { _aboutLive = true; Set(ref _trouble, full, nameof(Trouble)); Say(Status.Error, brief, seconds); }
    bool _live, _liveStarting, _talking, _consent;
    public bool LiveOn { get => _live; private set { Set(ref _live, value); Changed(nameof(StatusText), nameof(Indicator)); } }
    public bool LiveStarting { get => _liveStarting; private set => Set(ref _liveStarting, value); }
    public bool Talking { get => _talking; private set => Set(ref _talking, value); }
    double _level;
    public double Level { get => _level; private set => Set(ref _level, value); }
    string _caption = "";
    public string Caption { get => _caption; private set => Set(ref _caption, value); }
    /// Waiting for the user to agree to who receives the screen.
    public bool NeedsConsent { get => _consent; private set => Set(ref _consent, value); }
    Confirmation? _confirm;
    public Confirmation? Confirming { get => _confirm; private set { _asking = value is not null; if (value is null) Volatile.Write(ref _graceUntil, Environment.TickCount64 + 900); Set(ref _confirm, value); ListenForAnswer(); ConfirmChanged?.Invoke(); } }
    public Mode Mode => S.EffectiveMode;
    public string ModeNote => Providers.Named(S.Provider).Scripted && S.Mode is Mode.Background or Mode.Drive ? "The Demo model only plans. Pick a real model to let it act." : Mode.Note();
    public string? PrivateAppName => !S.PrivateMode ? null : S.PrivateApp.Length == 0 ? "" : WindowList.Shareable().FirstOrDefault(a => a.Exe.Equals(S.PrivateApp, StringComparison.OrdinalIgnoreCase)).Name ?? S.PrivateApp;
    public List<string> Recipients => Disclosure.Recipients(S.Provider, S.Model, LiveOn || LiveStarting ? _liveNow.Spec : null, S.SpeechSpec, _info?.Decider);
    public string Indicator => Disclosure.Indicator(S.PrivateMode, PrivateAppName, Recipients, _session?.Sending == true, S.VoiceLocal && !LiveOn) + (PhoneTalks ? $". Your phone talks with {LiveName}" : "") + (!_views.IsEmpty ? ". Your phone sees this screen live" : _phones?.AnyHere == true ? ". Your phone is connected" : "") + (_locks.Any ? $". {_locks.Say()}" : "");
    public List<TaskRecord> Recent => [.. History.Tasks.Take(4)];

    public AppState()
    {
        _tick = new(DispatcherPriority.Background, _ui) { Interval = TimeSpan.FromMilliseconds(200) };
        _tick.Tick += (_, _) => Tick();
        _mic.Chunk += OnMic;
        // Names in letters the English recogniser can read.
        Speech.Own = () => ["continue the task", "finish the task", .. Workflows.All.Select(w => string.Join(' ', Memory.Words(w.Name))).Where(n => n.Length > 1 && n.All(c => c < 128)).Select(n => "run " + n)];
        Speech.Called += t => On(() => Called(t));
        Speech.NoVoice += c => On(() => { if (_voiceless.Add(c)) { Log.Write($"voice: Windows has none for {c}"); Say(Status.Done, $"Windows has no {Tongue.Name(c)} voice yet. See Settings > Voice", 6); } });
        Converse();
        _brain.Happened += e => On(() => Happened(e));
        _brain.Exited += why => On(() => { if (_session is null && Link != Link.Connecting) return; Log.Write("the brain stopped"); Lost($"The brain stopped. {why}"); });
    }

    void On(Action a) { if (_ui.CheckAccess()) a(); else _ui.BeginInvoke(a); }

    public void Start(IOverlay overlay)
    {
        _overlay = overlay;
        WatchHands();
        ApplyTolerance();
        WatchLock();
        WatchPhones();
        Vigils.Begin = (q, window) =>
        {
            var said = new System.Threading.Tasks.TaskCompletionSource<string>();
            On(() => said.TrySetResult(Watched(q, window, _viaPhone ? _orderFrom : null)));
            return said.Task.Wait(4000) ? said.Task.Result : throw new LineException("open_failed: Raptra was busy, try it again");
        };
        PackOrder.Begin = q =>
        {
            var said = new System.Threading.Tasks.TaskCompletionSource<string>();
            On(() => { try { said.TrySetResult(PackWanted(q)); } catch (LineException e) { said.TrySetException(e); } });
            return said.Task.Wait(4000) ? said.Task.GetAwaiter().GetResult() : throw new LineException("open_failed: Raptra was busy, try it again");
        };
        Carried.Out = (what, window) => Carry(what, window, _viaPhone ? _orderFrom : null);
        _tick.Start();
        if (S.Onboarded) Connect();
        ListenAlong();
    }

    /// Watches the real mouse and keyboard. A Mac allows it only once the user has, so it can be asked again.
    public bool WatchHands()
    {
        if (Hooks is not null) return true;
        try
        {
            Hooks = new Hooks();
            Hooks.Input += OnInput;
            Hooks.RealHand += () => On(() => Lock(false, false, "a hand at the PC, in a test"));
            return true;
        }
        catch (InvalidOperationException e) { Log.Write(e.Message); return false; }
    }

    void ApplyTolerance() => _arbiter.MovesToTakeOver = S.Tolerance switch { Tolerance.Relaxed => 8, Tolerance.Strict => 1, _ => 3 };

    // The user's own hands. Runs off the UI thread so Esc Esc never waits for a window.
    void OnInput(UserEventKind kind, nint tag, double t, uint vk)
    {
        var s = _session;
        // While a question is on screen the user's hands are answering it, not taking over.
        var asking = _asking || Environment.TickCount64 < _graceUntil;
        switch (_arbiter.Observe(kind, tag, t, !asking && (s?.TakesOver ?? false)))
        {
            case Decision.KillAll: StopAll("escape"); break;
            case Decision.Interrupt: Log.Write("stopped: you used the mouse or keyboard while it was working"); s?.Stop("user-input"); On(() => { Finish(false, "You took over"); Say(Status.Paused, "Paused. You took over"); }); break;
        }
        if (kind == UserEventKind.Escape) On(() => EscPressed?.Invoke());
        if (_pupil is { } pupil && tag != Arbiter.EventTag && kind is not (UserEventKind.MouseMove or UserEventKind.Wheel)) Show(pupil, kind, vk);
    }
    public event Action? EscPressed;
    volatile bool _asking;
    long _graceUntil;

    public void StopAll(string scope = "escape")
    {
        var s = _session;
        if (IsBusy || LiveOn || s?.Busy == true) Log.Write(scope == "escape" ? "stopped: Esc Esc or Stop" : $"stopped: {scope}");
        s?.Stop(scope);
        _player.Flush();
        Speech.Stop();
        On(() =>
        {
            var was = IsBusy || LiveOn || Talking || Confirming is not null || _soon is not null;
            _soon = null;
            _queued = null;
            _askedAt = 0;
            if (Talking) CancelTalk();
            if (Confirming is not null) Confirming = null;
            if (LiveOn || LiveStarting) EndLive();
            if (Ringing is not null) Hush("stop");
            if (Assist != Assist.Off) Rest();
            _overlay.ClearDrawings(true);
            if (Learning) { EndLesson("stop"); if (!was) { Say(Status.Idle, "I stopped watching", 3); return; } }
            if (!was) { StopPack(); return; }
            Finish(false, "Stopped by you");
            Say(Status.Paused, "Stopped", 2.5);
        });
    }

    // Connecting

    public void Reconnect(bool restartBrain)
    {
        if (restartBrain)
        {
            // Hang up first: a brain that goes away on purpose is not a lost connection.
            var s = _session;
            _session = null;
            s?.Dispose();
            _brain.Stop();
        }
        _attempt = 0;
        Connect();
    }

    public async void Connect()
    {
        _connecting?.Cancel();
        var cts = _connecting = new();
        var old = _session;
        _session = null;
        old?.Dispose();
        if (LiveOn || LiveStarting) EndLive("the connection to the brain was renewed");
        if (!S.Covers(Recipients)) { Link = Link.Off; NeedsConsent = true; Refresh(); return; }
        NeedsConsent = false;
        (Link, Problem) = (Link.Connecting, null);
        try
        {
            var url = new Uri(S.BrainUrl);
            if (S.AutoStartBrain && url.IsLoopback)
            {
                if (!_brain.Running) await _brain.Start(S, url.Port, cts.Token);
                url = new Uri($"ws://127.0.0.1:{_brain.Port}/v1/session");
            }
            var cfg = new SessionConfig(Mode)
            {
                Url = url, OwnerToken = _brain.Running ? _brain.Token : null, DriveAllowed = S.DriveAllowed, PrivateMode = S.PrivateMode, PrivateExe = S.PrivateApp,
                HidePasswordManagers = S.HidePasswordManagers, DrawingOn = S.DrawingOn && !S.PrivateMode, DrawVisible = S.DrawingsVisible, Confirm = S.ConfirmRisky, AskEnter = S.AskBeforeEnter,
                MaxEdge = S.Speed < 0.25 ? 1600 : S.Speed > 0.75 ? 1280 : 1366,
            };
            var session = await System.Threading.Tasks.Task.Run(() => new Session(cfg, this, _overlay), cts.Token);
            try { _info = await session.Start(cts.Token); }
            catch { session.Dispose(); throw; }
            if (cts.IsCancellationRequested) { session.Dispose(); return; }
            _session = session;
            if (Known(null) is { Length: > 0 } known) session.Remember(known);
            if (_attempt > 0) Say(Status.Idle, "Back online", 2);
            _attempt = 0;
            Link = Link.Connected;
            if (Commandable && !_session!.Asleep) _ = _session.Names(); // the first look at a window is the slowest
            Refresh();
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (!cts.IsCancellationRequested) { Lost(Notice.Ours(e is System.Net.WebSockets.WebSocketException ? "Nothing answers at the brain's address." : e.Message)); }
        catch (Exception e) { Log.Write($"connect: {e.Message}"); }
    }

    static readonly double[] Delays = [0.5, 1, 2, 4, 8];

    async void Lost(string why)
    {
        Log.Write($"connection: {why}");
        var hadTask = Task is { Ended: null };
        var s = _session;
        _session = null;
        s?.Dispose();
        PackAsksAgain();
        _connecting?.Cancel();
        if (hadTask) Finish(false, "Lost the brain while working");
        Confirming = null;
        if (LiveOn || LiveStarting) EndLive("the brain was lost");
        CloseMic();
        var final = why == Session.AnotherRaptra || why.StartsWith("Open the app you want") || why.StartsWith("The brain is missing");
        if (final || _attempt >= Delays.Length) { (Link, Problem) = (Link.Problem, why.Length > 0 ? why : "Can't reach the brain"); Say(Status.Idle, null); return; }
        (Link, Problem) = (Link.Connecting, _attempt == 0 ? "Lost the brain. Reconnecting" : why);
        var wait = _connecting = new();
        try { await System.Threading.Tasks.Task.Delay(TimeSpan.FromSeconds(Delays[_attempt++]), wait.Token); } catch (OperationCanceledException) { return; }
        Connect();
    }

    // Asking

    Action? _queued;
    long _replacedAt = -10_000;

    public void Submit(string text, bool spoken = false, bool replay = false)
    {
        text = text.Trim();
        _viaPhone = _phoneSpeaks;
        if (_viaPhone || !spoken) Rest();
        if (text.Length == 0) return;
        // “Yes” to a question changes nothing. The phone knows what it listened for.
        if (_phoneTongue is { } heard) _tongue = heard; else if (!Quick.Answers(text)) _tongue = Tongue.Of(text, _tongue);
        if (!replay && !_withFiles && TryHere(text, spoken)) return;
        // One word that is no clear answer is a yes or a no that was heard only in part, not a new request that replaces the task.
        if (!replay && spoken && Confirming is not null && !text.Any(char.IsWhiteSpace)) { _unclear++; if (_viaPhone) _phoneNote = Unclear; Say(Status.Waiting, Unclear); return; }
        // Raptra asked something: this is the answer. The planner sees when it is not.
        if (!replay && Question is { } q) GoOn(q, text, spoken);
        else ToModel(text, spoken, replay);
    }

    /// Everything that needs no model: the memory, workflows, going on with a task, and clear commands.
    bool TryHere(string text, bool spoken) => TellsWhen(text, spoken) || TryPeople(text, spoken) || TryOwn(text, spoken) || TryDirect(text, spoken);

    /// The model plans it. `again`: a task that was not finished, or steps the user wrote down.
    void ToModel(string text, bool spoken, bool replay, Unfinished? again = null, string? answer = null)
    {
        var phone = _viaPhone;
        void Later() => _queued = () => { if (again is null) { _phoneSpeaks = phone; Submit(text, spoken, replay); _phoneSpeaks = false; } else ToModel(text, spoken, replay, again, answer); };
        if (!S.Covers(Recipients)) { Later(); NeedsConsent = true; DeckWanted?.Invoke(); return; }
        if (Providers.Named(S.Provider).KeyName is { } key && !KeyVault.Has(key) && S.AutoStartBrain)
        {
            Trouble = $"{S.Provider} needs a key before it can work. Add it in Settings > Models, or pick Demo or Local.";
            Say(Status.Error, "Add a key in Settings > Models", 5);
            DeckWanted?.Invoke();
            return;
        }
        if (_session is not { Open: true } s) { Later(); if (Link is Link.Problem or Link.Off) Reconnect(false); Say(Status.Thinking, "Starting the brain"); return; }
        if (S.PrivateMode && S.PrivateApp.Length == 0) { Say(Status.Error, "Pick an app in Settings > Privacy", 5); return; }
        // One task at a time: a new request replaces the one that is running.
        if (Running || Confirming is not null) Replace();
        (Answer, Trouble, Caption) = (null, null, "");
        Steps.Clear();
        Task = null;
        _overlay.ClearDrawings(false);
        ClearPlan();
        Question = null;
        Say(Status.Thinking, null);
        _askedAt = Environment.TickCount64;
        if (Missions) s.Speak(_tongue);
        s.Remember(Known(answer is null ? text : $"{text} {answer}"));
        TellFiles(s, text);
        if (again is null) s.Ask(text, spoken, replay);
        else if (Missions) s.Resume(again, answer);
        else s.Ask(answer is null ? again.Goal : $"{again.Goal}\nYou asked: {again.Summary}\nMy answer: {answer}", spoken);
    }
    /// When a request went to the brain that it has not begun yet. That counts as running: without it a second request
    /// right after the first would send no stop, the first would run, and the second be refused.
    long _askedAt;
    bool Running => Task is { Ended: null } || (_askedAt > 0 && Environment.TickCount64 - _askedAt < 30_000);
    void Replace()
    {
        (Confirming, _askedAt) = (null, 0);
        _session?.Stop("user-input");
        _replacedAt = Environment.TickCount64;
        Finish(false, Replaced);
    }

    /// The brain of this app takes more than another one may.
    int MemoryRoom => _brain.Running ? 3800 : 1900;

    public void Consent()
    {
        S.Accept(AskedRecipients);
        S.Save();
        NeedsConsent = false;
        if (_session is null) Connect(); else Refresh();
        if (_wantLive && !_callAsks) { _wantLive = false; StartLive(); }
        else if (_session is not null) RunQueued();
        if (_callAsks) (_callAsks, _wantLive, _callWhy) = (false, false, null);
    }
    void RunQueued() { if (_queued is { } q) { _queued = null; q(); } }

    void Refresh()
    {
        Changed(nameof(Indicator), nameof(Mode), nameof(ModeNote), nameof(Recipients), nameof(StatusText), nameof(Recent));
        if (Link == Link.Connected) RunQueued();
    }

    /// The written answer of a model: a card on the screen, and for the ear like everything else it says.
    public void ShowAnswer(string text) { Answer = text; if (Task is { } t) t.Answer = text; Speak(text); }
    public void InsertAnswer() { if (Answer is { } a) _session?.Insert(a); }
    public void DismissAnswer() { Answer = null; Trouble = null; Steps.Clear(); ClearPlan(); Question = null; Task = null; if (Status is Status.Error or Status.Paused or Status.Done) Say(Status.Idle, null); }
    public void AnswerConfirm(bool yes, string by = "you")
    {
        if (Confirming is not { } c) return;
        Log.Write($"answer: {(yes ? "yes" : "no")} ({by}, after {(DateTime.UtcNow - c.At).TotalSeconds:0.0} s)");
        if (c.Id.StartsWith(DirectId)) _directAnswer?.TrySetResult(yes);
        Confirming = null;
        _yesTo = yes ? c.Id : "";
        _session?.Reply(c.Id, yes);
        if (Steps.LastOrDefault(s => s.State == "waiting") is { } w) { w.State = yes ? "active" : "failed"; if (!yes) w.Time = T("Cancelled"); }
        Say(yes ? Status.Working : Status.Thinking, yes ? null : "Cancelled");
    }
    public void Drawings(string kind, IEnumerable<string>? ids = null) => _session?.DrawEvent(kind, ids);

    // Settings

    /// Saves, then does only what the change needs.
    public void Save(bool session = false, bool brain = false)
    {
        S.Save();
        ApplyTolerance();
        ListenAlong();
        SettingsChanged?.Invoke();
        if ((session || brain) && S.Onboarded) { if (IsBusy) StopAll(); Reconnect(brain); }
        Refresh();
    }
    public void SetMode(Mode m)
    {
        if (m == Mode.Drive && !S.DriveAllowed) { SettingsWanted?.Invoke("Safety"); return; }
        S.Mode = m;
        Save(session: true);
    }
    public void OpenSettings(string? page = null) => SettingsWanted?.Invoke(page);
    public void ShowDeck() => DeckWanted?.Invoke();

    // Talking

    readonly MemoryStream _talk = new();
    DateTime _talkStart;
    byte[] _lastTalk = [];

    /// The user is about to ask something.
    public void GetReady() { if (S.Provider == "Local" && S.Onboarded) LocalModels.Preload(S.Model); }

    public void TalkDown()
    {
        if (_locks.Input || Talking || LiveOn || LiveStarting) return;
        _voiceFrom = null;
        GetReady();
        if (!S.Covers(Recipients)) { NeedsConsent = true; DeckWanted?.Invoke(); return; }
        Speech.Stop();
        if (Ringing is not null) Hush("the talk keys");
        Rest();
        if (S.VoiceLocal) Speech.Load();
        lock (_talk) _talk.SetLength(0);
        _commanding = Commandable && Speech.CanCommand;
        if (_commanding) { Speech.Begin(Confirming is not null); _naming = TellNames(); }
        try { _mic.Open(S.Microphone); }
        catch (InvalidOperationException e) { Trouble = e.Message; Say(Status.Error, "The microphone did not open", 5); DeckWanted?.Invoke(); return; }
        _talkStart = DateTime.UtcNow;
        Talking = true;
        _session?.Hot(10);
        Say(Status.Listening, null);
    }

    void OnMic(byte[] pcm, double level)
    {
        if (Talking)
        {
            lock (_talk) if (_talk.Length < 60 * Media.SampleRate * 2) _talk.Write(pcm);
            if (_commanding) Speech.Pcm(pcm);
        }
        else if (_along && !LiveOn && !LiveStarting)
        {
            var own = _tones.Speaking || (Speech.Speaking && _assist != Assist.Listening);
            if (!own && _answering && _assist != Assist.Listening) Speech.Answer(pcm);
            if (!own || !_saysName) Speech.Hands(pcm, own);
        }
        else if (LiveOn && _call is null && (S.Headphones || !_player.Speaking)) { _session?.Audio(pcm); if (_answering) Speech.Answer(pcm); } // half duplex, so it does not hear itself
        On(() => Level = level);
    }

    void CancelTalk() { CloseMic(); (Talking, Level) = (false, 0); if (_commanding) Speech.Drop(); lock (_talk) _talk.SetLength(0); }

    public async void TalkUp()
    {
        if (!Talking) return;
        CloseMic();
        (Talking, Level) = (false, 0);
        byte[] pcm;
        lock (_talk) pcm = _talk.ToArray();
        if ((DateTime.UtcNow - _talkStart).TotalSeconds < 0.35) { if (_commanding) Speech.Drop(); Say(Status.Idle, $"Hold {Host.Keys(S.TalkKeys)} while you talk", 3); return; }
        _lastTalk = pcm;
        // Right after the start the recogniser may still be learning the commands. What was said is kept for it: nothing
        // goes to a company before it is known not to be a command.
        if (!_commanding && Commandable && SpeechHelper.Available)
        {
            Say(Status.Thinking, null);
            await System.Threading.Tasks.Task.WhenAny(Speech.Ready(), System.Threading.Tasks.Task.Delay(6000));
            if (Talking) return;
            if (_commanding = Speech.CanCommand) { Speech.Begin(Confirming is not null); Speech.Pcm(pcm); _naming = TellNames(); }
        }
        // The names on the screen decide what "click ..." means: right after the start, or in a big window, they may still be on their way.
        if (_commanding && !_naming.IsCompleted) await System.Threading.Tasks.Task.WhenAny(_naming, System.Threading.Tasks.Task.Delay(900));
        if (Talking) return; // the user started again
        _talkNumber++;
        var (clock, named) = (System.Diagnostics.Stopwatch.StartNew(), _naming.IsCompleted);
        if (_commanding && await Speech.End() is { Length: > 0 } command)
        {
            Caption = $"“{command}”";
            if (TryHere(command, true)) return;
        }
        Log.Write($"voice: {pcm.Length / 48000.0:0.0} s that are no command ({(!_commanding ? "not looked for" : $"{clock.ElapsedMilliseconds} ms{(named ? "" : ", without the names on the screen")}")})");
        await Sentence(pcm);
    }

    /// A whole sentence: Windows writes it down here, or the company the user chose does. Nothing is sent before this,
    /// and nothing at all when it was a command.
    async System.Threading.Tasks.Task Sentence(byte[] pcm)
    {
        Say(Confirming is null ? Status.Thinking : Status.Waiting, null);
        _answerDue = Confirming is null ? 0 : Environment.TickCount64 + 8000;
        // The answer to a question may be in a language Windows does not write down.
        if (S.VoiceLocal || (Confirming is not null && !(Missions && _session is { Open: true }))) { await Transcribe(pcm); return; }
        if (_session is not { Open: true } s) { Say(Status.Error, "The brain is not ready yet", 3); return; }
        _lastTalk = pcm;
        for (var i = 0; i < pcm.Length; i += 9600) s.Audio(pcm[i..Math.Min(pcm.Length, i + 9600)]);
        s.AudioEnd(Missions);
    }
    /// What the company wrote down. A command Windows did not recognise, or one in Tamil, still needs no model.
    void ISessionHost.Heard(string text) => On(() =>
    {
        Log.Write($"heard: {text.Length} characters"); // never the words
        if (_voiceFrom is not null) { WrittenDown(text, true); return; }
        if (Confirming is not null) { OnlyAnswer(text); return; }
        if (text.Trim().Length == 0) { Say(Status.Error, "I could not hear that. Try again", 3.5); return; }
        Caption = $"“{text}”";
        Submit(text, spoken: true);
    });
    /// While a question waits, only an answer counts. Anything unclear leaves it open.
    void OnlyAnswer(string text) { _answerDue = 0; if (text.Trim().Length == 0 || Quick.Parse(text, Quick_Around()) is not [{ What: Do.Yes or Do.No or Do.Stop }] || !TryDirect(text, true)) Say(Status.Waiting, Unclear); }
    const string Unclear = "Say yes, no or do it now";
    /// How often that happened, so that a phone can ask for the answer again.
    int _unclear;

    async System.Threading.Tasks.Task Transcribe(byte[] pcm)
    {
        try
        {
            var (text, sure) = await Speech.Listen(pcm, S.Language);
            Log.Write($"heard: {text.Length} characters, {sure:P0} sure"); // never the words
            if (_voiceFrom is not null) { WrittenDown(text, sure >= 0.45); return; }
            if (Confirming is not null) { OnlyAnswer(text); return; }
            if (text.Length == 0) { Say(Status.Error, "I could not hear that. Try again", 3.5); return; }
            if (sure < 0.45)
            {
                // Never act on a guess: the user checks the words first.
                Say(Status.Waiting, "Is this right? Press Enter to send", 6);
                HeardUnsure?.Invoke(text);
                return;
            }
            Caption = $"“{text}”";
            Submit(text, spoken: true);
        }
        catch (Exception e) when (e is InvalidOperationException or TimeoutException or IOException or System.ComponentModel.Win32Exception)
        {
            if (_voiceFrom is not null) WrittenDown("", true);
            Trouble = e.Message;
            Say(Status.Error, "I could not hear that", 4);
        }
    }

    // Live

    bool _wantLive;
    /// The Live model in use while Live is on, whatever is chosen meanwhile.
    (string Label, string Spec, string Key) _liveNow = Providers.Live[0];
    public string LiveName => (LiveOn || LiveStarting ? _liveNow : NextLive).Label;
    (string Label, string Spec, string Key) NextLive => Providers.LiveFor(S.LiveSpec, KeyVault.Has);
    public void ToggleLive() { if (LiveOn || LiveStarting) { Log.Write("live: you switched it off"); _session?.StopLive(); EndLive(); } else StartLive(); }

    void StartLive()
    {
        _liveNow = NextLive;
        if (!KeyVault.Has(_liveNow.Key)) { LiveTrouble($"Live needs a key from Google (Gemini) or OpenAI. Add {string.Join(" or ", Providers.Live.Select(l => l.Key))} in Settings > Models.", "Live needs a key", 4); EndCall(Trouble); return; }
        LiveStarting = true;
        if (!S.Covers(Recipients))
        {
            (LiveStarting, _wantLive, NeedsConsent, _callAsks) = (false, true, true, _call is not null);
            S.Accepted ??= [];
            EndCall("Answer the question of Raptra on the PC first, then try again.");
            return;
        }
        if (_session is not { Open: true } s) { LiveStarting = false; EndCall("The brain on the PC is not running yet."); Say(Status.Error, "The brain is not ready yet", 3); return; }
        Log.Write($"live: starting with {_liveNow.Label}, mode {Mode.Wire()}{(_call is null ? "" : ", for the phone")}");
        (_youBefore, _youNow) = ("", "");
        TellMemory(); // Live begins with what was said and done last, not with nothing
        s.StartLive(_liveNow.Spec, S.LiveSpeaks || _call is not null); // the phone has its own switch for the voice
    }
    /// Consent for Live names its company too.
    public List<string> AskedRecipients => Disclosure.Recipients(S.Provider, S.Model, _wantLive ? _liveNow.Spec : null, S.SpeechSpec);

    void EndLive(string? problem = null)
    {
        CloseMic();
        _player.Flush();
        (LiveOn, LiveStarting, Level) = (false, false, 0);
        EndCall(problem);
        Changed(nameof(Indicator));
        KeepLive(problem);
    }

    // From the session (background threads)

    void ISessionHost.Label(string label, string? detail) => On(() =>
    {
        switch (label)
        {
            case "Thinking": Say(Status.Thinking, detail is null ? null : Notice.Fit(Notice.Ours(detail))); break;
            case "Working": Say(Status.Working, detail is null ? null : Notice.Fit(Notice.Ours(detail))); break;
            case "Waiting for you": Say(Status.Waiting, null); break;
            case "Paused" when Environment.TickCount64 - _replacedAt < 1500: break; // about the task that was replaced
            case "Paused": if (Status is Status.Thinking or Status.Working or Status.Waiting) Say(Status.Paused, null, 2.5); break;
            case "Listening" or "Idle": if (Status is Status.Thinking or Status.Working or Status.Waiting && Task is null or { Ended: not null }) Say(Status.Idle, null); break;
        }
    });

    void ISessionHost.Task(string id, string state, string title, string origin, string? notes) => On(() =>
    {
        switch (state)
        {
            case "active":
                _askedAt = 0;
                if (Task is { Ended: null } now && now.Id == id) return;
                _fromUser = origin == "user";
                if (_run is { AtModel: true } run) { run.Id = id; Say(Status.Thinking, null); return; } // a part of the workflow that is shown already
                Steps.Clear();
                Task = new() { Id = id, Title = title, ModeName = Mode.Title() };
                Say(Status.Thinking, null);
                break;
            case "done" when _run?.Id == id: PartEnded(true, null); break;
            case "stopped" when _run?.Id == id: PartEnded(false, Trouble ?? "Stopped"); break;
            case "done" when Task?.Id == id: Finish(true, null); break;
            case "stopped" when Task?.Id == id: Finish(false, Trouble ?? "Stopped"); break;
        }
    });

    /// Why it ended, for the phone, whatever the language.
    string _end = "";
    void Finish(bool landed, string? problem)
    {
        if (Task is not { Ended: null } t) return;
        if (landed && Question is { } q) (landed, problem) = (false, $"Asked: {q.Summary}"); // not done yet
        (t.Ended, t.Landed, t.Problem, t.Answer) = (DateTime.UtcNow, landed, landed || problem is null ? null : problem == Replaced ? problem : T(problem), Answer);
        _end = landed ? "" : problem?.StartsWith("Stopped") == true ? "stopped" : problem?.StartsWith("You took over") == true ? "taken" : "";
        foreach (var s in Steps.Where(s => s.State is "active" or "waiting")) { s.State = landed ? "done" : "failed"; s.Record.Status = s.State; }
        t.Steps = [.. _before, .. Steps.Select(s => s.Record)];
        _before.Clear();
        EndPlan(t, landed);
        Learn(t, landed, problem);
        History.Add(t); MayBeHabit();
        Confirming = null;
        Elapsed = Clock(t.Seconds);
        Changed(nameof(Recent), nameof(Task));
        if (Question is not null) { Say(Status.Idle, "It has a question for you", 8); AnswerWanted?.Invoke(); }
        else if (landed) Say(Status.Done, Mode == Mode.DryRun ? "Planned. Nothing was clicked" : null, 2.5);
        else if (Status != Status.Paused) Say(Status.Error, Fit(problem ?? "That did not work"), 5);
        EndRun(t, landed, problem);
        if (_toRead && Question is null && !(_called && Answer is { Length: < 260 })) AnswerWanted?.Invoke(); // a short one is on the card
        _toRead = false;
    }
    /// The task ended with words the user waits for.
    bool _toRead;

    void ISessionHost.Say(string text) => On(() =>
    {
        text = T(text); // “Done” of a small model
        Answer = Answer is { Length: > 0 } a && Task is { Ended: null } ? $"{a}\n\n{text}" : text;
        if (Task is { } t) { t.Answer = Answer; if (t.Ended is not null) History.Save(); }
        Speak(text);
    });
    /// An answer in words: read out when it was called out, or when the user wants that always.
    void Speak(string text) { if (_called) Respond(text, true); else if (S.SpeakReplies && !LiveOn) SayAloud(text); }

    void ISessionHost.Problem(string code, string message, bool fallback) => On(() =>
    {
        Log.Write($"brain error {code}: {message}");
        _askedAt = 0;
        if (fallback && _lastTalk.Length > 0) { var pcm = _lastTalk; _lastTalk = []; _ = Transcribe(pcm); return; }
        var n = Notice.Error(code, message, S.Provider == "Local");
        Trouble = n.Full;
        if (Task is { Ended: null }) Finish(false, n.Short); else Say(Status.Error, n.Short, 5);
        if (code == "missing_key") DeckWanted?.Invoke();
    });

    void ISessionHost.Withdraw(string id) => On(() => { if (Confirming?.Id == id) AnswerConfirm(false, "no longer needed"); });
    void ISessionHost.Confirm(string id, string summary, double seconds, string? why) => On(() =>
    {
        var wait = Patience(seconds);
        var q = Describe.Question(summary);
        if (Steps.LastOrDefault() is { State: "active" } s) s.State = "waiting";
        else Steps.Add(new() { Text = T(q.Kept), State = "waiting", Record = new() { Text = q.Kept, CmdId = id } });
        (_youAtQuestion, _liveSaid, _liveSaidAt) = (_youNow, "", 0);
        Log.Write($"question{(id.StartsWith(Session.Own) ? "" : " of the brain")}: {(q.Ask.StartsWith("Type ") ? q.Kept : q.Ask.TrimEnd('?'))}{((why ?? q.Why) is { Length: > 0 } w ? $" ({w})" : "")}");
        Say(Status.Waiting, null);
        Confirming = new(id, T(q.Ask), T(why ?? q.Why), wait, DateTime.UtcNow) { HandsOnly = Risk.HandsOnly($"{summary} {why ?? q.Why}") };
        AskAloud(Confirming);
    });

    string _yesTo = "";
    void ISessionHost.StepStarted(string cmd, string line) => On(() =>
    {
        if (LineIsQuiet(line)) return;
        var text = Describe.Line(line);
        // The line itself, or what the user has just said yes to: that is one step, not two.
        if (Steps.LastOrDefault() is { } w && (w.Record.CmdId == cmd || (w.State == "active" && _yesTo.Length > 0 && w.Record.CmdId == _yesTo))) { (w.State, w.Text, w.Record.Text, w.Record.CmdId, _yesTo) = ("active", T(text), text, cmd, ""); return; }
        Steps.Add(new() { Text = T(text), State = "active", Record = new() { Text = text, CmdId = cmd } });
        if (Steps.Count > 60) Steps.RemoveAt(0);
        Say(Status.Working, null);
    });
    /// Lines that only speak, wait or end the task are not steps.
    static bool LineIsQuiet(string line) { try { return LineParser.Parse(line).Verb is Verb.None or Verb.Wait; } catch (LineException) { return true; } }

    void ISessionHost.StepFinished(string cmd, bool ok, string? error) => On(() =>
    {
        if (Steps.LastOrDefault(s => s.Record.CmdId == cmd) is not { } s) return;
        s.Record.Ms = (DateTime.UtcNow - s.Record.Started).TotalMilliseconds;
        s.State = s.Record.Status = ok ? "done" : "failed";
        s.Time = ok ? $"{s.Record.Ms / 1000:0.0} s" : T(Describe.Failure(error ?? ""));
        if (!ok) Log.Write($"step failed: {s.Text}: {error}");
    });

    void ISessionHost.Aim(double x, double y) => _overlay.FlyTo(x, y);
    void ISessionHost.Live(bool on, string? error) => On(() =>
    {
        // It ended where it was, to go on with the phone.
        if (_handOver) { if (on) return; _handOver = false; var c = _call; _call = null; EndLive(); _call = c; StartLive(); return; }
        var asked = LiveStarting;
        if (on)
        {
            if (!asked) return; // switched off again before it began
            _talkedLive = new() { Id = "live", Title = _call is null ? "Live conversation" : "Live conversation, on the phone", ModeName = Mode.Title(), Live = true };
            BeginTalk();
            if (_call is not null) { (LiveStarting, LiveOn, Caption) = (false, true, ""); Say(Status.Idle, "Live, from your phone", 3); TellPhones(true); return; }
            try { _mic.Open(S.Microphone); } catch (InvalidOperationException e) { _session?.StopLive(); EndLive(); LiveTrouble(e.Message, "The microphone did not open", 5); return; }
            (LiveStarting, LiveOn, Caption) = (false, true, "");
            Say(Status.Idle, "Live. Just talk", 3);
            return;
        }
        if (error is not null) Log.Write($"live: {(asked ? "did not start" : "ended")}: {error}");
        var n = error is null ? null : Notice.Live(_liveNow.Label, error, asked);
        EndLive(error);
        if (_callWhy is not null && n is not null) _callWhy = n.Full;
        if (n is not null) { LiveTrouble(n.Full, n.Short, 5); } else if (!asked) Say(Status.Idle, "Live is off", 2);
    });
    TaskRecord? _talkedLive;
    /// One thing Live did. It is in the log already; the steps are kept with the conversation in the history.
    void Happened(LiveLog.Entry e)
    {
        if (e.Step is null || _talkedLive is not { Ended: null } t) return;
        var s = new StepRecord { Text = e.Step, Status = e.Ok ? "done" : "failed", Ms = e.Ms };
        if (t.Steps.Count < 200) t.Steps.Add(s);
        _book?.Step(s);
    }
    void KeepLive(string? problem)
    {
        if (_talkedLive is not { } t) return;
        _talkedLive = null;
        var talk = _book;
        _book = null;
        talk?.End();
        var failed = t.Steps.Count(s => s.Status != "done");
        // It was a conversation, however it ended. Only one that never came about did not work.
        var some = t.Steps.Count > 0 || talk?.Turns.Any(x => x.It.Length > 0) == true;
        (t.Ended, t.Landed, t.Problem) = (DateTime.UtcNow, problem is null || some, problem is null ? null : Notice.Ended(_liveNow.Label, problem));
        if (S.MemoryOn && talk?.Turns.Where(x => x.You.Length + x.It.Length > 0).ToList() is { Count: > 0 } said)
        {
            t.Talk = said;
            if (talk.Title() is { } about) t.Title = $"Live{(t.Title.EndsWith("phone") ? " on the phone" : "")}: {about}";
        }
        if (t.Steps.Count > 0) t.Answer = $"{(t.Steps.Count == 1 ? "1 step" : $"{t.Steps.Count} steps")}, {(failed == 0 ? "all worked" : $"{failed} did not work")}";
        History.Add(t); MayBeHabit();
        Changed(nameof(Recent));
    }

    void ISessionHost.Transcript(string role, string text, bool final) => On(() =>
    {
        // What Raptra itself asks and says during Live follows the last words, too.
        if (role == "user" && Tongue.Of(text, _tongue) is var now && now != _tongue) { _tongue = now; if (Missions) _session?.Speak(now); }
        // Some models only ever add to what they heard. An answer in between begins a new sentence.
        if (role == "user") { _youNow = text; HeardInLive(text); } else if (final) _youBefore = _youNow;
        if (role == "user") text = SaidNow.After(_youBefore, text);
        if (role == "user") _book?.User(text, final); else _book?.Agent(text, final);
        if (_call is { } c) { if (role == "user") c.You = text; else c.It = text; }
        Caption = role == "user" ? $"“{text}”" : text;
    });
    string _youBefore = "", _youNow = "";
    /// The user began to talk, or the model stopped in the middle because of that.
    void ISessionHost.LiveActivity(string who, bool active) { if (who == "user" == active) { _player.Flush(); _call?.Voice.Hush(); } }
    void ISessionHost.Voice(byte[] pcm) { if (_call is { } c) c.Voice.Play(pcm); else _player.Play(pcm); }
    void ISessionHost.Capture(string? problem) => On(() => { if (problem is not null) { Trouble = problem; Say(Status.Error, Notice.Fit(problem), 4); } });
    void ISessionHost.Closed(string why) => On(() => { _attempt = 0; Lost(why.Length > 0 ? Notice.Ours(why) : "Lost the brain. Reconnecting"); });
    void ISessionHost.Tookover() { }

    // The clock

    DateTime? _until;
    void Say(Status s, string? pill, double seconds = 0)
    {
        _until = seconds > 0 ? DateTime.UtcNow.AddSeconds(seconds) : null;
        Status = s;
        Pill = pill is null ? null : T(pill);
        Echo(s, pill);
    }

    static string Clock(double s) => $"{(int)s / 60}:{(int)s % 60:00}";
    bool _wasSending;

    void Tick()
    {
        if (_until is { } u && DateTime.UtcNow > u) { _until = null; if (!IsBusy && !Talking) { Status = Status.Idle; Pill = null; } }
        if (Task is { Ended: null } t) Elapsed = Clock(t.Seconds);
        Timed();
        LookAtClock();
        LookAtWatch();
        LookAtPack();
        LookAtNumbers();
        LookAtLesson();
        LookForHabits();
        LookAfterTalk();
        LookAfterCall();
        LookAfterLiveAnswer();
        LookAfterLocks();
        TellPhones();
        if (Confirming is { } c)
        {
            // The clock stands still while the user speaks and until the words are there.
            if (!ConfirmHeld && !Talking && Environment.TickCount64 > _answerDue) _confirmLeft -= 0.2;
            if (Math.Abs((c.At - _confirmFor).TotalMilliseconds) > 0) (_confirmFor, _confirmLeft) = (c.At, c.Seconds);
            Changed(nameof(ConfirmLeft));
            if (_confirmLeft <= 0) { AnswerConfirm(false, "no answer in time"); _missed = (c.Id.StartsWith(DirectId) ? _asked : null, Environment.TickCount64); } // no answer means no
        }
        var sending = _session?.Sending == true;
        if (sending != _wasSending) { _wasSending = sending; Changed(nameof(Indicator)); }
    }
    DateTime _confirmFor;
    double _confirmLeft;
    long _answerDue;
    /// Hovering the question pauses its countdown.
    public bool ConfirmHeld { get; set; }
    public int ConfirmLeft => (int)Math.Ceiling(Math.Max(0, _confirmLeft));

    /// For a bug report: versions, choices and the redacted log. No keys, no typed text, no screenshots.
    public string Report() => $"""
        Raptra {Log.AppVersion}
        Windows {Environment.OSVersion.Version}, .NET {Environment.Version}
        Mode {Mode.Wire()}, provider {S.Provider}, model {S.Model}, private {S.PrivateMode}, speech {S.Speech}
        Locks {_locks.Say()}
        Link {Link}, problem: {Log.Redact(Problem ?? "none")}
        Last: {Log.Redact(Trouble ?? "nothing went wrong")}
        Closed before this: {LastEnd.Before ?? "in the normal way"}

        {string.Join("\n", Log.Tail(200))}
        """;

    public void Shutdown()
    {
        _tick.Stop();
        LeaveLocked();
        _phones?.Farewell(LastEnd.Word);
        _phones?.Dispose();
        Memory.Dispose();
        _session?.Dispose();
        _mic.Dispose();
        _player.Dispose();
        _tones.Dispose();
        Speech.Dispose();
        _brain.Dispose();
        Hooks?.Dispose();
    }
}
