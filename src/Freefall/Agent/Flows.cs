using Freefall.Core;
using Freefall.Native;

namespace Freefall.Agent;

/// Workflows: running them line by line, by name or at their time.
public sealed partial class AppState
{
    public Workflows Workflows { get; } = Workflows.Load();

    /// One run. A line that is a clear command is done at once; lines for the model that follow each other are one task
    /// for it, so that it knows what the line before found out.
    sealed class FlowRun(string name, TaskRecord task, List<string> rest, List<string> notes)
    {
        public string Name => name;
        public TaskRecord Task => task;
        /// Still to do. A line that failed stays the first one.
        public List<string> Rest => rest;
        public List<string> Notes => notes;
        public List<string> Did { get; } = [];
        /// The model is at it: its task in the brain, and what tells that it ended.
        public bool AtModel;
        public string? Id;
        public System.Threading.Tasks.TaskCompletionSource<(bool Ok, string? Why)> Part = new();
    }
    FlowRun? _run;

    public void Run(Workflow w, string by = "you")
    {
        Log.Write($"workflow: {w.Steps.Count} steps, started by {by}");
        RunSteps(w.Name, [.. w.Steps], []);
    }

    /// The line as commands, when Windows can do it alone.
    List<Quick>? Here(string line, Around at) => S.FastCommands && Quick.Parse(line, at) is { Count: > 0 } all && all[0].What is not (Do.Yes or Do.No or Do.Stop)
        && (all.All(q => q.System) || !S.PrivateMode && Mode != Mode.Guide && _session is { Open: true }) ? all : null;
    /// For the workflow page: does this line need the model?
    public bool NeedsModel(string line) => Quick.Parse(line, new(true, true, false, n => Opener.Known(n), n => n)) is not { Count: > 0 };

    async void RunSteps(string name, List<string> rest, List<string> notes, Unfinished? again = null, string? answer = null)
    {
        if (Task is { Ended: null }) { Confirming = null; _session?.Stop("user-input"); _replacedAt = Environment.TickCount64; Finish(false, Replaced); }
        // Right after the start the brain may still be on its way.
        for (var i = 0; i < 100 && Link == Link.Connecting; i++) { if (i == 0) Say(Status.Thinking, "Starting the brain"); await System.Threading.Tasks.Task.Delay(200); if (Task is { Ended: null }) return; }
        (Answer, Trouble, Caption) = (null, null, "");
        Steps.Clear();
        ClearPlan();
        Question = null;
        var t = new TaskRecord { Id = $"flow-{++_direct}", Title = name, ModeName = Mode.Title(), Asked = string.Join('\n', rest) };
        var r = _run = new(name, t, rest, notes);
        (Task, _fromUser) = (t, true);
        Say(Status.Working, null);
        string? wrong = null;
        while (wrong is null && (again is not null || rest.Count > 0))
        {
            if (!ReferenceEquals(_run, r)) return; // stopped or replaced
            var alone = false;
            if (again is null && Here(rest[0], Quick_Around()) is { } all)
            {
                ShowPlan([.. r.Did.Select(x => (x, "done")), (rest[0], "active"), .. rest.Skip(1).Select(x => (x, "waiting"))]);
                foreach (var q in all)
                {
                    var step = new StepView { Text = q.Said, State = "active", Record = new() { Text = q.Said, CmdId = t.Id } };
                    Steps.Add(step);
                    var (how, said) = await One(q, t, step, false, false, false);
                    if (how == Went.Gone || !ReferenceEquals(_run, r)) return;
                    if (how == Went.Model) { Steps.Remove(step); alone = true; break; }
                    if (how == Went.Failed) { wrong = said; break; }
                    notes.Add($"{q.Said}: {said}");
                    if (q.What is Do.Battery or Do.Time or Do.Date or Do.Network) ShowResult(said);
                }
                if (!alone) { if (wrong is null) { r.Did.Add(rest[0]); rest.RemoveAt(0); } continue; }
            }
            var part = again;
            if (part is null)
            {
                var lines = new List<string> { rest[0] };
                var lenient = new Around(true, true, false, Opener.Known, SystemControl.RunningApp);
                while (!alone && lines.Count < rest.Count && Here(rest[lines.Count], lenient) is null) lines.Add(rest[lines.Count]);
                rest.RemoveRange(0, lines.Count);
                part = new() { Goal = lines.Count == 1 ? lines[0] : $"{name}: {string.Join("; ", lines)}", Fresh = true, Steps = [.. lines.Select(l => new PlanStep { Text = l })], Notes = [.. notes.TakeLast(20)] };
            }
            wrong = await AskModel(r, part, answer);
            if (!ReferenceEquals(_run, r)) return;
            if (wrong is null) r.Did.AddRange(part.Steps.Select(x => x.Text));
            (again, answer) = (null, null);
        }
        if (!ReferenceEquals(_run, r)) return;
        if (wrong is not null && Question is null) Trouble = wrong;
        ShowPlan([.. r.Did.Select(x => (x, "done")), .. rest.Select((x, i) => (x, i == 0 && wrong is not null && !r.AtModel ? "failed" : "waiting"))]);
        Finish(wrong is null, wrong);
    }

    /// Null when the model did it, else why not.
    async System.Threading.Tasks.Task<string?> AskModel(FlowRun r, Unfinished part, string? answer)
    {
        if (!S.Covers(Recipients)) { NeedsConsent = true; FlyoutWanted?.Invoke(); return Back("Freefall may not send anything to the model yet. Agree in the panel first."); }
        if (Providers.Named(S.Provider).KeyName is { } key && !KeyVault.Has(key) && S.AutoStartBrain) return Back($"{S.Provider} needs a key before it can work. Add it in Settings > Models.");
        if (_session is not { Open: true } s) return Back("The brain is not connected.");
        if (S.PrivateMode && S.PrivateApp.Length == 0) return Back("Pick an app in Settings > Privacy first.");
        (r.AtModel, r.Id, r.Part) = (true, null, new(System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously));
        ShowPlan([.. r.Did.Select(x => (x, "done")), .. part.Steps.Select((x, i) => (x.Text, x.State == "done" ? "done" : i == part.Steps.FindIndex(y => y.State != "done") ? "active" : "waiting")), .. r.Rest.Select(x => (x, "waiting"))]);
        Say(Status.Thinking, null);
        s.Remember(S.MemoryOn ? Memory.Context(part.Goal, MemoryRoom) : "");
        if (Missions) s.Resume(part, answer); else s.Ask(answer is null ? part.Goal : $"{part.Goal}\nYou asked: {part.Summary}\nMy answer: {answer}");
        var (ok, why) = await r.Part.Task;
        r.Id = null;
        if (Question is not null) return "It has a question for you";
        r.AtModel = false;
        return ok ? null : why ?? "That did not work";

        string Back(string because) { r.Rest.InsertRange(0, part.Steps.Where(x => x.State != "done").Select(x => x.Text)); return because; }
    }
    void PartEnded(bool ok, string? why) => _run?.Part.TrySetResult((ok, why));

    /// The task is over, so the workflow is, too.
    void EndRun(TaskRecord t, bool landed, string? problem)
    {
        if (_run is not { } r || !ReferenceEquals(r.Task, t)) return;
        _run = null;
        r.Part.TrySetResult((landed, problem));
        if (landed) Unfinished.Drop(new() { Workflow = r.Name });
        Log.Write($"workflow: {(landed ? "done" : $"ended, {r.Rest.Count} steps left")}");
        if (Workflows.Named(r.Name) is not { } w) return;
        (w.Ran, w.Worked, w.Last) = (DateTime.UtcNow, landed, landed ? null : problem);
        Workflows.Save();
        FlowsChanged?.Invoke();
    }
    public event Action? FlowsChanged;

    /// After a change by the user: the recogniser learns the new names.
    public void SaveFlows() { Workflows.Save(); _ = Speech.Relearn(); FlowsChanged?.Invoke(); Changed(nameof(Workflows)); }

    bool Wanted(WorkflowTalk w, bool ta)
    {
        switch (w.What)
        {
            case WorkflowTalk.Wish.Show: SettingsWanted?.Invoke("Workflows"); return true;
            case WorkflowTalk.Wish.Run when Workflows.Named(w.Name) is { } f:
                // "Start Chrome" means the app, whatever a workflow is called.
                if (!w.Sure && Opener.Known(w.Name) is not null) return false;
                Run(f);
                return true;
            case WorkflowTalk.Wish.Timed when Workflows.Named(w.Name) is { } f:
                f.SetTime(w.Time, w.Days, DateTime.Now);
                SaveFlows();
                Reply($"“{f.Name}” will run {char.ToLowerInvariant(f.When()[0])}{f.When()[1..]}, while Freefall is on.");
                return true;
            case WorkflowTalk.Wish.Create:
                if (Workflows.Named(w.Name) is not null) { Reply($"There is already a workflow called “{w.Name}”. Change it in Settings > Workflows."); return true; }
                Workflows.All.Add(new() { Name = w.Name, Steps = w.Steps });
                SaveFlows();
                Reply(ta ? $"“{w.Name}” சேமித்துவிட்டேன். “{w.Name} ரன் பண்ணு” என்று சொல்லுங்கள்." : $"Saved. Say “run {w.Name}”.");
                return true;
            case WorkflowTalk.Wish.Save:
                if (StepsOf(History.Tasks.FirstOrDefault(t => !t.Live)) is not { Count: > 0 } steps) { Reply("There is nothing to save yet. Do it once, then say it again."); return true; }
                if (Workflows.Named(w.Name) is not null) { Reply($"There is already a workflow called “{w.Name}”. Pick another name."); return true; }
                Workflows.All.Add(new() { Name = w.Name, Steps = steps });
                SaveFlows();
                Reply((ta ? $"“{w.Name}” சேமித்துவிட்டேன்:" : $"Saved as “{w.Name}”:") + "\n" + string.Join("\n", steps.Select(x => "•  " + x)), ta ? "சேமித்துவிட்டேன்" : $"Saved. Say “run {w.Name}”");
                return true;
            default: return false;
        }
    }

    /// The lines that do a task again: the parts of its plan, or the request itself. Null when that is not known any more.
    public static List<string>? StepsOf(TaskRecord? t)
    {
        if (t is null || t.Live) return null;
        if (t.Id.StartsWith("flow-")) return t.Landed && t.Asked is { } lines ? [.. lines.Split('\n')] : t.Plan;
        if (t.Id.StartsWith(DirectId)) return t.Asked is { } a ? [.. System.Text.RegularExpressions.Regex.Split(a, @"\s*(?:,\s*(?:and\s+)?then\s+|\s+(?:and\s+)?then\s+)\s*").Where(x => x.Length > 0)] : null;
        return t.Plan is { Count: > 1 } p && t.Landed ? [.. p.Select(Quick.WithoutYes)] : [t.Title];
    }

    // By itself, at its time

    static readonly TimeSpan Late = TimeSpan.FromMinutes(10);
    (Workflow Flow, DateTime At)? _soon;
    long _lookAt;
    bool _locked;
    void WatchLock() => Microsoft.Win32.SystemEvents.SessionSwitch += (_, e) => On(() =>
    {
        if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionLock) _locked = true;
        if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionUnlock) _locked = false;
    });

    void Timed()
    {
        if (Environment.TickCount64 < _lookAt || !S.Onboarded) return;
        _lookAt = Environment.TickCount64 + 1000;
        var free = !_locked && !IsBusy && !Talking && !LiveOn && !LiveStarting && Confirming is null && Task is not { Ended: null };
        if (_soon is { } soon)
        {
            if (DateTime.UtcNow < soon.At || (!free && DateTime.UtcNow < soon.At + Late)) return;
            _soon = null;
            if (free) Run(soon.Flow, "its time");
            return;
        }
        var now = DateTime.Now;
        foreach (var w in Workflows.All.Where(w => w.Missed(now, Late)).ToList())
        {
            (w.Came, w.Last, w.Worked) = (now.Date, $"Missed at {w.Time}: {(_locked ? "the PC was locked" : "Freefall was off or busy")}", false);
            Log.Write("workflow: its time was missed");
            Workflows.Save();
            FlowsChanged?.Invoke();
        }
        if (!free || Workflows.All.FirstOrDefault(w => w.Due(now, Late)) is not { } due) return;
        due.Came = now.Date;
        Workflows.Save();
        _soon = (due, DateTime.UtcNow.AddSeconds(10));
        Log.Write("workflow: its time has come, starting in 10 s");
        Say(Status.Idle, $"“{(due.Name.Length > 12 ? due.Name[..11] + "…" : due.Name)}” in 10 s. Esc Esc stops it", 10);
    }
}
