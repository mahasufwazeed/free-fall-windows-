using Raptra.Agent;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.Tests;

/// Show it once: how a control is told apart, and what is written down of what a user does. On a screen made of paper.
static class Watched
{
    public static void Run(Action<string, bool, object?> check) { Told(check); Shown(check); }

    static UiNode N(string role, string name, double x, double y, double w = 80, double h = 20, Can can = Can.None) => new() { Role = role, Name = name, Enabled = true, Rect = new(x, y, w, h), Can = can, Pid = 7 };

    static void Told(Action<string, bool, object?> check)
    {
        UiNode save = N("button", "Save", 300, 400), anna = N("row", "Anna Berg, Monday, Hello", 0, 100, 400, 40), ben = N("row", "Ben Ode, Tuesday, Hi", 0, 140, 400, 40),
            editAnna = N("button", "Edit", 320, 110), editBen = N("button", "Edit", 320, 150), nameless = N("button", "", 250, 20, 24, 24), search = N("field", "Search", 40, 20, 200), street = N("field", "", 120, 220, 200), city = N("field", "", 120, 250, 200);
        List<UiNode> all = [search, nameless, anna, N("text", "Anna Berg", 10, 102), editAnna, ben, N("text", "Ben Ode", 10, 142), editBen, N("text", "Street", 40, 220, 60), street, N("text", "City", 40, 250, 60), city, save, N("text", "Save", 310, 402, 40), N("text", "Total", 10, 300), N("text", "Total", 10, 330)];
        string Of(UiNode n) => Spots.Of(n, all)?.ToString() ?? "";
        check("a button is told by its name", Of(save) == "“Save”", Of(save));
        check("one of several, by its row", Of(editBen) == "“Edit” next to “Ben Ode”" && Of(editAnna) == "“Edit” next to “Anna Berg”", $"{Of(editBen)} / {Of(editAnna)}");
        check("a field without a name, by the words before it", Of(street) == "the field next to “Street”" && Of(city) == "the field next to “City”", $"{Of(street)} / {Of(city)}");
        check("a long row, by its beginning", Of(anna) == "“Anna Berg”", Of(anna));
        check("a button without a name is told by something", Spots.Of(nameless, all) is { } s && ReferenceEquals(Spots.Find(all, s.Name, s.Near, false), nameless), Of(nameless));
        check("each of them is found again", all.Where(n => n.Role is "button" or "field").All(n => Spots.Of(n, all) is { } t && ReferenceEquals(Spots.Find(all, t.Name, t.Near, t.Field), n)), null);
        check("in two places at once is nowhere", Spots.Find(all, "", "Total", false) is null, null);
        check("what is not there is not told", Spots.Of(N("button", "Gone", 1, 1), all) is null && Spots.Find(all, "Edit", "Carla", false) is null, null);
        // Moved, and with others above: the words still lead to the right one.
        List<UiNode> later = [N("row", "Zoe Lang, now", 0, 100, 400, 40), N("text", "Zoe Lang", 10, 102), N("button", "Edit", 320, 110), .. all.Select(n => N(n.Role, n.Name, n.Rect.X, n.Rect.Y + 40, n.Rect.W, n.Rect.H))];
        check("also when something new came in above", Spots.Find(later, "Edit", "Ben Ode", false)?.Rect.Y == 190, Spots.Find(later, "Edit", "Ben Ode", false)?.Rect.Y);
    }

    /// A window made of paper: what is clicked and written changes it.
    sealed class Paper : ISight
    {
        public List<UiNode> All = [];
        public Dictionary<UiNode, UiNode> Up = [];
        public Dictionary<UiNode, string> Text = [];
        public UiNode? Has;
        public string Name = "Members";
        public UiNode? At(double x, double y) => All.Where(n => n.Rect.Contains(x, y)).MinBy(n => n.Rect.W * n.Rect.H);
        public UiNode? Parent(UiNode n) => Up.GetValueOrDefault(n);
        public UiNode? Focused() => Has;
        public string? Value(UiNode n) => n.Password ? null : Text.GetValueOrDefault(n);
        public List<UiNode> Scene() => [.. All.Where(n => !n.Password)];
        public string App(UiNode n) => Name;
        public bool Aside(UiNode n) => n.Pid == 1;
    }

    sealed class Hand(Paper p, Pupil pupil)
    {
        long _t = 1000;
        public void Click(UiNode n, int button = 0, string mods = "", int times = 1, (double X, double Y)? to = null)
        {
            double x = n.Rect.X + n.Rect.W / 2, y = n.Rect.Y + n.Rect.H / 2;
            for (var i = 0; i < times; i++)
            {
                pupil.Take(new(UserEventKind.MouseDown, "", x, y, button, mods, _t += i == 0 ? 900 : 200));
                if (Spots.Takes(n) || n.Password) p.Has = n; else if (n.Role is "button" or "row" or "checkbox") p.Has = n; else if (p.Up.TryGetValue(n, out var up)) p.Has = up;
                pupil.Take(new(UserEventKind.MouseUp, "", to?.X ?? x, to?.Y ?? y, button, mods, _t += 60));
            }
            pupil.Look(p.Scene());
        }
        public void Key(string k, string mods = "", Action? does = null)
        {
            // What Enter does shows while the pupil waits for it.
            if (k == "enter") pupil.Wait = () => { does?.Invoke(); does = null; };
            pupil.Take(new(UserEventKind.KeyDown, k, 0, 0, 0, mods, _t += 70));
            does?.Invoke();
            pupil.Take(new(UserEventKind.KeyUp, k, 0, 0, 0, mods, _t += 30));
        }
        public void Type(string text) { foreach (var c in text) Key(char.IsAsciiLetterOrDigit(c) ? c.ToString().ToLowerInvariant() : c == ' ' ? "space" : "", "", () => p.Text[p.Has!] += c); }
        public void Instead(string text) { Key("a", "ctrl"); p.Text[p.Has!] = ""; Type(text); }
    }

    static void Shown(Action<string, bool, object?> check)
    {
        UiNode name = N("field", "Full name", 100, 40, 200), city = N("field", "", 100, 70, 200), notes = N("field", "Notes", 100, 100, 200, 60), secret = N("field", "Code", 100, 170, 200), save = N("button", "Save", 100, 300), row = N("row", "Anna Berg, Monday, Hello there and more of it", 0, 400, 400, 40),
            words = N("text", "Anna Berg", 10, 402), kind = N("combobox", "Kind", 100, 200, 120), item = N("row", "Standard", 100, 220, 120), card = N("field", "Card number", 100, 240, 200), own = N("button", "Done", 700, 10), canvas = N("group", "", 500, 300, 200, 200), pic = N("image", "", 520, 320, 20, 20);
        (secret.Password, own.Pid) = (true, 1);
        (Paper P, Pupil L, Hand H) New()
        {
            var p = new Paper { All = [name, N("text", "City", 40, 70, 50), city, notes, secret, save, row, words, kind, item, card, own, canvas, pic], Up = { [words] = row, [pic] = canvas }, Text = { [name] = "", [city] = "", [notes] = "Old. ", [kind] = "Pick one", [card] = "" } };
            var l = new Pupil(p, k => k == "ctrl+shift+space", false) { Wait = () => { } };
            l.Look(p.Scene());
            return (p, l, new(p, l));
        }
        void Is(string what, Action<Paper, Pupil, Hand> does, params string[] lines)
        {
            var (p, l, h) = New();
            does(p, l, h);
            var got = l.End();
            check(what, got.Lines.SequenceEqual(lines), string.Join(" / ", got.Lines) + (got.Left.Count > 0 ? $"  [{string.Join(" | ", got.Left)}]" : ""));
        }
        void Left(string what, Action<Paper, Pupil, Hand> does, string note, int lines = 0)
        {
            var (p, l, h) = New();
            does(p, l, h);
            var got = l.End();
            check(what, got.Left.Exists(x => x.Contains(note)) && got.Lines.Count == lines && !string.Join(" ", got.Lines.Concat(got.Left)).Contains("hunter2"), string.Join(" / ", got.Lines) + $"  [{string.Join(" | ", got.Left)}]");
        }
        Is("a form: what is written, not how", (p, _, h) => { h.Click(name); h.Type("Anna Berg"); h.Key("tab", "", () => p.Has = city); h.Type("Bonn"); h.Click(save); }, "open “Members”", "fill “Full name” with “Anna Berg”", "fill the field next to “City” with “Bonn”", "click “Save”");
        Is("what is corrected is written once", (p, _, h) => { h.Click(name); h.Type("Anan"); h.Click(save); h.Click(name); h.Instead("Anna"); }, "open “Members”", "fill “Full name” with “Anan”", "click “Save”", "fill “Full name” with “Anna”");
        Is("text behind what was there", (p, _, h) => { h.Click(notes); h.Type("Paid"); h.Click(save); }, "open “Members”", "add “Paid” to “Notes”", "click “Save”");
        Is("the same words once more are meant as well", (p, _, h) => { p.Text[name] = "Anna Berg"; h.Click(name); h.Instead("Anna Berg"); h.Click(save); }, "open “Members”", "fill “Full name” with “Anna Berg”", "click “Save”");
        Is("copying them out is no step", (p, _, h) => { p.Text[name] = "Anna Berg"; h.Click(name); h.Key("a", "ctrl"); h.Key("c", "ctrl"); h.Key("right"); h.Click(save); }, "open “Members”", "click “Save”");
        Is("a look into a field is no step", (_, _, h) => { h.Click(name); h.Click(save); }, "open “Members”", "click “Save”");
        Is("pasted text, too", (p, _, h) => { h.Click(name); h.Key("v", "ctrl", () => p.Text[name] = "Ben Ode"); h.Click(save); }, "open “Members”", "fill “Full name” with “Ben Ode”", "click “Save”");
        Is("Enter sends", (p, _, h) => { h.Click(name); h.Type("Anna"); h.Key("enter", "", () => p.Text[name] = ""); }, "open “Members”", "fill “Full name” with “Anna”", "press enter");
        Is("Enter begins a line", (p, _, h) => { h.Click(notes); h.Key("enter", "", () => p.Text[notes] += "\r"); h.Type("Two"); h.Click(save); }, "open “Members”", "add “⏎Two” to “Notes”", "click “Save”");
        Is("two quick clicks open", (_, _, h) => h.Click(words, times: 2), "open “Members”", "double-click “Anna Berg”");
        Is("on a button they are two presses", (_, _, h) => h.Click(save, times: 2), "open “Members”", "click “Save”", "click “Save”");
        Is("the right button", (_, _, h) => h.Click(words, 1), "open “Members”", "right-click “Anna Berg”");
        Is("a choice from a list is clicks", (p, _, h) => { h.Click(kind); h.Click(item); p.Text[kind] = "Standard"; h.Click(save); }, "open “Members”", "click “Kind”", "click “Standard”", "click “Save”");
        Is("shortcuts, but not Raptra's own", (_, _, h) => { h.Click(save); h.Key("s", "ctrl"); h.Key("space", "ctrl+shift"); h.Key("f5"); }, "open “Members”", "click “Save”", "press ctrl+s", "press f5");
        Is("the space bar presses a button", (p, _, h) => { p.Has = save; h.Key("space"); }, "open “Members”", "click “Save”");
        Is("another app is opened first", (p, _, h) => { h.Click(save); p.Name = "Word"; h.Click(save); }, "open “Members”", "click “Save”", "open “Word”", "click “Save”");
        Is("Raptra's own windows are no step", (_, _, h) => { h.Click(save); h.Click(own); }, "open “Members”", "click “Save”");
        Is("the last field counts though nobody left it", (_, _, h) => { h.Click(save); h.Click(name); h.Type("Zoe"); }, "open “Members”", "click “Save”", "fill “Full name” with “Zoe”");
        Left("a password is never kept", (p, _, h) => { h.Click(secret); foreach (var c in "hunter2") h.Key(c.ToString()); }, "A password");
        Left("nor the number of a card", (p, _, h) => { h.Click(card); h.Type("4111"); h.Click(save); }, "You fill it in yourself", 2);
        Left("dragging is told and not done", (_, _, h) => { h.Click(save); h.Click(words, to: (300, 90)); }, "Dragging", 2);
        Left("a click on something without a name", (_, _, h) => { h.Click(save); h.Click(pic); }, "no name", 2);
        Left("deleting stays with the user", (p, _, h) => { h.Click(words); h.Key("delete"); }, "deleting", 2);
        Left("text that cannot be read", (p, _, h) => { p.Text.Remove(name); h.Click(name); h.Key("a"); h.Click(save); }, "does not say what is in it", 2);
        {
            var (p, l, h) = New();
            for (var i = 0; i < 30; i++) h.Click(save);
            var got = l.End();
            check("it ends at the most steps there are", got.Lines.Count == Lesson.Most && got.Left.Exists(x => x.Contains("after step")), got.Lines.Count);
            check("every line can be read again", got.Lines.Skip(1).All(x => Lesson.Read(x, _ => null) is not null), null);
        }
        {
            // The window was not looked at yet: which of the two is meant shows with the next look.
            var p = new Paper { All = [N("text", "Anna Berg", 10, 100), N("button", "Edit", 200, 100), N("text", "Ben Ode", 10, 140), N("button", "Edit", 200, 140)] };
            var l = new Pupil(p, _ => false, false);
            new Hand(p, l).Click(p.All[3]);
            check("a click before the first look is told by the next one", l.End().Lines is [_, "click “Edit” next to “Ben Ode”"], null);
        }
    }
}
