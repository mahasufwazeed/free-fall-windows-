// Pictures of every window, drawn off the screen, in light and dark. Usage: Raptra.Tests looks <folder>
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Raptra.Agent;
using Raptra.Core;
using Raptra.UI;

namespace Raptra.Tests;

static class Looks
{
    public static int Run(string folder)
    {
        var t = new Thread(() => Draw(folder));
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        return 0;
    }

    static void Settle(int ms)
    {
        var f = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        timer.Tick += (_, _) => { timer.Stop(); f.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(f);
    }

    static void Draw(string folder)
    {
        Directory.CreateDirectory(folder);
        var data = Path.Combine(folder, "data");
        Directory.CreateDirectory(data);
        Environment.SetEnvironmentVariable("RAPTRA_DATA", data);
        new Settings { Onboarded = true, Provider = "Local", Accepted = [] }.Save();
        var h = new History();
        h.Add(new() { Id = "1", Title = "Open Notepad and write a shopping list", Landed = true, Started = DateTime.UtcNow.AddHours(-3), Ended = DateTime.UtcNow.AddHours(-3).AddSeconds(14), Steps = [new() { Text = "Open Notepad", Status = "done", Ms = 900 }, new() { Text = "Type 42 characters", Status = "done", Ms = 310 }] });
        h.Add(new() { Id = "2", Title = "Send the report to the team", Problem = "Stopped by you", Started = DateTime.UtcNow.AddMinutes(-40), Ended = DateTime.UtcNow.AddMinutes(-40).AddSeconds(6) });
        h.Add(new() { Id = "3", Title = "What does this error mean?", Landed = true, Answer = "The file is open in another program. Close it there and try again.", Started = DateTime.UtcNow.AddMinutes(-2), Ended = DateTime.UtcNow.AddMinutes(-2).AddSeconds(4) });

        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext()); // as in the running app
        // The app itself must not start here (tray, hotkeys, brain): only its styles are needed.
        var ui = new App { Bare = true };
        ui.InitializeComponent();
        ui.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        using (var m = Memory.Load(data))
        {
            m.Tell("My manager is Priya, and mails to her are short and polite");
            m.Tell("I use Edge for work and Chrome for everything else");
            m.Record("make a table of the open invoices", true, "The table is in Excel: 12 invoices, 4 of them late", "excel", ["Open Excel"]);
            m.Record("சென்னைக்கு ரயில் நேரம் பாரு", true, "அடுத்த ரயில் 18:40");
            m.Record("book a table for two", false, "The page asked for a phone number");
            m.Flush();
        }
        var flows = new Workflows();
        flows.All.Add(new() { Name = "Good morning", Steps = ["volume 30", "open Gmail", "tell me who wrote to me since yesterday"], Timed = true, Time = "08:30", Days = [.. Workflow.Everyday[..5]], Ran = DateTime.UtcNow.AddHours(-5), Worked = true });
        flows.All.Add(new() { Name = "Quiet time", Steps = ["mute", "brightness 40", "show desktop"], Last = "The screen's brightness cannot be set", Ran = DateTime.UtcNow.AddDays(-1) });
        flows.Save();
        var open = UnfinishedTasks.Load();
        open.Put(new() { Goal = "Find the three cheapest flights to Berlin, put them in a table and mail it to Anna", State = "stopped", Summary = "Stopped by you", Steps = [new() { Text = "Find the flights", State = "done" }, new() { Text = "Make the table", State = "done" }, new() { Text = "Mail it to Anna" }] });
        var app = new AppState();
        var glow = new Wings(app);
        foreach (var look in (string[])["Light", "Dark"])
        {
            Skin.Apply(look);
            void Shoot(Window w, string name, int wait = 250)
            {
                (w.WindowStartupLocation, w.Left, w.Top, w.ShowActivated, w.ShowInTaskbar) = (WindowStartupLocation.Manual, -20000, 0, false, false);
                if (!w.IsVisible) w.Show();
                Settle(wait);
                var b = new RenderTargetBitmap((int)(w.ActualWidth * 1.25), (int)(w.ActualHeight * 1.25), 120, 120, PixelFormats.Pbgra32);
                b.Render(w);
                var e = new PngBitmapEncoder();
                e.Frames.Add(BitmapFrame.Create(b));
                using var f = File.Create(Path.Combine(folder, $"{name}-{look}.png"));
                e.Save(f);
            }
            var fly = new Deck(app);
            Shoot(fly, "panel");
            typeof(AppState).GetProperty(nameof(AppState.Task))!.SetValue(app, new TaskRecord { Id = "9", Title = "Find the price of the lamp, write it into the note and save it" });
            typeof(AppState).GetMethod("ShowPlan", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(app, [new List<(string, string)> { ("Open the shop and find the lamp", "done"), ("Write the price into the note", "active"), ("Save the note", "waiting") }]);
            app.Steps.Add(new() { Text = "Click", State = "done", Time = "0.2 s" });
            app.Steps.Add(new() { Text = "Type 26 characters", State = "active" });
            typeof(AppState).GetProperty(nameof(AppState.Status))!.SetValue(app, Status.Working);
            Shoot(fly, "panel-working");
            fly.Close();
            typeof(AppState).GetProperty(nameof(AppState.Task))!.SetValue(app, null);
            app.Steps.Clear();
            app.DismissAnswer();
            typeof(AppState).GetProperty(nameof(AppState.Status))!.SetValue(app, Status.Idle);

            // A conversation without keys
            void Now(Assist a, string heard, string answer) { foreach (var (n, v) in new (string, object)[] { (nameof(AppState.HeardNow), heard), (nameof(AppState.AnswerNow), answer), (nameof(AppState.Level), 0.55), (nameof(AppState.Assist), a) }) typeof(AppState).GetProperty(n)!.SetValue(app, v); }
            Now(Assist.Listening, "", ""); Shoot(glow, "glow-listening", 700);
            Now(Assist.Listening, "What is fifteen times", ""); Shoot(glow, "glow-words", 500);
            Now(Assist.Answering, "What is fifteen times seven?", "15 × 7 = 105"); Shoot(glow, "glow-answer", 500);
            Now(Assist.Answering, "Who wrote to me this morning?", "Three people did. Priya asks for the report by Friday, Anna moved the lunch to one o'clock, and the bank says that your new card is on its way. None of them needs an answer today."); Shoot(glow, "glow-long", 500);
            Now(Assist.Off, "", ""); Settle(600);

            var set = new SettingsWindow(app);
            foreach (var page in (string[])["General", "Voice", "Models", "Workflows", "Memory", "Contacts", "Phone", "Safety", "Shortcuts", "Privacy", "About"]) { set.Go(page); Shoot(set, "settings-" + page, page is "Models" ? 1800 : page is "Voice" or "Privacy" ? 900 : 150); }
            // The page About, from the question to the finished download
            var installed = Path.Combine(AppContext.BaseDirectory, "raptra-files.txt");
            File.WriteAllText(installed, "");
            var (web, update) = Updating.Pretend();
            SettingsWindow.Update = update;
            set.Go("General"); set.Go("About"); Shoot(set, "update-asks");
            _ = update.Look(); Shoot(set, "update-found", 900);
            _ = update.Load(); Shoot(set, "update-loads", 500);
            for (var i = 0; i < 40 && update.Now == Updates.Step.Loading; i++) Shoot(set, "update-ready", 250);
            web.Has["latest"] = (403, [], 0);
            _ = update.Look(); Shoot(set, "update-not", 700);
            web.Dispose();
            File.Delete(installed);
            Updates.Tidy();
            set.Go("Phone");
            app.Phones.StartPairing("tcp://127.0.0.1:1");
            Settle(900);
            Shoot(set, "settings-Phone-code");
            if (All(set).OfType<System.Windows.Controls.RadioButton>().Any(b => b.Content as string == "iPhone")) throw new InvalidOperationException("the iPhone is offered although its page is not online");
            SettingsWindow.Iphones = true;
            set.Go("General"); set.Go("Phone");
            Settle(400);
            All(set).OfType<System.Windows.Controls.RadioButton>().First(b => b.Content as string == "iPhone").RaiseEvent(new(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Settle(400);
            Shoot(set, "settings-Phone-iphone");
            SettingsWindow.Iphones = false;
            app.Phones.StopPairing();
            // The list of what you can say, opened
            set.Go("Voice");
            Settle(900);
            static IEnumerable<DependencyObject> All(DependencyObject d) { for (var i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) { var c = VisualTreeHelper.GetChild(d, i); yield return c; foreach (var x in All(c)) yield return x; } }
            All(set).OfType<System.Windows.Controls.Button>().First(b => b.Content as string == "Show the list").RaiseEvent(new(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Settle(900);
            All(set).OfType<System.Windows.Controls.ScrollViewer>().First(v => v.ScrollableHeight > 0).ScrollToVerticalOffset(330);
            Shoot(set, "settings-Voice-list");
            set.Go("Workflows");
            Settle(200);
            All(set).OfType<System.Windows.Controls.Button>().First(b => System.Windows.Automation.AutomationProperties.GetName(b) == "Edit Good morning").RaiseEvent(new(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Settle(1500);
            Shoot(set, "settings-Workflows-edit", 900);
            set.Close();
            var his = new HistoryWindow(app);
            his.Fill();
            Shoot(his, "history");
            his.Close();
        }
        app.Speech.Stop();
        Environment.Exit(0);
    }
}
