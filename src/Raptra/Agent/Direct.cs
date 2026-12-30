using System.IO;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.Agent;

/// Clear commands, spoken or typed, are carried out here at once: no model, no screenshot, no waiting. See Core/Quick.cs
/// for what counts as one. Everything else goes on to the model.
public sealed partial class AppState
{
    const string DirectId = "direct-";
    System.Threading.Tasks.TaskCompletionSource<bool>? _directAnswer;
    int _direct;
    volatile bool _commanding, _along;

    /// The commands are in English and Tamil. Windows itself hears only the English ones.
    bool Commandable => S.FastCommands && (S.Language.Length == 0 || S.Language.Split('-')[0].ToLowerInvariant() is "en" or "ta");

    /// What the user has in front of them, for commands such as "next tab".
    Around Quick_Around()
    {
        var h = _session?.Worked() ?? WindowList.Front()?.Hwnd ?? 0;
        var exe = h == 0 ? "" : Processes.Exe(WindowList.OwnerOf(h).Pid);
        return new(Quick.HasTabs(exe), Quick.IsBrowser(exe), Confirming is not null, Opener.Known, SystemControl.RunningApp) { Phone = _viaPhone, Numbers = NumbersOn, Learning = Learning, Lesson = Lesson is not null, Flow = n => Workflows.Named(n) is not null };
    }

    /// True when it was a command: it is being done, or was answered.
    bool TryDirect(string text, bool spoken)
    {
        if ((!Commandable && !(Confirming is not null && Quick.Answers(text))) || (Question is not null && GoesOn(text) is not null)) return false;
        if (Confirming is null && Quick.Answers(text))
        {
            if (Question is not null) return false; // the model asked, not Windows
            // Too late for the last question, or there was none.
            var late = _missed is { } m && Environment.TickCount64 - m.At < 60_000 ? _missed : null;
            _missed = null;
            if (late?.Q is { } q && Quick.Parse(text, Quick_Around() with { Asking = true }) is [{ What: Do.Yes }]) { _ = q.What == Do.Again ? Repeat(q with { Now = true }, spoken) : RunDirect([q with { Now = true }], spoken, false); return true; }
            Say(Status.Idle, late is null ? "Nothing is waiting for your answer" : "That question ran out. Please ask again", 3);
            return true;
        }
        if (Quick.Parse(text, Quick_Around()) is not { Count: > 0 } all) return false;
        switch (all[0].What)
        {
            case Do.Yes or Do.No:
                if (Confirming is not { } c) return false;
                if (all[0].What == Do.Yes && c.HandsOnly) { Log.Write("answer: a spoken yes is not enough for a password or a payment"); Say(Status.Waiting, "Click Allow or press the key for this"); return true; }
                AnswerConfirm(all[0].What == Do.Yes, spoken ? "you, by voice" : "you");
                return true;
            case Do.Stop:
                if (Learning && !IsBusy && !LiveOn) { LessonDone(); return true; }
                if (!IsBusy && !LiveOn && Confirming is null) { Say(Status.Idle, "Nothing is running", 2); return true; }
                StopAll("you said stop");
                return true;
        }
        // The PC's own controls work in every mode. What touches an app needs a mode that may act, and a session to act in.
        var apps = all.Any(q => !q.System && !q.Teaches);
        if (apps && (S.PrivateMode || Mode == Mode.Guide || _session is not { Open: true })) return false;
        // While a question waits, "next tab" is no answer to it.
        if (Confirming is not null && !all.All(q => q.Beside)) return false;
        if (all is [{ What: Do.Again } again]) { _ = Repeat(again, spoken); return true; }
        _ = RunDirect(all, spoken, all.All(q => q.Beside) && (Running || LiveOn || Question is not null), text);
        return true;
    }

    const string Stopped = "It was stopped";
    /// `Wrong`: why it did not work. `Said`: what was done.
    async System.Threading.Tasks.Task<(string? Wrong, string Said)> RunDirect(List<Quick> all, bool spoken, bool beside, string? asked = null)
    {
        var t = new TaskRecord { Id = $"{DirectId}{++_direct}", Title = string.Join(_tongue == "ta" ? ", பிறகு " : ", then ", all.Select(q => T(q.Said))), ModeName = Mode.Title(), Asked = asked, Does = [.. all.Select(q => q.Said)] };
        if (!beside)
        {
            // One task at a time, as with any other request.
            if (Running) Replace();
            (Answer, Trouble) = (null, null);
            Steps.Clear();
            ClearPlan();
            Question = null;
            Task = t;
            Say(Status.Working, null);
        }
        var said = "";
        string? wrong = null;
        var phone = _viaPhone;
        var pupil = _pupil;
        for (var i = 0; i < all.Count && wrong is null; i++)
        {
            var q = all[i];
            // Both sound the same to the recogniser: unmuting what is not muted means mute.
            if (spoken && q.What == Do.Unmute) try { if (!SystemControl.Muted) q = q with { What = Do.Mute }; } catch (LineException) { }
            var step = new StepView { Text = T(q.Said), State = "active", Record = new() { Text = q.Said, CmdId = t.Id } };
            if (!beside) Steps.Add(step);
            (var how, said) = await One(q, t, step, beside, i == 0, spoken, phone);
            if (how == Went.Gone) return (Stopped, "");
            if (how == Went.Model && q.What is (Do.ToPhone or Do.Pack) && !beside && all.Count == 1 && asked is not null)
            {
                if (ReferenceEquals(Task, t)) { Task = null; Steps.Clear(); ToModel(asked, spoken, false); }
                return (null, "");
            }
            if (how == Went.Model && q.What is (Do.ToPhone or Do.Pack)) { said = q.What == Do.Pack ? "I found no folder of that name" : "I found no file like that"; (step.State, step.Record.Status) = ("failed", "failed"); how = Went.Failed; }
            if (how == Went.Model && all.Count == 1)
            {
                // Nothing of exactly that name: the model looks at the screen instead.
                if (ReferenceEquals(Task, t)) { Task = null; Steps.Clear(); ToModel($"Click “{q.Text}”", spoken, false); }
                return (null, "");
            }
            if (how == Went.Model) { said = $"There is no single “{q.Text}” to click"; (step.State, step.Record.Status) = ("failed", "failed"); }
            if (how != Went.Done) wrong = said;
            t.Steps.Add(step.Record);
        }
        // What the user says while they show something is a part of it, as a click would be.
        if (pupil is not null && ReferenceEquals(pupil, _pupil) && wrong is null && asked is not null && all.All(q => q.What is Do.Open or Do.Search or Do.Click or Do.Keys)) pupil.Told(asked);
        if (beside)
        {
            (t.Ended, t.Landed, t.Problem) = (DateTime.UtcNow, wrong is null, wrong is null ? null : T(wrong));
            History.Add(t); MayBeHabit();
            Changed(nameof(Recent));
            Caption = T(wrong ?? said);
            if (_called && all is [{ Tells: true }] && wrong is null) Respond(T(said), true); else if (_called && IsBusy) Respond(T(wrong ?? said), wrong is not null);
            if (!IsBusy) Say(wrong is null ? Status.Done : Status.Error, Fit(wrong ?? said), 2.5);
            return (wrong, said);
        }
        if (!ReferenceEquals(Task, t) || t.Ended is not null) return (wrong, said);
        if (all is [{ Tells: true }] && wrong is null) { Answer = T(said); Speak(Answer); }
        Trouble = wrong;
        Finish(wrong is null, wrong);
        if (wrong is null) Say(Status.Done, Fit(said), 2.5);
        return (wrong, said);
    }

    /// Gone: replaced or stopped meanwhile. Model: nothing of exactly that name is there to click.
    enum Went { Done, Failed, Gone, Model }

    /// Does one command, and says what was done or why not.
    async System.Threading.Tasks.Task<(Went How, string Said)> One(Quick q, TaskRecord t, StepView step, bool beside, bool first, bool spoken, bool phone = false)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        string said;
        var ok = true;
        try
        {
            if (Mode == Mode.DryRun) said = $"Planned: {q.Said}";
            else
            {
                _missed = null;
                if (q.Asks && !q.Now && !await AskDirect(q, step)) throw new LineException("bad_command: " + Executor.NotAllowed);
                if (!beside && (!ReferenceEquals(Task, t) || t.Ended is not null)) return (Went.Gone, "");
                var h = _session?.Worked() ?? WindowList.Front()?.Hwnd ?? 0;
                var done = q.Teaches ? Taught(q) : q.What is Do.Numbers or Do.NoNumbers ? await Numbering(q.What == Do.Numbers) : q.What == Do.Guard ? Guarded(q, phone) : q.What == Do.ToPhone ? await CarryOut(q.Text, h, phone) : q.What == Do.Pack ? await SendPack(q, step, h, phone) : q.Clocked ? Clocked(q) : q.System ? await System.Threading.Tasks.Task.Run(() => SystemControl.Run(q, h)) : q.What == Do.CloseApp ? await System.Threading.Tasks.Task.Run(() => SystemControl.CloseApp(q.Text))
                    : _session is { Open: true } s ? await s.Direct(q, first) : throw new LineException("no_target_app");
                if (done is null) return (Went.Model, "");
                said = done;
            }
            step.Record.Ms = clock.Elapsed.TotalMilliseconds;
            (step.State, step.Record.Status, step.Time) = ("done", "done", $"{step.Record.Ms / 1000:0.0} s");
        }
        catch (LineException e)
        {
            ok = false;
            said = e.Message.StartsWith("open_failed: ") ? char.ToUpperInvariant(e.Message[13]) + e.Message[14..] : e.Message.StartsWith("open_not_found: ") ? char.ToUpperInvariant(e.Message[16]) + e.Message[17..] : Describe.Failure(e.Message);
            (step.State, step.Record.Status, step.Time) = ("failed", "failed", "");
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // A fault of Raptra's own. Said, so that nobody waits for something that is not coming.
            ok = false;
            said = "Something went wrong in Raptra itself. The log says where";
            (step.State, step.Record.Status, step.Time) = ("failed", "failed", "");
            Log.Write($"command: {Log.Fault(e)}");
        }
        // The names of the user's files are nobody's business who gets to read the log.
        var rows = RowsWork is { Going: true };
        Log.Write($"command: {(q.What == Do.ToPhone ? "Send to the phone" : rows ? $"{q.What}, for a row" : q.Said)}: {(ok ? "done" : rows || q.What is Do.ToPhone or Do.Pack ? "failed" : "failed, " + said)} ({(_run is not null ? "workflow" : spoken ? "voice" : "typed")}, {clock.ElapsedMilliseconds} ms)");
        return (ok ? Went.Done : Went.Failed, said);
    }

    async System.Threading.Tasks.Task<bool> AskDirect(Quick q, StepView step, string why = "")
    {
        var id = $"{DirectId}{_direct}-{Environment.TickCount64}";
        var answer = _directAnswer = new(System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously);
        step.State = "waiting";
        _asked = q;
        Log.Write($"question: {(q.What is Do.Again or Do.Pack ? q.What.ToString() : q.Said)}");
        Say(Status.Waiting, null);
        Confirming = new(id, T($"{q.Said}?"), why, Patience(60), DateTime.UtcNow);
        AskAloud(Confirming);
        while (!answer.Task.IsCompleted && Confirming?.Id == id) await System.Threading.Tasks.Task.Delay(25);
        return answer.Task.IsCompleted && answer.Task.Result;
    }
    /// A question that ran out. If it was about a direct command, "do it now" within a minute still means it.
    (Quick? Q, long At)? _missed;
    Quick? _asked;

    /// While a question waits and the microphone is open anyway (Live, hands free), "do it now" and "no" answer it.
    volatile bool _answering;
    void ListenForAnswer()
    {
        var on = Confirming is { HandsOnly: false } && Commandable && SpeechHelper.Available && (LiveOn || _along);
        if (on == _answering) return;
        _answering = on;
        Speech.Answers(on);
    }

    // The recogniser's side

    System.Threading.Tasks.Task _naming = System.Threading.Tasks.Task.CompletedTask;
    int _talkNumber;
    async System.Threading.Tasks.Task TellNames()
    {
        var mine = ++_talkNumber;
        List<string> names = [];
        try { if (_session is { Open: true } s && !S.PrivateMode && Mode is Mode.Background or Mode.Drive) names = await s.Names().WaitAsync(TimeSpan.FromMilliseconds(1700)); }
        catch (TimeoutException) { }
        if (mine == _talkNumber) Speech.OnScreen(NumbersOn ? names.Concat(Numbers.Select(t => "#" + Numbered.Words(t.N))) : names);
    }

    /// The microphone is open and waits for "Hey Raptra".
    public bool HearsName => _along;

    /// Gets the recogniser ready, and the microphone too when the user wants to talk without touching a key.
    async void ListenAlong()
    {
        if (!S.Onboarded || !Commandable || !SpeechHelper.Available || _locks.Input) { if (_along) { _along = false; Rest(); if (!Talking && !LiveOn && !LiveStarting) CloseMic(); Speech.HandsFree(false); Changed(nameof(HearsName)); } return; }
        try
        {
            await System.Threading.Tasks.Task.Run(Speech.Ready);
            var on = S.HandsFree && Commandable && !_locks.Input;
            Speech.HandsFree(on);
            if (on == _along) return;
            _along = on;
            if (!on) Rest();
            Log.Write($"hands free: {(on ? "listening for “Hey Raptra” on this PC" : "off")}");
            if (on) _mic.Open(S.Microphone); else if (!Talking && !LiveOn && !LiveStarting) CloseMic();
            Changed(nameof(HearsName));
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or System.ComponentModel.Win32Exception)
        {
            _along = false;
            Log.Write($"hands free: {e.Message}");
            if (S.HandsFree) { Trouble = e.Message; Say(Status.Error, "Hands free did not start", 4); }
        }
    }
    /// Closed, unless it is still needed to hear "Raptra".
    void CloseMic() { if (!_along || !S.HandsFree) _mic.Close(); }

    void Called(string text)
    {
        // An answer to the question on the screen. Everything else needs "Raptra" first, or Live.
        if (Confirming is { } c && Quick.Answers(text) | text.StartsWith("stop") | text.StartsWith("don't") | text.StartsWith("no "))
        {
            if (!_answering || (DateTime.UtcNow - c.At).TotalSeconds < 0.5) return;
            Caption = $"“{text}”";
            if (_called) Said(text);
            AnswerConfirm(text.StartsWith("yes") || text is "do it now" or "go ahead", "you, by voice");
            return;
        }
        if (Talking || LiveOn || LiveStarting) return;
        if (Ringing is not null && Quieting(text)) { Hush("you, by voice"); return; }
        Said(text);
        if (!Here(text)) Say(Status.Idle, "I heard you, but not what to do", 2.5);
    }
    void SayAloud(string text) { if (_locks.Display) return; _saysName = text.Contains("raptra", StringComparison.OrdinalIgnoreCase); try { // what nobody may read there, nobody may hear there
        Speech.Say(text, S.Voice, S.VoiceRate, Tongue.Tag(Tongue.Of(text, _tongue))); } catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception) { Log.Write($"voice: {e.Message}"); } }
}
