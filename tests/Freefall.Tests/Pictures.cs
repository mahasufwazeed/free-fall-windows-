// Checks what a screenshot for the model contains. Usage: Freefall.Tests capture <folder for the pictures>
using System.Diagnostics;
using System.IO;
using System.Windows.Media.Imaging;
using Freefall.Core;
using Freefall.Native;

namespace Freefall.Tests;

static class Pictures
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(nint c);

    static byte[] Pixels(byte[] jpeg, out int w, out int h)
    {
        var f = new FormatConvertedBitmap(BitmapFrame.Create(new MemoryStream(jpeg)), System.Windows.Media.PixelFormats.Bgr32, null, 0);
        (w, h) = (f.PixelWidth, f.PixelHeight);
        var b = new byte[w * h * 4];
        f.CopyPixels(b, w * 4, 0);
        return b;
    }

    /// How long each visible window takes to answer. Program names only.
    public static int Windows()
    {
        var uia = new Uia();
        foreach (var w in WindowList.All().Where(w => w.OnScreen && !WindowList.IsShell(w.Class)))
            for (var i = 0; i < 2; i++)
            {
                var t = Stopwatch.StartNew();
                List<RectD>? r = null; var err = "";
                try { r = uia.PasswordRects(w.Hwnd); } catch (Exception e) { err = e.GetType().Name; }
                Console.WriteLine($"{t.ElapsedMilliseconds,6} ms  {(r is null ? "no answer" : r.Count + " fields")} {err}  {Processes.Exe(w.Pid)}  {w.Class}  {w.Rect.W}x{w.Rect.H}{(w.Tool ? " tool" : "")}{(w.SeeThrough ? " see-through" : "")}{(w.Excluded ? " excluded" : "")}");
            }
        return 0;
    }

    /// Each way of pressing a button, one at a time.
    public static int Press(string folder)
    {
        using var fx = new FixtureApp(folder, "Freefall fixture", 120, 120);
        var uia = new Uia();
        var r = fx.Rect("save");
        double x = r.X + r.W / 2, y = r.Y + r.H / 2;
        var top = Win32.GetAncestor(Win32.WindowFromPoint(new POINT { X = (int)x, Y = (int)y }), 2);
        Console.WriteLine($"fixture {fx.Window:x}, under the point {top:x}, in front {Win32.GetForegroundWindow():x}");
        var n = uia.At(x, y);
        Console.WriteLine($"found {n?.Role} '{n?.Name}' can {n?.Can} pid ok {n?.Pid == fx.Pid}");
        for (var way = 0; way < 2; way++)
        {
            fx.Mark();
            string how;
            try
            {
                if (way == 0) how = $"accessibility: {(n is null ? "-" : uia.Press(n))}";
                else { how = "posted messages"; InputPoster.BackgroundPointer(Planner.Plan(LineParser.Parse($"click {(int)x} {(int)y}"), new Mapping(new RectD(0, 0, 4000, 4000), 4000, 4000)), _ => true); }
            }
            catch (Exception e) { how = e.GetType().Name + " " + e.Message; }
            Thread.Sleep(400);
            Console.WriteLine($"{how} -> {string.Join(" / ", fx.New)}");
        }
        return 0;
    }

    public static int Run(string folder)
    {
        var bad = 0;
        void Check(string what, bool ok, object? got = null) { Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}{(got is null ? "" : $" ({got})")}"); if (!ok) bad++; }
        using var fx = new FixtureApp(folder, "Freefall fixture", 120, 120);
        var uia = new Uia();
        var fields = new SecretFields(uia);
        var d = Displays.At(fx.Rect("window").X, fx.Rect("window").Y);
        var cap = new Capturer(() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency) { Secrets = () => fields.Look() };
        var t = Stopwatch.StartNew();
        var full = cap.Screen(d);
        Check($"whole display in {t.ElapsedMilliseconds} ms", Math.Max(full.Width, full.Height) == 1366, $"{full.Width}x{full.Height}, {full.Jpeg.Length / 1024} KB");
        {
            // Only the part where the test's own window is.
            var a = new Freefall.Core.Mapping(full.Region, full.Width, full.Height).ToFrame(fx.Rect("window"));
            var crop = new CroppedBitmap(BitmapFrame.Create(new MemoryStream(full.Jpeg)), new((int)a[0], (int)a[1], (int)a[2], (int)a[3]));
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(crop));
            using var o = File.Create(Path.Combine(folder, "screen.png")); enc.Save(o);
        }
        t.Restart();
        for (var i = 0; i < 5; i++) cap.Screen(d);
        Check($"then {t.ElapsedMilliseconds / 5} ms each", t.ElapsedMilliseconds / 5 < 300);
        var px = Pixels(full.Jpeg, out var w, out _);
        var m = new Freefall.Core.Mapping(full.Region, full.Width, full.Height);
        int Dark(string name)
        {
            // How much of a control's middle strip is black.
            var r = m.ToFrame(fx.Rect(name));
            int n = 0, all = 0;
            for (var y = (int)r[1] + 5; y < r[1] + r[3] - 5; y++) for (var x = (int)r[0] + 6; x < r[0] + r[2] - 6; x++) { all++; var i = (y * w + x) * 4; if (px[i] + px[i + 1] + px[i + 2] < 60) n++; }
            return all == 0 ? -1 : 100 * n / all;
        }
        var hidden = uia.PasswordRects(fx.Window);
        Check("the password field is found where it is", hidden is [var one1] && Math.Abs(one1.X - fx.Rect("password").X) < 6 && Math.Abs(one1.W - fx.Rect("password").W) < 12, $"found {(hidden is null ? "nothing, unreadable" : string.Join(" ", hidden))}, is at {fx.Rect("password")}, window {fx.Window:x}");
        Check("the password field is black", Dark("password") > 97, $"{Dark("password")} %");
        Check("the field next to it is not", Dark("name") < 20, $"{Dark("name")} %");
        // The same field once its window is no longer the one in front.
        using (var over = new FixtureApp(folder, "Other app", 700, 420))
        {
            px = Pixels(cap.Screen(d).Jpeg, out w, out _);
            Check("still black when another app is in front", Dark("password") > 97, $"{Dark("password")} %");
        }
        t.Restart();
        var one = cap.App(Processes.Bind(fx.Pid)!.Value);
        Check($"one app only in {t.ElapsedMilliseconds} ms", one.Region.W < 900 && one.Region.H < 700, $"{one.Region.W}x{one.Region.H}");
        File.WriteAllBytes(Path.Combine(folder, "private.jpg"), one.Jpeg);
        t.Restart();
        var rows = Uia.Table(uia.Tree(WindowList.All().Where(x => x.Pid == fx.Pid)), fx.Pid, m).Rows;
        Check($"its controls in {t.ElapsedMilliseconds} ms", rows.Any(r => r.Title == "Save") && rows.Any(r => r.Title == "Delete account"), $"{rows.Count} rows");
        Check("the password itself is never read", rows.All(r => r.Value?.Contains("secret") != true) && rows.Any(r => r.Role == Uia.SecureRole));
        return bad == 0 ? 0 : 1;
    }
}
