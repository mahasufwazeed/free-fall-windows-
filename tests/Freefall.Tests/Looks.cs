// Pictures of every window, drawn off the screen, in light and dark. Usage: Freefall.Tests looks <folder>
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Freefall.Agent;
using Freefall.Core;
using Freefall.UI;

namespace Freefall.Tests;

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
        Environment.SetEnvironmentVariable("FREEFALL_DATA", data);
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
        var app = new AppState();
        foreach (var look in (string[])["Light", "Dark"])
        {
            Theme.Apply(look);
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
            var fly = new Flyout(app);
            Shoot(fly, "panel");
            typeof(AppState).GetProperty(nameof(AppState.Task))!.SetValue(app, new TaskRecord { Id = "9", Title = "Reply to Sam that Friday works" });
            app.Steps.Add(new() { Text = "Click", State = "done", Time = "0.2 s" });
            app.Steps.Add(new() { Text = "Type 26 characters", State = "active" });
            typeof(AppState).GetProperty(nameof(AppState.Status))!.SetValue(app, Status.Working);
            Shoot(fly, "panel-working");
            fly.Close();
            typeof(AppState).GetProperty(nameof(AppState.Task))!.SetValue(app, null);
            app.Steps.Clear();
            typeof(AppState).GetProperty(nameof(AppState.Status))!.SetValue(app, Status.Idle);

            var set = new SettingsWindow(app);
            foreach (var page in (string[])["General", "Voice", "Models", "Safety", "Shortcuts", "Privacy", "About"]) { set.Go(page); Shoot(set, "settings-" + page, page is "Models" ? 1800 : page is "Voice" or "Privacy" ? 900 : 150); }
            // The list of what you can say, opened
            set.Go("Voice");
            Settle(900);
            static IEnumerable<DependencyObject> All(DependencyObject d) { for (var i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) { var c = VisualTreeHelper.GetChild(d, i); yield return c; foreach (var x in All(c)) yield return x; } }
            All(set).OfType<System.Windows.Controls.Button>().First(b => b.Content as string == "Show the list").RaiseEvent(new(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Settle(900);
            All(set).OfType<System.Windows.Controls.ScrollViewer>().First(v => v.ScrollableHeight > 0).ScrollToVerticalOffset(330);
            Shoot(set, "settings-Voice-list");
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
