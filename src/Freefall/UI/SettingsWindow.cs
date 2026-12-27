using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Freefall.Agent;
using Freefall.Core;
using Freefall.Native;

namespace Freefall.UI;

public sealed partial class SettingsWindow : Window
{
    static readonly (string Name, string Icon)[] Pages =
        [("General", "\uE713"), ("Voice", "\uE720"), ("Models", "\uE99A"), ("Workflows", "\uE8FD"), ("Memory", "\uE8F1"), ("Phone", "\uE8EA"), ("Safety", "\uEA18"), ("Shortcuts", "\uE765"), ("Privacy", "\uE72E"), ("About", "\uE946")];
    static SettingsWindow? _open;
    readonly AppState _app;
    readonly ListBox _nav = new() { Background = Brushes.Transparent, BorderThickness = new(0), Margin = new(10, 12, 10, 10) };
    readonly StackPanel _page = new() { Margin = new(28, 18, 28, 28), MaxWidth = 620 };
    readonly ScrollViewer _scroll;
    public Action? Onboard;
    Settings S => _app.S;

    public static SettingsWindow Open(AppState app, string? page, Action onboard)
    {
        _open ??= new(app) { Onboard = onboard };
        _open.Show();
        if (_open.WindowState == WindowState.Minimized) _open.WindowState = WindowState.Normal;
        _open.Activate();
        if (page is not null) _open.Go(page);
        return _open;
    }

    internal SettingsWindow(AppState app)
    {
        _app = app;
        (Title, Width, Height, MinWidth, MinHeight) = ("Freefall settings", 860, 660, 700, 460);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SetResourceReference(BackgroundProperty, "Surface");
        FontFamily = (FontFamily)Application.Current.Resources["Ui"];
        SourceInitialized += (_, _) => Theme.Dress(this);
        foreach (var (name, icon) in Pages)
        {
            var item = new ListBoxItem { Style = Ui.Style("NavItem"), Tag = name, Content = Ui.Row(new TextBlock { Text = icon, Style = Ui.Style("Glyph"), Width = 20, Margin = new(0, 0, 10, 0) }, new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center }) };
            AutomationProperties.SetName(item, name);
            _nav.Items.Add(item);
        }
        _nav.SelectionChanged += (_, _) => Fill();
        var side = new Border { Width = 190, Child = _nav };
        side.SetResourceReference(Border.BackgroundProperty, "Sunken");
        DockPanel.SetDock(side, Dock.Left);
        _scroll = new ScrollViewer { Content = _page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        Content = new DockPanel { Children = { side, _scroll } };
        Closed += (_, _) => _open = null;
        Theme.Changed += () => { if (IsVisible) Fill(); };
        _nav.SelectedIndex = 0;
    }

    internal void Go(string page) => _nav.SelectedIndex = Math.Max(0, Array.FindIndex(Pages, p => p.Name == page));
    string Page => (_nav.SelectedItem as ListBoxItem)?.Tag as string ?? "General";

    void Fill()
    {
        _page.Children.Clear();
        _page.Children.Add(Ui.Text(Page, "Title", new(0, 0, 0, 14)));
        switch (Page)
        {
            case "Voice": Voice(); break;
            case "Models": Models(); break;
            case "Workflows": Flows(); break;
            case "Memory": MemoryPage(); break;
            case "Phone": PhonePage(); break;
            case "Safety": Safety(); break;
            case "Shortcuts": Shortcuts(); break;
            case "Privacy": Privacy(); break;
            case "About": About(); break;
            default: General(); break;
        }
        _scroll.ScrollToTop();
    }

    // Rows

    StackPanel Section(string title)
    {
        _page.Children.Add(Ui.Text(title, "Strong", new(2, _page.Children.Count > 1 ? 18 : 0, 0, 7)));
        var p = new StackPanel();
        _page.Children.Add(Ui.Card(p));
        return p;
    }

    static void Add(StackPanel to, UIElement row)
    {
        if (to.Children.Count > 0) { var line = new Border { Height = 1, Margin = new(-12, 11, -12, 11) }; line.SetResourceReference(Border.BackgroundProperty, "Edge"); to.Children.Add(line); }
        to.Children.Add(row);
    }

    static DockPanel Row(string title, string? note, FrameworkElement? control)
    {
        var d = new DockPanel { MinHeight = 32 };
        if (control is not null)
        {
            control.VerticalAlignment = VerticalAlignment.Center;
            control.Margin = new(16, 0, 0, 0);
            if (AutomationProperties.GetName(control).Length == 0) AutomationProperties.SetName(control, title);
            DockPanel.SetDock(control, Dock.Right);
            d.Children.Add(control);
        }
        var t = Ui.Column(Ui.Text(title));
        if (note is not null) t.Children.Add(Ui.Text(note, "Note", new(0, 2, 0, 0)));
        t.VerticalAlignment = VerticalAlignment.Center;
        d.Children.Add(t);
        return d;
    }

    void Toggle(StackPanel to, string title, string? note, bool on, Action<bool> set)
    {
        var c = new CheckBox { IsChecked = on };
        c.Click += (_, _) => set(c.IsChecked == true);
        Add(to, Row(title, note, c));
    }

    static UniformGrid2 Segments(IEnumerable<(string Text, bool On, Action Pick)> items, double width)
    {
        var g = new UniformGrid2 { Rows = 1 };
        var group = Guid.NewGuid().ToString();
        foreach (var (text, on, pick) in items)
        {
            var b = new RadioButton { Content = text, IsChecked = on, GroupName = group, Style = Ui.Style("Segment") };
            b.Click += (_, _) => pick();
            g.Children.Add(b);
        }
        g.Width = width;
        return g;
    }
    static Border Tray(UIElement c) { var b = new Border { Child = c, CornerRadius = new(8), Padding = new(3), BorderThickness = new(1) }; b.SetResourceReference(Border.BackgroundProperty, "Raised"); b.SetResourceReference(Border.BorderBrushProperty, "Edge"); return b; }

    static ComboBox Combo(IEnumerable<(string Label, string Value)> items, string now, Action<string> set, double width = 220)
    {
        var c = new ComboBox { Width = width };
        foreach (var (l, v) in items) c.Items.Add(new ComboBoxItem { Content = l, Tag = v, IsSelected = v == now });
        c.SelectionChanged += (_, _) => { if (c.SelectedItem is ComboBoxItem { Tag: string v }) set(v); };
        return c;
    }

    Slider Slide(double v, double min, double max, double step, Action<double> set, double width = 150)
    {
        var s = new Slider { Minimum = min, Maximum = max, Value = v, TickFrequency = step, IsSnapToTickEnabled = true, SmallChange = step, LargeChange = step, Width = width };
        s.ValueChanged += (_, _) => set(s.Value);
        return s;
    }

    // Pages

    void General()
    {
        var b = Section("Behaviour");
        Add(b, Row("How it acts", _app.ModeNote, Tray(Segments(((Mode[])[Mode.DryRun, Mode.Background, Mode.Drive, Mode.Guide]).Select(m => (m.Title(), S.Mode == m, (Action)(() => { _app.SetMode(m); Fill(); }))), 330))));
        Add(b, Row("Speed", "Careful sends sharper screenshots. Fast sends smaller ones and answers sooner.", Ui.Row(Ui.Text("Careful", "Tiny", new(0, 5, 8, 0)), Named(Slide(S.Speed, 0, 1, 0.5, v => { S.Speed = v; _app.Save(session: true); }), "Speed"), Ui.Text("Fast", "Tiny", new(8, 5, 0, 0)))));
        Toggle(b, "Start with Windows", "Waits quietly by the clock until you need it.", Startup.On, Startup.Set);
        Add(b, Row("Theme", null, Tray(Segments(((string[])["System", "Light", "Dark"]).Select(t => (t, S.Theme == t, (Action)(() => { S.Theme = t; _app.Save(); Theme.Apply(t); }))), 220))));
        Add(b, Row("Longest task", "A task with several parts is planned, done part by part, and checked. After this time it stops and waits for you.", Combo([("10 minutes", "10"), ("20 minutes", "20"), ("40 minutes", "40"), ("90 minutes", "90")], S.TaskMinutes.ToString(), x => { S.TaskMinutes = int.Parse(x); _app.Save(brain: true); }, 150)));
        var d = Section("The buddy");
        Toggle(d, "Show the buddy", "The orange drop that shows what Freefall is doing and where.", S.ShowBuddy, v => { S.ShowBuddy = v; _app.Save(); });
        Toggle(d, "Follow my pointer when idle", "Off: it waits in the corner by the clock.", S.FollowCursor, v => { S.FollowCursor = v; _app.Save(); });
        Add(d, Row("Flying speed", null, Tray(Segments(Enum.GetValues<BuddySpeed>().Select(x => (x.ToString(), S.BuddySpeed == x, (Action)(() => { S.BuddySpeed = x; _app.Save(); }))), 220))));
        var w = Section("Drawing on screen");
        Toggle(w, "Let Freefall draw on my screen", "Boxes, arrows, numbered steps, notes and written answers. Esc clears them.", S.DrawingOn, v => { S.DrawingOn = v; _app.Save(session: true); });
        Toggle(w, "Let the model see its drawings", "On: the drawings are in the screenshots, so the model can check where it drew. Private mode never includes them.", S.DrawingsVisible, v => { S.DrawingsVisible = v; _app.Save(session: true); });
        var o = Section("Setup");
        Add(o, Row("First-run setup", "Your settings and what you agreed to stay as they are.", Ui.Button("Run it again", () => Onboard?.Invoke())));
    }
    static T Named<T>(T e, string name) where T : FrameworkElement { AutomationProperties.SetName(e, name); return e; }

    async void Voice()
    {
        var v = Section("Microphone");
        Add(v, Row("Microphone", "Open only while you hold the talk keys, while Live is on, or while hands free is on.", Combo([("Windows default", ""), .. Microphone.Devices().Select(d => (d, d))], S.Microphone, x => { S.Microphone = x; _app.Save(); })));
        Add(v, Row("Microphone access", "Desktop apps need it switched on in Windows.", Ui.Button("Open Windows settings", () => Opener.Shell("ms-settings:privacy-microphone"))));
        var c = Section("Commands");
        Toggle(c, "Do clear commands at once", "“Open Notepad”, “volume 40”, “click Save”: understood on this PC, without a model. In English, and in Tamil when you type it or let Google or OpenAI write down what you say.", S.FastCommands, on => { S.FastCommands = on; _app.Save(); Fill(); });
        if (S.FastCommands) Toggle(c, "Hey Freefall", "Say “Hey Freefall” and what you want, in one go or after the tone. The microphone stays open, and the name is listened for on this PC only. What you say after it counts as if you held the keys.", S.HandsFree, on => { S.HandsFree = on; _app.Save(); Fill(); });
        if (S.FastCommands && S.HandsFree)
        {
            Toggle(c, "Answer out loud", "What you asked by calling it is answered with a Windows voice, also when “Speak replies” is off.", S.CallAloud, on => { S.CallAloud = on; _app.Save(); });
            Toggle(c, "Keep listening after an answer", "For six seconds you can go on without the name. “Thanks” ends it.", S.CallFollow, on => { S.CallFollow = on; _app.Save(); });
            Toggle(c, "Sounds", "A soft tone when it listens and when it stops.", S.CallSound, on => { S.CallSound = on; _app.Save(); });
        }
        if (S.FastCommands) Add(c, Row("What you can say", null, Ui.Button(_said ? "Hide the list" : "Show the list", () => { _said = !_said; Fill(); })));
        if (S.FastCommands && _said) foreach (var (what, words) in Sayings.Concat(OwnSayings)) Add(c, Row(what, words, null));
        if (_app.Alarms.All.Count > 0)
        {
            var due = Section("Timers and reminders");
            foreach (var x in _app.Alarms.All.Take(20)) Add(due, Row(x.Line(DateTime.Now), null, Named(Ui.Button("Cancel", () => { _app.Forget(x); Fill(); }), $"Cancel {x.Line(DateTime.Now)}")));
        }
        var t = Section("Everything else you say");
        Add(t, Row("Written down by", "Google and OpenAI understand every language: speak Tamil and the answer is Tamil, speak English and it is English. On this PC, Freefall writes down English itself, and Windows the other languages listed below. A command that is understood here stays on this PC. Google or OpenAI get the sound of everything else you say with the keys held, or after “Hey Freefall”, and only after you agree.",
            Combo([("This PC", "windows"), ("Google", "google"), ("OpenAI", "cloud")], S.VoiceLocal ? "windows" : S.Speech, x => { S.Speech = x; _app.Save(brain: true); Fill(); })));
        if (S.SpeechKey is { } key && !KeyVault.Has(key)) Add(t, Row($"{(S.Speech == "google" ? "Google" : "OpenAI")} key missing", $"Add {key} in Models. Until then Windows writes it down.", Ui.Button("Go to Models", () => Go("Models"))));
        var lang = new ContentControl();
        Add(t, Row("Language", S.VoiceLocal ? "Only languages with offline speech installed in Windows are listed." : "The language you speak.", lang));
        var r = Section("Spoken replies");
        Toggle(r, "Speak replies", "Answers are always written on screen. This reads them out loud too, with a Windows voice of the answer's language. For Tamil, Hindi and others add one in Windows once: Speech > Manage voices > Add voices.", S.SpeakReplies, on => { S.SpeakReplies = on; _app.Save(); });
        Add(r, Row("Voices in Windows", null, Ui.Button("Open Windows settings", () => Opener.Shell("ms-settings:speech"))));
        var voice = new ContentControl();
        Add(r, Row("Voice", null, voice));
        Add(r, Row("Rate", null, Ui.Row(Ui.Button("Try it", () => _app.Speech.Say("This is how I sound.", S.Voice, S.VoiceRate), "Ghost"), Named(Slide(S.VoiceRate, 0, 1, 0.1, x => { S.VoiceRate = x; _app.Save(); }), "Rate"))));
        var l = Section("Live conversation");
        Add(l, Row("Live model", "Follows the provider when you pick Gemini or OpenAI in Models. Your microphone, or that of your phone, and one screenshot a second go to this company while Live is on.", Combo(Providers.Live.Select(x => (x.Label, x.Spec)), S.LiveSpec, x => { S.LiveSpec = x; _app.Save(brain: true); Fill(); })));
        var (chosen, used) = (Providers.Live.FirstOrDefault(x => x.Spec == S.LiveSpec), Providers.LiveFor(S.LiveSpec, KeyVault.Has));
        if (!KeyVault.Has(used.Key)) Add(l, Row("Live needs a key", $"Add {string.Join(" or ", Providers.Live.Select(x => x.Key))} in Models.", Ui.Button("Go to Models", () => Go("Models"))));
        else if (used.Spec != chosen.Spec) Add(l, Row($"Using {used.Label}", $"{chosen.Label ?? "The chosen model"} has no key yet. Add {chosen.Key} in Models to use it.", Ui.Button("Go to Models", () => Go("Models"))));
        Toggle(l, "Live speaks", "Off: you only see its words.", S.LiveSpeaks, on => { S.LiveSpeaks = on; _app.Save(); });
        Toggle(l, "I wear headphones", "On: you can interrupt while it speaks. Off: the microphone pauses then, so it does not hear itself.", S.Headphones, on => { S.Headphones = on; _app.Save(); });
        (string[] Voices, string[] Languages) info = ([], []);
        try { info = await _app.Speech.Info(); } catch (Exception e) when (e is TimeoutException or System.IO.IOException or InvalidOperationException or System.ComponentModel.Win32Exception) { Log.Write($"speech info: {e.Message}"); }
        voice.Content = Combo([("Windows default", ""), .. info.Voices.Select(x => (x.Replace("Microsoft ", "").Replace(" Desktop", ""), x))], S.Voice, x => { S.Voice = x; _app.Save(); });
        IEnumerable<(string, string)> langs = S.VoiceLocal ? info.Languages.Select(x => (LanguageName(x), x)) : ((string[])["en", "es", "fr", "de", "it", "pt", "nl", "pl", "tr", "ar", "hi", "ta", "ur", "bn", "zh", "ja", "ko", "ru", "uk", "id"]).Select(x => (LanguageName(x), x)).OrderBy(x => x.Item1);
        lang.Content = Combo([(S.VoiceLocal ? "Same as Windows" : "Detect it", ""), .. langs], S.Language, x => { S.Language = x; _app.Save(brain: !S.VoiceLocal); });
    }
    bool _said;
    public static readonly (string What, string Words)[] Sayings =
    [
        ("Apps and websites", "“open Notepad”, “switch to WhatsApp”, “close Paint”, “open YouTube”, “search for train times”, “search YouTube for piano”"),
        ("In the app in front", "“click Save”, “press Enter”, “type hello”, “scroll down”, “go to the bottom”, “select all”, “copy”, “paste”, “undo”, “save”"),
        ("In the browser", "“new tab”, “next tab”, “close tab”, “go back”, “refresh”, “zoom in”"),
        ("Windows", "“maximise this window”, “snap left”, “show the desktop”, “take a screenshot”, “lock the screen”, “open Wi-Fi settings”"),
        ("Sound and screen", "“volume 40”, “mute”, “brightness 60”, “next song”, “pause”"),
        ("Timers and reminders", "“set a timer for ten minutes”, “remind me at five to call Anna”, “wake me up at 7”, “how much time is left?”, “cancel the timer”, “snooze”"),
        ("Sums", "“what is 15 percent of 240?”, “twelve times nine”, “ten miles in kilometres”"),
        ("Asks first", "“close this window”, “restart the computer”, “shut down”, “click Send”. Add “do it now” to skip the question."),
        ("When it asks", "“do it now” or “yes”, “no” or “cancel”. “Stop” ends everything."),
    ];
    static string LanguageName(string c) { try { return System.Globalization.CultureInfo.GetCultureInfo(c).EnglishName; } catch (System.Globalization.CultureNotFoundException) { return c; } }

    void Models()
    {
        var m = Section("Model");
        Add(m, Row("Provider", Providers.Named(S.Provider).Blurb, Combo(Providers.All.Select(p => (p.Name, p.Name)), S.Provider, x => { S.Use(x); _app.Save(brain: true); Fill(); })));
        var p = Providers.Named(S.Provider);
        if (!p.Scripted && p.Vendor != "chatgpt")
        {
            var box = new TextBox { Text = S.Model, Width = 250, FontFamily = (FontFamily)Application.Current.Resources["Mono"], FontSize = 12 };
            var use = Ui.Button("Use", () => { }, "ButtonBase", new(6, 0, 0, 0));
            use.IsEnabled = false;
            void Apply() { S.Models[S.Provider] = box.Text.Trim(); _app.Save(brain: true); use.IsEnabled = false; }
            box.TextChanged += (_, _) => use.IsEnabled = box.Text.Trim() != S.Model;
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Apply(); };
            use.Click += (_, _) => Apply();
            if (p.Vendor == "ollama") Add(m, OnThisPc());
            Add(m, Row("Model", p.Vendor == "ollama" ? "It must understand pictures. Get it first with: ollama pull " + p.DefaultModel : "It must understand pictures. Leave it empty for the default.", Ui.Row(Named(box, "Model"), use)));
        }
        if (p.KeyName is { } own) Add(m, KeyRow(own, p.KeyHint, p.KeyUrl));
        else if (p.KeyUrl.Length > 0) Add(m, Row(p.KeyHint, null, Ui.Button("Open the page", () => Opener.Shell(p.KeyUrl))));
        var k = Section("Other keys");
        foreach (var x in Providers.All.Where(x => x.KeyName is not null && x.KeyName != p.KeyName)) Add(k, KeyRow(x.KeyName!, $"{x.Name}. {x.KeyHint}", x.KeyUrl));
        _page.Children.Add(Ui.Text("Keys are kept in Windows Credential Manager on this PC, never in a file. Freefall hands the brain only the keys your choices need.", "Note", new(2, 9, 0, 0)));
        var b = Section("Brain");
        Add(b, Row("Connection", _app.Problem ?? _app.Link switch { Link.Connected => "Connected", Link.Connecting => "Starting", _ => "Not connected" }, Ui.Button("Restart it", () => { _app.Reconnect(true); Later(1500); })));
        Toggle(b, "Start the brain automatically", "The brain plans the steps. It runs on this PC and answers only to this app.", S.AutoStartBrain, on => { S.AutoStartBrain = on; _app.Save(brain: true); Fill(); });
        if (!S.AutoStartBrain)
        {
            var url = new TextBox { Text = S.BrainUrl, Width = 290, FontFamily = (FontFamily)Application.Current.Resources["Mono"], FontSize = 12 };
            url.LostFocus += (_, _) => { if (Uri.TryCreate(url.Text.Trim(), UriKind.Absolute, out var u) && u.Scheme is "ws" or "wss" && url.Text.Trim() != S.BrainUrl) { S.BrainUrl = url.Text.Trim(); _app.Save(brain: true); } else url.Text = S.BrainUrl; };
            Add(b, Row("Address", "Use wss:// for a brain on another computer.", url));
        }
    }
    /// The models Ollama already has, or what is missing.
    DockPanel OnThisPc()
    {
        var note = Ui.Text("Looking for Ollama…", "Note");
        var slot = new ContentControl();
        DockPanel.SetDock(slot, Dock.Right);
        var row = new DockPanel { Children = { slot, Ui.Column(Ui.Text("On this PC", "Strong"), note) } };
        _ = Fill(LocalModels.Look());
        return row;

        async System.Threading.Tasks.Task Fill(System.Threading.Tasks.Task<LocalModels> look)
        {
            var l = await look;
            slot.Content = null;
            if (!l.Installed) { note.Text = "Ollama is not installed. It is a free program that runs models on your own PC."; slot.Content = Ui.Button("Get Ollama", () => Opener.Shell("https://ollama.com/download/windows")); }
            else if (!l.Running) { note.Text = "Ollama is installed but not running."; slot.Content = Ui.Button("Start it", () => { slot.Content = null; note.Text = "Starting Ollama…"; _ = Fill(LocalModels.Start()); }); }
            else if (l.Models.Count == 0) note.Text = $"Ollama has no model that understands pictures yet. Open a terminal and type: ollama pull {Providers.Named("Local").DefaultModel}";
            else
            {
                note.Text = "Models in Ollama that understand pictures.";
                if (l.Better(S.Model) is { } b) { S.Models["Local"] = b; _app.Save(brain: true); this.Fill(); return; }
                slot.Content = Combo(l.Models.Select(x => (x, x)), S.Model, x => { S.Models["Local"] = x; _app.Save(brain: true); this.Fill(); });
            }
        }
    }

    async void Later(int ms) { await System.Threading.Tasks.Task.Delay(ms); if (IsVisible && Page == "Models") Fill(); }

    FrameworkElement KeyRow(string name, string hint, string page)
    {
        var have = KeyVault.Has(name);
        var slot = new ContentControl();
        void Saved() => slot.Content = Ui.Row(SavedMark(), Ui.Button("Replace", Edit, "Ghost"), Ui.Button("Remove", () => { KeyVault.Delete(name); _app.Save(brain: true); Edit(); }, "Ghost"));
        void Edit()
        {
            var box = new PasswordBox { Width = 190 };
            Named(box, $"Paste {name}");
            var save = Ui.Button("Save", () => { }, "Primary", new(6, 0, 0, 0));
            save.IsEnabled = false;
            box.PasswordChanged += (_, _) => save.IsEnabled = box.Password.Trim().Length >= 8;
            void Go() { if (!save.IsEnabled) return; if (KeyVault.Save(name, box.Password)) { box.Clear(); Saved(); _app.Save(brain: true); } else save.Content = "Try again"; }
            save.Click += (_, _) => Go();
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Go(); };
            slot.Content = Ui.Row(Ui.Button("Get a key", () => Opener.Shell(page), "LinkButton", new(0, 0, 6, 0)), box, save);
        }
        if (have) Saved(); else Edit();
        return Row(name, hint, slot);
    }
    static TextBlock SavedMark() { var t = new TextBlock { Text = "Saved", FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 8, 0) }; t.SetResourceReference(TextBlock.ForegroundProperty, "Landed"); return t; }

    void Safety()
    {
        var s = Section("Asking first");
        Toggle(s, "Ask before sending, deleting, paying or entering a password", "Off: Freefall asks only before quitting an app or closing a window or tab.", S.ConfirmRisky, v => { S.ConfirmRisky = v; _app.Save(session: true); });
        Toggle(s, "Ask before Enter in a text field", "Enter can send a message. Off: fewer questions in search boxes and forms.", S.AskBeforeEnter, v => { S.AskBeforeEnter = v; _app.Save(brain: true); });
        Add(s, Row("Always asks", "Closing a window or an app, sleep, restart, shutting down and signing out. Say “do it now” to go ahead.", null));
        Add(s, Row("Needs your click", "Passwords, signing in and payments. A spoken yes is not enough for these.", null));
        var n = Ui.Text($"{S.Countdown} s", "Strong", new(10, 3, 0, 0));
        n.Width = 34;
        Add(s, Row("Countdown", "How long a question waits. If you do not answer, Freefall does not do it.", Ui.Row(Named(Slide(S.Countdown, 3, 30, 1, v => { S.Countdown = (int)v; n.Text = $"{S.Countdown} s"; _app.Save(); }), "Countdown"), n)));
        var d = Section("Drive mode");
        Toggle(d, "Allow Drive mode", "Drive uses your real mouse and keyboard. Press Esc twice to stop, or just move the mouse to take over.", S.DriveAllowed, v => { S.DriveAllowed = v; if (!v && S.Mode == Mode.Drive) S.Mode = Mode.Background; _app.Save(session: true); });
        Add(d, Row("Taking over", S.Tolerance switch { Tolerance.Relaxed => "A bump of the mouse does not stop it. A clear move does.", Tolerance.Strict => "Any movement stops it at once.", _ => "A small move of the mouse stops it." }, Tray(Segments(Enum.GetValues<Tolerance>().Select(t => (t.ToString(), S.Tolerance == t, (Action)(() => { S.Tolerance = t; _app.Save(); Fill(); }))), 250))));
        var w = Section("Always on");
        Add(w, Row("Stop everything", "Works in every mode and in every app.", Cap("Esc  Esc")));
        Add(w, Row("Never touched", "Apps running as administrator and the Windows permission prompt. Windows keeps both for you alone.", null));
    }
    static Border Cap(string t) => new() { Style = Ui.Style("Keycap"), Child = Ui.Text(t, "Strong") };

    void Shortcuts()
    {
        var s = Section("Keys");
        Add(s, KeyPick("Push to talk (hold)", S.TalkKeys, false, v => S.TalkKeys = v));
        Add(s, KeyPick("Open the panel", S.OpenKeys, true, v => S.OpenKeys = v));
        Add(s, KeyPick("Also stop with", S.StopKeys, true, v => S.StopKeys = v));
        Add(s, Row("Stop everything", "Always on. It cannot be changed.", Cap("Esc  Esc")));
        _page.Children.Add(Ui.Text("Click a shortcut, then press the new keys. Use Ctrl, Alt or Shift with another key, or a function key alone.", "Note", new(2, 9, 0, 0)));
    }

    FrameworkElement KeyPick(string title, string now, bool clearable, Action<string> set)
    {
        var b = Ui.Button(now.Length == 0 ? "Not set" : now, () => { });
        b.MinWidth = 150;
        var rec = false;
        b.Click += (_, _) => { rec = true; b.Content = "Press the keys…"; b.Focus(); };
        b.LostKeyboardFocus += (_, _) => { if (rec) { rec = false; Fill(); } };
        b.PreviewKeyDown += (_, e) =>
        {
            if (!rec) return;
            e.Handled = true;
            var k = e.Key == Key.System ? e.SystemKey : e.Key;
            if (k == Key.Escape) { rec = false; Fill(); return; }
            if (k is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
            var m = Keyboard.Modifiers;
            var fkey = k is >= Key.F1 and <= Key.F24;
            var name = k == Key.Space ? "Space" : k is >= Key.A and <= Key.Z || fkey ? k.ToString() : k is >= Key.D0 and <= Key.D9 ? k.ToString()[1..] : null;
            var keys = string.Join("+", ((string?[])[m.HasFlag(ModifierKeys.Control) ? "Ctrl" : null, m.HasFlag(ModifierKeys.Alt) ? "Alt" : null, m.HasFlag(ModifierKeys.Shift) ? "Shift" : null, name]).Where(x => x is not null));
            if (name is null || (!fkey && (m & (ModifierKeys.Control | ModifierKeys.Alt)) == 0)) { b.Content = "Add Ctrl or Alt…"; return; }
            if (keys != now && ((string[])[S.TalkKeys, S.OpenKeys, S.StopKeys]).Contains(keys)) { b.Content = "Already in use…"; return; }
            rec = false;
            set(keys);
            _app.Save();
            Fill();
        };
        var row = Ui.Row(b);
        if (clearable && now.Length > 0) row.Children.Add(Ui.Button("\uE711", () => { set(""); _app.Save(); Fill(); }, "IconButton"));
        return Row(title, UI.Tray.Taken.Contains(now) ? "Another program is using these keys. Pick others." : null, Named(row, title));
    }

    void Privacy()
    {
        var p = Section("What leaves your PC");
        Add(p, Row("Share", S.PrivateMode ? "Only that app's windows are sent. Everything else is black, and Freefall reads and acts in that app only." : "Every window on the display you are using can go to the model while Freefall works for you.",
            Tray(Segments([("Whole screen", !S.PrivateMode, () => { S.PrivateMode = false; _app.Save(session: true); Fill(); }), ("One app (Private)", S.PrivateMode, () => { S.PrivateMode = true; _app.Save(session: S.PrivateApp.Length > 0); Fill(); })], 270))));
        if (S.PrivateMode)
        {
            var apps = WindowList.Shareable().Select(a => (a.Name, a.Exe)).ToList();
            if (S.PrivateApp.Length > 0 && !apps.Any(a => a.Exe.Equals(S.PrivateApp, StringComparison.OrdinalIgnoreCase))) apps.Insert(0, ($"{S.PrivateApp} (not open)", S.PrivateApp));
            Add(p, Row("App to share", "Open apps are listed.", Combo([("Pick an app", ""), .. apps], apps.FirstOrDefault(a => a.Exe.Equals(S.PrivateApp, StringComparison.OrdinalIgnoreCase)).Exe ?? "", x => { S.PrivateApp = x; _app.Save(session: x.Length > 0); })));
        }
        Add(p, Row("Right now", _app.Indicator + ".", null));
        var v = Section("What the model sees");
        Toggle(v, "Hide password managers", "1Password, Bitwarden, KeePass, Dashlane, LastPass, Proton Pass and Windows sign-in windows are black in every screenshot. Password fields always are.", S.HidePasswordManagers, x => { S.HidePasswordManagers = x; _app.Save(session: true); });
        Toggle(v, "Let the model see Freefall", "Off: Freefall's own windows and the buddy are left out of screenshots. That includes your own screenshots and recordings: turn this on to take a picture of Freefall.", S.ModelSeesFreefall, x => { S.ModelSeesFreefall = x; _app.Save(); });
        Notes();
        var a = Section("What you agreed to");
        Add(a, Row(S.Accepted is { Count: > 0 } l ? $"Sending to {Disclosure.List(l)}" : "Nothing is sent to any company", "Freefall asks again before a new company gets anything.", S.Accepted is { Count: > 0 } ? Ui.Button("Take it back", () => { S.Accepted = null; _app.Save(session: true); Fill(); }) : null));
    }

    // Notes the model reads while one app is in front
    async void Notes()
    {
        var n = Section("Notes for one app");
        var body = Ui.Column(Ui.Text("Tell Freefall how you use an app, such as “In Outlook, always reply from my work address”. A note goes to the model only while that app is in use.", "Note"));
        n.Children.Add(body);
        var app = new ComboBox { Width = 170 };
        foreach (var a in WindowList.Shareable()) app.Items.Add(new ComboBoxItem { Content = a.Name });
        Named(app, "App");
        var text = new TextBox { MaxLength = 400, Margin = new(6, 0, 6, 0) };
        Named(text, "Note");
        var add = Ui.Button("Add", () => { });
        DockPanel.SetDock(app, Dock.Left);
        DockPanel.SetDock(add, Dock.Right);
        body.Children.Add(new DockPanel { Margin = new(0, 10, 0, 0), Children = { app, add, text } });
        var status = Ui.Text("", "Note", new(0, 6, 0, 0));
        var list = Ui.Column();
        body.Children.Add(status);
        body.Children.Add(list);
        add.Click += async (_, _) =>
        {
            if (app.SelectedItem is not ComboBoxItem { Content: string name } || text.Text.Trim().Length == 0) { status.Text = "Pick an app and write a note."; return; }
            add.IsEnabled = false;
            var (code, o) = await Brain("notes", "--json", "add", name, text.Text.Trim());
            add.IsEnabled = true;
            if (code == 0) { text.Clear(); status.Text = ""; } else status.Text = Reason(o);
            await Load();
        };
        await Load();

        async System.Threading.Tasks.Task Load()
        {
            var (_, o) = await Brain("notes", "--json", "list");
            list.Children.Clear();
            try
            {
                using var doc = JsonDocument.Parse(o);
                if (doc.RootElement.Obj("apps") is not { } apps) return;
                foreach (var a in apps.EnumerateObject())
                {
                    var name = a.Name;
                    var lines = a.Value.ValueKind == JsonValueKind.Array ? a.Value.EnumerateArray().Select(x => x.ToString()).ToList() : [];
                    // "remove" forgets this app's notes only ("clear" would forget every app's).
                    var clear = Ui.Button("Remove", async () => { await Brain("notes", "--json", "remove", name); await Load(); }, "Ghost");
                    list.Children.Add(Row(name, string.Join("\n", lines.Select(x => "•  " + x)), clear));
                }
            }
            catch (JsonException) { }
        }
        static string Reason(string o) { try { using var d = JsonDocument.Parse(o); return Notice.ForWindows(d.RootElement.Str("error", "The note was not saved.")); } catch (JsonException) { return "The note was not saved."; } }
        static async System.Threading.Tasks.Task<(int, string)> Brain(params string[] a)
        {
            try { return await BrainProcess.Run(a); }
            catch (Exception e) when (e is System.IO.IOException or TimeoutException or InvalidOperationException or System.ComponentModel.Win32Exception) { Log.Write($"notes: {e.Message}"); return (1, ""); }
        }
    }

    void About()
    {
        var a = Section("Freefall for Windows");
        Add(a, Row($"Version {Log.AppVersion} Master Edition", "Talk. It clicks. The Windows desktop app for the open-source Freefall agent.", null));
        Add(a, NewVersion());
        Button copy = null!;
        copy = Ui.Button("Copy a report", () => Flyout.Copied(copy, _app.Report()));
        Add(a, Row("Something wrong?", "Copies versions, your choices and the log. Keys and typed text are removed.", copy));
        Add(a, Row("Log and data", Paths.Data, Ui.Button("Open the folder", () => System.Diagnostics.Process.Start("explorer.exe", $"\"{Paths.Data}\""))));
        var c = Section("Credits");
        Add(c, Row("Freefall", "MIT License. Copyright the Freefall contributors. The brain, the protocol and the design come from the Freefall project.", Ui.Button("Project page", () => Opener.Shell("https://github.com/walidboulanouar/freefall"))));
    }
}

/// Equal columns, usable from code with a plain name.
public sealed class UniformGrid2 : System.Windows.Controls.Primitives.UniformGrid;
