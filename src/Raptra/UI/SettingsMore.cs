using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Raptra.Agent;
using Raptra.Core;

namespace Raptra.UI;

/// The pages for the memory and for workflows.
public sealed partial class SettingsWindow
{
    /// What only Raptra itself understands: these go with the commands on the Voice page.
    public static readonly (string What, string Words)[] OwnSayings =
    [
        ("Memory", "“remember that I use Edge”, “what do you remember?”, “forget about the old address”, “what did I do yesterday?”"),
        ("Contacts", "“message Anna on WhatsApp: I am on my way”, “call Ravi”, “what is Anna's number?”, “Priya's number is 98765 43210”"),
        ("Your phone", "“send this to my phone”, “send the newest download to my phone”, “send rent.pdf to my phone”, “send a screenshot to my phone”"),
        ("Workflows", "“run good morning”, “save this as a workflow called invoices”, “run good morning every weekday at 8:30”"),
        ("Long tasks", "“continue the task” goes on where it stopped."),
        ("Tamil", "“நோட்பேட் ஓபன் பண்ணு”, “வால்யூம் 40 வை”, “யூடியூப்ல இளையராஜா பாட்டு தேடு”, “கீழே போ”, “இப்பவே பண்ணு”, “volume kammi pannu”"),
    ];

    // Memory

    void MemoryPage()
    {
        var m = Section("Memory");
        Toggle(m, "Remember", "What you ask for, how it went, what you talk about in Live and what you tell Raptra. It is kept on this PC. Only what fits a request goes along with it to your model, the Live model too.", S.MemoryOn, x => { S.MemoryOn = x; _app.Save(); _app.MemorySwitched(); Fill(); });
        Toggle(m, "Notice habits", "When you ask for the same thing at the same time on several days, Raptra offers to do it by itself. It looks only at your history on this PC, and nothing happens without your yes.", S.NoticeHabits, x => { S.NoticeHabits = x; _app.Save(); _app.HabitsSwitched(); });
        var n = _app.Memory.Count;
        if (!S.MemoryOn && n == 0) return;
        var (damaged, restored) = _app.Memory.Repaired;
        Add(m, Row(n == 1 ? "1 thing kept" : $"{n:N0} things kept", (S.MemoryOn ? "Each one is on the disk the moment it happens, with a checksum, and there is a copy from every day." : "Nothing new is kept, and nothing goes along with requests. What is here stays until you delete it.")
            + (damaged > 0 ? $" At the last start {(damaged == 1 ? "1 line was" : $"{damaged} lines were")} damaged; {restored} came back from the copy." : ""), null));

        // Words heard wrong and tasks that never began teach nothing, and only get in the way.
        var thin = _app.Memory.Thinned;
        if (thin.Count > 0)
        {
            Button tidy = null!;
            var shown = false;
            tidy = Ui.Button("Tidy up", () =>
            {
                if (shown) { _app.Forget(thin.Select(x => x.Id)); Fill(); return; }
                shown = true;
                tidy.Content = thin.Count == 1 ? "Delete this one" : $"Delete these {thin.Count}";
                m.Children.Add(Ui.Text(string.Join(" · ", thin.Take(40).Select(x => x.Text.Length > 40 ? x.Text[..40] + "…" : x.Text)) + (thin.Count > 40 ? " …" : ""), "Note", new(0, 8, 0, 0)));
            });
            Add(m, Row(thin.Count == 1 ? "1 thing says nothing" : $"{thin.Count} things say nothing", "Single words and tasks that were stopped at once. They no longer go along with requests. You see them before they are deleted.", tidy));
        }

        var f = Section("What you told Raptra");
        var fact = Named(new TextBox { MaxLength = Memory.MaxText }, "Something to remember");
        var add = Ui.Button("Remember", () => { }, "ButtonBase", new(6, 0, 0, 0));
        DockPanel.SetDock(add, Dock.Right);
        var note = Ui.Text("For example: I use Edge. My manager is Priya. Write mails short and polite.", "Note", new(0, 6, 0, 0));
        void Tell()
        {
            if (fact.Text.Trim().Length == 0) return;
            if (_app.Memory.Tell(fact.Text) is null) { note.Text = "Passwords, codes and keys are not kept."; return; }
            _app.MemorySwitched();
            Fill();
        }
        add.Click += (_, _) => Tell();
        fact.KeyDown += (_, e) => { if (e.Key == Key.Enter) Tell(); };
        if (S.MemoryOn) f.Children.Add(Ui.Column(new DockPanel { Children = { add, fact } }, note));
        var facts = _app.Memory.Facts;
        foreach (var x in facts.Take(100)) Add(f, Kept(x, f));
        if (facts.Count == 0 && !S.MemoryOn) f.Children.Add(Ui.Text("Nothing yet.", "Note"));

        var t = Section("What you did together");
        var find = Named(new TextBox(), "Search the memory");
        var hint = Ui.Text("Search", "Note", new(10, 0, 0, 0));
        (hint.IsHitTestVisible, hint.VerticalAlignment) = (false, VerticalAlignment.Center);
        var list = Ui.Column();
        list.Margin = new(0, 10, 0, 0);
        t.Children.Add(new Grid { Children = { find, hint } });
        t.Children.Add(list);
        void Show()
        {
            hint.Visibility = find.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            list.Children.Clear();
            var some = find.Text.Trim().Length > 0 ? _app.Memory.Find(find.Text, 30).Where(x => !x.Fact).ToList() : [.. _app.Memory.Tasks.Take(30)];
            foreach (var x in some) Add(list, Kept(x, list));
            if (some.Count == 0) list.Children.Add(Ui.Text(find.Text.Length > 0 ? "Nothing like that." : "Nothing yet.", "Note"));
        }
        find.TextChanged += (_, _) => Show();
        Show();

        if (n == 0) return;
        var d = Section("Start over");
        Button all = null!;
        var sure = false;
        all = Ui.Button("Forget everything", () => { if (!sure) { sure = true; all.Content = "Really forget everything?"; return; } _app.ForgetAll(); Fill(); });
        Add(d, Row("Delete all of it", "From this PC, the copies and what was said in Live, too. This cannot be undone.", all));
    }

    DockPanel Kept(Note n, StackPanel from)
    {
        DockPanel row = null!;
        var x = Ui.Button("\uE711", () =>
        {
            _app.Forget(n.Id);
            // The line above goes, too.
            var i = from.Children.IndexOf(row);
            from.Children.RemoveAt(i);
            if (i > 0 && from.Children[i - 1] is Border { Height: 1 } line) from.Children.Remove(line);
        }, "IconButton");
        (x.ToolTip, x.FontSize, x.Width, x.Height, x.MinHeight) = ("Forget this", 11, 28, 28, 28);
        AutomationProperties.SetName(x, $"Forget: {n.Text}");
        if (n.Fact)
        {
            // What the user told Raptra can be corrected on the spot.
            var pen = Ui.Button("\uE70F", () =>
            {
                var i = from.Children.IndexOf(row);
                var box = Named(new TextBox { Text = n.Text, MaxLength = Memory.MaxText }, $"Change: {n.Text}");
                var wrong = Ui.Text("", "Note", new(0, 4, 0, 0));
                void Keep() { if (box.Text.Trim().Length == 0) return; if (!_app.Memory.Change(n.Id, box.Text)) { wrong.Text = "Passwords, codes and keys are not kept."; return; } _app.MemorySwitched(); Fill(); }
                var save = Ui.Button("Save", Keep, "Primary", new(6, 0, 0, 0));
                DockPanel.SetDock(save, Dock.Right);
                box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Keep(); else if (e.Key == Key.Escape) { e.Handled = true; Fill(); } };
                from.Children.RemoveAt(i);
                from.Children.Insert(i, Ui.Column(new DockPanel { Children = { save, box } }, wrong));
                box.Focus();
                box.SelectAll();
            }, "IconButton");
            (pen.ToolTip, pen.FontSize, pen.Width, pen.Height, pen.MinHeight) = ("Change this", 11, 28, 28, 28);
            AutomationProperties.SetName(pen, $"Change: {n.Text}");
            return Row(n.Text, Ui.Ago(n.At), Ui.Row(pen, x)) is var line ? row = line : row;
        }
        var sub = n.Fact ? Ui.Ago(n.At) : $"{(n.Kind == "talk" ? "Said in Live" : n.Worked ? n.Live ? "Worked, in Live" : "Worked" : "Did not work")} · {Ui.Ago(n.At)}{(n.Times > 1 ? $" · {n.Times} times" : "")}{(n.Result is { } r ? $"\n{(r.Length > 200 ? r[..200] + "…" : r)}" : "")}";
        row = Row(n.Text, sub, x);
        AutomationProperties.SetName(x, $"Forget: {n.Text}");
        return row;
    }

    // Workflows

    Workflow? _editing;
    /// A new workflow from something that worked, to look over and name.
    public static void New(AppState app, string name, List<string> steps)
    {
        app.OpenSettings("Workflows");
        if (_open is not { } w) return;
        w._editing = new() { Name = name.Length > Workflow.MaxName ? "" : name, Steps = [.. steps] };
        w.Fill();
    }

    void Flows()
    {
        if (_editing is { } e) { Edit(e); return; }
        var all = _app.Workflows.All;
        var s = Section("Your workflows");
        Add(s, Row("Several things under one name", "Say or type “run” and the name, click it in the deck, or let it run at its time. Clear commands need no model; everything else is done by the model you picked.",
            Ui.Button("New workflow", () => { _editing = new(); Fill(); }, "Primary")));
        foreach (var w in all)
        {
            var run = Ui.Button("Run", () => _app.Run(w));
            AutomationProperties.SetName(run, $"Run {w.Name}");
            var edit = Ui.Button("Edit", () => { _editing = new() { Id = w.Id, Name = w.Name, Steps = [.. w.Steps], Timed = w.Timed, Time = w.Time, Days = [.. w.Days], Came = w.Came, Ran = w.Ran, Worked = w.Worked, Last = w.Last }; Fill(); }, "Ghost", new(4, 0, 0, 0));
            AutomationProperties.SetName(edit, $"Edit {w.Name}");
            var last = w.Last is { } why && !w.Worked ? $"\n{(why.StartsWith("Missed") ? "" : "Last time: ")}{why}" : w.Ran is { } ran ? $"\nWorked {Ui.Ago(ran)}" : "";
            Add(s, Row(w.Name, $"{string.Join(" › ", w.Steps.Select(x => x.Length > 50 ? x[..50] + "…" : x))}\n{w.When()}{last}", Ui.Row(run, edit)));
        }
        var more = Workflows.Examples.Where(x => _app.Workflows.Named(x.Name) is null).ToList();
        if (more.Count == 0) return;
        var ex = Section("To begin with");
        foreach (var (name, what, steps) in more)
        {
            var add = Ui.Button("Add", () => { _app.Workflows.All.Add(new() { Name = name, Steps = [.. steps] }); _app.SaveFlows(); Fill(); });
            AutomationProperties.SetName(add, $"Add {name}");
            Add(ex, Row(name, what, add));
        }
    }

    void Edit(Workflow w)
    {
        var isNew = !_app.Workflows.All.Any(x => x.Id == w.Id);
        var s = Section(isNew ? "New workflow" : "Change the workflow");
        var name = Named(new TextBox { Text = w.Name, MaxLength = Workflow.MaxName, Width = 260 }, "Name");
        name.TextChanged += (_, _) => w.Name = name.Text.Trim();
        Add(s, Row("Name", "Short, and easy to say.", name));

        var steps = Named(new TextBox { Text = string.Join("\n", w.Steps), AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 130, MaxHeight = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Top, Margin = new(0, 8, 0, 6) }, "Steps, one a line");
        var who = Ui.Text("", "Note");
        var later = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        async void Look()
        {
            later.Stop();
            var lines = Workflow.Lines(steps.Text);
            if (lines.Count == 0) { who.Text = "For example: open Gmail. Then on the next line: tell me who wrote to me today."; return; }
            var model = await System.Threading.Tasks.Task.Run(() => lines.Where(_app.NeedsModel).ToList());
            who.Text = Host.Here(model.Count == 0 ? "All of it is done at once on this PC, without a model."
                : $"{(model.Count == lines.Count ? "The model does all of it" : $"The model does {string.Join(", ", model.Select(l => $"“{(l.Length > 40 ? l[..40] + "…" : l)}”"))}. The rest is done at once on this PC")}.");
        }
        later.Tick += (_, _) => Look();
        steps.TextChanged += (_, _) => { w.Steps = Workflow.Lines(steps.Text); later.Stop(); later.Start(); };
        Add(s, Ui.Column(Ui.Text("Steps, one a line"), Ui.Text("Write them as you would say them. They are done from top to bottom. When one does not work, the rest waits.", "Note", new(0, 2, 0, 0)), steps, who));
        Look();

        var time = Section("When");
        Toggle(time, "Run by itself", "While Raptra is on and the PC is not locked. You see it 10 seconds before; Esc Esc stops it. What asks first still asks, and no answer means no.", w.Timed, on => { w.Timed = on; if (on && w.Days.Count == 0) w.Days = [.. Workflow.Everyday[..5]]; Fill(); });
        if (w.Timed)
        {
            var (h, min) = (w.Time[..2], w.Time[3..]);
            void Set() => w.Time = $"{h}:{min}";
            Add(time, Row("Time", null, Ui.Row(Named(Combo(Enumerable.Range(0, 24).Select(x => ($"{x:00}", $"{x:00}")), h, x => { h = x; Set(); }, 64), "Hour"), Ui.Text(":", "Strong", new(5, 6, 5, 0)),
                Named(Combo(Enumerable.Range(0, 12).Select(x => $"{x * 5:00}").Append(min).Distinct().Order().Select(x => (x, x)), min, x => { min = x; Set(); }, 64), "Minute"))));
            var days = Ui.Row();
            foreach (var d in Workflow.Everyday)
            {
                var b = Ui.Button(d.ToString()[..2], () => { if (!w.Days.Remove(d)) w.Days.Add(d); Fill(); }, w.Days.Contains(d) ? "Primary" : "ButtonBase", new(0, 0, 4, 0));
                (b.MinWidth, b.Padding) = (38, new(4, 4, 4, 4));
                AutomationProperties.SetName(b, $"{d}{(w.Days.Contains(d) ? ", on" : ", off")}");
                days.Children.Add(b);
            }
            Add(time, Row("Days", null, days));
        }

        var wrong = Ui.Text("", "Note");
        wrong.SetResourceReference(TextBlock.ForegroundProperty, "Bad");
        var save = Ui.Button(isNew ? "Save" : "Save changes", () =>
        {
            if (Memory.Words(w.Name).FirstOrDefault() is null) { wrong.Text = "It needs a name."; return; }
            if (w.Steps.Count == 0) { wrong.Text = "It needs at least one step."; return; }
            if (_app.Workflows.Named(w.Name) is { } other && other.Id != w.Id) { wrong.Text = $"There is already a workflow called “{other.Name}”."; return; }
            if (w.Timed && w.Days.Count == 0) { wrong.Text = "Pick at least one day."; return; }
            if (w.Timed) w.SetTime(w.Time, w.Days, DateTime.Now);
            _app.Workflows.Put(w);
            _app.SaveFlows();
            _editing = null;
            Fill();
        }, "Primary");
        var foot = Ui.Row(save, Ui.Button("Cancel", () => { _editing = null; Fill(); }, "Ghost", new(6, 0, 0, 0)));
        foot.Margin = new(0, 8, 0, 0);
        if (!isNew)
        {
            Button gone = null!;
            var sure = false;
            gone = Ui.Button("Delete", () => { if (!sure) { sure = true; gone.Content = "Really delete it?"; return; } _app.Workflows.Remove(w); _app.SaveFlows(); _editing = null; Fill(); }, "Ghost", new(6, 0, 0, 0));
            foot.Children.Add(gone);
        }
        Beside(null, Ui.Column(wrong, foot), 0);
    }
}
