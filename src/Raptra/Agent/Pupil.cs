using System.Collections.Concurrent;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.Agent;

/// What the pupil can see. A test has a screen of its own.
public interface ISight
{
    UiNode? At(double x, double y);
    UiNode? Parent(UiNode n);
    UiNode? Focused();
    /// What is in a field. Null: a password, or it does not say.
    string? Value(UiNode n);
    /// Everything with a name in the window in front, and everything that can be pressed.
    List<UiNode> Scene();
    /// What “open” would have to say for the app of this control. Empty: nothing opens it.
    string App(UiNode n);
    /// Raptra's own windows, the taskbar and the Start menu.
    bool Aside(UiNode n);
}

/// Watches the user do something once, and writes it down as lines. It looks at what is under the pointer and what is in a field
/// when it is left; the keys that were pressed are never kept, but for shortcuts and Enter.
public sealed class Pupil : IDisposable
{
    public readonly record struct Seen(UserEventKind Kind, string Key, double X, double Y, int Button, string Mods, long At);

    sealed class Did { public string Line = ""; public UiNode? Node, On; public string How = ""; public bool Sure = true; public bool Press; }
    sealed class Into { public required UiNode Node; public string Name = "", Was = "", Now = ""; public Lesson.Spot? Spot; public bool Typed, Wrote; }

    readonly ISight _see;
    readonly Func<string, bool> _mine;
    readonly BlockingCollection<Seen> _events = new();
    readonly List<Did> _did = [];
    readonly Lesson _lesson = new();
    readonly Thread? _thread;
    volatile List<UiNode>? _scene;
    System.Threading.Tasks.Task? _looking;
    bool _stale = true;
    long _input, _looked, _took = 100;
    Into? _into;
    Did? _last;
    (double X, double Y, long At, bool Field) _down;
    string _app = "";
    bool _menu;
    volatile bool _over;

    /// The number of steps changed.
    public event Action? Changed;
    public int Steps { get { lock (_did) return _did.Count; } }
    public bool Full => Steps >= Lesson.Most;
    public long LastInput => Interlocked.Read(ref _input);

    /// `mine`: the keys that call Raptra. `runs`: false in a test, which hands the events over itself.
    public Pupil(ISight see, Func<string, bool> mine, bool runs = true)
    {
        (_see, _mine, _input) = (see, mine, Environment.TickCount64);
        if (!runs) return;
        _thread = new(Run) { IsBackground = true, Name = "raptra-pupil", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    /// From the watcher's thread: only taken down, looked at elsewhere.
    public void Put(Seen e)
    {
        if (_over || _events.IsAddingCompleted) return;
        try { _events.TryAdd(e); } catch (InvalidOperationException) { }
    }

    void Run()
    {
        while (!_events.IsCompleted)
        {
            try
            {
                if (_events.TryTake(out var e, 90)) Take(e);
                else if (!_over) Rest();
            }
            catch (InvalidOperationException) when (_events.IsCompleted) { }
            catch (Exception x) when (x is UiaException or System.Runtime.InteropServices.COMException or InvalidCastException or LineException) { Log.Write($"watching: {x.GetType().Name}"); }
        }
    }

    // Between the events: a fresh look at the window, so that the next click can be told from what was there before it

    void Rest()
    {
        var now = Environment.TickCount64;
        if (_looking is { IsCompleted: false } || now - LastInput < 280 || !(_stale || now - _looked > Math.Max(1500, _took * 8))) return;
        _stale = false;
        _looking = System.Threading.Tasks.Task.Run(() =>
        {
            var from = Environment.TickCount64;
            try { Look(_see.Scene()); }
            catch (Exception x) when (x is UiaException or System.Runtime.InteropServices.COMException or InvalidCastException) { }
            (_looked, _took) = (Environment.TickCount64, Environment.TickCount64 - from);
        });
    }
    /// A new look at the window. What was not clear about the last click may be now.
    public void Look(List<UiNode> scene)
    {
        _scene = scene;
        lock (_did) foreach (var d in _did.Where(d => !d.Sure && d.Node is not null)) if (Spots.Of(d.Node!, scene) is { } s) (d.Line, d.Sure) = (Lesson.Click(s, d.How), true);
        if (_into is { Spot: null } f) f.Spot = Spots.Of(f.Node, scene);
    }

    // One thing the user did

    public void Take(Seen e)
    {
        if (e.Kind is UserEventKind.MouseMove) return;
        Interlocked.Exchange(ref _input, Environment.TickCount64);
        switch (e.Kind)
        {
            case UserEventKind.MouseDown: Down(e); break;
            case UserEventKind.MouseUp: Up(e); break;
            case UserEventKind.KeyDown or UserEventKind.Escape: Key(e); break;
            case UserEventKind.KeyUp: if (_events.Count == 0) { Sample(); Focus(); } break;
        }
        _stale = true;
    }

    void Down(Seen e)
    {
        // First what is there: the press itself comes with the button going up, and then it may be gone.
        var hit = _see.At(e.X, e.Y);
        Sample();
        _down = (e.X, e.Y, e.At, hit is not null && Spots.Takes(hit));
        if (hit is null || _see.Aside(hit)) { Leave(); _last = null; return; }
        var on = Climb(hit);
        if (_into is { } f && (on is null || !Spots.Same(on, f.Node))) Leave();
        if (hit.Password || on is { Password: true }) { Note("A password. You type it yourself"); _last = null; return; }
        if (e.Mods.Length > 0 && e.Mods != "shift") { Note("A click with a key held down"); _last = null; return; }
        if (e.Button > 1) { _last = null; return; }
        if (on is null)
        {
            if (hit.Role is "image" or "group" && hit.Name.Length == 0) Note("A click on something that has no name");
            _last = null;
            return;
        }
        if (Spots.Takes(on) && on.Role != "combobox") { _menu = e.Button == 1; _last = null; App(on); return; } // what is written there tells it
        if (_menu && on.Role == "menuitem") { _menu = false; _last = null; return; } // Paste, from the menu of a field: the field tells that as well
        _menu = false;
        // The second of two quick clicks on the same thing. On a button it is one more press.
        if (_last is { On: { } was, How: "" } l && e.Button == 0 && e.At - _lastAt < 520 && was.Role is not ("button" or "checkbox" or "radio" or "tab" or "menuitem") && Spots.Same(was, on))
        {
            lock (_did) (l.How, l.Line) = ("double", Lesson.Read(l.Line, _ => null) is { } q ? Lesson.Click(new(q.Text, q.Near), "double") : l.Line);
            _last = null;
            return;
        }
        App(on);
        Press(on, hit, e.Button == 1 ? "right" : "");
        _lastAt = e.At;
    }
    long _lastAt;

    void Press(UiNode on, UiNode hit, string how)
    {
        // In a long row the words under the pointer say best what is meant.
        var by = on.Role is "row" or "cell" or "group" && hit.Role is "text" or "cell" && hit.Name.Trim().Length is > 1 and <= 60 && !Spots.Same(on, hit) ? hit : on;
        var spot = _scene is { } s ? Spots.Of(by, s) ?? (ReferenceEquals(by, on) ? null : Spots.Of(on, s)) : null;
        var name = Spots.Short(by.Name);
        var d = new Did { Node = by, On = on, How = how, Sure = spot is not null, Press = true, Line = Lesson.Click(spot ?? new(name), how) };
        Add(d);
        _last = d;
    }

    void Up(Seen e)
    {
        var dragged = Math.Abs(e.X - _down.X) > 14 || Math.Abs(e.Y - _down.Y) > 14;
        if (dragged && _last is { } l && !_down.Field) { lock (_did) _did.Remove(l); _last = null; Note("Dragging something"); Changed?.Invoke(); }
        if (_events.Count == 0) Focus();
    }

    static readonly HashSet<string> Clipboard = ["a", "c", "v", "x", "z", "y"], Moving = ["left", "right", "up", "down", "home", "end", "pageup", "pagedown"];
    void Key(Seen e)
    {
        var k = e.Key;
        if (k.Length == 0 && _into is null) { Focus(); }
        var chord = e.Mods.Length > 0 && e.Mods != "shift";
        var full = e.Mods.Length > 0 ? $"{e.Mods}+{k}" : k;
        if (k.Length > 0 && _mine(full)) return;
        Focus();
        var at = _here;
        if (at is null || _see.Aside(at)) return;
        if (at.Password) { Note("A password. You type it yourself"); return; }
        var field = Spots.Takes(at);
        if (chord)
        {
            if (k.Length == 0 || k is "tab" || e.Mods.Contains("win")) return;
            if (field && (Clipboard.Contains(k) || Moving.Contains(k) || k is "backspace" or "delete")) { if (_into is { } i) (i.Typed, i.Wrote) = (true, i.Wrote || k == "v"); return; }
            if (!field && k is "c" or "x") return;
            Leave();
            App(at);
            Add(new() { Line = Lesson.Keys(full) });
            return;
        }
        switch (k)
        {
            case "enter": Enter(at, field); break;
            case "space" when !field: if (Spots.Presses(at)) { App(at); Press(at, at, ""); _last = null; } break;
            case "tab": break;
            case "escape": Leave(); Add(new() { Line = Lesson.Keys("escape") }); break;
            case "delete" or "backspace" when !field: Note("The Delete key. Raptra leaves deleting to you"); break;
            case var x when Moving.Contains(x) && !field: Note("The arrow keys"); break;
            case var x when x.Length is 2 or 3 && x[0] == 'f' && char.IsAsciiDigit(x[1]): Leave(); App(at); Add(new() { Line = Lesson.Keys(full) }); break;
            default:
                if (_into is { } f) (f.Typed, f.Wrote) = (true, f.Wrote || k.Length <= 1 || k == "space");
                else if (field) Note($"What you wrote into {(at.Name.Trim().Length > 0 ? $"“{Spots.Short(at.Name)}”" : "a field")}: it does not say what is in it");
                break;
        }
    }

    /// Enter sends, presses, or begins a new line. Which of them it was shows a moment later.
    void Enter(UiNode at, bool field)
    {
        if (!field) { if (Spots.Presses(at)) { App(at); Press(at, at, ""); _last = null; } else { App(at); Add(new() { Line = Lesson.Keys("enter") }); } return; }
        if (_into is { } f)
        {
            var before = f.Now;
            Wait();
            var now = _see.Value(f.Node);
            if (now is not null && Breaks(now) > Breaks(before)) { (f.Now, f.Typed) = (now, true); return; }
            // It was read before Enter took effect, or the app has emptied it since.
            if (now is { Length: > 0 } && now.StartsWith(before, StringComparison.Ordinal)) f.Now = now.TrimEnd('\r', '\n');
            Leave(true);
        }
        App(at);
        Add(new() { Line = Lesson.Keys("enter") });
    }
    static int Breaks(string s) => s.Replace("\r\n", "\n").Count(c => c is '\n' or '\r');
    /// A test does not wait.
    public Action Wait = () => Thread.Sleep(170);

    // Fields

    UiNode? _here;
    /// Has the keyboard gone somewhere else?
    void Focus()
    {
        var n = _here = _see.Focused();
        if (_into is { } f && n is not null && Is(n, f.Node)) return;
        Leave();
        if (n is null || n.Password || !Spots.Takes(n) || _see.Aside(n)) return;
        // Only what a person has to type themself: signing in, cards, signatures. Raptra would ask for it each time anyway.
        if (Risk.HandsOnly(n.Name)) { Note($"“{Spots.Short(n.Name)}”. You fill it in yourself"); return; }
        if (_see.Value(n) is not { } value) return;
        _into = new() { Node = n, Name = n.Name, Was = value, Now = value, Spot = _scene is { } s ? Spots.Of(n, s) : null };
    }
    /// A field that grows with its text, or moves, stays the same field.
    static bool Is(UiNode a, UiNode b) => ReferenceEquals(a, b) || a.Role == b.Role && a.Pid == b.Pid && a.Name == b.Name && a.Id == b.Id && (Spots.Same(a, b) || a.Rect.Intersect(b.Rect) is not null);
    void Sample() { if (_into is { } f && _see.Value(f.Node) is { } now) f.Now = now; }

    void Leave(bool sampled = false)
    {
        if (_into is not { } f) return;
        _into = null;
        if (!sampled && _see.Value(f.Node) is { } last && !(last.Length == 0 && f.Now.Length > 0 && !f.Typed)) f.Now = last;
        string was = Plain(f.Was), now = Plain(f.Now);
        // The same words written once more are meant as well: the next row has others. Copying them out is not.
        if (was == now && !(f.Wrote && now.Length > 0) || (f.Node.Role == "combobox" && !f.Typed)) return;
        var spot = f.Spot ?? (_scene is { } s ? Spots.Of(f.Node, s) : null) ?? (f.Name.Trim().Length > 0 ? new(Spots.Short(f.Name), "", true) : null);
        if (spot is null) { Note("What you wrote into a field that has no name"); return; }
        if (now.Length > Lesson.Longest && !(was.Length > 0 && now.StartsWith(was) && now.Length - was.Length <= Lesson.Longest)) { Note($"What you wrote into {spot}: it is too long"); return; }
        App(f.Node);
        // Written behind what was there, or in its place?
        var line = was.Length > 0 && now.Length > was.Length && now.StartsWith(was) ? Lesson.Add(spot, now[was.Length..]) : Lesson.Fill(spot, now);
        lock (_did)
        {
            // The click that opened a list which was then typed into, and the same field once more.
            if (_did.LastOrDefault() is { Press: true, Node: { } n } c && Is(n, f.Node)) _did.Remove(c);
            if (_did.LastOrDefault() is { } l && l.Line.StartsWith("fill ") && Lesson.Read(l.Line, _ => null) is { } q && q.Text == Lesson.Clean(spot.Name) && q.Near == Lesson.Clean(spot.Near)) { l.Line = Lesson.Fill(spot, now); Changed?.Invoke(); return; }
        }
        Add(new() { Line = line });
    }
    static string Plain(string s) => s.Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\n');

    // The lines

    UiNode? Climb(UiNode hit)
    {
        UiNode? n = hit, row = null;
        for (var up = 0; n is not null && up < 7; up++, n = _see.Parent(n))
        {
            if (n.Password) return n;
            if (Spots.Takes(n) && (n.Role != "document" || _see.Focused() is { } f && Is(f, n) && _see.Value(n) is not null)) return n;
            // A cell belongs to its row, a word in it can be a button of its own.
            if (n.Role is "cell") { row ??= n; continue; }
            if (Spots.Presses(n)) return n;
            if (n.Role is "document") break;
        }
        return row;
    }
    void App(UiNode n)
    {
        var a = _see.App(n);
        if (a.Length == 0) { if (_app != "-") { _app = "-"; Note("Going to another window. Leave it open"); } return; }
        if (a == _app) return;
        _app = a;
        Add(new() { Line = Lesson.Open(a) });
    }
    void Add(Did d)
    {
        lock (_did) { if (_did.Count >= Lesson.Most) { Note($"What came after step {Lesson.Most}"); return; } _did.Add(d); }
        Changed?.Invoke();
    }
    void Note(string what) { lock (_did) if (!_lesson.Left.Contains(what)) _lesson.Left.Add(what); }
    /// Something the user had Raptra do meanwhile.
    public void Told(string line) { if (!_over) Add(new() { Line = line }); }

    /// The end. What is still in a field is taken down as well.
    public Lesson End()
    {
        _over = true;
        _events.CompleteAdding();
        if (_thread is not null && Thread.CurrentThread != _thread) _thread.Join(3000);
        try { Sample(); Leave(true); }
        catch (Exception x) when (x is UiaException or System.Runtime.InteropServices.COMException or InvalidCastException) { }
        lock (_did)
        {
            foreach (var d in _did.ToList())
                if (d.Press && !d.Sure && Lesson.Read(d.Line, _ => null) is not { Text.Length: > 0 }) { _did.Remove(d); Note("A click on something that has no name"); }
            // Going to an app and doing nothing there is no step.
            for (var i = _did.Count - 1; i > 0; i--) if (_did[i - 1].Line.StartsWith("open “") && _did[i].Line.StartsWith("open “")) _did.RemoveAt(i - 1);
            if (_did is [.., { } z] && z.Line.StartsWith("open “") && _did.Count > 1) _did.Remove(z);
            _lesson.Lines.AddRange(_did.Select(d => d.Line));
        }
        return _lesson;
    }
    public void Dispose() { _over = true; _events.CompleteAdding(); }
}
