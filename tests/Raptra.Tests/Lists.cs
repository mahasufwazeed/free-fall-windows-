// Two windows with lists, tick boxes and buttons for the flow tests: one made with Windows Forms, one with WPF.
// Both have the same things in them and write what really happened to the log.
// Usage: Raptra.Tests lists <forms or wpf> <title> <x> <y> <log file> <layout file>
//        Raptra.Tests select <folder>    selects, ticks and scrolls in both without mouse and keyboard, in seconds
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using D = System.Drawing;
using F = System.Windows.Forms;
using W = System.Windows;
using C = System.Windows.Controls;

namespace Raptra.Tests;

static class Lists
{
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    static readonly string[] Reports = [.. Enumerable.Range(1, 120).Select(i => $"Report {i}")], Topics = ["News", "Sports", "Weather", "Music", "Travel", "Food"], Files = ["notes.txt", "photo.png", "plan.pdf", "song.mp3"];
    static string _log = "";
    static Func<nint> _window = () => 0;
    static void Log(string what) => File.AppendAllText(_log, (GetForegroundWindow() == _window() ? "front" : "behind") + "\t" + what + "\n", new UTF8Encoding(false));
    static string All(IEnumerable<string> names) => string.Join(", ", names);

    public static int Run(string[] a)
    {
        _log = a[4];
        var t = new Thread(() => { if (a[0] == "wpf") Wpf(a); else if (a[0] == "chat") Chats.Show(a, Log, r => Ready(a, r), h => _window = h); else Forms(a); });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        return 0;
    }
    public static int Select(string folder)
    {
        int ok = 0, bad = 0;
        var uia = new Raptra.Native.Uia();
        foreach (var kind in (string[])["forms", "wpf"])
        {
            using var on = new FixtureApp(folder, $"Select {kind}", 900, 420, kind);
            IEnumerable<Raptra.Native.UiNode> All(Raptra.Native.UiNode n) => n.Children.SelectMany(All).Prepend(n);
            Raptra.Native.UiNode Tree() => uia.Window(on.Window)!;
            Raptra.Native.UiNode? Item(string name) => All(Tree()).FirstOrDefault(n => n.Name == name && n.Role is "row" or "checkbox" && n.Name == name && !n.Offscreen);
            string Now() => string.Join(",", All(Tree()).Where(n => n.Role == "row" && n.Name.StartsWith("Report") && Raptra.Native.Uia.StateOf(n) == "selected").Select(n => n.Name[7..]));
            void Check(string what, string want, string got) { if (want == got) ok++; else { bad++; Console.WriteLine($"  FAIL {kind}: {what}: wanted {want}, got {got}"); } }
            uia.Press(Item("Report 2")!);
            Check("select one", "2", Now());
            Raptra.Native.Uia.SwitchSelected(Item("Report 5")!);
            Raptra.Native.Uia.SwitchSelected(Item("Report 9")!);
            Check("add two", "2,5,9", Now());
            Raptra.Native.Uia.SwitchSelected(Item("Report 5")!);
            Check("take one out", "2,9", Now());
            uia.Press(Item("Report 7")!);
            Check("select only one again", "7", Now());
            Check("far away", "True", $"{Raptra.Native.Uia.Reveal(Tree(), "Report 88")}");
            Thread.Sleep(150);
            Check("is on the screen", "True", $"{Item("Report 88") is not null}");
            uia.Press(Item("Report 88")!);
            Raptra.Native.Uia.Reveal(Tree(), "Report 4");
            Thread.Sleep(150);
            Check("and back", "True", $"{Item("Report 4") is not null}");
            Raptra.Native.Uia.SwitchSelected(Item("Report 4")!);
            uia.Press(Item("Report 6")!);
            Raptra.Native.Uia.Reveal(Tree(), "Report 88");
            Thread.Sleep(150);
            Check("nothing far away stays selected", "False", $"{Raptra.Native.Uia.StateOf(Item("Report 88")!) == "selected"}");
            Check("not there", "False", $"{Raptra.Native.Uia.Reveal(Tree(), "Report 500")}");
        }
        Console.WriteLine($"{ok} passed, {bad} failed");
        return bad == 0 ? 0 : 1;
    }

    static void Ready(string[] a, D.Rectangle r) { Log("ready"); File.WriteAllText(a[5], $"window {r.X + r.Width / 2} {r.Y + r.Height / 2} {r.X} {r.Y} {r.Width} {r.Height}\n"); }

    static void Forms(string[] a)
    {
        F.Application.EnableVisualStyles();
        var form = new F.Form { Text = a[1], StartPosition = F.FormStartPosition.Manual, Location = new(int.Parse(a[2]), int.Parse(a[3])), ClientSize = new(760, 470), Font = new("Segoe UI", 10) };
        var reports = new F.ListBox { AccessibleName = "Reports", SelectionMode = F.SelectionMode.MultiExtended, Bounds = new(20, 20, 220, 300) };
        reports.Items.AddRange(Reports);
        var topics = new F.CheckedListBox { AccessibleName = "Topics", Bounds = new(260, 20, 220, 170) }; // one click selects, the next one ticks
        topics.Items.AddRange(Topics);
        var files = new F.ListView { AccessibleName = "Files", View = F.View.Details, CheckBoxes = true, FullRowSelect = true, Bounds = new(500, 20, 240, 170) };
        files.Columns.Add("Name", 200);
        foreach (var f in Files) files.Items.Add(f);
        files.Items[0].Checked = true;
        var read = new F.CheckBox { Text = "I have read it", Bounds = new(260, 210, 200, 30) };
        var daily = new F.RadioButton { Text = "Daily", Checked = true, Bounds = new(500, 210, 100, 30) };
        var weekly = new F.RadioButton { Text = "Weekly", Bounds = new(610, 210, 120, 30) };
        var archive = new F.Button { Text = "Archive selected", Bounds = new(20, 340, 220, 40) };
        var delete = new F.Button { Text = "Delete selected", Bounds = new(20, 390, 220, 40) };
        var go = new F.Button { Text = "Continue", Enabled = false, Bounds = new(260, 260, 220, 40) };
        var apply = new F.Button { Text = "Apply choices", Bounds = new(500, 260, 220, 40) };
        var info = new F.TextBox { AccessibleName = "Note", Bounds = new(260, 340, 460, 30) };
        form.Controls.AddRange([reports, topics, files, read, daily, weekly, archive, delete, go, apply, info]);
        IEnumerable<string> Picked() => reports.SelectedItems.Cast<string>();
        archive.Click += (_, _) => Log("archive " + All(Picked()));
        delete.Click += (_, _) => Log("delete " + All(Picked()));
        read.CheckedChanged += (_, _) => { go.Enabled = read.Checked; Log($"read {read.Checked}"); };
        go.Click += (_, _) => Log("continue");
        info.TextChanged += (_, _) => Log("note " + info.Text);
        apply.Click += (_, _) => Log($"apply {All(topics.CheckedItems.Cast<string>())} | {All(files.CheckedItems.Cast<F.ListViewItem>().Select(i => i.Text))} | {(weekly.Checked ? "weekly" : "daily")}");
        _window = () => form.Handle;
        form.Shown += (_, _) => Ready(a, form.Bounds);
        var end = new F.Timer { Interval = 300_000, Enabled = true };
        end.Tick += (_, _) => form.Close();
        F.Application.Run(form);
    }

    static void Wpf(string[] a)
    {
        var page = new C.Canvas();
        T Put<T>(T c, double x, double y, double w, double h) where T : W.FrameworkElement { (c.Width, c.Height) = (w, h); C.Canvas.SetLeft(c, x); C.Canvas.SetTop(c, y); page.Children.Add(c); return c; }
        static T Named<T>(T c, string name) where T : W.DependencyObject { W.Automation.AutomationProperties.SetName(c, name); return c; }
        // Rows further down do not exist for Windows until the list is scrolled there.
        var reports = Named(Put(new C.ListBox { SelectionMode = C.SelectionMode.Extended, ItemsSource = Reports }, 20, 20, 220, 300), "Reports");
        var topics = Named(Put(new C.ListBox(), 260, 20, 220, 170), "Topics");
        foreach (var t in Topics) topics.Items.Add(new C.CheckBox { Content = t });
        var files = Named(Put(new C.ListView(), 500, 20, 220, 170), "Files");
        foreach (var f in Files) files.Items.Add(new C.CheckBox { Content = f, IsChecked = f == Files[0] });
        var read = Put(new C.CheckBox { Content = "I have read it" }, 260, 210, 200, 30);
        Put(new C.RadioButton { Content = "Daily", IsChecked = true }, 500, 210, 100, 30);
        var weekly = Put(new C.RadioButton { Content = "Weekly" }, 610, 210, 120, 30);
        var archive = Put(new C.Button { Content = "Archive selected" }, 20, 340, 220, 40);
        var delete = Put(new C.Button { Content = "Delete selected" }, 20, 390, 220, 40);
        var go = Put(new C.Button { Content = "Continue", IsEnabled = false }, 260, 260, 220, 40);
        var apply = Put(new C.Button { Content = "Apply choices" }, 500, 260, 220, 40);
        var info = Named(Put(new C.TextBox(), 260, 340, 460, 30), "Note");
        IEnumerable<string> Picked() => Reports.Where(reports.SelectedItems.Contains);
        static IEnumerable<string> Ticked(C.ItemsControl l) => l.Items.Cast<C.CheckBox>().Where(b => b.IsChecked == true).Select(b => (string)b.Content);
        archive.Click += (_, _) => Log("archive " + All(Picked()));
        delete.Click += (_, _) => Log("delete " + All(Picked()));
        void Read() { go.IsEnabled = read.IsChecked == true; Log($"read {read.IsChecked}"); }
        read.Checked += (_, _) => Read();
        read.Unchecked += (_, _) => Read();
        go.Click += (_, _) => Log("continue");
        info.TextChanged += (_, _) => Log("note " + info.Text);
        apply.Click += (_, _) => Log($"apply {All(Ticked(topics))} | {All(Ticked(files))} | {(weekly.IsChecked == true ? "weekly" : "daily")}");
        var w = new W.Window { Title = a[1], Content = page, Width = 780, Height = 510, ResizeMode = W.ResizeMode.NoResize, WindowStartupLocation = W.WindowStartupLocation.Manual };
        _window = () => new W.Interop.WindowInteropHelper(w).Handle;
        w.SourceInitialized += (_, _) => Raptra.Native.Win32.SetWindowPos(_window(), 0, int.Parse(a[2]), int.Parse(a[3]), 0, 0, 0x0001 | 0x0004);
        w.ContentRendered += (_, _) => { Raptra.Native.Win32.GetWindowRect(_window(), out var r); Ready(a, new(r.Left, r.Top, r.Width, r.Height)); };
        var end = new W.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(5), IsEnabled = true };
        end.Tick += (_, _) => w.Close();
        w.ShowDialog();
    }
}
