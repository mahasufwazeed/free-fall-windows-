using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Shapes;
using System.Windows.Media;
using Raptra.Agent;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.UI;

/// Five short steps: who thinks, what is sent, what it may do, how to talk to it, a first try without risk. On the left the
/// raptor and the way through them, on the right one step at a time. A Mac has one more in front: what macOS has to allow.
public sealed class OnboardingWindow : Hull
{
    /// The step before the first one, on a system that asks.
    const int Access = -1;
    static readonly int First = Feel.Rights.Length > 0 ? Access : 0;
    static readonly (string Name, string What)[] Way = [.. First == Access ? new[] { ("Access", "What macOS opens for it") } : [], ("Mind", "Who does the thinking"), ("Data", "What leaves this PC"), ("Reach", "What it may do"), ("Voice", "How you talk to it"), ("First strike", "A try without risk")];
    readonly AppState _app;
    readonly Action _done;
    readonly StackPanel _body = new() { Margin = new(0, 0, 14, 0) }, _way = new() { Margin = new(34, 40, 20, 0) };
    readonly RaptorMark _face = new() { Width = 128, Height = 128, Themed = true, Badge = false, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(30, 30, 0, 0) };
    readonly Button _next, _back;
    readonly TextBlock _title = Ui.Text("", "Title", new(0, 0, 0, 6)), _lead = Ui.Text("", "Note", new(0, 0, 0, 20));
    readonly bool _only;
    int _step;
    Settings S => _app.S;

    /// `only`: nothing but what the system has to allow, for someone who has been through the rest.
    public OnboardingWindow(AppState app, Action done, bool only = false) : base(only ? "Raptra needs your permission" : "Welcome to Raptra", only ? "Access" : "First start", 980, 720, fixedSize: true)
    {
        (_app, _done, _only) = (app, done, only);
        _title.FontSize = 30;
        _lead.FontSize = 14;
        _lead.LineHeight = 20;
        _back = Ui.Button("Back", () => Go(_step - 1), "Ghost");
        _next = Ui.Button("Continue", () => Next(), "Primary");
        (_next.MinWidth, _next.MinHeight) = (150, 42);
        _next.IsDefault = true;
        var foot = new DockPanel { Margin = new(0, 18, 0, 0), LastChildFill = false, Children = { _back, _next } };
        DockPanel.SetDock(_next, Dock.Right);
        DockPanel.SetDock(foot, Dock.Bottom);
        var head = Ui.Column(_title, _lead);
        DockPanel.SetDock(head, Dock.Top);
        var right = new DockPanel { Margin = new(40, 34, 26, 26), Children = { foot, head, new ScrollViewer { Content = _body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false } } };
        var line = Ui.Text("Sees. Dives. Strikes.", "Strong", new(34, 12, 0, 0));
        line.SetResourceReference(TextBlock.ForegroundProperty, "AccentText");
        var side = new Border { Width = 290, BorderThickness = new(0, 0, 1, 0), Child = Ui.Column(_face, new Wordmark { Height = 26, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(34, 22, 0, 0) }, line, _way) };
        side.SetResourceReference(Border.BackgroundProperty, "Sunken");
        side.SetResourceReference(Border.BorderBrushProperty, "Edge");
        DockPanel.SetDock(side, Dock.Left);
        Body = new DockPanel { Children = { side, right } };
        Skin.Changed += _face.InvalidateVisual;
        app.PropertyChanged += Changed;
        Closed += (_, _) => { _step = int.MaxValue; app.PropertyChanged -= Changed; Skin.Changed -= _face.InvalidateVisual; };
        // Allowed already, such as after the start that macOS asks for: straight on.
        Go(!_only && Feel.Rights.All(x => x.Has()) ? 0 : First);
    }

    void Changed(object? s, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppState.Status)) { _face.State = _app.Status; _face.InvalidateVisual(); }
        if (_step is 3 or 4 && e.PropertyName is nameof(AppState.StatusText) or nameof(AppState.Caption) or nameof(AppState.Trouble) or nameof(AppState.Answer)) Live();
    }
    Action _live = () => { };
    void Live() => _live();

    void Go(int step)
    {
        _step = Math.Clamp(step, First, 4);
        _live = () => { };
        _way.Children.Clear();
        var at = _step - First;
        for (var i = 0; i < (_only ? 1 : Way.Length); i++)
        {
            var (here, past) = (i == at, i < at);
            var node = new Path { Data = Geometry.Parse("M8 0 L16 8 L8 16 L0 8 Z"), Width = 16, Height = 16, StrokeThickness = 2, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 2, 16, 0) };
            node.SetResourceReference(Shape.StrokeProperty, here || past ? "Mark" : "Ink3");
            if (here || past) node.SetResourceReference(Shape.FillProperty, "Mark");
            node.Opacity = here ? 1 : past ? 0.55 : 0.6;
            var name = Ui.Text(Way[i].Name, "Strong");
            name.FontSize = 15;
            name.SetResourceReference(TextBlock.ForegroundProperty, here ? "Ink" : "Ink3");
            _way.Children.Add(new DockPanel { Margin = new(0, 0, 0, 16), Children = { node, Ui.Column(name, Ui.Text(Way[i].What, "Tiny", new(0, 1, 0, 0))) } });
        }
        AutomationProperties.SetName(_way, _only ? Way[at].Name : $"Step {at + 1} of {Way.Length}: {Way[at].Name}");
        _back.Visibility = _step == First ? Visibility.Hidden : Visibility.Visible;
        _next.Content = _step switch { 1 => "I agree", 4 => "Finish", _ => "Continue" };
        _next.IsEnabled = true;
        _next.Style = Ui.Style("Primary");
        _body.Children.Clear();
        if (_step is 3 or 4 && !_app.IsBusy) _app.DismissAnswer(); // these pages show what happens now, not an older answer or error
        switch (_step) { case Access: Allow(); break; case 0: Agent(); break; case 1: Sent(); break; case 2: Act(); break; case 3: Talk(); break; default: Try(); break; }
    }

    void Next()
    {
        if (_step == Access) { S.FewerRights = !Feel.Rights.All(x => x.Has()); S.Save(); }
        if (_step == 1)
        {
            S.Accept(_app.AskedRecipients);
            S.Onboarded = true;
            S.Save();
            _app.Reconnect(true);
        }
        if (_step == 4 || _only) { _done(); Close(); return; }
        Go(_step + 1);
    }

    /// The stance chosen before the first try; it comes back when this window closes.
    Mode? _before;
    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        if (_before is { } m) { S.Mode = m; _app.Save(session: true); }
    }

    void Say(string title, string lead) { _title.Text = Host.Here(title); _lead.Text = Host.Here(lead); }

    /// What the system has to allow. It is asked for by itself, one after the other: the page is there, and the first question comes.
    void Allow()
    {
        Say(_only ? "Raptra needs your permission" : "Let Raptra in", _only ? "Something it needs is closed. After an update macOS asks for it again." : "macOS asks you about four things, one after the other. The first question comes by itself.");
        var gates = new Gates([.. Feel.Rights.Select(x => new Gates.Gate(x.Name, x.Dialog, x.State, x.First))]);
        var cards = Feel.Rights.Select(_ => new ContentControl { Focusable = false, Margin = new(0, 0, 0, 10) }).ToArray();
        foreach (var c in cards) _body.Children.Add(c);
        var note = Ui.Text("", "Note", new(2, 8, 0, 0));
        _body.Children.Add(note);
        var again = Ui.Button("It is on: start Raptra again", Feel.StartAgain, "Ghost", new(0, 10, 0, 0));
        again.HorizontalAlignment = HorizontalAlignment.Left;
        _body.Children.Add(again);
        Draw();
        Watch();

        void Draw()
        {
            for (var i = 0; i < cards.Length; i++)
            {
                var (x, on, now) = (Feel.Rights[i], gates.Allowed(i), i == gates.At);
                var mark = new Path { Data = Geometry.Parse("M8 0 L16 8 L8 16 L0 8 Z"), Width = 16, Height = 16, StrokeThickness = 2, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 16, 0), Opacity = on || now ? 1 : 0.6 };
                mark.SetResourceReference(Shape.StrokeProperty, on || now ? "Mark" : "Ink3");
                if (on) mark.SetResourceReference(Shape.FillProperty, "Mark");
                DockPanel.SetDock(mark, Dock.Left);
                FrameworkElement side = on ? Ui.Text("Allowed", "Note") : Ui.Button(now && !x.Dialog ? "Open the list" : "Allow…", x.Ask, now ? "Primary" : "ButtonBase");
                if (!on) AutomationProperties.SetName(side, $"Allow {x.Name}");
                (side.VerticalAlignment, side.Margin) = (VerticalAlignment.Center, new(16, 0, 0, 0));
                DockPanel.SetDock(side, Dock.Right);
                cards[i].Content = Ui.Card(new DockPanel { Children = { mark, side, Ui.Column(Ui.Text(x.Name, "Strong"), Ui.Text(now && !x.Dialog ? $"{x.Why} In the list that opens, switch Raptra on." : x.Why, "Note")) } });
            }
            note.Text = gates.Open ? "Everything is open. You can close it again at any time in System Settings > Privacy & Security."
                : gates.At < 0 ? "Raptra works without these, but it can do less. The buttons ask again whenever you like."
                : Feel.Rights[gates.At].Dialog ? "macOS shows a small window. Choose Allow there." : "macOS lets nobody but you switch this on, not even Raptra itself. As soon as it is on, this page goes on by itself.";
            again.Visibility = gates.At >= 0 && Feel.Rights[gates.At].Restart ? Visibility.Visible : Visibility.Collapsed;
            _next.Content = _only ? "Done" : gates.Open ? "Continue" : "Continue without";
            _next.Style = Ui.Style(gates.At < 0 ? "Primary" : "Ghost");
        }
        async void Watch()
        {
            await System.Threading.Tasks.Task.Delay(900); // the page first, then the question
            while (_step == Access) { if (gates.Step()) Draw(); await System.Threading.Tasks.Task.Delay(700); }
        }
    }

    void Agent()
    {
        Say("Pick its mind", "Raptra has eyes and claws of its own. The thinking is done by the model you pick here. You can change it any time.");
        var slot = new ContentControl { Margin = new(0, 6, 0, 0) };
        foreach (var name in (string[])["Demo", "Local", "OpenRouter", "OpenAI", "Anthropic", "Gemini"])
        {
            var p = Providers.Named(name);
            var tag = p.Scripted ? "Start here" : p.Local ? "Free, private" : KeyVault.Has(p.KeyName!) ? "Key saved" : "Needs a key";
            var chip = Ui.Text(tag, "Tiny");
            chip.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(chip, Dock.Right);
            var b = new RadioButton { GroupName = "agent", IsChecked = S.Provider == name, Style = Ui.Style("Choice"), Margin = new(0, 0, 0, 7) };
            AutomationProperties.SetName(b, $"{name}. {p.Blurb}");
            b.Content = new DockPanel { Children = { chip, Ui.Column(Ui.Text(name, "Strong"), Ui.Text(p.Blurb, "Note")) } };
            Feel.Chosen(b, () => { S.Use(name); S.Save(); slot.Content = Extra(p); });
            _body.Children.Add(b);
        }
        slot.Content = Extra(Providers.Named(S.Provider));
        _body.Children.Add(slot);
    }

    FrameworkElement? Extra(Provider p)
    {
        if (p.Vendor == "ollama") return Local();
        if (p.KeyName is null || KeyVault.Has(p.KeyName)) return null;
        var box = new PasswordBox { Width = 300 };
        AutomationProperties.SetName(box, $"Paste {p.KeyName}");
        var save = Ui.Button("Save key", () => { }, "ButtonBase", new(6, 0, 0, 0));
        var note = Ui.Text($"Paste your {p.Name} key. It is kept in Windows Credential Manager.", "Note", new(2, 0, 0, 6));
        save.Click += (_, _) => { if (box.Password.Trim().Length >= 8 && KeyVault.Save(p.KeyName, box.Password)) { box.Clear(); note.Text = "Key saved."; } else note.Text = "That does not look like a key."; };
        return Ui.Column(note, Ui.Row(box, save, Ui.Button("Get a key", () => Opener.Shell(p.KeyUrl), "LinkButton", new(6, 0, 0, 0))));
    }

    /// Finds what Ollama already has, so nothing needs typing.
    FrameworkElement Local()
    {
        var note = Ui.Text("Looking for Ollama…", "Note");
        note.VerticalAlignment = VerticalAlignment.Center;
        var slot = new ContentControl { Margin = new(10, 0, 0, 0) };
        DockPanel.SetDock(slot, Dock.Right);
        _ = Fill(LocalModels.Look());
        return new DockPanel { Margin = new(2, 4, 12, 0), Children = { slot, note } };

        async System.Threading.Tasks.Task Fill(System.Threading.Tasks.Task<LocalModels> look)
        {
            var l = await look;
            slot.Content = null;
            if (!l.Installed) { note.Text = Host.Here("Needs Ollama, a free program that runs models on your own PC."); slot.Content = Ui.Button("Get Ollama", () => Opener.Shell(LocalModels.Page)); }
            else if (!l.Running) { note.Text = "Ollama is installed but not running."; slot.Content = Ui.Button("Start Ollama", () => { slot.Content = null; note.Text = "Starting Ollama…"; _ = Fill(LocalModels.Start()); }); }
            else if (l.Models.Count == 0) note.Text = $"Ollama has no model that understands pictures yet. In a terminal, type: ollama pull {Providers.Named("Local").DefaultModel}";
            else
            {
                if (l.Better(S.Models.GetValueOrDefault("Local") ?? Providers.Named("Local").DefaultModel) is { } b) { S.Models["Local"] = b; S.Save(); }
                note.Text = Host.Here($"Ready. Raptra will use {S.Models.GetValueOrDefault("Local") ?? Providers.Named("Local").DefaultModel}, which is already on this PC.");
            }
        }
    }

    static UIElement Point(string icon, string title, string text)
    {
        var g = new TextBlock { Text = icon, Style = Ui.Style("Glyph"), FontSize = 18, Width = 24, Margin = new(0, 2, 14, 0), VerticalAlignment = VerticalAlignment.Top };
        g.SetResourceReference(TextBlock.ForegroundProperty, "AccentText");
        DockPanel.SetDock(g, Dock.Left);
        return new DockPanel { Margin = new(0, 0, 0, 14), Children = { g, Ui.Column(Ui.Text(title, "Strong"), Ui.Text(text, "Note", new(0, 1, 0, 0))) } };
    }

    void Sent()
    {
        Say("What leaves this PC", "Nothing, until you agree. Then only this:");
        var to = _app.AskedRecipients;
        // New here: the memory is on unless the user says no on this page.
        if (!S.Onboarded && !S.MemoryOffered) (S.MemoryOn, S.MemoryOffered) = (true, true);
        var words = Ui.Text(Disclosure.FirstRun(to, S.VoiceLocal, S.MemoryOn), "Body");
        _body.Children.Add(Ui.Card(words, new(0, 0, 0, 10)));
        var keep = new CheckBox { IsChecked = S.MemoryOn };
        AutomationProperties.SetName(keep, "Memory");
        keep.Click += (_, _) => { (S.MemoryOn, S.MemoryOffered) = (keep.IsChecked == true, true); words.Text = Disclosure.FirstRun(to, S.VoiceLocal, S.MemoryOn); };
        DockPanel.SetDock(keep, Dock.Right);
        _body.Children.Add(Ui.Card(new DockPanel { Children = { keep, Ui.Column(Ui.Text("Memory", "Strong"), Ui.Text("So it knows your habits and what worked before. See and delete all of it in Settings > Memory.", "Note")) } }, new(0, 0, 0, 18)));
        _body.Children.Add(Point("\uE72E", "Password managers are hidden", "Password fields and password managers are black in every screenshot."));
        _body.Children.Add(Point("\uE8A7", "Share one app only, if you like", "Private mode sends a single app's windows. Settings > Privacy."));
        _body.Children.Add(Point("\uE777", "It asks again", "Pick another company's model later and Raptra asks before it gets anything."));
    }

    void Act()
    {
        Say("How far it reaches", First == Access ? "What you have allowed is one thing. Within it, Raptra sets limits of its own." : "Windows asks for no permissions here, so Raptra sets limits of its own.");
        _body.Children.Add(Point("\uE7B3", "See", "It takes screenshots only while it works for you."));
        _body.Children.Add(Point("\uE720", "Hear", "The microphone is open only while you hold the talk keys, or while Live is on. Hands free is off until you turn it on."));
        _body.Children.Add(Point("\uE962", "Act", "In Shadow it works inside apps and leaves your mouse alone. It asks before sending, deleting or paying."));
        _body.Children.Add(Point("\uE71A", "Stop", "Press Esc twice, any time, in any app. Everything stops."));
        var allow = new CheckBox { IsChecked = S.DriveAllowed };
        AutomationProperties.SetName(allow, "Allow Strike");
        allow.Click += (_, _) => { S.DriveAllowed = allow.IsChecked == true; _app.Save(); };
        DockPanel.SetDock(allow, Dock.Right);
        _body.Children.Add(Ui.Card(new DockPanel { Children = { allow, Ui.Column(Ui.Text("Allow Strike", "Strong"), Ui.Text("Optional. It takes your real mouse and keyboard, for apps that Shadow cannot reach.", "Note")) } }));
    }

    void Talk()
    {
        Say("Speak, and let go", "Hold these keys in any app, say what you want, let go.");
        var keys = Ui.Row();
        foreach (var k in Host.Keys(S.TalkKeys).Split('+')) { var cap = Ui.Keycap(k, new(0, 0, 10, 0)); (cap.Padding, cap.Corner, ((TextBlock)cap.Child).FontSize) = (new(20, 12, 20, 13), 10, 18); keys.Children.Add(cap); }
        _body.Children.Add(keys);
        if (Tray.Taken.Contains(S.TalkKeys)) _body.Children.Add(Ui.Text("Another program is using these keys. Pick others in Settings > Shortcuts.", "Note", new(0, 8, 0, 0)));
        var heard = Ui.Text("Try it now: hold the keys and say “scroll down”.");
        _live = () => heard.Text = _app.Talking || _app.Status == Status.Listening ? "Listening…" : _app.Caption.Length > 0 ? $"Heard {_app.Caption}" : _app.TaskTrouble ?? "Try it now: hold the keys and say “scroll down”.";
        _body.Children.Add(Ui.Card(heard, new(0, 20, 0, 0)));
        _body.Children.Add(Ui.Text("Microphone not working? Windows Settings > Privacy & security > Microphone > Let desktop apps access your microphone.", "Note", new(2, 14, 0, 0)));
    }

    void Try()
    {
        Say("A first strike, without claws", "As a Scout, Raptra plans every step and shows it, and touches nothing.");
        var out1 = Ui.Text("", "Body");
        var go = Ui.Button("Send the scout", () => { if (S.EffectiveMode != Mode.DryRun) { _before ??= S.Mode; S.Mode = Mode.DryRun; _app.Save(session: true); } _app.Submit("show me a scouting flight"); }, "Primary");
        go.HorizontalAlignment = HorizontalAlignment.Left;
        _body.Children.Add(go);
        var card = Ui.Card(out1, new(0, 14, 0, 18));
        _live = () => { out1.Text = _app.TaskTrouble ?? (_app.Answer is { } a ? a : _app.StatusText); };
        Live();
        _body.Children.Add(card);
        _body.Children.Add(Point("\uE8A5", "It sits by the clock", "Click the raptor next to the clock. If you do not see it, open the ˄ arrow there and drag it out."));
        _body.Children.Add(Point("\uE765", $"Or press {Host.Keys(S.OpenKeys)}", "The deck opens in any app: type or say what you want."));
    }
}
