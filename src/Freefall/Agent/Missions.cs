using System.Collections.ObjectModel;
using Freefall.Core;
using Freefall.Native;

namespace Freefall.Agent;

/// Tasks with several parts, what is left of them after a stop, the memory, and what the user says about all that.
public sealed partial class AppState
{
    public UnfinishedTasks Unfinished { get; } = UnfinishedTasks.Load();
    /// The parts of the task. States as for steps, and "later" for those still to come.
    public ObservableCollection<StepView> Plan { get; } = [];
    public bool HasPlan => Plan.Count > 0;
    readonly List<StepRecord> _before = [];
    int _planAt = -1;
    bool _fromUser;
    /// This app started the brain itself, so it knows about plans and answers.
    bool Missions => _brain.Running;

    /// Freefall asked this and waits: the next request is the answer.
    Unfinished? _question;
    public Unfinished? Question
    {
        get => _question is { } q && DateTime.UtcNow - q.At < TimeSpan.FromMinutes(30) ? q : null;
        private set { _question = value; Changed(nameof(Question), nameof(Left)); }
    }
    /// What the panel offers to go on with.
    public Unfinished? Left => Task is { Ended: null } || Question is not null ? null : Unfinished.Latest is { } u && (u.Steps.Count > 1 || u.Workflow is not null) ? u : null;

    void ClearPlan() { Plan.Clear(); _before.Clear(); _planAt = -1; Changed(nameof(HasPlan)); }
    void ShowPlan(List<(string Text, string State)> rows)
    {
        if (rows.Count < 2) return;
        var at = rows.FindIndex(r => r.State == "active");
        // Below the plan stand the clicks and keys of the part that runs now.
        if (at >= 0 && at != _planAt) { _before.AddRange(Steps.Select(s => s.Record)); Steps.Clear(); _planAt = at; }
        for (var i = 0; i < rows.Count; i++)
        {
            if (i == Plan.Count) Plan.Add(new());
            (Plan[i].Text, Plan[i].State) = (rows[i].Text, rows[i].State == "waiting" ? "later" : rows[i].State);
        }
        while (Plan.Count > rows.Count) Plan.RemoveAt(Plan.Count - 1);
        Changed(nameof(HasPlan));
    }
    void EndPlan(TaskRecord t, bool landed)
    {
        foreach (var p in Plan.Where(p => p.State == "active")) p.State = landed ? "done" : "failed";
        if (Plan.Count > 1 && Plan.Where(p => p.State == "done").Select(p => p.Text).ToList() is { Count: > 0 } did) t.Plan = did;
    }

    void ISessionHost.Mission(Unfinished m, string note) => On(() =>
    {
        if (Task is not { Ended: null } t || (_run is null ? t.Title != m.Goal : !_run.AtModel)) return; // replaced or stopped here meanwhile
        List<(string, string)> rows = [.. m.Steps.Select(s => (s.Text, s.State))];
        if (_run is { AtModel: true } r)
        {
            (m.Workflow, m.Then) = (r.Name, [.. r.Rest]);
            rows = [.. r.Did.Select(x => (x, "done")), .. rows, .. r.Rest.Select(x => (x, "waiting"))];
        }
        ShowPlan(rows);
        switch (m.State)
        {
            case "working":
                Unfinished.Put(m);
                if (note.Length > 0) Say(Status.Thinking, Notice.Fit(note));
                return;
            case "done":
                Unfinished.Drop(m);
                _run?.Notes.Add($"{m.Goal}: {m.Summary}");
                _cameOut = m.Summary;
                if (m.Steps.Count > 1) ShowResult(m.Summary);
                return;
            case "asked":
                Unfinished.Put(m);
                Question = m;
                ShowResult(m.Summary);
                return;
            default:
                Unfinished.Put(m);
                return;
        }
    });
    string? _cameOut;

    /// Unless it was said already.
    void ShowResult(string text)
    {
        if (text.Length == 0 || Answer?.Contains(text) == true) return;
        Answer = Answer is { Length: > 0 } a ? $"{a}\n\n{text}" : text;
        if (Task is { } t) t.Answer = Answer;
        _toRead = true;
        if (S.SpeakReplies && !LiveOn) SayAloud(text);
    }

    /// A task that ended before it was finished can be gone on with later.
    void KeepOpen(TaskRecord t, string? problem)
    {
        if (t.Id.StartsWith(DirectId) || !_fromUser || Mode is Mode.DryRun or Mode.Guide) return;
        var name = _run is { } r && ReferenceEquals(r.Task, t) ? r.Name : null;
        if (Unfinished.Latest is { } u && u.At >= t.Started && u.Title == (name ?? t.Title))
        {
            if (u.State == "working") { (u.State, u.Summary) = ("stopped", problem ?? "Stopped"); Unfinished.Put(u); }
        }
        else if (name is not null) { if (_run!.Rest.Count > 0) Unfinished.Put(new() { Goal = name, Workflow = name, State = "stopped", Summary = problem ?? "Stopped", Then = [.. _run.Rest], Notes = [.. _run.Notes] }); }
        else Unfinished.Put(new() { Goal = t.Title, State = "stopped", Summary = problem ?? "Stopped", Steps = [new() { Text = t.Title }] });
    }

    /// Goes on with a task where it stopped, or with the user's answer to its question.
    public void GoOn(Unfinished u, string? answer = null, bool spoken = false)
    {
        if (u.Workflow is { } name) RunSteps(name, [.. u.Then], [.. u.Notes], u.Steps.Count > 0 ? u : null, answer);
        else ToModel(u.Goal, spoken, false, u, answer);
    }
    public void ForgetLeft() { if (Left is { } u) Unfinished.Drop(u); Changed(nameof(Left)); }

    // The memory

    /// What a task that ended is remembered by: the request, what came of it, and the way there.
    void Learn(TaskRecord t, bool landed, string? problem)
    {
        var came = _cameOut;
        _cameOut = null;
        if (!landed) KeepOpen(t, problem);
        if (!S.MemoryOn || t.Id.StartsWith(DirectId) || !_fromUser || _run is not null || Question is not null || problem == Replaced || Mode is Mode.DryRun) return;
        var how = (t.Plan ?? [.. t.Steps.Where(s => s.Status == "done").Select(s => s.Text)]).Aggregate(new List<string>(), (l, x) => { if (l.LastOrDefault() != x) l.Add(x); return l; });
        var result = landed ? (came is { Length: > 3 } ? came : t.Answer) : problem;
        string? app = null;
        try { if (_session?.Worked() is { } h && h != 0) app = Processes.Exe(WindowList.OwnerOf(h).Pid); } catch (Exception e) when (e is ArgumentException or InvalidOperationException) { }
        Memory.Record(t.Title, landed, result, app, how);
        Changed(nameof(Memory));
    }
    const string Replaced = "Replaced by a new request";
    void TellMemory() => _session?.Remember(S.MemoryOn && !Memory.IsEmpty ? Memory.Context(null, MemoryRoom) : "");
    public void MemorySwitched() { S.MemoryOffered = true; TellMemory(); Changed(nameof(Memory)); }
    public void Forget(params IEnumerable<string> ids) { Memory.Forget(ids); TellMemory(); Changed(nameof(Memory)); }
    public void ForgetAll() { Memory.Clear(); TellMemory(); DropLeft(); Changed(nameof(Memory)); }
    public void ClearHistory() { History.Clear(); DropLeft(); Changed(nameof(Recent)); }
    /// What an unfinished task found out is a memory, too.
    void DropLeft() { if (Task is { Ended: null }) return; Unfinished.Clear(); Question = null; Changed(nameof(Left)); }
    /// Offered once in the panel to those who used Freefall before.
    public bool OffersMemory => S.Onboarded && !S.MemoryOn && !S.MemoryOffered;

    /// What the user says to Freefall itself and not about the PC. True when that was it.
    bool TryOwn(string text, bool spoken)
    {
        if (Confirming is not null) return false;
        var ta = Tamil.Is(text);
        string L(string english, string tamil) => ta ? tamil : english;
        if (GoesOn(text) is { } sure)
        {
            if (Question is not null) return false; // the answer to the question
            if (Task is { Ended: null }) { if (!sure) return false; Say(Status, "Still at it", 2); return true; }
            if (Unfinished.Latest is { } u && (sure || DateTime.UtcNow - u.At < TimeSpan.FromHours(12))) { Log.Write("goes on with an unfinished task"); GoOn(u, null, spoken); return true; }
            if (!sure) return false;
            Reply(L("There is no unfinished task.", "பாதியில் நின்ற வேலை எதுவும் இல்லை."));
            return true;
        }
        if (WorkflowTalk.Parse(text, Workflows.Named) is { } w && Wanted(w, ta)) return true;
        if (MemoryTalk.Parse(text) is not { } m) return false;
        if (m.What == MemoryTalk.Wish.Did) { Reply(Did(m.About, ta)); return true; }
        var found = m.What is MemoryTalk.Wish.Ask or MemoryTalk.Wish.Forget && m.About.Length > 0 && m.About.ToLowerInvariant() is not ("me" or "என்னை" or "என்ன") ? Memory.Find(m.About, 6, strict: true) : null;
        // "What do you know about Sydney" is a question for the model, unless the user told Freefall about Sydney.
        if (m.What == MemoryTalk.Wish.Ask && found is { Count: 0 }) return false;
        if (!S.MemoryOn)
        {
            if (m.What != MemoryTalk.Wish.Tell && !Memory.IsEmpty) { }
            else { Reply(L("Memory is off, so I cannot keep that. You can turn it on in Settings > Memory.", "மெமரி ஆஃப்ல இருக்கு, அதனால் இதை வைத்துக்கொள்ள முடியாது. Settings > Memory-ல் ஆன் பண்ணலாம்."), L("Memory is off", "மெமரி ஆஃப்")); return true; }
        }
        switch (m.What)
        {
            case MemoryTalk.Wish.Tell:
                var kept = Memory.Tell(m.About);
                if (kept is not null) { TellMemory(); Changed(nameof(Memory)); }
                Reply(kept is null ? L("I do not keep passwords, codes or keys.", "பாஸ்வேர்ட், கோட், கீ எதையும் நான் வைத்துக்கொள்ள மாட்டேன்.") : L($"I will remember: {kept.Text}", $"ஞாபகம் வைத்துக்கொள்கிறேன்: {kept.Text}"), kept is null ? null : L("I will remember that", "ஞாபகம் வைத்துக்கொண்டேன்"));
                return true;
            case MemoryTalk.Wish.Ask:
                var list = found ?? [.. Memory.Facts.Take(12)];
                Reply(list.Count == 0 ? L("Nothing yet. Say “remember that …” and I will keep it.", "இன்னும் எதுவும் இல்லை. “… ஞாபகம் வை” என்று சொல்லுங்கள்.")
                    : L("This is what I remember:", "எனக்கு ஞாபகம் இருப்பது:") + "\n" + string.Join("\n", list.Select(n => "•  " + n.Text + (n.Result is { } x ? $" → {x}" : ""))));
                return true;
            case MemoryTalk.Wish.Forget:
                if (found is not { Count: > 0 }) { Reply(L("I remember nothing about that.", "அதைப் பற்றி எனக்கு எதுவும் ஞாபகம் இல்லை.")); return true; }
                _ = ForgetAsked(found, L("Forgotten", "மறந்துவிட்டேன்"));
                return true;
            default:
                _ = ForgetAsked(null, L("Everything is forgotten", "எல்லாவற்றையும் மறந்துவிட்டேன்"));
                return true;
        }
    }

    async System.Threading.Tasks.Task ForgetAsked(List<Note>? some, string done)
    {
        var what = some is null ? $"{Memory.Count} things. This cannot be undone" : string.Join(" · ", some.Select(n => n.Text.Length > 60 ? n.Text[..60] + "…" : n.Text));
        if (!await AskHere(some is null ? "Forget everything I remember?" : some.Count == 1 ? "Forget this?" : $"Forget these {some.Count} things?", what)) { Say(Status.Idle, "Nothing was forgotten", 2.5); return; }
        if (some is null) ForgetAll(); else Forget(some.Select(n => n.Id));
        Reply(done + ".");
    }

    /// A short answer from Freefall itself. A task that runs is left alone.
    void Reply(string full, string? brief = null)
    {
        if (Task is { Ended: null }) { Say(Status, Notice.Fit(brief ?? full), 3); return; }
        (Trouble, Task) = (null, null);
        Steps.Clear();
        ClearPlan();
        Question = null;
        Answer = full;
        Say(Status.Done, Notice.Fit(brief ?? full), 3.5);
        if (full.Contains('\n') || Notice.Fit(full) != full) AnswerWanted?.Invoke();
        if (S.SpeakReplies) SayAloud(full);
    }

    /// From the history, which is there with the memory off, too.
    string Did(string when, bool ta)
    {
        var today = DateTime.Now.Date;
        var (from, to) = when switch { "yesterday" => (today.AddDays(-1), today), "week" => (today.AddDays(-6), today.AddDays(1)), "today" => (today, today.AddDays(1)), _ => (DateTime.MinValue, today.AddDays(1)) };
        var l = History.Tasks.Where(t => t.Started.ToLocalTime() is var a && a >= from && a < to).ToList();
        if (l.Count == 0) return ta ? "எதுவும் இல்லை." : "Nothing.";
        return string.Join("\n", l.Take(12).Select(t => $"{(t.Landed ? "✓" : "✕")}  {t.Started.ToLocalTime().ToString(t.Started.ToLocalTime().Date == today ? "HH:mm" : "ddd HH:mm")}  {t.Title}")) + (l.Count > 12 ? $"\n… {(ta ? "மேலும்" : "and")} {l.Count - 12}{(ta ? "" : " more")}" : "");
    }

    /// "Continue": true when it can only mean the task, false when it could also mean the music. Null: something else.
    static bool? GoesOn(string said)
    {
        if (Tamil.Is(said)) return Tamil.Continues(said) ? true : null;
        var s = System.Text.RegularExpressions.Regex.Replace(said.ToLowerInvariant().Trim(' ', '.', '!'), @"\s+|^(?:please|freefall|ok|okay)[\s,]+", " ").Trim();
        if (s is "continue" or "resume" or "go on" or "carry on" or "keep going") return false;
        return System.Text.RegularExpressions.Regex.IsMatch(s, @"^(?:(?:continue|resume|carry on|go on|keep going)(?: with)?(?: (?:the|that|my|your|this))?(?: (?:last|old|unfinished))? (?:task|work|job|plan)|(?:continue|go on|carry on) where (?:you|we) (?:stopped|left off)|finish (?:the|that|your|my)(?: last| unfinished)? (?:task|job|work))$") ? true : null;
    }

    /// Asks the user something of Freefall's own.
    async System.Threading.Tasks.Task<bool> AskHere(string ask, string why)
    {
        var id = $"{DirectId}{++_direct}-{Environment.TickCount64}";
        var answer = _directAnswer = new(System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously);
        _asked = null;
        Say(Status.Waiting, null);
        Confirming = new(id, ask, why, Math.Clamp(Math.Max(S.Countdown, 15), 1, 60), DateTime.UtcNow);
        while (!answer.Task.IsCompleted && Confirming?.Id == id) await System.Threading.Tasks.Task.Delay(25);
        return answer.Task.IsCompleted && answer.Task.Result;
    }
}
