// Pictures of the windows of the Mac app, drawn without a screen, so they can be made on any computer. Usage: Raptra.Mac.Tests looks <folder>
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Raptra.Agent;
using Raptra.Core;
using Raptra.Native;
using Raptra.UI;

namespace Raptra.Mac.Tests;

static class Looks
{
    static void Settle(int ms) { var end = Environment.TickCount64 + ms; do { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Thread.Sleep(10); } while (Environment.TickCount64 < end); }
    /// What a screen reader finds in the settings, and that it can choose each page.
    static int Aloud(SettingsWindow w)
    {
        var bad = 0;
        w.Show(); Settle(200);
        static IEnumerable<AutomationPeer> All(AutomationPeer p) { yield return p; foreach (var c in p.GetChildren()) foreach (var x in All(c)) yield return x; }
        var top = ControlAutomationPeer.CreatePeerForElement(w);
        foreach (var page in (string[])["Phone", "About", "Contacts", "General"])
        {
            var row = All(top).FirstOrDefault(p => p.GetName() == page && p.GetAutomationControlType() == AutomationControlType.ListItem);
            if (row?.GetProvider<IInvokeProvider>() is { } press) press.Invoke(); else if (row?.GetProvider<ISelectionItemProvider>() is { } pick) pick.Select();
            Settle(150);
            var said = All(top).Where(p => p.IsControlElement()).Select(p => p.GetName() ?? "").ToList();
            var signs = said.Count(n => n.Length == 1 && n[0] is >= '\uE000' and <= '\uF8FF');
            var ok = row is not null && said.Contains(page switch { "Phone" => "Connect a phone", "About" => "This version", "Contacts" => "New contact", _ => "Speed" }) && signs == 0;
            if (!ok) bad++;
            Console.WriteLine($"{(ok ? "ok  " : "FAIL")} a screen reader chooses {page}: {row?.GetType().Name ?? "no row"}, {signs} signs read out{(ok ? "" : $": {string.Join(" | ", said.Take(60))}")}");
        }
        return bad;
    }
    static void Set(AppState app, string what, object? to) => typeof(AppState).GetProperty(what)!.SetValue(app, to);

    public static int Run(string folder, string[] only)
    {
        // On a PC: the library that has every function and does nothing (pretend.py).
        if (OperatingSystem.IsWindows()) System.Runtime.InteropServices.NativeLibrary.SetDllImportResolver(typeof(AppState).Assembly, (name, _, _) => name == "raptra" ? System.Runtime.InteropServices.NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory, "pretend", "raptra.dll")) : 0);
        Directory.CreateDirectory(folder);
        var data = Path.Combine(folder, "data");
        if (Directory.Exists(data)) Directory.Delete(data, true); // made by an earlier run
        Directory.CreateDirectory(data);
        Environment.SetEnvironmentVariable("RAPTRA_DATA", data);
        Host.Mac = true;
        App.Bare = true;
        AppBuilder.Configure<App>().UseSkia().UseHarfBuzz().UseHeadless(new() { UseHeadlessDrawing = false }).SetupWithoutStarting();
        new Settings { Onboarded = true, Provider = "Local", Accepted = [] }.Save();
        var h = new History();
        h.Add(new() { Id = "1", Title = "Open Notes and write a shopping list", Landed = true, Started = DateTime.UtcNow.AddHours(-3), Ended = DateTime.UtcNow.AddHours(-3).AddSeconds(14), Steps = [new() { Text = "Open Notes" }, new() { Text = "Type 26 characters" }] });
        h.Add(new() { Id = "2", Title = "Send the report to the team", Problem = "Stopped by you", Started = DateTime.UtcNow.AddMinutes(-40), Ended = DateTime.UtcNow.AddMinutes(-40).AddSeconds(6) });
        using (var m = Memory.Load(data)) { m.Tell("My manager is Priya, and mails to her are short and polite"); m.Record("make a table of the open invoices", true, "The table is in Numbers: 12 invoices, 4 of them late", "numbers", ["Open Numbers"]); m.Flush(); }
        var bad = 0;
        var app = new AppState();
        if (only.ElementAtOrDefault(0) is not ("Light" or "Dark")) only = ["", .. only];
        foreach (var look in only[0] is "" ? (string[])["Light", "Dark"] : [only[0]])
        {
            Skin.Apply(look);
            void Shoot(Avalonia.Controls.Window w, string name, int wait = 200)
            {
                if (only.Length > 1 && !only[1..].Any(name.Contains)) return;
                try
                {
                    if (!w.IsVisible) w.Show();
                    Settle(wait);
                    if (w.CaptureRenderedFrame() is { } b) b.Save(Path.Combine(folder, $"{name}-{look}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default); else throw new InvalidOperationException("no picture");
                    Console.WriteLine($"ok   {name}-{look}");
                }
                catch (Exception e) { bad++; Console.WriteLine($"FAIL {name}-{look}: {e}"); }
            }
            var deck = new Deck(app);
            Shoot(deck, "panel");
            Set(app, nameof(AppState.Task), new TaskRecord { Id = "9", Title = "Find the price of the lamp, write it into the note and save it" });
            app.Steps.Add(new() { Text = "Click", State = "done", Time = "0.2 s" });
            app.Steps.Add(new() { Text = "Type 26 characters", State = "active" });
            Set(app, nameof(AppState.Status), Status.Working);
            Shoot(deck, "panel-working");
            deck.Close();
            Set(app, nameof(AppState.Task), null);
            app.Steps.Clear();
            Set(app, nameof(AppState.Status), Status.Idle);

            var glow = new Wings(app);
            void Now(Assist a, string heard, string answer) { foreach (var (n, v) in new (string, object)[] { (nameof(AppState.HeardNow), heard), (nameof(AppState.AnswerNow), answer), (nameof(AppState.Level), 0.55), (nameof(AppState.Assist), a) }) Set(app, n, v); }
            Now(Assist.Listening, "What is fifteen times", ""); Shoot(glow, "wings-words", 700);
            Now(Assist.Answering, "What is fifteen times seven?", "15 × 7 = 105"); Shoot(glow, "wings-answer", 500);
            Now(Assist.Off, "", ""); Settle(400);

            var gate = new Gate(app);
            gate.Say("Press “Send” in Mail", "It sends a message.\nClick, or say “do it now” or “no”. No answer means no.", 6, 8);
            Shoot(gate, "gate");
            gate.Hide();
            var tag = new Companion(app);
            tag.Look(Status.Working, "Typing 26 characters");
            Shoot(tag, "companion");
            tag.Hide();

            var set = new SettingsWindow(app);
            if (only.Length < 2) bad += Aloud(set);
            foreach (var page in (string[])["General", "Voice", "Models", "Workflows", "Memory", "Contacts", "Phone", "Safety", "Shortcuts", "Privacy", "About"])
                try { set.Go(page); Shoot(set, "settings-" + page); } catch (Exception e) { bad++; Console.WriteLine($"FAIL settings-{page}: {e}"); }
            app.Phones.StartPairing("tcp://127.0.0.1:1");
            set.Go("Phone");
            Settle(500);
            Shoot(set, "settings-Phone-code");
            app.Phones.StopPairing();
            app.S.Phones.Add(new PhoneDevice { Id = "looks", Name = "Pixel 9", Seen = DateTime.UtcNow });
            set.Go("General"); set.Go("Phone");
            Shoot(set, "settings-Phone-linked");
            app.S.Phones.Clear();
            set.Close();
            var his = new HistoryWindow(app);
            his.Fill();
            Shoot(his, "history");
            his.Close();
            app.S.Onboarded = false;
            // What macOS has to allow, at different moments: just opened, waiting for a switch, all of it open.
            var real = Feel.Rights;
            int[] state = [-1, -1, 0, 0];
            Feel.Rights = [.. real.Select((x, i) => x with { State = () => state[i], First = () => { } })];
            var again = new OnboardingWindow(app, () => { }, only: true);
            Shoot(again, "access-1-first-question", 1400);
            (state[0], state[1]) = (1, 0);
            Shoot(again, "access-2-switch", 1000);
            (state[1], state[2]) = (1, 1);
            Shoot(again, "access-3-restart", 1000);
            again.Close();
            var first = new OnboardingWindow(app, () => { });
            state[3] = 1;
            for (var i = 0; i < 6; i++)
            {
                Shoot(first, $"onboarding-{i}", i == 0 ? 1200 : 200);
                if (i == 5) break; // here the button starts a first try
                if (first.GetVisualDescendants().OfType<Button>().LastOrDefault(b => b.IsVisible && b.IsEnabled && b.Theme == Ui.Style("Primary")) is not { } next) break;
                next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Settle(100);
            }
            first.Close();
            Feel.Rights = real;
            app.S.Onboarded = true;
        }
        Console.WriteLine($"looks: {bad} failed");
        return bad == 0 ? 0 : 1;
    }
}
