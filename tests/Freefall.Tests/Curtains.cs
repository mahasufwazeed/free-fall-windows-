// The display lock on the real screen. It is seen for some seconds, so it waits until nobody has touched this PC for a while.
// Usage: Freefall.Tests curtain <folder for the pictures> [seconds without a touch before it starts]
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Freefall.Core;
using Freefall.Native;
using Freefall.UI;

namespace Freefall.Tests;

static class Curtains
{
    [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize, dwTime; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO i);
    [DllImport("kernel32.dll")] static extern uint GetTickCount();
    static double Idle() { var i = new LASTINPUTINFO { cbSize = 8 }; return GetLastInputInfo(ref i) ? unchecked(GetTickCount() - i.dwTime) / 1000.0 : 0; }

    static readonly List<string> Failed = [];
    static void Check(string what, bool ok, object? got = null) { Console.WriteLine($"  {(ok ? "ok  " : "FAIL")} {what}{(got is null ? "" : $" ({got})")}"); if (!ok) Failed.Add(what); }

    /// Lets the windows of this program work while the test waits.
    static void Wait(int ms) { var f = new DispatcherFrame(); var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (_, _) => { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f); }

    static bool Until(Func<bool> f, int ms) { for (var t = Stopwatch.StartNew(); t.ElapsedMilliseconds < ms; Wait(40)) if (f()) return true; return f(); }

    /// How much neighbouring points differ, on average: text has much of it, a blur next to none.
    public static double Detail(byte[] jpeg)
    {
        var f = new System.Windows.Media.Imaging.FormatConvertedBitmap(System.Windows.Media.Imaging.BitmapFrame.Create(new MemoryStream(jpeg)), System.Windows.Media.PixelFormats.Gray8, null, 0);
        int w = f.PixelWidth, h = f.PixelHeight;
        var b = new byte[w * h];
        f.CopyPixels(b, w, 0);
        double sum = 0;
        long n = 0;
        // Not the middle: the words of the lock itself are there.
        for (var y = 0; y < h; y++) for (var x = 1; x < w; x++) if (Math.Abs(x - w / 2) > w / 5 || Math.Abs(y - h / 2) > h / 5) { sum += Math.Abs(b[y * w + x] - b[y * w + x - 1]); n++; }
        return sum / n;
    }

    sealed class Layer : FloatingWindow { public Layer() : base(true) { } }

    /// How much of the right edge is the same in both. The Start menu is on the left or in the middle, and the taskbar comes with it.
    static double Same(byte[] a, byte[] b)
    {
        static (byte[], int, int) Grey(byte[] j)
        {
            var f = new System.Windows.Media.Imaging.FormatConvertedBitmap(System.Windows.Media.Imaging.BitmapFrame.Create(new MemoryStream(j)), System.Windows.Media.PixelFormats.Gray8, null, 0);
            var g = new byte[f.PixelWidth * f.PixelHeight];
            f.CopyPixels(g, f.PixelWidth, 0);
            return (g, f.PixelWidth, f.PixelHeight);
        }
        var ((x, w, h), (y, _, _)) = (Grey(a), Grey(b));
        var same = 0;
        int from = w * 4 / 5, to = h * 9 / 10;
        for (var r = 0; r < to; r++) for (var c = from; c < w; c++) if (Math.Abs(x[r * w + c] - y[r * w + c]) < 24) same++;
        return same / (double)(to * (w - from));
    }

    /// Where the time goes. Nothing is seen on the screen.
    static int Speed()
    {
        var d = Displays.All()[0];
        int w = (int)d.Bounds.W / Blur.Smaller, h = (int)d.Bounds.H / Blur.Smaller;
        double Took(int n, Action a) { a(); var p = Process.GetCurrentProcess(); p.Refresh(); var (c, t) = (p.TotalProcessorTime, Stopwatch.StartNew()); for (var i = 0; i < n; i++) { a(); Thread.Sleep(20); } var wall = t.Elapsed.TotalMilliseconds / n - 20; p.Refresh(); Console.WriteLine($"      processor {(p.TotalProcessorTime - c).TotalMilliseconds / n:0.0} ms, wall {wall:0.0} ms"); return wall; }
        Console.WriteLine("  the picture");
        Took(60, () => Curtain.Picture(d.Bounds, w, h));
        var b = new byte[w * h * 4];
        Random.Shared.NextBytes(b);
        Console.WriteLine("  of that, making it soft");
        Took(60, () => Blur.Soften(b, w, h));
        return 0;
    }

    public static int Run(string[] args)
    {
        if (args is ["speed"]) return Speed();
        var (folder, still) = (Path.GetFullPath(args[0]), args.Length > 1 ? int.Parse(args[1]) : 300);
        Directory.CreateDirectory(folder);
        Environment.SetEnvironmentVariable("FREEFALL_DATA", folder); // its log is not the one of the user's Freefall
        for (var t = Stopwatch.StartNew(); Idle() < still || EndToEnd.QuietSeconds() < still; Thread.Sleep(500)) if (t.Elapsed.TotalMinutes > 100) { Console.WriteLine("SKIPPED: this PC is in use"); return 3; }
        Console.WriteLine($"{DateTime.Now:HH:mm:ss} starting, nobody touched this PC for {Idle():0} s");
        var began = GetTickCount();
        bool Touched() { var i = new LASTINPUTINFO { cbSize = 8 }; GetLastInputInfo(ref i); return unchecked((int)(i.dwTime - began)) > 0; }
        var code = 0;
        var ui = new Thread(() =>
        {
            var app = new App { Bare = true };
            app.InitializeComponent();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Freefall.UI.Theme.Apply("Light");
            using var fx = new FixtureApp(folder, "Freefall fixture", 120, 120);
            var uia = new Uia();
            var d = Displays.All()[0];
            var shot = new Capturer(() => 0) { MaxEdge = 1920, Quality = 90, HidePasswordManagers = false };
            byte[] Shot(string name) { var j = shot.Screen(d).Jpeg; File.WriteAllBytes(Path.Combine(folder, name + ".jpg"), j); return j; }
            var save = fx.Rect("save");
            var (x, y) = (save.X + save.W / 2, save.Y + save.H / 2);
            nint Top() => Win32.GetAncestor(Win32.WindowFromPoint(new POINT { X = (int)x, Y = (int)y }), 2);
            // It has to lie on top, whatever program is in front. If it does not, nothing is tried: what is there is not the test's.
            Win32.SetWindowPos(fx.Window, -1, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
            Wait(300);
            if (Top() != fx.Window) { Console.WriteLine("STOPPED: another window is above the test window"); code = 4; return; }
            var clear = Shot("1-before");
            var cpu = Process.GetCurrentProcess();
            Curtain? c = null;
            // Freefall draws on the screen in such a window. It must not take the phone's picture away, either.
            var layer = new Layer { Title = "Freefall test layer", Left = d.Bounds.X / d.Scale, Top = d.Bounds.Y / d.Scale, Width = d.Bounds.W / d.Scale, Height = d.Bounds.H / d.Scale };
            layer.Show();
            layer.SeenByModel(false);
            try
            {
                var clock = Stopwatch.StartNew();
                c = Curtain.Draw("This PC is locked", "Only the connected phone can see and use it. Here: press Ctrl+Alt+Del, choose Lock, and sign in to Windows.", out var problem);
                Check("the display lock is there", c is not null, problem ?? $"{clock.ElapsedMilliseconds} ms");
                if (c is null) return;
                Wait(900);
                if (Touched()) return;
                var through = Shot("2-phone");
                Check("a picture for the phone is as sharp as before", Math.Abs(Detail(through) - Detail(clear)) < Detail(clear) * 0.1, $"{Detail(clear):0.00} before, {Detail(through):0.00} with the lock");
                Check("a click goes through it", Top() == fx.Window);
                Check("accessibility sees through it", uia.At(x, y) is { } n && n.Pid == fx.Pid, uia.At(x, y)?.Name);
                Check("nothing is above it", c.Over is null && !c.IsDark, c.Over);
                // What changes behind it still reaches the phone.
                Win32.SetWindowPos(fx.Window, 0, 420, 260, 0, 0, 0x0001 | 0x0004 | 0x0010);
                Wait(500);
                var moved = Shot("3-phone-moved");
                Check("the phone sees what changes behind it", !moved.AsSpan().SequenceEqual(through) && WindowList.All().Any(w => w.Hwnd == fx.Window && Math.Abs(w.Rect.X - 420) < 12));
                var quick = new Layer { Title = "Freefall test menu", Background = System.Windows.Media.Brushes.White, Left = 40, Top = 40, Width = 300, Height = 200 };
                quick.Show();
                var took = Stopwatch.StartNew();
                while (c.Over is not null && took.ElapsedMilliseconds < 1000) Wait(1);
                Check("a menu that opens is covered at once", took.ElapsedMilliseconds < 60, $"{took.ElapsedMilliseconds} ms");
                quick.Close();
                // The Start menu is drawn above every window a program can show. Then the display goes grey, and only the display.
                void Win() { foreach (var up in (uint[])[0, 2]) { Win32.SendInput(1, [new INPUT { type = 1, u = new() { ki = new() { wVk = 0x5B, dwFlags = up } } }], Marshal.SizeOf<INPUT>()); Thread.Sleep(40); } began = GetTickCount() + 60; }
                Win();
                var open = Until(() => c.IsDark, 2500);
                Check("the display goes grey while the Start menu is open", open && Gamma.IsFlat(d.Device), c.Over ?? "nothing above it");
                Wait(400);
                var beside = Shot("3-start");
                Check("the phone sees the Start menu", Detail(beside) > 1, $"{Detail(beside):0.00}");
                Check("and all beside it, as clearly as before", Same(moved, beside) > 0.97, $"{Same(moved, beside) * 100:0.0}% of the right edge is the same");
                Win();
                Check("and the blur is back when it closes", Until(() => !c.IsDark, 2500) && !Gamma.IsFlat(d.Device), c.Over);
                Wait(300);
                // A Freefall that was killed at that moment leaves the display grey. The next one puts it right.
                Gamma.Flatten(d.Device);
                var stuck = Gamma.IsFlat(d.Device);
                Gamma.Repair();
                Check("a display that stayed grey is put right", stuck && !Gamma.IsFlat(d.Device));
                Gamma.Restore();
                Check("with the phone still seeing all", Same(moved, Shot("3-closed")) > 0.97, $"{Same(moved, Shot("3-closed")) * 100:0.0}%");
                Wait(300);
                cpu.Refresh();
                var (used, at) = (cpu.TotalProcessorTime, Stopwatch.StartNew());
                Wait(3000);
                cpu.Refresh();
                Console.WriteLine($"       the lock itself takes {(cpu.TotalProcessorTime - used).TotalMilliseconds / at.ElapsedMilliseconds * 100:0.0}% of one processor core");
                if (Touched()) return;
                c.Dispose();
                c = Curtain.Draw("This PC is locked", "Only the connected phone can see and use it. Here: press Ctrl+Alt+Del, choose Lock, and sign in to Windows.", out problem, seen: true);
                Wait(1200);
                var dim = Shot("4-display");
                Check("on the display nothing can be read", Detail(dim) < 0.6, $"{Detail(dim):0.00}, was {Detail(clear):0.00}");
                c!.Dispose();
                c = null;
                Wait(300);
                Check("and all is back afterwards", Math.Abs(Detail(Shot("5-after")) - Detail(clear)) < Detail(clear) * 0.15);
            }
            catch (Exception e) { Check("no surprise", false, e.ToString()); }
            finally { c?.Dispose(); layer.Close(); if (Touched()) { Console.WriteLine("STOPPED: someone started using this PC"); code = 4; } }
        });
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        ui.Join();
        Console.WriteLine($"{Failed.Count} failed");
        return code != 0 ? code : Failed.Count > 0 ? 1 : 0;
    }
}
