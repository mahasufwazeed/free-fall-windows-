using System.IO;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.Agent;

/// "Watch me", and then "do that for every row in Contacts": what the user has shown once is done again, for each row of a table.
/// All of it stays on this PC: no model sees what was shown, and none sees the table.
public sealed partial class AppState
{
    /// The last thing that was shown. It is forgotten when Raptra ends, unless it was given a name.
    public Lesson? Lesson { get; private set; }
    public bool Learning => _pupil is not null;
    public int LessonSteps => _pupil?.Steps ?? Lesson?.Lines.Count ?? 0;
    Pupil? _pupil;
    long _learnShown;
    int _learnCount;
    /// Nobody shows anything for so long: it was forgotten.
    const long LearnRests = 5 * 60_000;

    /// The rows that are being done, or that are left when it had to stop.
    public sealed class RowWork(string name, string table, Lesson.Fit fit, IReadOnlyList<IReadOnlyList<string>> rows, List<int> todo)
    {
        public string Name => name;
        public string Table => table;
        public Lesson.Fit Fit => fit;
        public IReadOnlyList<IReadOnlyList<string>> Rows => rows;
        /// By their place in the table. The one that is being done, or that did not work, is the first.
        public List<int> Todo => todo;
        public int All { get; } = todo.Count;
        public int Done => All - todo.Count;
        public bool Going { get; set; }
        /// What was said to begin it.
        public required Quick Order { get; init; }
        public bool Halted { get; set; }
        /// Why it stopped, and at which step.
        public string? Trouble { get; set; }
        /// As the table shows it: the head is line 1.
        public int Line => todo.Count > 0 ? todo[0] + 2 : 0;
        public string Said => Going ? $"Row {Done + 1} of {All}" : Trouble is null ? $"Done for {Rows_(All)}" : Halted ? $"{Done} of {Rows_(All)} done, then it was stopped" : $"{Done} of {Rows_(All)} done. Row {Line} of the table did not work: {Trouble}";
        static string Rows_(int n) => n == 1 ? "1 row" : $"{n} rows";
    }
    public RowWork? RowsWork { get; private set; }

    sealed class Sight(AppState app, Uia uia) : ISight
    {
        public UiNode? At(double x, double y) => uia.At(x, y);
        public UiNode? Parent(UiNode n) => uia.Parent(n);
        public UiNode? Focused() => uia.Focused();
        public string? Value(UiNode n) => n.Password ? null : Uia.ValueOf(n);
        public List<UiNode> Scene() => app._session is { Open: true } s ? s.Scene() : [];
        readonly Dictionary<uint, string> _apps = [];
        public string App(UiNode n)
        {
            if (_apps.TryGetValue(n.Pid, out var known)) return known;
            // One that is not in the Start menu can still be brought to the front, by what stands at the end of its title.
            var title = WindowList.All().FirstOrDefault(w => w.OnScreen && w.Pid == n.Pid && w.Title.Length > 0)?.Title ?? "";
            foreach (var name in (string[])[Processes.Name(n.Pid), Processes.Exe(n.Pid), title.Split(" - ")[^1].Trim()])
                if (name.Length > 1 && Opener.Known(name) is { } app && !app.Contains("://")) return _apps[n.Pid] = app;
            return _apps[n.Pid] = "";
        }
        public bool Aside(UiNode n)
        {
            if (n.Pid == Processes.Self || n.Pid == 0) return true;
            var h = Win32.WindowFromPoint(new() { X = (int)(n.Rect.X + n.Rect.W / 2), Y = (int)(n.Rect.Y + n.Rect.H / 2) });
            if (h == 0) return false;
            h = Win32.GetAncestor(h, 2);
            // The taskbar has no say in an app. The files on the desktop do.
            return WindowList.All().FirstOrDefault(w => w.Hwnd == h) is { } w && WindowList.IsShell(w.Class) && w.Class is not ("Progman" or "WorkerW") || Processes.Exe(n.Pid) is "StartMenuExperienceHost" or "SearchHost" or "ShellExperienceHost";
        }
    }

    /// Everything about showing: "watch me", "that's it", "forget it", "call it Invoices".
    string Taught(Quick q)
    {
        switch (q.What)
        {
            case Do.Learn:
                if (S.PrivateMode) throw new LineException("open_failed: in Private mode Raptra looks at one app only, so it cannot watch you");
                if (_locks.Display || _locks.Input) throw new LineException("open_failed: the PC is locked");
                if (Hooks is null) throw new LineException("open_failed: Raptra may not notice the mouse and keyboard on this PC");
                if (_session is not { Open: true }) throw new LineException("open_failed: Raptra is not ready yet");
                if (RowsWork is { Going: true }) throw new LineException("open_failed: Raptra is still doing the rows of a table");
                _pupil?.Dispose();
                HideNumbers();
                var p = _pupil = new(new Sight(this, new Uia()), Calls);
                (_learnShown, _learnCount) = (0, -1);
                p.Changed += () => On(() => { if (ReferenceEquals(_pupil, p)) Changed(nameof(Lesson)); });
                Changed(nameof(Lesson));
                Log.Write("watching the user: started");
                return "I am watching. Do it once, then say “done”";
            case Do.Learned:
                if (_pupil is null) throw new LineException("open_failed: nothing was being watched. Say “watch me” first");
                var learned = EndLesson("you") ?? throw new LineException("open_failed: I saw nothing that I could do again. Say “watch me”, then click and type as usual");
                // Before it is done a hundred times, somebody should have seen it.
                DeckWanted?.Invoke();
                return learned;
            case Do.Unlearn:
                ForgetLesson();
                return "Forgotten";
            default:
                if (Lesson is not { } l) throw new LineException("open_failed: there is nothing to keep. Say “watch me” first");
                var name = q.Text.Trim();
                if (name.Length is 0 or > Workflow.MaxName) throw new LineException($"open_failed: a name can have up to {Workflow.MaxName} letters");
                if (Workflows.Named(name) is not null) throw new LineException($"open_failed: there is already a workflow called “{name}”. Pick another name");
                Workflows.All.Add(new() { Name = name, Steps = [.. l.Lines] });
                SaveFlows();
                return $"Kept. Say “run {name}”, or “run {name} for every row in …”";
        }
    }

    /// Taken down on the thread that hears of it, looked at on another.
    static void Show(Pupil p, UserEventKind kind, uint vk)
    {
        var key = kind is UserEventKind.MouseDown or UserEventKind.MouseUp ? "" : Hooks.KeyName(vk);
        if (key is null) return; // Shift, Ctrl and the like: they show with the key they are held for
        bool Down(params ushort[] vks) => vks.Any(v => Win32.GetAsyncKeyState(v) < 0);
        bool ctrl = Down(0xA2, 0xA3), alt = Down(0xA4, 0xA5), shift = Down(0xA0, 0xA1), win = Down(0x5B, 0x5C);
        // Alt Gr on a PC and Option on a Mac write letters.
        if (Host.Mac ? alt && !ctrl && !win : Down(0xA5)) (ctrl, alt) = (false, false);
        // On a Mac “ctrl” in a line means Command, as it does everywhere in Raptra.
        var mods = string.Join('+', new[] { win ? Host.Mac ? "cmd" : "win" : "", ctrl ? Host.Mac ? "ctl" : "ctrl" : "", alt ? "alt" : "", shift ? "shift" : "" }.Where(m => m.Length > 0));
        Win32.GetCursorPos(out var at);
        p.Put(new(kind, key, at.X, at.Y, kind is UserEventKind.MouseDown or UserEventKind.MouseUp ? (int)vk : 0, mods, Environment.TickCount64));
    }

    /// The keys that call Raptra are no part of what is shown.
    bool Calls(string chord)
    {
        static string Same(string k) => string.Join('+', k.ToLowerInvariant().Replace(" ", "").Replace("control", "ctrl").Replace("ctl", "ctrl").Replace("windows", "win").Replace("command", "cmd").Replace("option", "alt").Split('+').Order());
        var k = Same(chord);
        return ((string?[])[S.TalkKeys, S.OpenKeys, S.StopKeys]).Any(x => x is { Length: > 0 } && Same(x) == k);
    }

    /// Null: there was nothing in it.
    string? EndLesson(string by)
    {
        if (_pupil is not { } p) return null;
        _pupil = null;
        var l = p.End();
        Log.Write($"watching the user: ended by {by}, {l.Lines.Count} steps, {l.Left.Count} left out");
        if (l.Lines.Count == 0 || l.Lines.All(x => x.StartsWith("open “"))) { Changed(nameof(Lesson)); return null; }
        (Lesson, RowsWork) = (l, null);
        Changed(nameof(Lesson), nameof(RowsWork));
        return $"Learned: {l.Lines.Count} {(l.Lines.Count == 1 ? "step" : "steps")}. Say “do it again”, or “do that for every row in …”";
    }
    public void ForgetLesson()
    {
        _pupil?.Dispose();
        _pupil = null;
        if (RowsWork is { Going: true }) return;
        (Lesson, RowsWork) = (null, null);
        Changed(nameof(Lesson), nameof(RowsWork));
    }
    /// The rows are done or given up. What was shown stays.
    public void PutRowsAway() { if (RowsWork is not { Going: true }) { RowsWork = null; Changed(nameof(RowsWork)); } }
    public void LessonDone() { if (EndLesson("a click") is { } said) Say(Status.Done, Fit(said), 4); else Say(Status.Idle, "I saw nothing that I could do again", 4); }
    public void LessonAgain() => _ = Repeat(new(Do.Again), false);

    void LookAtLesson()
    {
        if (_pupil is not { } p) return;
        var now = Environment.TickCount64;
        if (S.PrivateMode || _locked || _locks.Display || p.Full || now - p.LastInput > LearnRests)
        {
            var said = EndLesson(p.Full ? "the most steps" : "time");
            if (!_locked) Say(said is null ? Status.Idle : Status.Done, said is null ? "I stopped watching" : Fit(said), 4);
            return;
        }
        // What is said here goes away by itself. That somebody is watching has to stay to be seen.
        if (Status != Status.Idle && !(Status == Status.Done && _until is null)) return;
        var n = p.Steps;
        if (n == _learnCount && Pill is not null && now - _learnShown < 4000) return;
        (_learnCount, _learnShown) = (n, now);
        Pill = T($"Watching: {n} {(n == 1 ? "step" : "steps")}. Say “done”");
    }

    // Again

    /// The lines that are meant: a workflow of that name, or what was shown last.
    (string Name, List<string> Lines)? Meant(Quick q) =>
        q.Value.Length > 0 ? Workflows.Named(q.Value) is { } w ? (w.Name, [.. w.Steps]) : null : Lesson is { } l ? ("What you showed me", [.. l.Lines]) : null;

    async System.Threading.Tasks.Task Repeat(Quick q, bool spoken)
    {
        if (Meant(q) is not { } m) { Reply("There is nothing to do again. Say “watch me”, do it once, and say “done”."); return; }
        if (q.N == 0) { Log.Write($"shown: again, {m.Lines.Count} steps"); RunSteps(m.Name, m.Lines, []); return; }
        try
        {
            var name = q.Text;
            var window = _session?.Worked() ?? 0;
            var (file, all) = await System.Threading.Tasks.Task.Run(() =>
            {
                var from = name == "this" ? FileDesk.Selected(window).Where(Sheets.Reads).ToList() : Lesson.Tables(name, Carried.Places());
                return (from.FirstOrDefault(), from);
            });
            if (file is null) { Reply(name == "this" ? "Which table? Say it with its name, such as “do that for every row in Contacts”." : $"I found no table called “{name}” in your folders. It has to be an Excel or a CSV file."); return; }
            // Two of the same name: a wrong guess would be done a hundred times.
            if (all.Count > 1 && !Path.IsPathFullyQualified(name)) { Reply($"There are {all.Count} tables like that: {string.Join(", ", all.Take(4).Select(f => $"“{Path.GetFileName(f)}” in {Path.GetFileName(Path.GetDirectoryName(f))}"))}. Select the right one in the file manager and say “do it for every row”."); return; }
            var table = await System.Threading.Tasks.Task.Run(() => Sheets.Read(file));
            var title = Path.GetFileNameWithoutExtension(file);
            if (Lesson.Match(m.Lines, table) is not { } fit) { Reply($"Nothing of what you showed me is in “{title}”. Show it with one of its rows, and I know which value belongs where."); return; }
            var rest = Enumerable.Range(0, table.Rows.Count).Where(i => i != fit.Row).ToList();
            var todo = rest.Where(i => !fit.Lacks(table.Rows[i])).ToList();
            if (todo.Count == 0) { Reply($"There is no other row in “{title}”."); return; }
            await DoRows(new(m.Name, title, fit, table.Rows, todo) { Order = q }, rest.Count - todo.Count, q.Now, spoken);
        }
        catch (InvalidDataException e) { Reply(e.Message + "."); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Reply("The table could not be opened. Is it open in another program?"); Log.Write($"shown: the table could not be read, {e.GetType().Name}"); }
    }

    /// Goes on with the row that did not work, or with the one after it.
    public void GoOnWithRows(bool without)
    {
        if (RowsWork is not { Going: false, Trouble: not null } w) return;
        if (without) w.Todo.RemoveAt(0);
        if (w.Todo.Count == 0) { w.Trouble = null; Changed(nameof(RowsWork)); return; }
        _ = DoRows(w, 0, true, false);
    }

    async System.Threading.Tasks.Task DoRows(RowWork w, int left, bool sure, bool spoken)
    {
        if (_session is not { Open: true } || S.PrivateMode || Mode == Mode.Guide) { Reply(Mode == Mode.Guide ? "In Guide mode Raptra shows and does not click. Choose another mode first." : "Raptra is not ready for that yet."); return; }
        if (Running) Replace();
        var q = w.Order with { N = w.Todo.Count, Near = w.Table };
        (Answer, Trouble, Caption) = (null, null, "");
        Steps.Clear();
        ClearPlan();
        Question = null;
        var t = new TaskRecord { Id = $"rows-{++_direct}", Title = $"{w.Name}: {w.Todo.Count} rows of “{w.Table}”", ModeName = Mode.Title() };
        // Stop, Esc Esc and the user's own hands end a run of this kind.
        var r = _run = new(w.Name, t, [], []);
        (Task, _fromUser) = (t, true);
        Say(Status.Working, null);
        if (!sure)
        {
            var step = new StepView { Text = T(q.Said), State = "waiting", Record = new() { Text = q.Said, CmdId = t.Id } };
            Steps.Add(step);
            var more = w.Fit.Shown.Where(l => !l.StartsWith("open “")).ToList();
            var why = $"For each: {string.Join(", ", more.Take(8))}{(more.Count > 8 ? $", and {more.Count - 8} more" : "")}.{(left > 0 ? $" {left} {(left == 1 ? "row is" : "rows are")} left out: something is missing in them." : "")}";
            var yes = await AskDirect(q, step, why);
            if (!ReferenceEquals(_run, r)) return;
            if (!yes) { Finish(false, "You did not allow it"); return; }
            Steps.Clear();
        }
        (RowsWork, w.Going, w.Halted, w.Trouble) = (w, true, false, null);
        Changed(nameof(RowsWork));
        Log.Write($"shown: {w.Todo.Count} rows, {w.Fit.Lines.Count} steps each");
        KeepAwake();
        var first = true;
        string? wrong = null;
        while (w.Todo.Count > 0 && wrong is null)
        {
            var lines = w.Fit.For(w.Rows[w.Todo[0]]);
            Steps.Clear();
            Changed(nameof(RowsWork));
            Say(Status.Working, w.Said);
            for (var i = 0; i < lines.Count && wrong is null; i++)
            {
                if (Quick.Parse(lines[i], Quick_Around()) is not { Count: > 0 } all) { wrong = $"“{w.Fit.Shown[i]}” is not something Raptra can do by itself"; break; }
                // The yes was for the steps as they were shown. What the table puts into the name of a button was not.
                var asked = !Risk.Press(all[0].Text) || w.Fit.Shown[i] == lines[i];
                foreach (var one in all)
                {
                    var step = new StepView { Text = one.Said, State = "active", Record = new() { Text = one.Said, CmdId = t.Id } };
                    Steps.Add(step);
                    var (how, said) = await One(one with { Now = asked }, t, step, false, first, spoken);
                    first = false;
                    if (how == Went.Gone || !ReferenceEquals(_run, r)) { w.Halted = true; Ended("it was stopped"); return; }
                    if (how == Went.Done) continue;
                    wrong = $"{(how == Went.Model ? "it is not there" : said)} ({one.Said})";
                    break;
                }
            }
            if (wrong is null) w.Todo.RemoveAt(0);
        }
        Ended(wrong);
        if (!ReferenceEquals(_run, r)) return;
        Steps.Clear();
        if (wrong is null) Answer = T(w.Said + "."); else Trouble = T(w.Said);
        Finish(wrong is null, wrong is null ? null : w.Said);
        if (wrong is null) Say(Status.Done, Fit(w.Said), 4);
        // Who had to wait for it has gone to do something else.
        if ((DateTime.UtcNow - t.Started).TotalSeconds > 60) Alarms.Add(new() { Kind = "pack", Text = w.Said, At = DateTime.Now });

        void Ended(string? why)
        {
            (w.Going, w.Trouble) = (false, why);
            Log.Write($"shown: {(why is null ? "done" : "ended early")}, {w.Done} of {w.All} rows");
            KeepAwake();
            Changed(nameof(RowsWork));
        }
    }
}
