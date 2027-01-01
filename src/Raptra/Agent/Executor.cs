using System.IO;
using System.Text.Json.Nodes;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.Agent;

/// Where drawings and the companion's flights go. The UI implements it.
public interface IOverlay
{
    /// Returns an error code, or null when it was drawn.
    string? Draw(DrawSpec spec, Mapping map, RectD? element);
    void Point(double x, double y, string label);
    void ClearDrawings(bool byUser);
    void FlyTo(double x, double y);
    void Copied(byte[] png);
    /// Draws the locks on the display, or takes them away. Returns why it cannot.
    string? Shade(Locks now);
    /// Hides one of Raptra's own windows until the task is over. False when it is not one that can.
    bool StepAside(nint window);
}

/// Carries out one command line. Everything here runs on the session's own thread.
public sealed class Executor(SessionConfig cfg, Uia uia, IOverlay overlay)
{
    public readonly InputPoster Poster = new();
    public Binding? Target;
    /// Frames and element tables the brain can refer to, newest last.
    readonly FrameBook _frames = new();
    readonly LinkedList<(string Id, List<ElementRow> Rows, Mapping Map)> _tables = new();
    readonly Lock _gate = new();
    (uint Pid, nint Top)? _actedIn;
    long _actedAt;
    /// The window the agent last worked in.
    (uint Pid, nint Top)? _acted { get => _actedIn; set { _actedIn = value; _actedAt = Environment.TickCount64; } }
    UiNode? _field, _clicked;
    volatile bool _ctrl;
    /// In Background no real key goes down: Ctrl is only remembered for the clicks that follow.
    public bool CtrlHeld => _ctrl;
    public void LetGo() => _ctrl = false;
    /// In Background, the field that typed text goes to while its window is not in front.
    public UiNode? TypesInto => cfg.Mode == Mode.Background && _field is { Password: false } f && !InFront(f.Pid) ? f : null;
    /// The app in front before the user opened Raptra's own panel.
    public (uint Pid, nint Hwnd)? LastFront;

    const string Bad = "bad_command: ";
    const string SecureField = "secure_field";
    const string BackgroundFocus = "background_focus: that app is not in front, and focusing it would take the keyboard from you; click it with coordinates, or let the user switch to Strike (the mode with the real mouse)";

    public void AddFrame(uint seq, Mapping m) => _frames.Add(seq, m);
    public Mapping? Frame(uint? seq) => seq == Here ? Whole() : _frames.Find(seq);
    /// For direct commands: a "picture" that is the desktop itself, one pixel to one pixel. No screenshot is needed.
    const uint Here = uint.MaxValue;
    static Mapping Whole()
    {
        var all = Displays.All();
        double x = all.Min(d => d.Bounds.X), y = all.Min(d => d.Bounds.Y);
        int w = (int)(all.Max(d => d.Bounds.Right) - x), h = (int)(all.Max(d => d.Bounds.Bottom) - y);
        return new(new(x, y, w, h), w, h);
    }
    public Mapping? Latest => _frames.Latest;
    /// A new list comes only when the controls changed. A window that changes all the time makes several a second.
    public void AddTable(string id, List<ElementRow> rows, Mapping m) { lock (_gate) { _tables.AddLast((id, rows, m)); while (_tables.Count > 60) _tables.RemoveFirst(); } }
    ElementRow? Row(string? table, int n) { lock (_gate) return _tables.Where(t => t.Id == table).SelectMany(t => t.Rows).FirstOrDefault(r => r.N == n); }

    public void NewTask() { _lost = null; _aim = null; _acted = null; _field = null; _clicked = null; _ctrl = false; }

    /// The brain's question with the name of what a click would land on, and the companion sent there to show it.
    public string Named(string summary)
    {
        var cut = summary.IndexOf(" (", StringComparison.Ordinal);
        Line l;
        try { l = LineParser.Parse(cut > 0 ? summary[..cut] : summary); } catch (LineException) { return summary; }
        if (l.At is not { } at || Latest is not { } map) return summary;
        double x, y;
        try { (x, y) = map.ToScreen(at.X, at.Y); } catch (LineException) { return summary; }
        overlay.FlyTo(x, y);
        var hit = NameAt(x, y);
        _askedOn = (x, y, hit?.Name, TopAt(x, y), hit is null ? Look?.Invoke(x, y) : null);
        return cut > 0 || hit is null ? summary : $"{summary} ({hit.Role} \"{hit.Name.Trim().Replace('"', '\'')}\")";
    }
    UiNode? NameAt(double x, double y)
    {
        var look = Task.Run(() =>
        {
            var n = uia.At(x, y);
            for (var up = 0; n is not null && up < 3; up++, n = uia.Parent(n))
                if (n.Role is "window" or "document") return null;
                else if (!string.IsNullOrWhiteSpace(n.Name)) return n;
            return null;
        });
        try { return look.Wait(700) ? look.Result : null; } catch (AggregateException) { return null; }
    }
    /// Not equality: the same thing is never compressed twice in the same way.
    internal static bool Differs(byte[]? a, byte[]? b) => a is not null && b is not null && (a.Length != b.Length || a.Zip(b, (x, y) => Math.Abs(x - y)).Average() > 10);
    nint TopAt(double x, double y) => Win32.WindowFromPoint(new POINT { X = (int)Math.Floor(x), Y = (int)Math.Floor(y) }) is not 0 and var h && !Mine(h) ? Win32.GetAncestor(h, 2) : 0;

    /// Grey points of the last picture around a place on the screen. Set by the session.
    public Func<double, double, byte[]?>? Look;
    /// What the brain's last question was about: the place, the name of what is there, its window, and how it looked when
    /// it has no name.
    (double X, double Y, string? Name, nint Window, byte[]? Look)? _askedOn;
    /// A yes is for what the question named, however long it took. Something else is there now: ask the model again.
    void SameAsAsked(double x, double y)
    {
        if (_askedOn is not { } q || Math.Abs(q.X - x) + Math.Abs(q.Y - y) > 4) return;
        _askedOn = null;
        for (var i = 0; (q.Window != 0 && TopAt(x, y) is not 0 and var w && w != q.Window) || (q.Name is not null ? NameAt(x, y)?.Name != q.Name : Differs(q.Look, Look?.Invoke(x, y))); i++)
        {
            if (i == 4) throw new LineException("stale_target");
            Thread.Sleep(80);
        }
    }

    static JsonObject Via(string via) => new() { ["via"] = via };

    public JsonObject Run(WireCommand c)
    {
        Line l;
        try { l = LineParser.Parse(c.Raw); } catch (LineException e) { throw new LineException(Bad + e.Message); }
        try { return Act(c, l); }
        catch (LineException e) when (!IsCode(e.Message)) { throw new LineException(Bad + e.Message); }
    }

    static readonly string[] Codes = ["stale_target", "no_frame_mapping", "no_target_app", "off_target", "element_disabled", "background_focus", "bad_command", "draw_", "secure_field", "ax_focus_failed", "open_", "interrupted", NoField];
    static bool IsCode(string m) => Codes.Any(m.StartsWith);

    JsonObject Act(WireCommand c, Line l)
    {
        if (l.Verb is Verb.None) return Via("noop");
        if (l.Verb is Verb.Wait) { for (var t = 0; t < l.Ms && !Poster.Cancelled(); t += 20) Thread.Sleep(Math.Min(20, l.Ms - t)); return Via("noop"); }
        if (l.IsOverlay) return Overlay(c, l);

        var dry = cfg.Mode == Mode.DryRun || c.Mode == Mode.DryRun;
        if (!dry)
        {
            if (c.Mode is { } m && m != cfg.Mode) throw new LineException($"{Bad}mode {m.Wire()} in a {cfg.Mode.Wire()} session");
            if (cfg.Mode == Mode.Guide) throw new LineException(Bad + "coach mode never acts");
            if (cfg.Mode == Mode.Drive && !cfg.DriveAllowed) throw new LineException(Bad + "drive needs consent");
        }
        if (cfg.PrivateMode && (Target is not { } b || !Processes.Alive(b))) throw new LineException("no_target_app");
        if (l.IsElement) { var e = Element(c, l, dry); _pressed = (double.NaN, double.NaN, Environment.TickCount64); return e; }
        if (l.Verb == Verb.Release && l.Keys[0] == "all")
        {
            if (dry) return Planned(["release all"]);
            _ctrl = false;
            var names = Poster.Release(false);
            return new() { ["via"] = "hid-events", ["released"] = Strings(names) };
        }
        if (l.Verb == Verb.Open) return Open(l.Text, dry);
        if (l.Verb == Verb.Copy) return Copy(c, dry);

        List<InputEvent> events;
        if (l.Verb is Verb.Type or Verb.Press or Verb.Hold or Verb.Release) events = Planner.Plan(l, default);
        else
        {
            var map = Frame(c.FrameSeq) ?? throw new LineException("no_frame_mapping");
            events = Planner.Plan(l, map);
            overlay.FlyTo(events[0].X, events[0].Y);
        }
        if (dry) return Planned(events.Where(e => e.Kind != EventKind.Sleep).Select(e => e.ToString()));
        if (l.Verb is Verb.Press or Verb.Hold && Keys.IsSessionChord(l.Keys)) throw new LineException("that shortcut locks or signs out of Windows; Raptra never presses it");
        var o = cfg.Mode == Mode.Drive ? Drive(c, l, events) : Background(c, l, events);
        if (Presses(l)) _pressed = (events[0].X, events[0].Y, Environment.TickCount64);
        else if (l.Verb == Verb.Press) _pressed = (double.NaN, double.NaN, Environment.TickCount64); // Tab, or a shortcut that opens a search box
        return o;
    }

    static JsonArray Strings(IEnumerable<string> s) => new([.. s.Select(x => (JsonNode?)JsonValue.Create(x))]);
    static JsonObject Planned(IEnumerable<string> p) => new() { ["via"] = "dry-run", ["planned"] = Strings(p) };

    JsonObject Overlay(WireCommand c, Line l)
    {
        if (l.Verb == Verb.Clear) { overlay.ClearDrawings(false); return Via("overlay"); }
        var map = Frame(c.FrameSeq) ?? Latest ?? throw new LineException("no_frame_mapping");
        if (l.Verb == Verb.Point)
        {
            var (x, y) = map.ToScreen(Math.Clamp(l.X, 0, map.Width - 1), Math.Clamp(l.Y, 0, map.Height - 1));
            overlay.Point(x, y, l.Text);
            return Via("overlay");
        }
        if (!cfg.DrawingOn) throw new LineException("draw_paused");
        RectD? el = null;
        if (l.Draw!.Element is { } n)
        {
            var row = Row(c.Table, n) ?? throw new LineException("stale_target");
            if (row.Role == Uia.SecureRole) throw new LineException("draw_secure_field");
            el = row.Node.Rect;
        }
        return overlay.Draw(l.Draw, map, el) is { } err ? throw new LineException(err) : Via("overlay");
    }

    JsonObject Open(string name, bool dry, string? path = null)
    {
        if (path is null && Quick.FromLine(name) is { } q) return System(q, dry);
        if (path is null && Handed.FromLine(name) is { } h) return FromPhone(h.Copies, h.N, dry);
        if (cfg.PrivateMode && dry) return Planned([$"open {name}"]);
        if (dry) return new() { ["via"] = "dry-run", ["planned"] = Strings([$"open {(path is null ? Opener.Kind(name) : "app")}"]) };
        // The same page twice in a moment is a second try because the first looked slow. One tab is enough.
        if (!cfg.PrivateMode && name == _page.Url && Environment.TickCount64 - _page.At < 15_000 && Win32.IsWindow(_page.Window))
        {
            Win32.Activate(_page.Window);
            return new() { ["via"] = "noop", ["open"] = "url", ["opened_app"] = "already open", ["front"] = Win32.Title(_page.Window) };
        }
        var before = Win32.GetForegroundWindow();
        var title = Win32.Title(before);
        var (kind, what) = path is null || cfg.PrivateMode ? Opener.Open(name, cfg.PrivateMode ? Target : null) : Opener.OpenApp(path) ?? throw new LineException("open_not_found");
        nint front = 0;
        for (var i = 0; i < 100 && !Poster.Cancelled(); i++)
        {
            Thread.Sleep(30);
            var f = Win32.GetForegroundWindow();
            if (f == 0) continue;
            var pid = WindowList.OwnerOf(f).Pid;
            if (pid == Processes.Self) continue;
            // It was in front already: an app is ready at once, a page once the window shows another title.
            if (f == before && i < 40 && !(kind == "app" ? Processes.Name(pid) == what : kind == "url" && Win32.Title(f) != title)) continue;
            (_acted, _field, _clicked) = ((pid, f), null, null);
            LastFront = (pid, f);
            front = f;
            break;
        }
        if (kind == "url" && front != 0) _page = (name, front, Environment.TickCount64);
        return new() { ["via"] = "hid-events", ["open"] = kind, ["opened_app"] = what, ["front"] = Win32.Title(front) };
    }
    (string Url, nint Window, long At) _page = ("", 0, 0);

    /// `open "system volume 40"`: the model's way to the PC's own controls. What closes or ends something, or locks the
    /// user out, asks every time: a page the model reads could have talked it into that.
    JsonObject System(Quick q, bool dry)
    {
        if (cfg.PrivateMode) throw new LineException("off_target_app");
        if (dry) return Planned([q.Said]);
        if ((q.Asks || q.What == Do.Lock) && AskUser?.Invoke(q.Said, "Raptra always asks before this") != true) throw new LineException(Bad + NotAllowed);
        // To the user's own phone and nowhere else, so no page can talk the model into giving anything away.
        if (q.What == Do.Watch) return new() { ["via"] = "hid-events", ["open"] = "system", ["opened_app"] = q.Said, ["said"] = Vigils.Begin?.Invoke(q, Worked()) ?? throw new LineException("open_failed: nobody can keep watch here") };
        if (q.What == Do.Pack) return new() { ["via"] = "hid-events", ["open"] = "system", ["opened_app"] = q.Said, ["said"] = PackOrder.Begin?.Invoke(q) ?? throw new LineException("open_failed: there is no pack here") };
        var said = q.What != Do.ToPhone ? SystemControl.Run(q, Worked()) : Carried.Out?.Invoke(q.Text, Worked()) ?? throw new LineException("open_not_found: no file like that is in the user's folders. Select it in the file manager, then open “system send the selected file to my phone”");
        return new() { ["via"] = "hid-events", ["open"] = "system", ["opened_app"] = q.Said, ["said"] = said };
    }
    /// `open "system copy file 1"`: a file the user sent from the phone. By its number only: no page can name another one.
    JsonObject FromPhone(bool copies, int n, bool dry)
    {
        if (cfg.PrivateMode) throw new LineException("off_target_app");
        var all = Handed.Now;
        if (n < 1 || n > all.Count) throw new LineException("open_not_found: there is no file " + n + " from the phone");
        var (file, name) = all[n - 1];
        if (!global::System.IO.File.Exists(file)) throw new LineException("open_failed: " + name + " is not there any more");
        var what = copies ? $"Copy {name}" : $"Open {name}";
        if (dry) return Planned([what]);
        if (!copies && FileNames.Dangerous(name) && AskUser?.Invoke(what, "It can run a program on this PC") != true) throw new LineException(Bad + NotAllowed);
        if (copies) FileDesk.Copy([file]); else FileDesk.Open(file);
        if (!copies) Thread.Sleep(900);
        return new() { ["via"] = "hid-events", ["open"] = "system", ["opened_app"] = what, ["said"] = copies ? $"{name} is on the clipboard" : $"{name} is opening" };
    }
    /// The window the user or the agent works in, never one of Raptra's own.
    public nint Worked() => WindowList.Front() is { } f && f.Pid != Processes.Self ? f.Hwnd : LastFront is { } l && Win32.IsWindow(l.Hwnd) ? l.Hwnd : WindowList.Behind()?.Hwnd ?? 0;

    // Direct commands: what the user said word for word, with the same guards as the model's lines

    /// Does one command that needs an app. Null: there is nothing of that name to click, so the model should look.
    public string? Direct(Quick q)
    {
        _now = q.Now;
        try { return Directly(q); } finally { _now = false; }
    }
    string? Directly(Quick q)
    {
        // The line as the model would write it, so that a question about it reads the same.
        JsonObject Do1(Line l) => Act(new("direct", l.Verb switch { Verb.Press => $"press {string.Join('+', l.Keys)}", Verb.Type => $"type {JsonValue.Create(l.Text)?.ToJsonString()}", Verb.Scroll => $"scroll {l.X} {l.Y} 0 {l.Y2}", Verb.Double => $"double {l.X} {l.Y}", _ => $"click {l.X} {l.Y}{(l.Button == MouseButton.Right ? " right" : "")}" }, Here, null, null, null, false, false, null), l);
        // The talk keys may still be on their way up.
        for (var i = 0; i < 75 && Keys.ModifierVks.Any(v => Win32.GetAsyncKeyState(v) < 0); i++) Thread.Sleep(20);
        switch (q.What)
        {
            case Do.Open or Do.Search: return Open(q.Text, cfg.Mode == Mode.DryRun, q.App)["front"]?.ToString() is { Length: > 0 } t ? t : q.Said;
            case Do.Keys:
                if (q.Text == "enter" && cfg is { Confirm: true, AskEnter: true } && uia.Focused() is { } at && (at.Password || (at.IsField && Risk.EnterSends(at.Name, Processes.Exe(at.Pid)))) && (at.Password || !_now)
                    && AskUser?.Invoke($"press enter ({(at.Password ? "secure field" : at.Role)} \"{at.Name.Replace('"', '\'')}\")", null) != true) throw new LineException(Bad + NotAllowed);
                Do1(new(Verb.Press) { Keys = Host.Chord(q.Text).Split('+') });
                return q.Said;
            case Do.Type:
                for (var i = 0; i < 40 && uia.Focused() is not { IsField: true }; i++) Thread.Sleep(30); // an app that just opened
                Do1(new(Verb.Type) { Text = q.Text });
                return q.Said;
            case Do.Scroll:
            {
                var map = Whole();
                Win32.GetCursorPos(out var p);
                var h = Worked();
                if (h != 0 && Win32.GetWindowRect(h, out var r) && !(p.X > r.Left && p.X < r.Right && p.Y > r.Top && p.Y < r.Bottom && Lands(h, p.X, p.Y))) p = new() { X = (r.Left + r.Right) / 2, Y = (r.Top + r.Bottom) / 2 };
                Do1(new(Verb.Scroll) { X = p.X - (long)map.Region.X, Y = p.Y - (long)map.Region.Y, Y2 = q.N * 120 });
                return q.Said;
            }
            case Do.Click when q.Shown:
            {
                if (Awaited(q, false) is not { } n) return null;
                var map = Whole();
                Do1(new(q.Value == "double" ? Verb.Double : Verb.Click) { X = (long)(n.Rect.X + n.Rect.W / 2 - map.Region.X), Y = (long)(n.Rect.Y + n.Rect.H / 2 - map.Region.Y), Count = q.Value == "double" ? 2 : 1, Button = q.Value == "right" ? MouseButton.Right : MouseButton.Left });
                Thread.Sleep(150); // what it changes begins to change
                return q.Said;
            }
            case Do.Fill: return Awaited(q, true) is { } into ? Filled(q, into, Do1) : null;
            case Do.Click:
            {
                if (Named(Awake(o => Named(o, q.Text) is not null), q.Text) is not { } n) return null;
                var map = Whole();
                Do1(new(Verb.Click) { X = (long)(n.Rect.X + n.Rect.W / 2 - map.Region.X), Y = (long)(n.Rect.Y + n.Rect.H / 2 - map.Region.Y) });
                return $"Clicked “{n.Name}”";
            }
            case Do.Number:
            {
                if (_tagged.FirstOrDefault(t => t.Tag.N == q.N) is not { Tag: { } tag } it) throw new LineException($"open_failed: there is no number {q.N} on the screen now");
                double x = it.Node.Rect.X + it.Node.Rect.W / 2, y = it.Node.Rect.Y + it.Node.Rect.H / 2;
                if (!StillThere(it.Node, x, y)) throw new LineException("open_failed: the screen has moved on since. The numbers are new now, look again");
                var map = Whole();
                Do1(new(q.Text == "double" ? Verb.Double : Verb.Click) { X = (long)(x - map.Region.X), Y = (long)(y - map.Region.Y), Count = q.Text == "double" ? 2 : 1, Button = q.Text == "right" ? MouseButton.Right : MouseButton.Left });
                return it.Node is { Password: false, Name: { Length: > 0 and < 60 } name } ? $"Clicked “{name}”" : $"Clicked number {q.N}";
            }
        }
        throw new LineException(Bad + "not a direct command");
    }

    bool _now;

    // What the user has shown once

    /// Everything a person could mean in the window in front: what has a name, and what can be pressed or written into without one.
    public List<UiNode> Scene()
    {
        var o = new List<UiNode>();
        if (Within() is not { } from) return o;
        foreach (var (w, _) in from)
            if (uia.Window(w.OwnerHwnd) is { } root) Walk(root, w.Hwnd);
        return o;
        void Walk(UiNode n, nint window)
        {
            if (n.Password || o.Count > 1500) return;
            var named = n.Name.Trim().Length is > 0 and < 400;
            if ((named && Pressable.Contains(n.Role) && n.Role is not "group" || Spots.Presses(n) || Spots.Takes(n)) && !n.Offscreen && n.Rect is { W: > 2, H: > 2 } && Lands(window, n.Rect.X + n.Rect.W / 2, n.Rect.Y + n.Rect.H / 2)) o.Add(n);
            foreach (var c in n.Children) Walk(c, window);
        }
    }

    /// The control that was shown. A window that opens or a page that loads needs its time, and nothing is clicked while it moves.
    UiNode? Awaited(Quick q, bool field)
    {
        var end = Environment.TickCount64 + 6000;
        var looked = false;
        for (UiNode? last = null; !Poster.Cancelled(); Thread.Sleep(90))
        {
            var n = Spots.Find(Scene(), q.Text, q.Near, field);
            if (n is not null && last is not null && Spots.Same(n, last)) return n;
            last = n;
            var left = end - Environment.TickCount64;
            if (n is null && left < 0) return null;
            if (n is not null && left < -2000) return n; // it moves all the time
            // Further down in a list.
            if (n is null && !looked && left < 4700) { looked = true; try { Reveal(q.Near.Length > 0 ? q.Near : q.Text); } catch (LineException) { } }
        }
        return null;
    }

    string Filled(Quick q, UiNode n, Func<Line, JsonObject> act)
    {
        if (n.Password) throw new LineException(Bad + "a password is typed by the user");
        static string Plain(string s) => s.Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\n');
        var (was, value) = (Uia.ValueOf(n) is { } v ? Plain(v) : null, q.Value);
        if (q.N == 0 && was == value) return q.Said;
        if (q.N == 0 && was is { Length: > Lesson.Longest }) throw new LineException($"open_failed: there is a long text in “{n.Name}” already, and it would be gone");
        var map = Whole();
        bool There() { for (var i = 0; i < 25; i++, Thread.Sleep(40)) if (uia.Focused() is { } f) { if (f.Password) throw new LineException(Bad + "a password is typed by the user"); if (f.IsField && f.Rect.Intersect(n.Rect) is not null) return true; } return false; }
        act(new(Verb.Click) { X = (long)(n.Rect.X + n.Rect.W / 2 - map.Region.X), Y = (long)(n.Rect.Y + n.Rect.H / 2 - map.Region.Y) });
        if (!There() && !(Uia.Focus(n) && There())) throw new LineException($"open_failed: the cursor does not go into “{n.Name}”");
        void Press(string keys) => act(new(Verb.Press) { Keys = Host.Chord(keys).Split('+') });
        if (q.N == 1) Press("ctrl+end");
        else if (was is not "") { Press("ctrl+a"); if (value.Length == 0) Press("backspace"); }
        // Where Enter sends, a new line needs Shift.
        var lines = value.Contains('\n') && Risk.EnterSends(n.Name, Processes.Exe(n.Pid)) ? value.Split('\n') : [value];
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0) Press("shift+enter");
            if (lines[i].Length > 0) act(new(Verb.Type) { Text = lines[i] });
        }
        // Some fields write a number or a date in their own way. But something has to have changed.
        for (var i = 0; i < 20; i++, Thread.Sleep(40))
            if (Uia.ValueOf(n) is not { } now || Plain(now) == (q.N == 1 ? was + value : value) || (i > 8 && Plain(now) != was)) return q.Said;
        throw new LineException($"open_failed: “{(n.Name.Length > 0 ? n.Name : q.Near)}” did not take what was written");
    }

    /// The controls that can be seen and pressed in the window in front.
    List<UiNode> Shown()
    {
        var o = new List<UiNode>();
        if (Within() is not { } from) return o;
        foreach (var (w, _) in from)
            if (uia.Window(w.OwnerHwnd) is { } root) Walk(root, w.Hwnd);
        return o;
        void Walk(UiNode n, nint window)
        {
            if (n.Password || o.Count > 600) return;
            if ((n.Role is "field" or "combobox" || (Pressable.Contains(n.Role) && n.Role is not "group")) && n.Name.Length is > 0 and < 80 && !n.Offscreen && n.Rect is { W: > 2, H: > 2 } && Lands(window, n.Rect.X + n.Rect.W / 2, n.Rect.Y + n.Rect.H / 2)) o.Add(n);
            foreach (var c in n.Children) Walk(c, window);
        }
    }
    /// Browsers, and apps built like one, describe a page only once somebody asks, and need a moment for it the first time.
    readonly System.Collections.Concurrent.ConcurrentDictionary<nint, bool> _awake = new();
    public bool Asleep => Worked() is var h && h != 0 && !_awake.ContainsKey(h) && WindowList.All().Any(w => w.Hwnd == h && (w.Class.StartsWith("Chrome_WidgetWin") || w.Class.StartsWith("Mozilla") || Uia.HasPage(h)));
    List<UiNode> Awake(Func<List<UiNode>, bool> enough)
    {
        var (asleep, h) = (Asleep, Worked());
        var o = Shown();
        if (!asleep) return o;
        var t = global::System.Diagnostics.Stopwatch.StartNew();
        // Done once the list has grown and stands still, or when nothing more comes.
        for (int first = o.Count, same = 0; !enough(o) && same < (o.Count > first ? 2 : 6) && t.ElapsedMilliseconds < 1500;)
        {
            Thread.Sleep(90);
            var more = Shown();
            same = more.Count == o.Count ? same + 1 : 0;
            o = more;
        }
        _awake[h] = true;
        return o;
    }
    /// The one control of that name. Null when there is none, or when it could be several.
    public static UiNode? Named(IReadOnlyList<UiNode> shown, string name)
    {
        var want = Quick.Plain(name);
        if (want.Length == 0) return null;
        int Fits(UiNode n)
        {
            var has = Quick.Plain(n.Name);
            return has == want ? 3 : has.StartsWith(want + " ") && has.Length < want.Length + 24 ? 2 : want.Length > 2 && $" {has} ".Contains($" {want} ") && has.Split(' ').Length <= want.Split(' ').Length + 3 ? 1 : 0;
        }
        var fit = shown.Where(n => n.Enabled).Select(n => (N: n, F: Fits(n))).Where(x => x.F > 0).ToList();
        if (fit.Count == 0) return null;
        List<UiNode> Best(IEnumerable<(UiNode N, int F)> of) => of.GroupBy(x => x.F).MaxBy(g => g.Key)?.Select(x => x.N).ToList() ?? [];
        var best = Best(fit);
        // The words "Name" next to the field "Name *": the field is meant.
        if (best.All(n => n.Role is "text" or "image") && Best(fit.Where(x => x.N.IsField)) is [var field]) return field;
        // A button and the text on it are one thing.
        var controls = best.Where(n => n.Role is not ("text" or "image")).ToList();
        if (controls.Count > 0) best = controls;
        return best.Count == 1 || best.Skip(1).All(n => n.Rect.Intersect(best[0].Rect) is not null) ? best[0] : null;
    }
    // Numbers on everything

    volatile List<(Numbered.Tag Tag, UiNode Node)> _tagged = [];
    /// Everything that can be pressed or written into, named or not, in the window in front and what lies on top of it.
    List<UiNode> Pressables()
    {
        var o = new List<UiNode>();
        if (Within() is not { } from) return o;
        foreach (var (w, _) in from)
            if (uia.Window(w.OwnerHwnd) is { } root) Walk(root, w.Hwnd, false);
        return o;
        void Walk(UiNode n, nint window, bool row)
        {
            if (o.Count > 1200) return;
            // A page is a "document" as well, a sheet of paper to write on is one without anything in it.
            var takes = n.Password || n.Role is "field" or "combobox" || (n.Role == "document" && n.Children.Count == 0);
            var presses = n.Role is "button" or "link" or "tab" or "menuitem" or "row" or "checkbox" or "radio" or "slider" || (n.Role == "cell" && !row) || (n.Role is "image" or "text" or "group" && (n.Can & (Can.Invoke | Can.Toggle)) != 0);
            if ((takes || presses) && n.Enabled && !n.Offscreen && n.Rect is { W: > 5, H: > 5 } && Lands(window, n.Rect.X + n.Rect.W / 2, n.Rect.Y + n.Rect.H / 2)) o.Add(n);
            if (!n.Password) foreach (var c in n.Children) Walk(c, window, row || n.Role == "row");
        }
    }
    public List<Numbered.Tag> Tags()
    {
        try
        {
            if (Asleep) Awake(_ => false);
            var all = Pressables();
            var tags = Numbered.Of([.. all.Select(n => (n.Rect, n.Password ? Uia.SecureRole : n.Role, n.Password ? "" : n.Name))]).Select(t => (t.Tag, all[t.I])).ToList();
            _tagged = tags;
            return [.. tags.Select(t => t.Tag)];
        }
        catch (Exception e) when (e is UiaException or global::System.Runtime.InteropServices.COMException or InvalidCastException) { return []; }
    }
    /// The number was read a moment ago. What is at that place now?
    bool StillThere(UiNode was, double x, double y)
    {
        bool It(UiNode n) => n.Role == was.Role && n.Password == was.Password && (n.Password || n.Name == was.Name) && Math.Abs(n.Rect.X - was.Rect.X) < 4 && Math.Abs(n.Rect.Y - was.Rect.Y) < 4;
        var at = uia.At(x, y);
        for (var up = 0; at is not null && up < 6; up++, at = uia.Parent(at)) if (It(at)) return true;
        return Pressables().Exists(It);
    }

    /// The names a voice command could mean right now.
    public List<string> Names()
    {
        try { return [.. Awake(_ => false).Where(n => n.Enabled && n.Role is not ("text" or "image" or "cell")).Select(n => Quick.Plain(n.Name)).Where(n => n.Length is > 1 and <= 40 && n.Split(' ').Length <= 5).Distinct().Take(150)]; }
        catch (Exception e) when (e is UiaException or global::System.Runtime.InteropServices.COMException or InvalidCastException) { return []; }
    }

    JsonObject Copy(WireCommand c, bool dry)
    {
        if (dry) return Planned(["copy picture"]);
        if (c.ImagePng is null) throw new LineException("copy needs the picture from the brain");
        byte[] png;
        try { png = Convert.FromBase64String(c.ImagePng); } catch (FormatException) { throw new LineException("the picture could not be read"); }
        overlay.Copied(png);
        return Via("noop");
    }

    // Password fields

    static bool Submits(string k) => k is "return" or "enter" or "ret" or "↩";
    static bool IntoField(Line l) => l.Verb switch
    {
        Verb.Type => true,
        Verb.Press => l.Keys.Any(Submits) || (l.Keys.Any(k => k is "space" or "spacebar") && l.Keys.All(k => k is "space" or "spacebar" or "shift")),
        Verb.Hold => Submits(l.Keys[0]) || l.Keys[0] is "space" or "spacebar",
        _ => false,
    };
    /// Text such as "name TAB secret" leaves the checked field and types on.
    static bool LeavesFieldThenTypes(Line l)
    {
        if (l.Verb != Verb.Type) return false;
        for (var i = 0; i < l.Text.Length; i++)
            if (char.IsControl(l.Text[i]) && l.Text[i] is not ('\n' or '\r'))
                return l.Text.AsSpan(i + 1).IndexOfAnyExcept('\t', '\b') >= 0;
        return false;
    }

    (double X, double Y, long At)? _pressed;
    /// An app moves the keyboard a moment after a click, in its own time. Text that follows at once must be judged by
    /// where the keyboard will be: a click on the word "Password" puts it in the field beside it.
    void Settle()
    {
        if (_pressed is not { } p) return;
        _pressed = null;
        long Age() => Environment.TickCount64 - p.At;
        if (Age() > 1500) return;
        var on = double.IsNaN(p.X) ? null : Soon(() => uia.At(p.X, p.Y));
        var wary = on is not null && (on.Password || Risk.HandsOnly(on.Name));
        while (Age() < (wary ? 1200 : 250))
        {
            var f = Soon(uia.Focused);
            if (f is { Password: true } || (!wary && f is { IsField: true } && on is not null && f.Rect.Contains(p.X, p.Y))) return;
            Thread.Sleep(20);
        }
    }

    void GuardSecure(WireCommand c, Line l, Func<bool> secure)
    {
        if (c.Confirmed) return;
        if (IntoField(l)) Settle();
        if (LeavesFieldThenTypes(l) || (IntoField(l) && secure())) throw new LineException(SecureField);
    }

    /// Asks the user here on the PC: the line, what it lands on, and why. Set by the session.
    public Func<string, string?, bool>? AskUser;

    /// The brain asks about risky requests, but with the whole screen shared it cannot see which button a click lands
    /// on. This looks right before the click and asks when the brain has not.
    void GuardPress(WireCommand c, Func<UiNode?> under)
    {
        if (!cfg.Confirm || c.Confirmed) return;
        (string Role, string Name, string? Dialog)? Look()
        {
            var look = Task.Run(() => { try { return uia.Meaning(under()); } catch (Exception e) when (e is UiaException or global::System.Runtime.InteropServices.COMException or InvalidCastException) { return null; } });
            return look.Wait(2500) ? look.Result : null;
        }
        if (Look() is not { } on || !Risk.Press(on.Name, on.Dialog)) return;
        var why = Risk.Press(on.Name) ? null : on.Dialog;
        var ask = $"{c.Raw} ({on.Role} \"{on.Name.Replace('"', '\'')}\")";
        // "Click Send, do it now" has its yes already. Not for passwords, signatures and money.
        if (_now && !Risk.HandsOnly($"{on.Name} {why}")) return;
        if (AskUser?.Invoke(ask, why) != true) throw new LineException(Bad + NotAllowed);
        // The screen may have changed while the question was open: the yes was for this control only. While the question
        // closes, Windows may not say what is there for a moment: look again before the user is asked a second time.
        for (var i = 0; Look() is not { } now || now.Name != on.Name; i++) { if (i == 4) throw new LineException("stale_target"); Thread.Sleep(80); }
    }
    public const string NotAllowed = "not allowed by the user";
    static bool Presses(Line l) => l is { Verb: Verb.Click or Verb.Double, Button: not MouseButton.Right };
    /// Text with a space or a line break presses whatever has the keyboard, if that is a button.
    static bool TypesPress(Line l) => l.Verb == Verb.Type && l.Text.AsSpan().IndexOfAny(' ', '\n', '\r') >= 0;
    /// What has the keyboard, unless it takes text: a space in a field called "Delete reason" is only a space.
    UiNode? Button() => uia.Focused() is { IsField: false } n ? n : null;
    static bool PressesFocus(Line l) => l.Verb == Verb.Press && l.Keys.Count(k => Keys.TryVk(k, out var v) && v is 0x0D or 0x20) == 1;

    // Drive: the real mouse and keyboard

    /// Raptra's own windows are left out of the model's picture, so they must not catch what it aims at behind them.
    void MakeWay(IReadOnlyList<InputEvent> events)
    {
        Win32.GetCursorPos(out var at);
        foreach (var e in events)
        {
            if (e.Kind == EventKind.Move) at = new() { X = (int)Math.Floor(e.X), Y = (int)Math.Floor(e.Y) };
            else if (e.Kind is not (EventKind.ButtonDown or EventKind.Scroll)) continue;
            for (var i = 0; i < 4 && Win32.WindowFromPoint(at) is var h and not 0 && Mine(h); i++)
                if (!overlay.StepAside(Win32.GetAncestor(h, 2))) break;
        }
        if (cfg.Mode != Mode.Drive || !events.Any(e => e.Kind is EventKind.KeyDown or EventKind.Unicode)) return;
        if (Win32.GetForegroundWindow() is var f and not 0 && Mine(f) && overlay.StepAside(Win32.GetAncestor(f, 2)))
            for (var i = 0; i < 25 && (Win32.GetForegroundWindow() is var now && (now == 0 || Mine(now))); i++) Thread.Sleep(20);
    }

    bool Mine(nint h) => WindowList.OwnerOf(Win32.GetAncestor(h, 2)).Pid == Processes.Self;
    bool Allowed(nint h)
    {
        if (h == 0) return false;
        var pid = WindowList.OwnerOf(Win32.GetAncestor(h, 2) is var r and not 0 ? r : h).Pid;
        return pid != Processes.Self && (!cfg.PrivateMode || (Target is { } t && pid == t.Pid && Processes.Alive(t)));
    }

    JsonObject Drive(WireCommand c, Line l, List<InputEvent> events)
    {
        MakeWay(events);
        Into(l);
        GuardSecure(c, l, uia.FocusIsSecure);
        if (c.Confirmed && l.Verb is (Verb.Click or Verb.Double)) SameAsAsked(events[0].X, events[0].Y);
        if (Presses(l)) GuardPress(c, () => uia.At(events[0].X, events[0].Y));
        else if (PressesFocus(l)) GuardPress(c, uia.Focused);
        else if (TypesPress(l)) GuardPress(c, Button);
        else if (l.Verb == Verb.Hold && events.Any(e => e is { Kind: EventKind.ButtonDown, Button: MouseButton.Left })) GuardPress(c, () => Win32.GetCursorPos(out var p) ? uia.At(p.X, p.Y) : null);
        var keys = KeysGoTo(l, () => Soon(uia.Focused, 250));
        var hit = l is { Verb: Verb.Click, Button: MouseButton.Left, Count: 1 } ? Soon(() => uia.At(events[0].X, events[0].Y)) : null;
        var on = hit is null ? null : Soon(() => uia.Stateful(hit));
        var was = Before(l, keys);
        var field = hit is null ? null : Soon(() => FieldAround(hit));
        var before = field is null ? null : Soon(uia.Focused, 250);
        void Send() => Poster.Drive(events, (x, y) => Allowed(Win32.WindowFromPoint(new POINT { X = (int)Math.Floor(x), Y = (int)Math.Floor(y) })), Allowed);
        Send();
        Astray(l, was, Send);
        Moved(l);
        if (field is not null) return Aimed(Changed(Via("hid-events"), on), field, before);
        return Arrived(Went(Changed(Via("hid-events"), on), l, keys ?? hit), l, keys, was);
    }

    // The cursor: a click on a field is only half of it. In some apps it lands before the page takes notice, and the text
    // after it goes nowhere. So it is looked whether the field has the keyboard, and it is given to it when it has not.

    /// The field the last click was meant for, its window, whether the cursor was in it, and when it was last used. After a
    /// while the user may be somewhere else by hand, and the keys belong there.
    sealed record Aim(UiNode Field, nint Window, bool Was, long At)
    {
        /// What had the cursor before the click. When it is back there, the page has not moved on: the click was in vain.
        public (string, string, RectD)? Home { get; init; }
        /// Text went into it since the click.
        public bool Typed { get; init; }
        /// What stood in it at the click, and whether it was seen to change since: then what it says about its text is true.
        public string? Held { get; init; }
        public bool Shows { get; init; }
    }
    Aim? _aim;

    /// The text field at a place: what was hit, or what that lies in (the grey words of a chat's field are an element of their own).
    UiNode? FieldAround(UiNode? n)
    {
        for (var up = 0; n is not null && up < 4; up++, n = uia.Parent(n))
            if (n.Password || n.Role is "window" or "document") return null;
            else if (n.IsField) return n;
        return null;
    }

    /// Keys that change the text and leave the cursor where it is.
    static readonly HashSet<string> Editing = ["backspace", "delete", "home", "end", "left", "right", "up", "down", "ctrl+a", "cmd+a", "ctrl+v", "cmd+v", "ctrl+z", "cmd+z", "shift+enter", "shift+return"];
    static bool Edits(Line l) => l.Verb == Verb.Press && Editing.Contains(string.Join('+', l.Keys).Replace("control", "ctrl").Replace("command", "cmd"));
    static bool Enters(Line l) => l.Verb == Verb.Press && l.Keys is ["enter" or "return"];

    /// Tab, Enter and the like take the cursor somewhere else, and that is meant: what is typed next is not for the field before.
    void Moved(Line l) { if (l.Verb is not (Verb.Move or Verb.Scroll or Verb.Type) && !Edits(l)) _aim = null; }

    /// What has the keyboard, as far as it can be told apart from others.
    static (string, string, RectD)? Mark(UiNode? n) => n is null ? null : (n.Role, n.Name, n.Rect);
    static bool TakesText(UiNode n) => n.Password || n is { IsField: true } and not { Role: "document" };

    /// Waits until this field has the keyboard. False: something else has it, and `at` is what. Null: nobody can tell.
    bool? CursorIn(UiNode field, int tries, out UiNode? at)
    {
        at = null;
        for (var i = 0; i < tries; i++)
        {
            if (i > 0) Thread.Sleep(40);
            // A page inside an app says that its field has the cursor also while the keys go to the frame around it. So on
            // Windows it only counts together with what Windows says.
            var says = Soon(() => Uia.HasFocus(field) ? field : null, 250) is not null;
            if (says && Host.Mac) return true;
            at = Soon(uia.Focused, 250) ?? at;
            if ((at is null ? says : Mark(at) == Mark(field) || says && TakesText(at)) && Uia.KeysReach(field) != false) return true;
        }
        return at is null ? null : false;
    }

    /// Gives the keyboard to this field. A page can lose it again at once, so it is looked a moment later, and done again.
    bool? Put(UiNode field)
    {
        bool? there = false;
        for (var i = 0; i < 3 && there != true; i++)
        {
            if (Soon(() => Uia.Focus(field) ? field : null, 600) is null) return i == 0 ? null : there;
            Thread.Sleep(50);
            if (Uia.KeysReach(field) == false) { Soon(() => { Uia.PassKeysOn(); return field; }, 600); Thread.Sleep(30); }
            there = CursorIn(field, 3, out var at);
            // Everybody says it is there, only the way of the keys looks odd: no reason to refuse to type.
            if (i == 2 && there == false && !Elsewhere(at, field)) return null;
        }
        return there;
    }
    static bool Elsewhere(UiNode? at, UiNode field) => at is not null && Mark(at) != Mark(field);

    /// `before`: what had the keyboard before the click.
    JsonObject Aimed(JsonObject o, UiNode field, UiNode? before)
    {
        var window = Win32.GetForegroundWindow();
        var there = CursorIn(field, 6, out var at);
        // A search box that opens a bigger one: the click did give the cursor to a field, only to a new one. When the
        // cursor stayed in the field where it was before, the click did not work.
        if (there == false && TakesText(at!) && Elsewhere(at, field) && Mark(at) != Mark(before)) (field, there) = (at!, true);
        else if (there == false) there = Put(field);
        _aim = field.Password ? null : new(field, window, there == true, Environment.TickCount64) { Home = Mark(before), Held = Soon(() => Uia.ValueOf(field)) };
        if (there != true) Log.Write($"cursor: {(there is null ? "nobody can tell whether it is" : "it is not")} in the field that was clicked");
        if (!field.Password) o["keys"] = there switch { true => $"{Say(field)} has the cursor now, ready to type", null => $"{Say(field)} was clicked", _ => $"{Say(field)} was clicked, but the cursor is not in it" };
        return o;
    }

    /// Before text or Enter goes out: is the cursor still in the field it is for? When it cannot be put there, nothing is
    /// typed and the model hears it. The same line once more goes through, for pages that listen to keys anywhere.
    void BackInField(Line l)
    {
        if (l.Verb != Verb.Type && !Enters(l) && !Edits(l)) return;
        if (_aim is not { } a || a.Window != Win32.GetForegroundWindow() || Environment.TickCount64 - a.At > 30_000) { _aim = null; return; }
        var there = CursorIn(a.Field, 3, out var at);
        if (there == false)
        {
            // Typing opened something with a button in it: then Enter is for that.
            if (Enters(l) && TakesNoText.Contains(at!.Role)) { _aim = null; return; }
            // It was in the field, and the page moved it on to the next one, as with the digits of a code. A page that takes the
            // cursor back to where it was before the click has not moved on.
            if (a.Was && TakesText(at!) && Elsewhere(at, a.Field) && (a.Typed || Mark(at) != a.Home)) { _aim = at!.Password ? null : a with { Field = at }; return; }
            there = Put(a.Field); // null: the field is gone, or nobody can tell. Then the page knows better
        }
        if (there != false) { _aim = a with { Was = a.Was || there == true, At = Environment.TickCount64 }; return; }
        _aim = null;
        Log.Write("cursor: it could not be put into the field, so nothing was typed");
        throw new LineException($"{NoField}: the cursor is not in {Say(a.Field)}, so nothing was {(l.Verb == Verb.Type ? "typed" : "pressed")}. Click the field again and then {(l.Verb == Verb.Type ? "type the text" : "press the key")}");
    }

    /// The same, and a second look. On a slow PC the news that the page has taken the cursor away comes late: when it is on
    /// nothing that takes text by now, it is put back once more.
    void Into(Line l)
    {
        BackInField(l);
        for (var i = 0; i < 2 && l.Verb == Verb.Type && _aim is { } a && Soon(uia.Focused, 250) is { } at && !TakesText(at) && !TakesNoText.Contains(at.Role) && Elsewhere(at, a.Field); i++) BackInField(l);
    }

    /// macOS now and then swallows what is typed right behind a shortcut. So the field is read before and after, and a model
    /// hears it when nothing changed. It is not typed again by itself: some apps never show others what is in their fields.
    string? Before(Line l, UiNode? at)
    {
        if (!Host.Mac && _aim is null || l.Verb != Verb.Type || at is not { IsField: true, Password: false }) return null;
        var now = Soon(() => Uia.ValueOf(at));
        if (now is not null && _aim is { Held: { } held } a && now != held && Mark(at) == Mark(a.Field)) _aim = a with { Shows = true };
        return now;
    }

    /// A page can take the cursor away without Windows saying so in time. Then the text went nowhere: the field shows what it
    /// showed before, and nothing has the cursor. Only when both are certain it is typed once more, into the field. When the
    /// cursor is in the field, that is certain only if the field was seen to show every change, and after a longer look.
    void Astray(Line l, string? was, Action again)
    {
        if (l.Verb != Verb.Type || _aim is not { } a) return;
        bool Arrives(int looks)
        {
            for (var i = 0; i < looks; i++) { if (!Untouched(was!, Soon(() => Uia.ValueOf(a.Field)), l.Text)) return true; Thread.Sleep(60); }
            return false;
        }
        if (was is null) { _aim = a with { Typed = true }; return; }
        if (Arrives(6)) { _aim = a with { Typed = true, Shows = true }; return; }
        var there = CursorIn(a.Field, 1, out var at);
        if (there == false)
        {
            if (Elsewhere(at, a.Field) && (TakesText(at!) || TakesNoText.Contains(at!.Role)) || Put(a.Field) != true) return;
        }
        else if (!a.Shows) return;
        else if (Arrives(16)) { _aim = a with { Typed = true }; return; }
        Log.Write(there == false ? "typing: the page had taken the cursor away, so the text went nowhere. It is typed again, into the field" : "typing: the text did not arrive, though the cursor is in the field. It is typed again");
        again();
        _aim = a with { Was = true, Typed = true, At = Environment.TickCount64 };
    }

    static JsonObject Arrived(JsonObject o, Line l, UiNode? at, string? was)
    {
        if (was is null || at is null) return o;
        for (var i = 0; i < 6; i++) { if (!Untouched(was, Soon(() => Uia.ValueOf(at)), l.Text)) return o; Thread.Sleep(60); }
        Log.Write("typing: the field shows the same text as before");
        o["keys"] = $"{Say(at)} still shows the same text as before. Look whether yours is there. If not, click the field and type it again";
        return o;
    }
    /// Text with Enter in it may be sent and gone already, so that says nothing.
    public static bool Untouched(string was, string? now, string text) => now == was && text.Trim().Length > 0 && !text.AsSpan().ContainsAny("\n\r\t") && !now.Contains(text.Trim());

    /// What Windows can say within a moment, or null: a slow app must not hold up the work.
    static T? Soon<T>(Func<T?> read, int ms = 400) where T : class
    {
        var t = Task.Run(() => { try { return read(); } catch (Exception e) when (e is UiaException or global::System.Runtime.InteropServices.COMException or InvalidCastException) { return null; } });
        return t.Wait(ms) ? t.Result : null;
    }

    /// Adds what the control that was clicked shows now: ticked or not, selected or not. So nobody has to guess it from
    /// a picture, and a second click does not undo the first.
    JsonObject Changed(JsonObject o, UiNode? on)
    {
        if (on is null) return o;
        Thread.Sleep(90);
        // The chats in a list are opened, not selected. "Is now not selected" would sound as if the click had failed.
        if (Soon(() => uia.StateNow(on)) is { } state && !(state == "not selected" && Uia.StateOf(on) == state)) o["element"] = new JsonObject { ["role"] = on.Role, ["title"] = on.Name, ["state"] = state };
        return o;
    }

    /// Text that is typed while a button has the keyboard goes nowhere, and the Enter after it presses that button. A model
    /// that sees "ok" believes it is written. So it hears it before anything happens. The same line once more goes through:
    /// some pages do listen to keys wherever they are.
    const string NoField = "no_field";
    static readonly HashSet<string> TakesNoText = ["button", "link", "tab", "checkbox", "radio", "slider"];
    string? _lost;

    UiNode? KeysGoTo(Line l, Func<UiNode?> focused)
    {
        var types = l.Verb == Verb.Type;
        if (!types && !PressesFocus(l)) { if (l.Verb != Verb.Move) _lost = null; return null; }
        var at = focused();
        var nowhere = at is { Password: false } && TakesNoText.Contains(at.Role);
        if (nowhere && (types ? l.Text.Trim().Length >= 3 && _lost != l.Text : _lost is not null))
        {
            _lost = types ? l.Text : null;
            throw new LineException($"{NoField}: {Say(at!)} has the keyboard, not a text field, so nothing was {(types ? "typed" : "pressed")}. Click the text field and {(types ? "type it again" : "type the text again")} there");
        }
        _lost = null;
        return at;
    }
    static string Say(UiNode n) => n.Name.Trim() is { Length: > 0 } s ? $"the {n.Role} \"{(s.Length > 60 ? s[..60] : s)}\"" : $"a {n.Role}";

    /// Says where the keys went, so that the wrong field is noticed at once.
    static JsonObject Went(JsonObject o, Line l, UiNode? at)
    {
        if (l.Verb == Verb.Click) { if (at is { Password: false, IsField: true } and not { Role: "document" }) o["keys"] = $"{Say(at)} has the cursor now, ready to type"; }
        else if (at is { Password: false }) o["keys"] = l.Verb == Verb.Type ? $"it went to {Say(at)}" : TakesNoText.Contains(at.Role) ? $"it pressed {Say(at)}" : null;
        return o;
    }

    // Background: inside the app, without moving the pointer or taking the keyboard

    static readonly HashSet<string> Pressable = ["button", "link", "tab", "menuitem", "row", "cell", "checkbox", "radio", "slider", "image", "text", "group"];

    static string Pick => Host.Mac ? "cmd" : "ctrl";
    /// Shortcuts of the computer itself: sent to one app alone they do nothing. On a Mac the same key is the one for the app's own.
    public static string? NotForAnApp(Line l)
    {
        if (l.Verb != Verb.Press) return null;
        var vk = l.Keys.Select(k => Keys.TryVk(k, out var v) ? v : (ushort)0).ToHashSet();
        if (!vk.Contains(0x5B) && !vk.Contains(0x5C)) return null;
        if (!Host.Mac) return "Windows-key shortcuts need Strike, the mode with the real keyboard";
        return vk.Contains(0x09) || vk.Contains(0x20) ? "cmd+tab and cmd+space belong to macOS and need Strike, the mode with the real keyboard" : null;
    }

    JsonObject Background(WireCommand c, Line l, List<InputEvent> events)
    {
        if (l.Verb is Verb.Hold or Verb.Release)
        {
            // Ctrl (on a Mac Command) for picking several list items works here too; every other key needs the real keyboard.
            if (l.Keys is not ["ctrl" or "control"] && !(Host.Mac && l.Keys is ["cmd" or "command"])) throw new LineException(Bad + $"only {Pick} can be held in Shadow (to pick several list items); other keys need Strike, the mode with the real keyboard");
            _ctrl = l.Verb == Verb.Hold;
            return Via("noop");
        }
        if (l.At is not null) return BackgroundPointer(c, l, events);

        var (pid, top) = KeyTarget();
        var front = InFront(pid);
        if (front) Into(l);
        GuardSecure(c, l, () =>
        {
            var (secret, why) = front ? (uia.FocusIsSecure(), "the field with the keyboard") : SecureIn(top);
            // Only kinds and names of apps, never what stands in a field.
            if (secret) Log.Write($"password check: {why}. Typing into {Processes.Name(pid)}, window {top}{(front ? ", in front" : $", in front is {(WindowList.Front() is { } f ? $"{Processes.Name(f.Pid)} {f.Hwnd}" : "nothing")}")}; clicked: {_clicked?.Role ?? "nothing readable"}, field: {_field?.Role ?? "none"}");
            return secret;
        });
        if ((front || Host.Mac) && NotForAnApp(l) is { } no) throw new LineException(no);
        if (front)
        {
            if (PressesFocus(l)) GuardPress(c, uia.Focused);
            else if (TypesPress(l)) GuardPress(c, Button);
            var at = KeysGoTo(l, () => Soon(uia.Focused, 250));
            var was = Before(l, at);
            void Send() => Poster.Drive(events, (_, _) => false, h => h != 0 && WindowList.OwnerOf(h).Pid == pid);
            Send();
            Astray(l, was, Send);
            Moved(l);
            return Arrived(Went(Via("pid-events"), l, at), l, at, was);
        }
        var to = KeysGoTo(l, () => _field ?? _clicked);
        if (l.Verb == Verb.Type && _field is { } f && !f.Password && f.Pid == pid && Uia.Append(f, l.Text)) return Went(Via("ax-value"), l, f);
        InputPoster.BackgroundKeys(events, _field is { Hwnd: not 0 } w && Win32.IsWindow(w.Hwnd) ? w.Hwnd : InputPoster.FocusIn(top));
        Moved(l);
        // The app has moved on to its next field by itself, and what is typed now goes there.
        if (l.Verb == Verb.Press && l.Keys.Contains("tab")) (_field, _clicked) = (null, null);
        return Went(Via("pid-events"), l, to);
    }

    (uint Pid, nint Top) KeyTarget()
    {
        if (cfg.PrivateMode)
        {
            var t = Target!.Value;
            var w = WindowList.All().FirstOrDefault(w => w.Pid == t.Pid && w.OnScreen && !WindowList.IsShell(w.Class)) ?? throw new LineException("off_target_window");
            return (t.Pid, w.Hwnd);
        }
        if (_acted is { } a && Win32.IsWindow(a.Top)) return a;
        if (WindowList.Front() is { } f && f.Pid != Processes.Self) return f;
        return LastFront is { } l && Win32.IsWindow(l.Hwnd) ? l : WindowList.Behind() ?? throw new LineException("no_target_app");
    }
    static bool InFront(uint pid) => WindowList.Front() is { } f && f.Pid == pid;

    (bool Secret, string Why) SecureIn(nint top)
    {
        if (_field is { } f) return (f.Password || Uia.IsPassword(f), "the field that was clicked");
        if (_clicked is { Password: true }) return (true, "what was clicked");
        // An app that is busy for a moment is asked again. Without an answer it counts as a password.
        var root = uia.Window(top);
        for (var i = 0; root is null && i < 8 && Win32.IsWindow(top); i++) { Thread.Sleep(60); root = uia.Window(top); }
        if (root is null) return (true, "its window could not be read");
        static bool Any(UiNode n) => n.Password ? n.Focused : n.Children.Any(Any);
        return (Any(root), "a password field in its window has the keyboard");
    }

    JsonObject BackgroundPointer(WireCommand c, Line l, List<InputEvent> events)
    {
        double x = events[0].X, y = events[0].Y;
        MakeWay(events);
        var h = Win32.WindowFromPoint(new POINT { X = (int)Math.Floor(x), Y = (int)Math.Floor(y) });
        if (h == 0) throw new LineException("off_target_window");
        if (Mine(h)) throw new LineException("off_target_window: that is Raptra itself");
        if (!Allowed(h)) throw new LineException("off_target_window: blocked by another app's window");
        var top = Win32.GetAncestor(h, 2);
        var pid = WindowList.OwnerOf(top).Pid;
        _acted = (pid, top);
        if (l.Verb == Verb.Move) return Via("noop");
        if (c.Confirmed && l.Verb is (Verb.Click or Verb.Double)) SameAsAsked(x, y);
        if (Presses(l)) GuardPress(c, () => uia.At(x, y));
        if (_ctrl)
        {
            if (l is not { Verb: Verb.Click, Button: MouseButton.Left, Count: 1 }) throw new LineException(Bad + $"with {Pick} held only list items can be clicked in Background");
            var item = uia.At(x, y);
            for (var up = 0; item is not null && up < 4 && !item.Can.HasFlag(Can.Select); up++) item = uia.Parent(item);
            if (item is null || Uia.SwitchSelected(item) is null) throw new LineException(Bad + $"that is not a list item that can be picked with {Pick} in Shadow; that needs Strike, the mode with the real mouse");
            return Changed(Via("ax-press"), item);
        }
        var before = InFront(pid) ? Soon(uia.Focused, 250) : null;
        if (l is { Verb: Verb.Click, Button: MouseButton.Left, Count: 1 } && Click(x, y, pid) is { } via)
        {
            _aim = null;
            if (_field is not { Password: false } f || f.Role == "document") return Went(via, l, _field);
            if (InFront(pid)) return Aimed(via, f, before);
            // Some apps come to the front by themselves when a field gets the cursor, a moment later. The field is known then.
            _aim = new(f, top, false, Environment.TickCount64) { Held = Soon(() => Uia.ValueOf(f)) };
            return Went(via, l, _field);
        }
        if (l.Verb is Verb.Click or Verb.Double) { _clicked = uia.At(x, y); _field = _clicked is { IsField: true } or { Password: true } ? _clicked : null; }
        InputPoster.BackgroundPointer(events, w => WindowList.OwnerOf(Win32.GetAncestor(w, 2)).Pid == pid);
        return Via("pid-events");
    }

    JsonObject? Click(double x, double y, uint pid)
    {
        var hit = uia.At(x, y);
        (_clicked, _field) = (hit, null);
        if (hit is null) return null;
        var n = hit;
        for (var up = 0; n is not null && up < 4; up++, n = uia.Parent(n))
        {
            if (n.Role == "window" || (n.Role == "document" && up > 0)) break;
            if (n.Password || n.IsField)
            {
                _field = n;
                if (InFront(pid) && Uia.Focus(n)) return Via("ax-focus");
                // Behind another window: remember it. Typing goes to it without taking the focus.
                if (n.Hwnd != 0 || n.Password || !n.Can.HasFlag(Can.Value)) return null;
                return Via("ax-focus");
            }
            // Only something about as big as what was hit: a click on a card's text may press
            // the card, but never the whole list around it.
            if (up > 0 && n.Rect.W * n.Rect.H > Math.Max(hit.Rect.W * hit.Rect.H * 40, 60_000)) break;
            if (!n.Enabled) throw new LineException("element_disabled");
            if (Pressable.Contains(n.Role) && (n.Can & (Can.Invoke | Can.Toggle | Can.Select | Can.Expand)) != 0 && uia.Press(n, x) is { } via)
                return Changed(new() { ["via"] = via, ["element"] = new JsonObject { ["role"] = n.Role, ["title"] = n.Name } }, (n.Can & (Can.Toggle | Can.Select)) != 0 ? n : null);
        }
        return null;
    }

    // Element lines: `press #4`, `type #7 "text"` (Private mode)

    JsonObject Element(WireCommand c, Line l, bool dry)
    {
        if (Target is not { } t || !cfg.PrivateMode) throw new LineException("no_target_app");
        if (c.ElementN is not { } n || c.Table is null) throw new LineException("element line without a table");
        if (n != l.N) throw new LineException("element id differs from the table reference");
        var old = Row(c.Table, n) ?? throw new LineException("stale_target");
        var map = Latest ?? throw new LineException("no_frame_mapping");
        var windows = WindowList.All().Where(w => w.Pid == t.Pid && w.OnScreen && !WindowList.IsShell(w.Class)).ToList();
        // Read again right before acting: it must still be the element the brain chose.
        var now = Uia.Table(uia.Tree(windows), t.Pid, map).Rows.FirstOrDefault(old.Same) ?? throw new LineException("stale_target");
        var secure = now.Role == Uia.SecureRole;
        if (!now.Enabled && l.Verb != Verb.FocusElement) throw new LineException("element_disabled");
        var info = new JsonObject { ["role"] = now.Role, ["title"] = now.Title, ["label"] = now.Label };
        overlay.FlyTo(now.Node.Rect.X + now.Node.Rect.W / 2, now.Node.Rect.Y + now.Node.Rect.H / 2);
        if (dry) return new() { ["via"] = "dry-run", ["planned"] = Strings([$"ax {l.Verb switch { Verb.PressElement => "press", Verb.FocusElement => "focus", _ => "insert" }} #{n}"]), ["element"] = info };

        if (l.Verb == Verb.PressElement) GuardPress(c, () => now.Node);
        var front = InFront(t.Pid);
        if (cfg.Mode == Mode.Drive && !front && windows.Count > 0) front = Win32.Activate(windows[0].Hwnd) && InFront(t.Pid);
        var top = windows.Count > 0 ? windows[0].Hwnd : 0;
        _acted = (t.Pid, top);
        _clicked = null;
        JsonObject Done(string via) => new() { ["via"] = via, ["element"] = info };

        if (l.Verb == Verb.TypeElement)
        {
            if (secure && !c.Confirmed) throw new LineException(SecureField);
            if (!secure && now.Role != "document" && Uia.Append(now.Node, l.Text)) { _field = now.Node; return Done("ax-value"); }
            if (!front)
            {
                if (secure || now.Node.Hwnd == 0) throw new LineException(BackgroundFocus);
                InputPoster.BackgroundKeys(Planner.Plan(l with { Verb = Verb.Type }, map), now.Node.Hwnd);
                return Done("pid-events");
            }
            if (!Uia.Focus(now.Node)) throw new LineException(c.AxOnly ? "ax_focus_failed" : "off_target_element");
            _field = now.Node;
            Poster.Drive(Planner.Plan(l with { Verb = Verb.Type }, map), (_, _) => false, h => h != 0 && WindowList.OwnerOf(h).Pid == t.Pid);
            return Done(cfg.Mode == Mode.Drive ? "hid-events" : "pid-events");
        }
        if (l.Verb == Verb.FocusElement || secure || now.Node.IsField)
        {
            _field = now.Node;
            if (!front)
            {
                if (secure || !now.Node.Can.HasFlag(Can.Value)) throw new LineException(BackgroundFocus);
                return Done("ax-focus");
            }
            return Uia.Focus(now.Node) ? Done("ax-focus") : throw new LineException("ax_focus_failed");
        }
        return uia.Press(now.Node) is { } via ? Done(via) : throw new LineException("element has no press action");
    }

    /// What is on the screen to press, read and pick from, for Live's search. Password managers answer nothing, and
    /// neither does a window that could not be read (Failed).
    public (string? App, JsonArray Rows, List<long[]> Windows, Mapping Map, bool Failed)? Elements()
    {
        if (Latest is not { } map || Within() is not { } from) return null;
        var roots = new List<(UiNode, int, Func<double, double, bool>)>();
        foreach (var (w, layer) in from)
            if (uia.Window(w.OwnerHwnd) is { } n && (!cfg.PrivateMode || n.Pid == Target?.Pid))
                roots.Add((n, layer, cfg.PrivateMode ? (_, _) => true : (x, y) => Lands(w.Hwnd, x, y)));
        return (Processes.Name(from[^1].W.Pid), Uia.Listing(roots, map), [.. from.Select(f => map.ToFrame(f.W.Rect))], map, roots.Count == 0);
    }

    /// Scrolls a list to the item with this name (see Uia.Reveal).
    public bool? Reveal(string name)
    {
        if (cfg.Mode is not (Mode.Background or Mode.Drive) || Within() is not { } from) return null;
        bool? found = null;
        foreach (var (w, _) in from)
            if (uia.Window(w.OwnerHwnd) is { } n && (!cfg.PrivateMode || n.Pid == Target?.Pid) && Uia.Reveal(n, name) is { } r) { if (r) return true; found = false; }
        return found;
    }

    /// The windows Live may look at now, the topmost first.
    List<(AppWindow W, int Layer)>? Within()
    {
        var all = WindowList.All();
        List<(AppWindow W, int Layer)> from = [];
        if (cfg.PrivateMode) { if (Target is { } t) from = [.. all.Where(w => w.Pid == t.Pid && w.OnScreen && !WindowList.IsShell(w.Class)).Select(w => (w, 0))]; }
        else
        {
            var front = WindowList.Front() is { } fr && fr.Pid != Processes.Self ? fr.Hwnd : LastFront is { } l && Win32.IsWindow(l.Hwnd) ? l.Hwnd : WindowList.Behind()?.Hwnd ?? 0;
            // In Background the agent may work in a window beside or behind the one the user has in front. In Drive it
            // is always the front one, whatever it worked in before.
            var mine = cfg.Mode == Mode.Background && _acted is { } a && a.Top != front && Win32.IsWindow(a.Top) && Environment.TickCount64 - _actedAt < 60_000 ? a.Top : 0;
            var main = mine != 0 ? mine : front;
            var owner = all.FirstOrDefault(w => w.Hwnd == main)?.Pid;
            foreach (var w in all.Where(w => w.OnScreen))
            {
                if (w.Hwnd == main) break;
                // An open menu, a drop-down or a dialog is a window of its own on top.
                if (w.Pid == owner && w.Hwnd != front && !WindowList.IsShell(w.Class)) from.Add((w, 2));
            }
            foreach (var h in (nint[])[main, front]) if (h != 0 && from.All(f => f.W.Hwnd != h) && all.FirstOrDefault(w => w.Hwnd == h && w.OnScreen) is { } w) from.Add((w, h == main ? 1 : 0));
        }
        if (from.Count == 0 || (cfg.HidePasswordManagers && from.Any(f => PasswordManagers.Is(Processes.Exe(f.W.Pid), f.W.Title)))) return null;
        return from;
    }

    /// Would a click there reach this window? Raptra's own windows step aside first.
    bool Lands(nint window, double x, double y)
    {
        var h = Win32.WindowFromPoint(new POINT { X = (int)Math.Floor(x), Y = (int)Math.Floor(y) });
        return h != 0 && (Win32.GetAncestor(h, 2) is var top && (top == window || h == window) || Mine(h));
    }
}
