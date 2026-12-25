using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Freefall.Agent;
using Freefall.Core;
using Freefall.Native;

namespace Freefall.UI;

/// Five short steps: who thinks, what is sent, what it may do, how to talk to it, a safe first try.
public sealed class OnboardingWindow : Window
{
    readonly AppState _app;
    readonly Action _done;
    readonly StackPanel _body = new();
    readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 0, 0, 18) };
    readonly Button _next, _back;
    readonly TextBlock _title = Ui.Text("", "Title", new(0, 0, 0, 6)), _lead = Ui.Text("", "Note", new(0, 0, 0, 16));
    int _step;
    Settings S => _app.S;

    public OnboardingWindow(AppState app, Action done)
    {
        (_app, _done) = (app, done);
        (Title, Width, Height, ResizeMode) = ("Welcome to Freefall", 720, 740, ResizeMode.CanMinimize);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = (FontFamily)Application.Current.Resources["Ui"];
        SourceInitialized += (_, _) => Theme.Dress(this);
        Color C(string s) => (Color)ColorConverter.ConvertFromString(s);
        Background = Theme.Dark
            ? new LinearGradientBrush([new(C("#1F3357"), 0), new(C("#33364D"), 0.45), new(C("#5A3B33"), 0.8), new(C("#7A4430"), 1)], new Point(0, 0), new Point(0, 1))
            : new LinearGradientBrush([new(C("#8DB3EC"), 0), new(C("#C9D3EA"), 0.45), new(C("#F6C9A8"), 0.78), new(C("#F4A27C"), 1)], new Point(0, 0), new Point(0, 1));
        _title.FontSize = 26;
        _lead.FontSize = 13.5;
        _lead.LineHeight = 20;
        _back = Ui.Button("Back", () => Go(_step - 1), "Ghost");
        _next = Ui.Button("Continue", () => Next(), "Primary");
        _next.MinWidth = 130;
        _next.IsDefault = true;
        var foot = new DockPanel { Margin = new(0, 14, 0, 0), LastChildFill = false, Children = { _back, _next } };
        DockPanel.SetDock(_next, Dock.Right);
        DockPanel.SetDock(foot, Dock.Bottom);
        var mark = Ui.Drop(46);
        (mark.HorizontalAlignment, mark.Margin) = (HorizontalAlignment.Left, new(-4, 0, 0, 12));
        var head = Ui.Column(mark, _title, _lead);
        DockPanel.SetDock(head, Dock.Top);
        var card = new Border { CornerRadius = new(14), Padding = new(32, 26, 32, 22), BorderThickness = new(1), Child = new DockPanel { Children = { foot, head, new ScrollViewer { Content = _body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false } } } };
        card.SetResourceReference(Border.BackgroundProperty, "Surface");
        card.SetResourceReference(Border.BorderBrushProperty, "Edge");
        DockPanel.SetDock(_dots, Dock.Top);
        Content = new DockPanel { Margin = new(44, 22, 44, 36), Children = { _dots, card } };
        app.PropertyChanged += Changed;
        Closed += (_, _) => app.PropertyChanged -= Changed;
        Go(0);
    }

    void Changed(object? s, System.ComponentModel.PropertyChangedEventArgs e) { if (_step is 3 or 4 && e.PropertyName is nameof(AppState.StatusText) or nameof(AppState.Caption) or nameof(AppState.Trouble) or nameof(AppState.Answer)) Live(); }
    Action _live = () => { };
    void Live() => _live();

    void Go(int step)
    {
        _step = Math.Clamp(step, 0, 4);
        _live = () => { };
        _dots.Children.Clear();
        for (var i = 0; i < 5; i++) _dots.Children.Add(new Border { Width = i == _step ? 22 : 8, Height = 8, CornerRadius = new(4), Margin = new(4, 0, 4, 0), Background = Brushes.White, Opacity = i <= _step ? 0.95 : 0.4 });
        AutomationProperties.SetName(_dots, $"Step {_step + 1} of 5");
        _back.Visibility = _step == 0 ? Visibility.Hidden : Visibility.Visible;
        _next.Content = _step switch { 1 => "I agree", 4 => "Finish", _ => "Continue" };
        _next.IsEnabled = true;
        _body.Children.Clear();
        if (_step is 3 or 4 && !_app.IsBusy) _app.DismissAnswer(); // these pages show what happens now, not an older answer or error
        switch (_step) { case 0: Agent(); break; case 1: Sent(); break; case 2: Act(); break; case 3: Talk(); break; default: Try(); break; }
    }

    void Next()
    {
        if (_step == 1)
        {
            S.Accept(_app.AskedRecipients);
            S.Onboarded = true;
            S.Save();
            _app.Reconnect(true);
        }
        if (_step == 4) { _done(); Close(); return; }
        Go(_step + 1);
    }

    /// The way of working chosen before the dry run; it comes back when this window closes.
    Mode? _before;
    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        if (_before is { } m) { S.Mode = m; _app.Save(session: true); }
    }

    void Say(string title, string lead) { _title.Text = title; _lead.Text = lead; }

    void Agent()
    {
        Say("Pick your agent", "Freefall looks at your screen, thinks with the model you pick, and does the clicking. You can change this any time.");
        var slot = new ContentControl { Margin = new(0, 6, 0, 0) };
        foreach (var name in (string[])["Demo", "Local", "OpenRouter", "OpenAI", "Anthropic", "Gemini"])
        {
            var p = Providers.Named(name);
            var tag = p.Scripted ? "Start here" : p.Local ? "Free, private" : KeyVault.Has(p.KeyName!) ? "Key saved" : "Needs a key";
            var chip = Ui.Text(tag, "Tiny");
            chip.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(chip, Dock.Right);
            var b = new RadioButton { GroupName = "agent", IsChecked = S.Provider == name, Style = Ui.Style("Choice"), Margin = new(0, 0, 12, 6) };
            AutomationProperties.SetName(b, $"{name}. {p.Blurb}");
            b.Content = new DockPanel { Children = { chip, Ui.Column(Ui.Text(name, "Strong"), Ui.Text(p.Blurb, "Note")) } };
            b.Checked += (_, _) => { S.Use(name); S.Save(); slot.Content = Extra(p); };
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
            if (!l.Installed) { note.Text = "Needs Ollama, a free program that runs models on your own PC."; slot.Content = Ui.Button("Get Ollama", () => Opener.Shell("https://ollama.com/download/windows")); }
            else if (!l.Running) { note.Text = "Ollama is installed but not running."; slot.Content = Ui.Button("Start Ollama", () => { slot.Content = null; note.Text = "Starting Ollama…"; _ = Fill(LocalModels.Start()); }); }
            else if (l.Models.Count == 0) note.Text = $"Ollama has no model that understands pictures yet. In a terminal, type: ollama pull {Providers.Named("Local").DefaultModel}";
            else
            {
                if (l.Better(S.Models.GetValueOrDefault("Local") ?? Providers.Named("Local").DefaultModel) is { } b) { S.Models["Local"] = b; S.Save(); }
                note.Text = $"Ready. Freefall will use {S.Models.GetValueOrDefault("Local") ?? Providers.Named("Local").DefaultModel}, which is already on this PC.";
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
        Say("What is sent, and to whom", "Nothing leaves your PC until you agree.");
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
        _body.Children.Add(Point("\uE777", "It asks again", "Pick another company's model later and Freefall asks before it gets anything."));
    }

    void Act()
    {
        Say("Let Freefall see, hear and act", "Windows needs no special permissions for this, so Freefall sets its own limits.");
        _body.Children.Add(Point("\uE7B3", "See", "It takes screenshots only while it works for you."));
        _body.Children.Add(Point("\uE720", "Hear", "The microphone is open only while you hold the talk keys, or while Live is on. Hands free is off until you turn it on."));
        _body.Children.Add(Point("\uE962", "Act", "Background mode works inside apps and leaves your mouse alone. It asks before sending, deleting or paying."));
        _body.Children.Add(Point("\uE71A", "Stop", "Press Esc twice, any time, in any app. Everything stops."));
        var allow = new CheckBox { IsChecked = S.DriveAllowed };
        AutomationProperties.SetName(allow, "Allow Drive mode");
        allow.Click += (_, _) => { S.DriveAllowed = allow.IsChecked == true; _app.Save(); };
        DockPanel.SetDock(allow, Dock.Right);
        _body.Children.Add(Ui.Card(new DockPanel { Children = { allow, Ui.Column(Ui.Text("Allow Drive mode", "Strong"), Ui.Text("Optional. It uses your real mouse and keyboard, for apps that ignore Background mode.", "Note")) } }));
    }

    void Talk()
    {
        Say("Talk to it", "Hold the keys, say what you want, let go.");
        var keys = Ui.Row();
        foreach (var k in S.TalkKeys.Split('+')) keys.Children.Add(new Border { Style = Ui.Style("Keycap"), Padding = new(14, 8, 14, 9), Margin = new(0, 0, 8, 0), Child = Ui.Text(k, "Strong") });
        _body.Children.Add(keys);
        if (Tray.Taken.Contains(S.TalkKeys)) _body.Children.Add(Ui.Text("Another program is using these keys. Pick others in Settings > Shortcuts.", "Note", new(0, 8, 0, 0)));
        var heard = Ui.Text("Try it now: hold the keys and say “scroll down”.");
        _live = () => heard.Text = _app.Talking || _app.Status == Status.Listening ? "Listening…" : _app.Caption.Length > 0 ? $"Heard {_app.Caption}" : _app.TaskTrouble ?? "Try it now: hold the keys and say “scroll down”.";
        _body.Children.Add(Ui.Card(heard, new(0, 20, 0, 0)));
        _body.Children.Add(Ui.Text("Microphone not working? Windows Settings > Privacy & security > Microphone > Let desktop apps access your microphone.", "Note", new(2, 14, 0, 0)));
    }

    void Try()
    {
        Say("Try it safely", "In a dry run Freefall plans every step and shows it, and clicks nothing.");
        var out1 = Ui.Text("", "Body");
        var go = Ui.Button("Show me a dry run", () => { if (S.EffectiveMode != Mode.DryRun) { _before ??= S.Mode; S.Mode = Mode.DryRun; _app.Save(session: true); } _app.Submit("show me a dry run"); }, "Primary");
        go.HorizontalAlignment = HorizontalAlignment.Left;
        _body.Children.Add(go);
        var card = Ui.Card(out1, new(0, 14, 0, 18));
        _live = () => { out1.Text = _app.TaskTrouble ?? (_app.Answer is { } a ? a : _app.StatusText); };
        Live();
        _body.Children.Add(card);
        _body.Children.Add(Point("\uE8A5", "Find it by the clock", "Click the orange drop next to the clock. If you do not see it, open the ˄ arrow there and drag the drop out."));
        _body.Children.Add(Point("\uE765", $"Or press {S.OpenKeys}", "It opens the panel from any app."));
    }
}
