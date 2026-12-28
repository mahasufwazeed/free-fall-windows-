using System.IO;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.Tests;

/// The apps of this PC as the phone gets them. Only reads: nothing is opened.
static class Shortcuts
{
    public static void Run(Action<string, bool, object?> check)
    {
        var all = AppList.Of(
        [
            ("Zoom", "zoom.exe"), ("Google Chrome", @"{6D809377}\Google\chrome.exe"), ("Chrome help", "https://support.google.com"), ("Git Release Notes", @"C:\Git\ReleaseNotes.html"), ("Manual", @"C:\x\guide.PDF"),
            ("Uninstall Zoom", "unzoom.exe"), ("Zoom Uninstaller", "un2.exe"), ("  ", "blank.exe"), ("No path", " "), ("google chrome", @"{6d809377}\google\CHROME.exe"), (" Two \t lines\n here ", "lines.exe"), (new string('n', 90), "long.exe"),
        ]);
        check("web pages, manuals and uninstallers are no apps", all.All(a => a.Name is "Zoom" or "Google Chrome" or "Two lines here" || a.Name.StartsWith("nnn")) && all.Count == 4, string.Join(" / ", all.Select(a => a.Name)));
        check("they stand in order", all.Select(a => a.Name).SequenceEqual(all.Select(a => a.Name).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)), null);
        check("a long name is cut", all.Max(a => a.Name.Length) == 60, null);
        check("an id says nothing of the path, and is always the same", AppList.IdOf(@"C:\A\b.exe") == AppList.IdOf(@" c:\a\B.EXE ") && AppList.IsId(AppList.IdOf("x")) && AppList.IdOf("x") != AppList.IdOf("y"), AppList.IdOf("x"));
        foreach (var bad in (string[])["", "calc.exe", "0123456789ABCDEF", "0123456789abcde", @"..\..\x", "0123456789abcdef0"]) check($"“{bad}” is no id", !AppList.IsId(bad), null);

        // The phone asks for the list, for icons and for an app at the same time, right after the start
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var counts = new int[5];
        System.Threading.Tasks.Parallel.For(0, counts.Length, new() { MaxDegreeOfParallelism = counts.Length }, i => { Thread.Sleep(i * 350); counts[i] = Opener.Apps().Count; });
        check("asked five times at once: each gets the whole list", counts.Distinct().Count() == 1 && counts[0] > 10, string.Join(", ", counts));
        Console.WriteLine($"       five at once: {clock.ElapsedMilliseconds} ms");

        // What is really there
        clock.Restart();
        var real = Opener.List();
        check("this PC has apps", real.Count > 10 && real.DistinctBy(a => a.Id).Count() == real.Count, real.Count);
        var took = clock.ElapsedMilliseconds;
        check("each can be found by its id", real.All(a => Opener.ById(a.Id)?.Path == a.Path) && Opener.ById("0000000000000000") is null && Opener.ById("calc.exe") is null, null);
        check("what is not in the list is not opened", Opener.OpenApp(@"C:\Windows\System32\cmd.exe /c exit") is null && Opener.OpenApp("https://example.com") is null, null);
        var some = real.Take(24).ToList();
        clock.Restart();
        foreach (var edge in (int[])[48, 96])
        {
            var icons = AppIcons.Of([.. some.Select(a => a.Path)], edge);
            var good = icons.Where(i => i is { Length: > 100 } && i[0] == 0x89 && i[1] == 'P').ToList();
            check($"Windows has a picture of nearly every app ({edge})", icons.Length == some.Count && good.Count >= some.Count - 2, good.Count);
#if MAC
            using var bmp = SkiaSharp.SKBitmap.Decode(good[0]!);
            var (PixelWidth, PixelHeight) = (bmp.Width, bmp.Height);
#else
            var bmp = new System.Windows.Media.Imaging.PngBitmapDecoder(new MemoryStream(good[0]!), System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames[0];
            var (PixelWidth, PixelHeight) = (bmp.PixelWidth, bmp.PixelHeight);
#endif
            check($"in the size that was asked for ({edge})", PixelWidth == edge && PixelHeight == edge, $"{PixelWidth} x {PixelHeight}");
            check($"a dozen fits into one message ({edge})", good.Average(g => g!.Length) * 12 * 4 / 3 < 220_000, good.Average(g => g!.Length));
        }
        check("an app that is not there has none", AppIcons.Of(["no such app"], 48) is [null], null);
        Console.WriteLine($"       {real.Count} apps in {took} ms, {some.Count * 2} pictures in {clock.ElapsedMilliseconds} ms");

        // What the phone is told, in Tamil as well
        foreach (var s in (string[])["The PC is locked. Unlock it first: nothing can be opened on a locked screen.", "Raptra asks something. Answer that first.", "Raptra is still working. Tap Stop first, or wait until it is done.",
            "That app is not on the PC any more. Take it off your shortcuts.", "Calculator is open", "Calculator was started. No window came to the front yet.", "That did not reach the Live model, because the conversation is over. Please send it again.",
            "Raptra is a Coach on the PC: it only shows, and opens nothing. Switch to Strike or Shadow there.", "Raptra is in Private mode on the PC and works in one app only.", "Raptra only plans on the PC and opens nothing. Switch to Strike or Shadow there.",
            "Windows did not say which apps there are. Please try again."])
            check($"“{s}” is known in Tamil", Tongue.Put(s, "ta") != s && Tongue.Put(s, "en") == s, Tongue.Put(s, "ta"));
    }
}
