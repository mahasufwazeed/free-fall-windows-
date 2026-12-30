using System.Text.RegularExpressions;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.Agent;

/// What a conversation without keys is doing right now.
public enum Assist { Off, Listening, Busy, Answering }

/// "Hey Raptra": it hears its name, listens until the user has finished, does it, says the answer and listens on for a
/// moment. Everything that is asked goes the same way as with the keys held; only what is around it is here.
public sealed partial class AppState
{
    Assist _assist;
    public Assist Assist { get => _assist; private set { if (_assist == value) return; Set(ref _assist, value); Changed(nameof(ShowPill)); } }
    string _heardNow = "", _answerNow = "";
    /// The words as they are understood, while they are said.
    public string HeardNow { get => _heardNow; private set => Set(ref _heardNow, value); }
    public string AnswerNow { get => _answerNow; private set => Set(ref _answerNow, value); }
    /// The request was called out, so whoever asked may be looking elsewhere: the answer is spoken.
    bool _called;
    int _again;
    long _assistUntil, _busySince;
    readonly VoicePlayer _tones = new();
    void Tone(byte[] pcm) { if (S.CallSound && !Speech.Speaking) _tones.Play(pcm); }
    /// Its own answer has its name in it: then the microphone must not listen for that.
    volatile bool _saysName;

    void Converse()
    {
        Speech.Woke += () => On(Woken);
        Speech.Waiting += () => On(() => { if (Assist == Assist.Listening && _called) Tone(Tones.Listening); });
        Speech.Words += t => On(() => { if (Assist == Assist.Listening) HeardNow = t; });
        Speech.Paused += t => On(() => Paused(t));
        Speech.Asked += (text, sure, pcm) => On(() => Asked(text, sure, pcm));
        Speech.Finished += () => On(() => { if (Assist == Assist.Answering) Answered(); });
        EscPressed += () => { if (Ringing is not null) Hush("Esc"); if (Assist != Assist.Off) { Speech.Stop(); Rest(); } };
    }

    void Woken()
    {
        if (Talking || LiveOn || LiveStarting || _locks.Input) { Speech.Enough(); return; }
        // It was talking, and the user talks now.
        Speech.Stop();
        Log.Write("hands free: called by name");
        _ = TellNames();
        GetReady();
        (_called, _again, HeardNow, AnswerNow) = (true, 0, "", "");
        Listening(40);
        if (!IsBusy) Say(Status.Listening, null, 40);
        _session?.Hot(10);
    }
    void Listening(double seconds) { _assistUntil = Environment.TickCount64 + (long)(seconds * 1000); Assist = Assist.Listening; }

    /// The conversation is over.
    void Rest(bool tone = false)
    {
        if (Assist == Assist.Off) { _called = false; return; }
        if (tone) Tone(Tones.Over);
        Speech.Enough();
        (_called, _assistUntil) = (false, 0);
        Assist = Assist.Off;
        if (Status == Status.Listening && !Talking) Say(Status.Idle, null);
    }

    /// Half a second of silence. What is complete by itself is done now; "search for hotels" may go on.
    void Paused(string text)
    {
        if (Assist != Assist.Listening || Confirming is not null || !Commandable) return;
        if (Quick.Parse(text, Quick_Around()) is not { Count: > 0 } all || !all.All(q => q.What is <= Do.Network or Do.Keys or Do.Scroll or Do.Stop or Do.CloseApp or Do.Settings)) return;
        Speech.Enough();
        Said(text);
        if (!Here(text)) Say(Status.Idle, "I heard you, but not what to do", 2.5);
    }
    void Said(string text) { (HeardNow, AnswerNow, _busySince) = (text, "", Environment.TickCount64); Caption = $"“{text}”"; Assist = Assist.Busy; _assistUntil = 0; }
    /// What needs no model, and so no company either, whoever writes down the rest.
    bool Here(string text) { if (!Tamil.Is(text)) _tongue = "en"; _viaPhone = false; return TryHere(text, true) || (Joined.Match(text) is { Success: true } and && TryHere(text[and.Length..], true)); }
    /// Someone who goes on talking begins like this. Only for what is done here: a model gets every word.
    static readonly Regex Joined = new(@"^(?:(?:and|okay|ok|alright|so|then|now|also|well|um|uh)\b[, ]*)+(?=\S)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    static readonly Regex Goodbye = new("^(?:(?:ok|okay|no|alright|great|good)[, ]+)?(?:thanks?(?: you)?(?: very much| so much| a lot)?|never ?mind|nothing|no(?: thanks| thank you)?|that(?:'s| is) (?:all|it)|good ?bye|bye|stop listening|go away|forget it)(?:[, ]+rap ?tra)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    void Asked(string text, double sure, byte[] pcm)
    {
        if (Talking || LiveOn || LiveStarting) return;
        if (Ringing is not null)
        {
            if (Quieting(text)) { Hush("you, by voice"); return; }
            // "Snooze", or anything else that can be done here. The rest is talk in the room.
            _called = true;
            if (text.Length == 0 || sure < 0.45 || !Here(text)) { _called = false; Speech.Follow(60); }
            return;
        }
        if (pcm.Length == 0 && Confirming is not null) { (Assist, _assistUntil) = (Assist.Busy, 0); return; } // it can still be answered by hand, or with “do it now”
        if (pcm.Length == 0) { Rest(tone: _called && AnswerNow.Length == 0); return; }
        if (Confirming is not null) { Said(text); if (text.Length > 0) OnlyAnswer(text); else _ = Sentence(pcm); return; }
        if (text.Length > 0 && Question is null && _remindOf is null && Goodbye.IsMatch(text.Trim(' ', '.', '!', ','))) { HeardNow = text; Rest(tone: true); return; }
        if (text.Length == 0) { Said(""); _ = Sentence(pcm); return; } // the models are not there: as before
        Said(text);
        if (sure >= 0.45 && Here(text)) { Look(); return; }
        // The company the user chose knows more languages than the model on this PC, Tamil among them.
        if (!S.VoiceLocal) { _ = Sentence(pcm); return; }
        Log.Write($"heard: {text.Length} characters on this PC, {sure:P0} sure"); // never the words
        if (sure < 0.45)
        {
            // Nobody is at the keys to correct it, so it asks again. Never act on a guess.
            if (_again++ > 0) { HeardUnsure?.Invoke(text); Rest(tone: true); return; }
            var again = _again;
            Respond("I did not get that. Please say it again", true);
            _again = again;
            return;
        }
        Submit(text, spoken: true);
        Look();
    }
    /// A request that waits for a click tells so.
    void Look() { if (NeedsConsent && Assist == Assist.Busy) Respond("Please look at the deck. I need your permission first", true); }

    /// An answer to something that was called out: on the card, and in the ear unless it is only "Volume 40%".
    void Respond(string text, bool aloud)
    {
        if (!_called) return;
        AnswerNow = text;
        Assist = Assist.Answering;
        var speak = aloud && S.CallAloud && !_locks.Display && SpeechHelper.Available;
        // The end of the voice is reported. Should that not happen, it still goes on.
        var ear = Aloud(text);
        _assistUntil = Environment.TickCount64 + (speak ? 4000 + ear.Length * 95 : 1600 + Math.Min(4000, text.Length * 45));
        _spoke = speak;
        if (speak) SayAloud(ear);
    }
    bool _spoke;
    /// For the ear: no signs of a page, no addresses, sums in words, and no whole page.
    string Aloud(string text)
    {
        var s = Regex.Replace(text, @"https?://\S+", " ");
        s = Regex.Replace(s, @"\[([^\]]+)\]\([^)]*\)", "$1");
        s = Regex.Replace(s, @"[*_`#|>]+", " ");
        if (Regex.IsMatch(s, @"\d.* = ")) s = Reckon.Aloud(s);
        s = Regex.Replace(s, "[ \t]{2,}", " ").Trim();
        if (s.Length <= 700) return s;
        var end = s.LastIndexOfAny(['.', '!', '?', '\n', '।'], 600);
        return $"{s[..(end > 200 ? end + 1 : 600)].Trim()} {T("The rest is on the screen")}.";
    }

    /// The answer was heard, or read long enough.
    void Answered()
    {
        if (Ringing is not null) return; // it goes on until someone has heard it
        if (IsBusy && Confirming is null) { (Assist, _assistUntil, _busySince) = (Assist.Busy, 0, Environment.TickCount64); return; }
        var asks = Question is not null || _remindOf is not null || Confirming is not null || _again > 0;
        if (!_called || !_along || LiveOn || LiveStarting || Talking || (!asks && !(S.CallFollow && _spoke))) { Rest(); return; }
        if (Confirming is { HandsOnly: true }) { (Assist, _assistUntil) = (Assist.Busy, 0); return; }
        HeardNow = "";
        Listening(40);
        Speech.Follow(asks ? 10 : 6);
        if (asks) Tone(Tones.Listening);
    }

    /// Whatever the app shows as the end of a request is the answer, when there was no other.
    void Echo(Status s, string? pill)
    {
        if (!_called || Assist != Assist.Busy || s is Status.Thinking or Status.Working or Status.Listening) return;
        if (s == Status.Waiting) { if (pill is not null) Respond(T(pill), true); return; }
        // The voice was faster than the end of the task: what it said was the answer, not “Done”.
        if (pill is null && AnswerNow.Length > 0 && s is Status.Done or Status.Idle && Environment.TickCount64 - _busySince <= 4000)
        {
            (Assist, _assistUntil) = (Assist.Answering, Environment.TickCount64 + (_spoke ? 300 : 2500));
            return;
        }
        if (s == Status.Idle && pill is null) return;
        // A short command is seen or heard by itself. After a longer wait it is good to know.
        Respond(T(pill ?? "Done"), s == Status.Error || Environment.TickCount64 - _busySince > 4000);
    }
    /// The question before something that cannot be undone.
    void AskAloud(Confirmation c)
    {
        if (!_called) return;
        Respond($"{c.Summary.TrimEnd('?')}? {T(c.HandsOnly ? "Please click for this one" : "Say “do it now” or “no”")}", true);
    }

    void LookAfterTalk()
    {
        if (_assistUntil == 0 || Environment.TickCount64 < _assistUntil) return;
        _assistUntil = 0;
        if (Assist == Assist.Answering) Answered(); else if (Assist == Assist.Listening) Rest();
    }

    // Timers, alarms and reminders

    public Alarms Alarms { get; } = Alarms.Load();
    public event Action? AlarmsChanged;
    Alarm? _ringing;
    /// What rings right now.
    public Alarm? Ringing { get => _ringing; private set => Set(ref _ringing, value); }
    long _ringAt, _ringUntil;
    /// "Remind me to call mum": and when?
    string? _remindOf;
    long _remindAsked;

    /// Does one of the commands about them, and says so.
    string Clocked(Quick q)
    {
        var now = DateTime.Now;
        switch (q.What)
        {
            case Do.Timer:
                Alarms.Add(new() { Kind = "timer", Text = q.Text, Seconds = q.N, At = now.AddSeconds(q.N) });
                Told();
                return $"Timer set: {Alarms.Span(q.N)}";
            case Do.Remind when q.At is not { }:
                (_remindOf, _remindAsked) = (q.Text, Environment.TickCount64);
                return "When should I remind you?";
            case Do.Remind:
                Alarms.Add(new() { Kind = q.Text.Length == 0 ? "alarm" : "reminder", Text = q.Text, At = q.At!.Value });
                Told();
                return q.Text.Length == 0 ? $"Alarm set for {Alarms.Moment(q.At.Value, now)}" : $"I will remind you {Alarms.Moment(q.At.Value, now)}: {q.Text}";
            case Do.Snooze:
                if (Ringing is not { } r) return "Nothing is ringing";
                var aloud = _called;
                Hush("snooze");
                if (aloud) { _called = true; Assist = Assist.Busy; }
                Alarms.Add(new() { Kind = r.Kind == "timer" ? "timer" : r.Kind, Text = r.Text, Seconds = q.N, At = now.AddSeconds(q.N) });
                Told();
                return $"Again in {Alarms.Span(q.N)}";
            case Do.NoAlarm:
                var (kind, name) = q.Text.Split(' ') is [var k, var n] ? (k, n) : (q.Text, "");
                if (Ringing is { } rings && rings.Kind == kind) { Hush("you"); return "Stopped"; }
                var those = Alarms.All.Where(a => a.Kind == kind && (name.Length == 0 || a.Text.Split(' ').Contains(name, StringComparer.OrdinalIgnoreCase))).ToList();
                if (those.Count == 0) return $"There is no {(name.Length > 0 ? name + " " : "")}{kind}";
                if (those.Count > 1 && !q.All) return $"There are {those.Count}. Say “cancel all {kind}s”, or its name";
                Alarms.Remove(those.Contains);
                Told();
                return those.Count == 1 ? $"Cancelled: {those[0].Line(now)}" : $"Cancelled: {those.Count} {kind}s";
            case Do.Packed or Do.NoPack:
                return Packed(q);
            case Do.Watch or Do.Watched or Do.NoWatch:
                return Watched(q, _session?.Worked() ?? WindowList.Front()?.Hwnd ?? 0, _viaPhone ? _orderFrom : null);
            default:
                return Alarms.All.Count == 0 ? "No timers and no reminders" : string.Join("\n", Alarms.All.Take(8).Select(a => a.Line(now)));
        }
    }
    void Told() => AlarmsChanged?.Invoke();
    public void Forget(Alarm a) { Alarms.Remove(x => x.Id == a.Id); Told(); }

    /// The answer to "When should I remind you?", if this is one.
    bool TellsWhen(string text, bool spoken)
    {
        if (_remindOf is not { } what) return false;
        _remindOf = null;
        if (Environment.TickCount64 - _remindAsked <= 60_000 && Goodbye.IsMatch(text.Trim(' ', '.', '!', ',')))
        {
            Caption = T("No reminder then");
            if (!IsBusy) Say(Status.Idle, "No reminder then", 2.5);
            return true;
        }
        if (Environment.TickCount64 - _remindAsked > 60_000 || Alarms.JustWhen(text, DateTime.Now) is not { } at) return false;
        _ = RunDirect([new Quick(Do.Remind, what) { At = at }], spoken, Running || LiveOn);
        return true;
    }

    static readonly Regex Quiets = new(@"\b(?:stop|off|quiet|enough|okay|ok|thanks|thank you|silence|got it|shut up|hush|cancel|dismiss|done|yes|போதும்|நிறுத்து)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static bool Quieting(string text) => text.Length > 0 && text.Split(' ').Length <= 6 && Quiets.IsMatch(text);

    void LookAtClock()
    {
        var (now, tick) = (DateTime.Now, Environment.TickCount64);
        if (Ringing is { } r)
        {
            if (tick > _ringUntil) { Hush("nobody"); return; }
            if (tick < _ringAt) return;
            _ringAt = tick + 5000;
            if (S.CallSound || r.Kind != "reminder") _tones.Play(Tones.Bell);
            return;
        }
        if (Alarms.All.Count == 0 || Alarms.All[0].At > now) return;
        // Not into a conversation with the model, and not over someone who is talking.
        if (LiveOn || LiveStarting || Talking || Assist == Assist.Listening) { if (now - Alarms.All[0].At < TimeSpan.FromSeconds(45)) return; }
        var due = Alarms.All[0];
        Alarms.Remove(a => a.Id == due.Id);
        Told();
        var late = now - due.At > TimeSpan.FromMinutes(2);
        Log.Write($"clock: a {due.Kind} is due{(late ? ", late: Raptra was off or the PC was asleep" : "")}"); // never what it is about
        Ring(due, late);
    }
    void Ring(Alarm a, bool late)
    {
        var tick = Environment.TickCount64;
        if (Assist != Assist.Off) Rest();
        Ringing = a;
        var text = late ? $"Missed {Alarms.Moment(a.At, DateTime.Now)}{(a.Text.Length > 0 ? $": {a.Text}" : "")}" : T(a.Rings);
        (_ringAt, _ringUntil) = (tick, tick + (late || a.Kind is "reminder" or "watch" or "pack" ? 9000 : 60_000));
        (HeardNow, AnswerNow) = ("", _locks.Display ? T("Something is due. Unlock the display to see it") : text);
        Assist = Assist.Answering;
        _assistUntil = 0;
        if (!IsBusy) Say(Status.Done, Fit(AnswerNow), (_ringUntil - tick) / 1000.0);
        TellPhones(true);
        RingPhones(a, late || a.Kind is "watch" or "pack" ? text : T(a.Rings));
        LookAtClock();
        if (_along && !LiveOn) Speech.Follow(60);
        // The bell first, then what it is about.
        if (S.CallAloud) _ = Later(1700, () => { if (ReferenceEquals(Ringing, a)) SayAloud(Aloud(text)); });
    }
    async System.Threading.Tasks.Task Later(int ms, Action what) { await System.Threading.Tasks.Task.Delay(ms); On(what); }
    /// It has been heard.
    public void Hush(string by)
    {
        if (Ringing is null) return;
        Log.Write($"clock: stopped ({by})");
        Ringing = null;
        _tones.Flush();
        Speech.Stop();
        if (Status == Status.Done) Say(Status.Idle, null);
        Rest();
        TellPhones(true);
    }
}
