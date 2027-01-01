// Pictures of every window, drawn off the screen, in light and dark. Usage: Raptra.Tests looks <folder>
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Raptra.Agent;
using Raptra.Native;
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
            // The numbers lie over what other programs show, so there is something to lie on.
            {
                var on = Core.Numbered.Of([.. Enumerable.Range(0, 14).Select(i => (new Core.RectD(20 + i * 34, 16, 28, 28), "button", "")), (new(20, 60, 300, 34), "field", "To"), (new(20, 104, 460, 150), "document", ""), (new(20, 268, 96, 34), "button", "Send"), (new(124, 268, 96, 34), "button", "Attach"), .. Enumerable.Range(0, 6).Select(i => (new Core.RectD(340, 60 + i * 7.5, 140, 7), "row", $"{i}"))]);
                var sheet = new NumberSheet(new Native.DisplayInfo(1, 0, new(0, 0, 640, 400), new(0, 0, 640, 400), 1.25, "", true));
                typeof(NumberSheet).GetField("_tags", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(sheet, on.Select(t => t.Tag).ToList());
                var top = (FrameworkElement)sheet.Content;
                top.Measure(new(512, 320)); top.Arrange(new(0, 0, 512, 320));
                var under = new DrawingVisual();
                using (var d = under.RenderOpen())
                {
                    d.DrawRectangle(look == "Dark" ? Brushes.Black : Brushes.White, null, new(0, 0, 512, 320));
                    foreach (var (_, t) in on) d.DrawRectangle(look == "Dark" ? Brushes.DimGray : Brushes.Gainsboro, null, new(t.Rect.X, t.Rect.Y, t.Rect.W, t.Rect.H));
                }
                var b = new RenderTargetBitmap(1024, 640, 192, 192, PixelFormats.Pbgra32);
                b.Render(under); b.Render(top);
                var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b));
                using var f = File.Create(Path.Combine(folder, $"numbers-{look}.png")); e.Save(f);
                sheet.Close();
            }
            var fly = new Deck(app);
            Shoot(fly, "panel");
            app.Vigils.All.AddRange([new() { What = "the download is finished", Kind = "download", Seen = "43 percent" }, new() { What = "the export is done", Then = "click save" }]);
            fly.Close();
            fly = new Deck(app);
            Shoot(fly, "panel-watch");
            app.Vigils.All.Clear();
            foreach (var (name, at) in new[] { ("panel-pack", 31), ("panel-pack-back", 47) })
            {
                var pack = new Core.Pack(new("Downloads", "invoices", "Go through all invoices in Downloads and make a table with company, date and total"), folder, [.. Enumerable.Range(1, 47).Select(i => $"bill {i}.pdf")], 8);
                for (var i = 0; i < 47; i++) pack.Rows[i].State = i < at ? i % 17 == 9 ? "other" : i == 22 ? "failed" : "done" : i < at + 8 ? "out" : "wait";
                var done = at == 47;
                typeof(Core.Pack).GetProperty(nameof(Core.Pack.Stage))!.SetValue(pack, done ? "done" : "read");
                if (done) { typeof(Core.Pack).GetProperty(nameof(Core.Pack.Answer))!.SetValue(pack, "All invoices together come to 7,260.40 euros. The largest is from Harbour Ltd with 1,912 euros."); typeof(Core.Pack).GetProperty(nameof(Core.Pack.Table))!.SetValue(pack, Path.Combine(folder, "none.xlsx")); }
                typeof(Core.Pack).GetProperty(nameof(Core.Pack.Title))!.SetValue(pack, "Invoices");
                var packStop = typeof(AppState).GetField("_packStop", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
                packStop.SetValue(app, done ? null : new CancellationTokenSource());
                typeof(AppState).GetProperty(nameof(AppState.Pack))!.SetValue(app, pack);
                fly.Close();
                fly = new Deck(app);
                Shoot(fly, name);
            }
            typeof(AppState).GetProperty(nameof(AppState.Pack))!.SetValue(app, null);
            // Shown once: while Raptra watches, what it has learned, and a table that could not be finished.
            var shown = new Lesson();
            shown.Lines.AddRange(["open “Members”", "click “New member”", "fill “Full name” with “Anna Berg”", "fill the field next to “City” with “Bonn”", "click “Save”"]);
            shown.Left.Add("A password. You type it yourself");
            var pupil = typeof(AppState).GetField("_pupil", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            var fit = Lesson.Match(shown.Lines, new Table(["Name", "City"], [["Anna Berg", "Bonn"], ["Ben Ode", "Kiel"], ["Zoe Lang", "Ulm"]]))!;
            foreach (var name in (string[])["panel-lesson-watching", "panel-lesson", "panel-lesson-rows", "panel-habit"])
            {
                pupil.SetValue(app, name.EndsWith("watching") ? new Pupil(null!, _ => false, false) : null);
                typeof(AppState).GetProperty(nameof(AppState.Lesson))!.SetValue(app, name is "panel-lesson" or "panel-lesson-rows" ? shown : null);
                typeof(AppState).GetProperty(nameof(AppState.RowsWork))!.SetValue(app, name.EndsWith("rows") ? new AppState.RowWork("What you showed me", "Contacts", fit, [["Anna Berg", "Bonn"], ["Ben Ode", "Kiel"], ["Zoe Lang", "Ulm"]], [1, 2]) { Order = new(Do.Again), Trouble = "it is not there (Click “New member”)" } : null);
                typeof(AppState).GetProperty(nameof(AppState.Habit))!.SetValue(app, name.EndsWith("habit") ? new Habits.Habit(["Open Outlook", "Open Teams"], null, "08:55", [.. Workflow.Everyday.Take(5)], 4, []) : null);
                fly.Close();
                fly = new Deck(app);
                Shoot(fly, name);
            }
            typeof(AppState).GetProperty(nameof(AppState.Habit))!.SetValue(app, null);
            fly.Close();
            fly = new Deck(app);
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
            All(set).OfType<System.Windows.Controls.RadioButton>().First(b => b.Content as string == "iPhone").RaiseEvent(new(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Settle(400);
            Shoot(set, "settings-Phone-iphone");
            app.Phones.StopPairing();
            // With a phone: whether it finds this PC from afar, and what that takes
            using (var relay = new FakeRelay())
            {
                KeyVault.Save("phone-looks", Convert.ToBase64String(new byte[32]));
                app.S.Phones.Add(new PhoneDevice { Id = "looks", Name = "Pixel 9", Seen = DateTime.UtcNow });
                (app.S.PhoneRelay, app.S.PhoneOn) = (relay.Address, true);
                app.UsePhones();
                CodePhone.Until(() => app.Phones.Lines.Any(l => l.Up));
                set.Go("General"); set.Go("Phone");
                Settle(700);
                All(set).OfType<System.Windows.Controls.ScrollViewer>().First(v => v.ScrollableHeight > 0).ScrollToVerticalOffset(260);
                Shoot(set, "settings-Phone-linked");
                app.S.Phones.Clear();
                (app.S.PhoneRelay, app.S.PhoneOn) = ("", false);
                app.UsePhones();
                KeyVault.Delete("phone-looks");
                Startup.Forget();
            }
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
