// The pictures of the real app for the README, drawn off the screen, large, light and dark. Usage: Raptra.Tests pictures <folder>
// The drawings around them are made by tools/pictures.
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Raptra.Agent;
using Raptra.Core;
using Raptra.UI;

namespace Raptra.Tests;

static class Gallery
{
    const double Large = 2.5;
    const BindingFlags Inside = BindingFlags.NonPublic | BindingFlags.Instance;

    public static int Run(string folder)
    {
        var t = new Thread(() => Draw(folder));
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        return 0;
    }

    static T Get<T>(object of, string field) => (T)of.GetType().GetField(field, Inside)!.GetValue(of)!;
    static void Put(AppState app, string name, object? value) => typeof(AppState).GetProperty(name)!.SetValue(app, value);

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
        var data = System.IO.Path.Combine(folder, "data");
        Directory.CreateDirectory(data);
        Environment.SetEnvironmentVariable("RAPTRA_DATA", data);
        new Settings { Onboarded = true, Provider = "Local", Accepted = [], ShowCompanion = false }.Save();
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var ui = new App { Bare = true };
        ui.InitializeComponent();
        ui.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var app = new AppState();
        var glow = new Wings(app);

        foreach (var look in (string[])["Light", "Dark"])
        {
            Theme.Apply(look);
            void Save(Visual v, double w, double h, string name, double scale = Large)
            {
                var b = new RenderTargetBitmap((int)(w * scale), (int)(h * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
                b.Render(v);
                var e = new PngBitmapEncoder();
                e.Frames.Add(BitmapFrame.Create(b));
                using var f = File.Create(System.IO.Path.Combine(folder, $"{name}-{look}.png"));
                e.Save(f);
            }
            void Shoot(Window w, string name, int wait = 300)
            {
                (w.WindowStartupLocation, w.Left, w.Top, w.ShowActivated, w.ShowInTaskbar) = (WindowStartupLocation.Manual, -20000, 0, false, false);
                if (!w.IsVisible) w.Show();
                Settle(wait);
                Save(w, w.ActualWidth, w.ActualHeight, name);
            }
            // What floats over the screen is never shown here: only its content is drawn.
            void Alone(Window w, string name, Size size)
            {
                var inside = (FrameworkElement)w.Content;
                w.Content = null;
                TextElementFont(inside);
                inside.Measure(size);
                var s = double.IsInfinity(size.Width) ? inside.DesiredSize : size;
                inside.Arrange(new(s));
                inside.UpdateLayout();
                Settle(60);
                Save(inside, s.Width, s.Height, name);
                w.Content = inside;
            }
            static void TextElementFont(FrameworkElement e) => System.Windows.Documents.TextElement.SetFontFamily(e, (FontFamily)Application.Current.Resources["Ui"]);

            // The panel, at rest and at work
            Put(app, nameof(AppState.Link), Link.Connected);
            var fly = new Deck(app);
            Shoot(fly, "panel");
            Put(app, nameof(AppState.Task), new TaskRecord { Id = "9", Title = "Write the price of the table lamp into the note" });
            typeof(AppState).GetMethod("ShowPlan", Inside)!.Invoke(app, [new List<(string, string)> { ("Find the table lamp in the shop", "done"), ("Write its price into the note", "active"), ("Check the note", "") }]);
            app.Steps.Add(new() { Text = "Click “Table lamp Ember”", State = "done", Time = "0.2 s" });
            app.Steps.Add(new() { Text = "Click the last line of the note", State = "done", Time = "0.1 s" });
            app.Steps.Add(new() { Text = "Type 4 characters", State = "active" });
            Put(app, nameof(AppState.Status), Status.Working);
            Shoot(fly, "panel-working");
            fly.Close();
            Put(app, nameof(AppState.Task), null);
            app.Steps.Clear();

            // The raptor in each state. As long as Raptra is not set up it shows nothing by itself.
            app.S.Onboarded = false;
            foreach (var s in Enum.GetValues<Status>())
            {
                Put(app, nameof(AppState.Status), s);
                var near = new Companion(app);
                var (bird, tag) = (Get<RaptorMark>(near, "_bird"), Get<Cut>(near, "_tag"));
                near.Look(s, app.StatusText);
                (bird.Level, bird.Phase, bird.Trail) = (0.5, 0.72, s == Status.Working ? new(18, 26) : default);
                tag.Visibility = s == Status.Idle ? Visibility.Collapsed : Visibility.Visible;
                Canvas.SetLeft(tag, 476);
                Canvas.SetTop(tag, 63);
                Alone(near, $"state-{s}", new(900, 160));
            }
            Put(app, nameof(AppState.Status), Status.Idle);
            app.S.Onboarded = true;

            // The question before something risky
            var ask = new Gate(app);
            ask.Say("Press “Send”?", "Click, or say “do it now” or “no”. No answer means no.", 6, 8);
            Alone(ask, "ask", new(684, 150));

            // "Hey Raptra"
            void Now(Assist a, string heard, string answer) { Put(app, nameof(AppState.HeardNow), heard); Put(app, nameof(AppState.AnswerNow), answer); Put(app, nameof(AppState.Level), 0.55); Put(app, nameof(AppState.Assist), a); }
            Now(Assist.Listening, "What is 15 percent", ""); Shoot(glow, "hey-words", 700);
            Now(Assist.Answering, "What is 15 percent of 240?", "15% of 240 = 36"); Shoot(glow, "hey-answer", 600);
            Now(Assist.Off, "", ""); Settle(600);

            // The first start: which model
            var first = new OnboardingWindow(app, () => { });
            Shoot(first, "welcome", 700);
            for (var i = 1; i < 5; i++) { typeof(OnboardingWindow).GetMethod("Go", Inside)!.Invoke(first, [i]); Shoot(first, $"welcome-{i + 1}"); }
            first.Close();
        }
        app.Speech.Stop();
        Environment.Exit(0);
    }
}
