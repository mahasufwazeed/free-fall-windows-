using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Raptra.Agent;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.Tests;

/// Files between the PC and a phone: the rules alone, on a line made up here that loses, delays and mixes up.
static class Files
{
    /// One transfer in made-up time. `loses`: this part of the pieces, and of the answers. `rate`: bytes per second the line takes.
    static (bool Same, double Seconds, int Sent, int Lost, int Most) Over(int size, double loses, int delay, int rate, int seed, int jitter = 0, long cut = -1)
    {
        var random = new Random(seed);
        var data = new byte[size];
        random.NextBytes(data);
        var folder = Path.Combine(Paths.Data, "files-" + seed);
        using var into = new Receiving(Path.Combine(folder, "x.part"), "x", "", size);
        var from = new Sending(size);
        var pieces = new PriorityQueue<int, long>();
        var answers = new PriorityQueue<(int, List<int>, bool), long>();
        long now = 0, free = 0;
        int sent = 0, most = 0;
        for (; now < 600_000 && !from.Done; now += 5)
        {
            if (now == cut) { pieces.Clear(); answers.Clear(); from.Anew(); }
            while (from.Next(now) is { } n)
            {
                sent++;
                most = Math.Max(most, from.Window);
                free = Math.Max(free, now) + FilePiece.Length(size, n) * 1000L / rate;
                if (random.NextDouble() >= loses) pieces.Enqueue(n, free + delay + random.Next(jitter + 1));
            }
            while (pieces.TryPeek(out var p, out var at) && at <= now)
            {
                pieces.Dequeue();
                into.Put(p, data.AsSpan(p * FilePiece.Size, FilePiece.Length(size, p)));
                var (to, more) = into.Has();
                if (random.NextDouble() >= loses) answers.Enqueue((to, more, into.Done), now + delay);
            }
            while (answers.TryPeek(out var a, out var when) && when <= now) { answers.Dequeue(); from.Got(a.Item1, a.Item2, a.Item3, now); }
        }
        into.Close();
        var same = from.Done && SHA256.HashData(File.ReadAllBytes(into.Path)).AsSpan().SequenceEqual(SHA256.HashData(data));
        return (same, now / 1000.0, sent, from.Lost, most);
    }

    static void Orders(Action<string, bool, object?> check)
    {
        foreach (var (text, what) in ((string, string)[])[
            ("", "Keep "), ("  ", "Keep "), ("open it", "Open "), ("Open this photo.", "Open "), ("please show me the pdf on the screen", "Open "), ("open", "Open "), ("இதை ஓபன் பண்ணு", "Open "), ("இந்த போட்டோவை காட்டு", "Open "),
            ("print it", "Print "), ("Print out this document please", "Print "), ("இதை பிரிண்ட் பண்ணு", "Print "), ("copy it", "Copy "), ("copy these files to the clipboard", "Copy "),
            ("save it", "Keep "), ("keep these files on my PC", "Keep "), ("இதை சேவ் பண்ணு", "Keep "), ("save it on the desktop", "Move desktop"), ("Put these photos into my Pictures folder", "Move pictures"), ("move it to documents", "Move documents"), ("save to photos", "Move pictures"),
            // For the model
            ("open Chrome", ""), ("what does it say", ""), ("print the second page", ""), ("save it as budget", ""), ("open it in Paint and make it smaller", ""), ("send it to Priya", ""), ("put it into my Word document", ""), ("copy the address into Excel", ""), ("translate it", ""), ("இதுல என்ன எழுதியிருக்கு", ""), ("இதை பிரியாவுக்கு அனுப்பு", "")])
            check($"with files, “{text}”", (Handed.Read(text) is { } r ? $"{r.What} {r.Where}" : "") == what, Handed.Read(text));
        foreach (var (text, means) in ((string, bool)[])[("translate it into Tamil", true), ("what is on the photo", true), ("அதை தமிழ்ல சொல்லு", true), ("open Chrome", false), ("volume 40", false), ("write a mail to Anna", false)])
            check($"speaks of what was sent: “{text}”", Handed.SpeaksOfIt(text) == means, means);
        check("the model's lines name a file by number", Handed.FromLine("system copy file 2") == (true, 2) && Handed.FromLine("System File 1") == (false, 1) && Handed.FromLine(@"system file C:\x.exe") is null && Handed.FromLine("file 1") is null && Quick.FromLine("system file 1") is null, null);
        foreach (var w in (string[])["desktop", "documents", "pictures", "videos", "music", "downloads"]) check($"the folder {w} is there", Handed.Folder(w) is { } p && Directory.Exists(p), Handed.Folder(w));

        // A PDF of three pages, written by hand
        var pdf = Path.Combine(Paths.Data, "three.pdf");
        const string page = "<</Type/Page/Parent 2 0 R/MediaBox[0 0 300 400]/Contents 4 0 R/Resources<</Font<</F 5 0 R>>>>>>", drawn = "BT /F 40 Tf 30 300 Td (Rent 850) Tj ET 0 0 0 rg 0 0 150 100 re f";
        var s = "%PDF-1.4\n";
        var places = new List<int>();
        foreach (var o in (string[])["<</Type/Catalog/Pages 2 0 R>>", "<</Type/Pages/Kids[3 0 R 6 0 R 7 0 R]/Count 3>>", page, $"<</Length {drawn.Length}>>stream\n{drawn}\nendstream", "<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>", page, page])
            { places.Add(s.Length); s += $"{places.Count} 0 obj{o}endobj\n"; }
        var table = s.Length;
        s += $"xref\n0 {places.Count + 1}\n0000000000 65535 f \n{string.Concat(places.Select(p => $"{p:0000000000} 00000 n \n"))}trailer<</Size {places.Count + 1}/Root 1 0 R>>\nstartxref\n{table}\n%%EOF\n";
        File.WriteAllText(pdf, s);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var (pages, count) = FileDesk.Pages(pdf, Path.Combine(Paths.Data, "three"), 2, 1000);
        check("a PDF becomes pictures, not more than wanted", count == 3 && pages.Count == 2 && pages.All(p => new FileInfo(p).Length > 2000), $"{count} pages, {pages.Count} pictures, {clock.ElapsedMilliseconds} ms");
#if !MAC
        if (pages.Count > 0)
        {
            var img = new System.Windows.Media.Imaging.BitmapImage(new Uri(pages[0]));
            var bits = new System.Windows.Media.Imaging.FormatConvertedBitmap(img, System.Windows.Media.PixelFormats.Bgr32, null, 0);
            var row = new byte[bits.PixelWidth * 4 * bits.PixelHeight];
            bits.CopyPixels(row, bits.PixelWidth * 4, 0);
            int Light(int x, int y) => row[(y * bits.PixelWidth + x) * 4];
            check("with what stands on the page", (bits.PixelWidth, bits.PixelHeight) == (750, 1000) && Light(100, 950) < 40 && Light(600, 950) > 220, $"{bits.PixelWidth} x {bits.PixelHeight}, {Light(100, 950)}, {Light(600, 950)}");
            Console.WriteLine($"       a PDF page as a picture: {clock.ElapsedMilliseconds / 2} ms, {new FileInfo(pages[0]).Length / 1024} KB");
        }
#endif
        File.WriteAllText(pdf, "%PDF-1.4 nothing");
        check("a broken PDF is no pictures and no crash", FileDesk.Pages(pdf, Path.Combine(Paths.Data, "none"), 2, 1000) is { Files.Count: 0 }, null);
        Handed.Now = [];
    }
#if !MAC
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)] static extern nint CreateWindowStationW(string? name, uint flags, uint access, nint sec);
    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)] static extern bool SetProcessWindowStation(nint h);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)] static extern nint CreateDesktopW(string name, nint a, nint b, uint flags, uint access, nint sec);
    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)] static extern bool SetThreadDesktop(nint h);
    /// The clipboard belongs to a window station. This one is our own, so what the user copied stays where it is.
    public static int Clip()
    {
        var own = CreateWindowStationW(null, 0, 0x37F, 0);
        if (own == 0 || !SetProcessWindowStation(own) || CreateDesktopW("clip", 0, 0, 0, 0x1FF, 0) == 0) { Console.WriteLine("clipboard: no window station of our own, not tested"); return 2; }
        var file = Path.Combine(Path.GetTempPath(), "clip வணக்கம் 1.txt");
        File.WriteAllText(file, "x");
        FileDesk.Copy([file]);
        string? got = null;
        var t = new Thread(() => { var d = System.Windows.Clipboard.GetDataObject(); got = d?.GetData(System.Windows.DataFormats.FileDrop) is string[] f ? string.Join("|", f) : "nothing"; });
        t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join(5000);
        var wrong = got == file ? new List<string>() : ["copied for others: " + got];
        // The other way: what is on it goes to the phone.
        var folder = Path.Combine(Path.GetTempPath(), "raptra-clip");
        if (FileDesk.Copied(folder) is not [var same] || same != file) wrong.Add("a file");
        void Put(Action what) { var p = new Thread(() => what()); p.SetApartmentState(ApartmentState.STA); p.Start(); p.Join(5000); }
        Put(() => System.Windows.Clipboard.SetText("வணக்கம் https://example.com"));
        if (FileDesk.Copied(folder) is not [var text] || File.ReadAllText(text) != "வணக்கம் https://example.com") wrong.Add("a text");
        Put(() => System.Windows.Clipboard.SetImage(System.Windows.Media.Imaging.BitmapSource.Create(3, 2, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, Enumerable.Range(0, 24).Select(i => (byte)(i * 10)).ToArray(), 12)));
        if (FileDesk.Copied(folder) is not [var png] || System.Windows.Media.Imaging.BitmapFrame.Create(new MemoryStream(File.ReadAllBytes(png))) is not { PixelWidth: 3, PixelHeight: 2 }) wrong.Add("a picture");
        Put(System.Windows.Clipboard.Clear);
        if (FileDesk.Copied(folder).Count != 0) wrong.Add("nothing");
        File.Delete(file);
        Directory.Delete(folder, true);
        Console.WriteLine($"clipboard: {5 - wrong.Count} passed, {wrong.Count} failed {string.Join(", ", wrong)}");
        return wrong.Count;
    }

    /// What is selected in a window of the Explorer. Opens one for a moment, so nobody may be at the PC.
    public static int Selected()
    {
        var folder = Path.Combine(Path.GetTempPath(), "raptra-selected " + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(folder);
        foreach (var n in (string[])["one.txt", "two வணக்கம்.txt", "three.txt"]) File.WriteAllText(Path.Combine(folder, n), n);
        nint window = 0;
        try
        {
            System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{Path.Combine(folder, "two வணக்கம்.txt")}\"")?.Dispose();
            bool Mine(nint h) => Win32.ClassName(h) == "CabinetWClass" && Win32.Title(h).StartsWith(Path.GetFileName(folder), StringComparison.OrdinalIgnoreCase);
            CodePhone.Until(() => (window = Win32.GetForegroundWindow()) != 0 && Mine(window), 12);
            if (!Mine(window)) { Console.WriteLine("selected: no window came to the front, not tested"); window = 0; return 2; }
            List<string> got = [];
            CodePhone.Until(() => (got = FileDesk.Selected(window)).Count > 0, 5);
            var ok = got is [var one] && Path.GetFileName(one) == "two வணக்கம்.txt";
            Console.WriteLine($"selected: {(ok ? "1 passed, 0 failed" : "FAIL " + string.Join("|", got))}");
            return ok ? 0 : 1;
        }
        finally { if (window != 0) Win32.PostMessageW(window, 0x0010, 0, 0); Thread.Sleep(600); try { Directory.Delete(folder, true); } catch (IOException) { } }
    }
#endif

    /// The two ends as they are in the app, with a line between them that takes 30 ms and loses some.
    static void Both(Action<string, bool, object?> check)
    {
        var (pc, phone) = (new PhoneDevice { Id = "phone" }, new PhoneDevice { Id = "phone" });
        var (random, loses, cut) = (new Random(9), 0.0, false);
        int pieces = 0;
        PhoneFiles? a = null, b = null; // a: the PC, b: stands for the phone
        var eats = 0; // so many of the last answers get lost
        bool Eaten(JsonObject o) => o["done"]?.GetValue<bool>() == true && Interlocked.Decrement(ref eats) >= 0;
        void Later(Action f) { lock (random) if (cut || random.NextDouble() < loses) return; _ = Task.Delay(30).ContinueWith(_ => f()); }
        JsonElement Read(JsonObject o) { using var d = JsonDocument.Parse(o.ToJsonString()); return d.RootElement.Clone(); }
        var most = 300_000_000L;
        var under = Path.Combine(Paths.Data, "both");
        a = new((d, o, _) => { if (Eaten(o)) return; var m = Read(o); Later(() => b!.Said(pc, m)); }, (d, p, _) => { Interlocked.Increment(ref pieces); Later(() => b!.Got(pc, p)); }, () => Path.Combine(under, "pc"), () => most) { Here = _ => !cut };
        b = new((d, o, _) => { if (Eaten(o)) return; var m = Read(o); Later(() => a.Said(phone, m)); }, (d, p, _) => { Interlocked.Increment(ref pieces); Later(() => a.Got(phone, p)); }, () => Path.Combine(under, "phone"), () => 300_000_000) { Here = _ => !cut };
        using var _1 = a; using var _2 = b;
        var came = new System.Collections.Concurrent.ConcurrentQueue<PhoneFile>();
        var back = new System.Collections.Concurrent.ConcurrentQueue<PhoneFile>();
        var went = new System.Collections.Concurrent.ConcurrentQueue<(string Name, string? Why)>();
        a.Came += (_, f) => came.Enqueue(f);
        b.Came += (_, f) => back.Enqueue(f);
        a.Went += (_, n, w) => went.Enqueue((n, w));
        b.Went += (_, n, w) => went.Enqueue((n, w));
        string Make(string name, int size) { Directory.CreateDirectory(under); var p = Path.Combine(under, name); var bytes = new byte[size]; random.NextBytes(bytes); File.WriteAllBytes(p, bytes); return p; }
        static bool Equal(string x, string y) => File.ReadAllBytes(x).AsSpan().SequenceEqual(File.ReadAllBytes(y));

        var photo = Make("photo.jpg", 1_300_000);
        var letter = Make("letter.pdf", 90_000);
        var none = Make("empty.txt", 0);
        check("files can be sent", b.Send(pc, photo) is null && b.Send(pc, letter) is null && b.Send(pc, none) is null, null);
        check("three files arrive, one after the other", CodePhone.Until(() => came.Count == 3 && went.Count == 3, 8) && came.Select(f => f.Name).SequenceEqual(["photo.jpg", "letter.pdf", "empty.txt"]) && went.All(w => w.Why is null), string.Join(", ", came.Select(f => f.Name)) + " / " + string.Join(", ", went));
        check("and are the same", came.All(f => Equal(f.Path, Path.Combine(under, f.Name))), null);
        check("they wait aside until their order comes", !Directory.Exists(Path.Combine(under, "pc")) && a.All(phone, came.Select(f => f.Id)) && !a.All(phone, ["0000000000000000"]), null);
        var kept = a.Take(phone, came.Select(f => f.Id));
        check("then they are in their folder", kept.Wrong is null && kept.Files.Select(f => f.Path).SequenceEqual(came.Select(f => Path.Combine(under, "pc", f.Name))) && kept.Files.All(f => Equal(f.Path, Path.Combine(under, f.Name))) && a.Take(phone, [kept.Files[0].Id]).Files[0].Path == kept.Files[0].Path, kept.Wrong);
        check("the PC finds a file by its number", kept.Files.All(f => a.Find(phone, f.Id)?.Path == f.Path) && a.Find(phone, "0000000000000000") is null && a.Find(new() { Id = "other" }, came.First().Id) is null, null);

        (loses, pieces) = (0.08, 0);
        while (went.TryDequeue(out _)) { }
        var film = Make("film.mp4", 5_000_000);
        a.Send(phone, film);
        check("a film goes to the phone over a line that loses 8%", CodePhone.Until(() => back.Count == 1 && went.Count == 1, 25) && Equal(back.First().Path, film), $"{back.Count}, {pieces} pieces for {FilePiece.Count(5_000_000)}");

        loses = 0;
        foreach (var n in (int[])[0, 300_000])
        {
            while (went.TryDequeue(out _)) { }
            back.Clear();
            eats = 2;
            a.Send(phone, Make("last.txt", n));
            check($"the last answer gets lost, and is asked for again ({n} bytes)", CodePhone.Until(() => went.Count == 1, 8) && back.Count == 1 && went.First().Why is null, $"{back.Count} {eats}");
        }
        back.Clear();
        while (went.TryDequeue(out _)) { }

        // The phone is gone in the middle of it, and comes back
        var film2 = Make("film2.mp4", 9_000_000);
        b.Send(pc, film2);
        CodePhone.Until(() => a.Moving is { Part: > 0.15 }, 5);
        var part = a.Moving?.Part ?? 0;
        (cut, pieces) = (true, 0);
        Thread.Sleep(500);
        cut = false;
        check("a break costs only what was on its way", CodePhone.Until(() => came.Count == 4, 15) && Equal(came.Last().Path, film2) && pieces <= FilePiece.Count(9_000_000) * (1 - part) + 26, $"{pieces} pieces after {part:P0}, {came.Count}");

        check("what is on its way has a name and a part", part is > 0 and < 1, part);
        var held = Directory.EnumerateFiles(Path.Combine(Paths.Data, "incoming")).Count();
        b.Send(pc, Make("never.mp4", 30_000_000));
        CodePhone.Until(() => a.Moving is { Part: > 0.02 }, 5);
        b.StopSending();
        check("stopped: nothing is left of it", CodePhone.Until(() => a.Moving is null && Directory.EnumerateFiles(Path.Combine(Paths.Data, "incoming")).Count() == held, 5), a.Moving);

        while (went.TryDequeue(out _)) { }
        most = 1000;
        b.Send(pc, letter);
        check("too large: the phone hears why", CodePhone.Until(() => went.Count == 1, 4) && went.First().Why?.Contains("1 KB") == true, went.FirstOrDefault().Why);
        most = 0;
        b.Send(pc, letter);
        check("switched off: the phone hears it", CodePhone.Until(() => went.Count == 2, 4) && went.Last().Why?.Contains("switched off") == true, went.LastOrDefault().Why);
        most = 300_000_000;
        a.Said(phone, Read(new() { ["t"] = "file", ["f"] = "../../../../evil.", ["name"] = "x", ["size"] = 5 }));
        a.Said(phone, Read(new() { ["t"] = "file", ["f"] = "00112233445566ff", ["name"] = "x", ["size"] = -5 }));
        a.Said(phone, Read(new() { ["t"] = "file", ["f"] = "00112233445566fe", ["name"] = "x", ["size"] = "7" }));
        a.Got(phone, FilePiece.Pack("00112233445566ff", 0, new byte[5]));
        check("offers that make no sense begin nothing", a.Moving is null && Directory.EnumerateFiles(Path.Combine(Paths.Data, "incoming")).Count() == held, a.Moving);
        var aside = came.Last();
        a.Said(phone, Read(new() { ["t"] = "filestop", ["f"] = aside.Id }));
        check("one that was taken back before its order leaves nothing", !File.Exists(aside.Path) && !a.All(phone, [aside.Id]) && a.Take(phone, [aside.Id]).Wrong is not null, aside.Path);
        a.Said(phone, Read(new() { ["t"] = "filestop", ["f"] = kept.Files[0].Id }));
        check("one with its order stays", File.Exists(kept.Files[0].Path), null);

        // Names that would lead out of the folder, and programs
        a.Said(phone, Read(new() { ["t"] = "file", ["f"] = "00112233445566aa", ["name"] = @"..\..\Startup\run.exe", ["size"] = 2 }));
        a.Got(phone, FilePiece.Pack("00112233445566aa", 0, [1, 2]));
        var run = a.Take(phone, ["00112233445566aa"]).Files.FirstOrDefault();
        check("a file cannot choose its folder", run?.Path == Path.Combine(under, "pc", "run.exe"), run?.Path);
#if !MAC
        check("a program is marked as one from outside, a photo is not", File.Exists(run!.Path + ":Zone.Identifier") && !File.Exists(kept.Files[0].Path + ":Zone.Identifier"), null);
#endif
        // A look: the small picture a phone makes of a film
        a.Said(phone, Read(new() { ["t"] = "file", ["f"] = "00112233445566ab", ["of"] = "00112233445566aa", ["name"] = "look.jpg", ["size"] = 3 }));
        a.Got(phone, FilePiece.Pack("00112233445566ab", 0, [1, 2, 3]));
        var look = a.Find(phone, "00112233445566aa")?.Look;
        // Sent while the phone is away: it waits, without hurry, and goes when the phone is back.
        (cut, loses) = (true, 0); back.Clear(); went.Clear();
        var before = pieces;
        check("a file for a phone that is away is taken", a.Send(phone, photo) is null && !CodePhone.Until(() => back.Count > 0 || went.Count > 0, 1.6) && pieces == before, $"{back.Count}, {pieces - before} pieces");
        cut = false;
        check("and arrives when the phone is back", CodePhone.Until(() => back.Count == 1 && went.Count == 1, 8) && went.First().Why is null && Equal(back.First().Path, photo), $"{back.Count}, {went.FirstOrDefault().Why}");
        check("without a phone it says so, and nothing breaks", a.Send(null, photo) == "No phone is connected yet" && a.Moving is null, a.Moving);
        check("a look belongs to its file and not into the folder", look is not null && File.ReadAllBytes(look).Length == 3 && !File.Exists(Path.Combine(under, "pc", "look.jpg")), look);
    }

    /// “Send this to my phone”: what is understood, and which file is found.
    static void Carrying(Action<string, bool, object?> check)
    {
        string Read(string text, bool phone = false) => Quick.Parse(text, Around.Nothing with { Phone = phone }) is { } q ? string.Join(" + ", q.Select(x => x.What == Do.ToPhone ? x.Text : x.What.ToString())) : "model";
        void Is(string text, string want, bool phone = false) => check($"“{text}”{(phone ? ", on the phone" : "")}", Read(text, phone) == want, $"{Read(text, phone)}, wanted {want}");
        Is("send this to my phone", "picked"); Is("Send this file to my phone, please.", "picked"); Is("copy these photos to my iPhone", "picked"); Is("send the selected files to my mobile", "picked"); Is("please send it to my phone now", "picked");
        Is("send a screenshot to my phone", "screen"); Is("Share the screen with my phone", "screen"); Is("send a picture of the screen to my phone", "screen"); Is("send my phone a screenshot", "screen");
        Is("send the clipboard to my phone", "copied"); Is("send what I copied to my phone", "copied"); Is("send the latest download to my phone", "find newest download"); Is("send Budget 2026.xlsx to my phone", "find budget 2026.xlsx");
        Is("send the rental contract to my phone", "find rental contract"); Is("send the newest photo to my phone", "find newest photo"); Is(@"send C:\Users\Me\My File.pdf to my phone", @"path C:\Users\Me\My File.pdf"); Is("send /Users/me/Plan B.pdf to my phone", "path /Users/me/Plan B.pdf");
        Is("send me the budget pdf", "find budget pdf", true); Is("send me a screenshot", "screen", true); Is("send me the newest photo", "find newest photo", true); Is("give me the clipboard", "copied", true); Is("send the invoice file to me", "find invoice file", true);
        Is("send me the budget pdf", "model"); Is("give me the weather", "model", true); Is("show me the screen", "model", true); Is("send me an email with the budget", "model", true); Is("get me a taxi", "model", true);
        Is("send a message to my phone", "model"); Is("send the contract and the invoice to my phone", "model"); Is("send the photo to Anna", "model"); Is("send the page about trains to my phone", "model"); Is("call my phone", "model"); Is("take a screenshot and send it to my phone", "Screenshot + picked");
        Is("இதை என் போனுக்கு அனுப்பு", "picked"); Is("இந்த ஃபைலை என் போனுக்கு அனுப்புங்க", "picked"); Is("ஸ்கிரீன்ஷாட் எடுத்து என் போனுக்கு அனுப்பு", "screen"); Is("என் போனுக்கு screenshot அனுப்பு", "screen"); Is("budget.xlsx என் போனுக்கு அனுப்பு", "find budget.xlsx");
        Is("idha en phone ku anuppu", "picked"); Is("கடைசி போட்டோவை என் போனுக்கு அனுப்பு", "find newest photo"); Is("எனக்கு screenshot அனுப்பு", "screen", true); Is("அம்மாவுக்கு போட்டோ அனுப்பு", "model"); Is("வாடகை ஒப்பந்தத்தை என் போனுக்கு அனுப்பு", "model");
        check("the model's line keeps the letters of a path", Quick.FromLine(@"system send C:\Data\Plan B.PDF to my phone") is { What: Do.ToPhone, Text: @"path C:\Data\Plan B.PDF" }, Quick.FromLine(@"system send C:\Data\Plan B.PDF to my phone"));
        check("and says the same words as the user", Quick.FromLine("system send the selected file to my phone") is { Text: "picked" } && Quick.FromLine("system send a screenshot to my phone") is { Text: "screen" }, null);

        var home = Path.Combine(Paths.Data, "carried");
        if (Directory.Exists(home)) Directory.Delete(home, true);
        var hours = 100;
        void Put(string name) { var f = Path.Combine(home, name); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, name); File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddHours(-hours--)); }
        foreach (var f in (string[])["docs/Rental Contract.pdf", "docs/old/rental contract 2019 draft.docx", "docs/Budget 2026.xlsx", "docs/Budget 2025.xlsx", "docs/invoice-march.pdf", "docs/invoice-april.pdf", "docs/~$Budget 2026.xlsx", "docs/Location services.txt", "docs/மின் கட்டணம்.pdf",
            "docs/node_modules/budget 2026.xlsx", "pics/IMG_1.jpg", "pics/IMG_2.HEIC", "pics/film.mp4", "down/setup.exe", "down/tickets.pdf", "down/half.pdf.crdownload", "docs/Project presentation.pdf", "docs/link to budget 2027.lnk"]) Put(f);
        string Found(string what) => string.Join(", ", Carried.Find(what, [Path.Combine(home, "docs"), Path.Combine(home, "pics"), Path.Combine(home, "down"), Path.Combine(home, "docs", "old"), Path.Combine(home, "away")], Path.Combine(home, "down")).Select(Path.GetFileName));
        void Finds(string what, string want) => check($"looking for “{what}”", Found(what) == want, $"{Found(what)}, wanted {want}");
        Finds("rental contract", "Rental Contract.pdf"); Finds("budget 2026.xlsx", "Budget 2026.xlsx"); Finds("budget 2026", "Budget 2026.xlsx"); Finds("budget excel", "Budget 2025.xlsx, Budget 2026.xlsx"); Finds("newest budget excel", "Budget 2025.xlsx");
        Finds("invoice pdf", "invoice-april.pdf, invoice-march.pdf"); Finds("april invoice", "invoice-april.pdf"); Finds("newest photo", "IMG_2.HEIC"); Finds("newest download", "tickets.pdf"); Finds("newest video", "film.mp4"); Finds("project presentation", "Project presentation.pdf");
        Finds("location", ""); Finds("budget 2031.xlsx", ""); Finds("photo", ""); Finds("மின் கட்டணம்", "மின் கட்டணம்.pdf"); Finds("budget 2027 file", ""); Finds("rent contract", "rental contract 2019 draft.docx, Rental Contract.pdf");
        Directory.Delete(home, true);
        check("the places where files are looked for are the user's own", Carried.Places().Any() && Carried.Places().All(p => !Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).Equals(p.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)), string.Join(", ", Carried.Places().Select(Path.GetFileName)));
    }

    public static void Run(Action<string, bool, object?> check)
    {
        Carrying(check);
        const int MB = 1_000_000;
        var good = Over(10 * MB, 0, 300, 1_500_000, 1);
        check("a file over a good line arrives whole, and nothing goes twice", good.Same && good.Sent == FilePiece.Count(10 * MB) && good.Seconds < 20, good);
        var slow = Over(3 * MB, 0, 400, 60_000, 2);
        check("a slow line takes no more than it can: little waits, nothing goes twice", slow.Same && slow.Sent <= FilePiece.Count(3 * MB) + 3 && slow.Seconds < 75, slow);
        foreach (var (loses, seed) in ((double, int)[])[(0.02, 3), (0.1, 4), (0.3, 5)])
        {
            var bad = Over(4 * MB, loses, 300, 800_000, seed, 200);
            check($"a line that loses {loses:P0} still brings the file whole", bad.Same, bad);
        }
        var cut = Over(5 * MB, 0, 300, 700_000, 6, 0, 3000);
        check("after a break it goes on where it was", cut.Same && cut.Sent < FilePiece.Count(5 * MB) + 26, cut);
        foreach (var size in (int[])[1, FilePiece.Size - 1, FilePiece.Size, FilePiece.Size + 1])
            check($"a file of {size} bytes", Over(size, 0, 50, MB, 7).Same, size);

        // The pieces themselves
        var piece = FilePiece.Pack("0123456789abcdef", 70000, [1, 2, 3]);
        check("a piece says which file and which place", FilePiece.Read(piece) == ("0123456789abcdef", 70000) && piece.Length == 16, FilePiece.Read(piece));
        check("no piece: too short, or of another kind", FilePiece.Read(piece[..13]) is null && FilePiece.Read([3, .. piece[1..]]) is null, null);
        check("names of files are sixteen small hex digits", FilePiece.Named("0123456789abcdef") && !FilePiece.Named("0123456789ABCDEF") && !FilePiece.Named("../../etc/passwd") && !FilePiece.Named(""), null);

        // What comes in
        var folder = Path.Combine(Paths.Data, "files-in");
        using (var into = new Receiving(Path.Combine(folder, "a.part"), "a", "", FilePiece.Size * 3 + 5))
        {
            var full = new byte[FilePiece.Size];
            check("a piece of the wrong length, twice, or beyond the end is refused", into.Put(1, full) && !into.Put(1, full) && !into.Put(0, full.AsSpan(1)) && !into.Put(4, full) && !into.Put(-1, full) && !into.Put(3, full), null);
            into.Put(3, new byte[5]);
            var has = into.Has();
            check("it says what is there beyond the first gap", has.To == 0 && has.More.SequenceEqual([1, 3]), $"{has.To} {string.Join(",", has.More)}");
            into.Put(0, full); into.Put(2, full);
            check("and is done when all are there", into.Done && into.Has().To == 4, into.Has().To);
        }
        check("what was not finished leaves nothing behind", !File.Exists(Path.Combine(folder, "a.part")), null);
        using (var none = new Receiving(Path.Combine(folder, "b.part"), "b", "", 0)) check("an empty file is there at once", none.Done, null);

        // Names
        foreach (var (given, want) in ((string, string)[])[
            ("photo.jpg", "photo.jpg"), ("../../Windows/System32/evil.dll", "evil.dll"), (@"C:\Users\a\b.txt", "b.txt"), ("a:b|c?.pdf", "a_b_c_.pdf"), ("con.txt", "_con.txt"), ("NUL", "_NUL"), ("COM1.tar.gz", "_COM1.tar.gz"),
            ("invoice\u202Egpj.exe", "invoicegpj.exe"), ("  .hidden. ", "hidden"), ("", "file"), ("...", "file"), ("வணக்கம் 1.pdf", "வணக்கம் 1.pdf"), ("a\u0000\nb.txt", "ab.txt"), ("name .txt", "name.txt")])
            check($"the name “{given.Replace("\u202E", "<rtl>").Replace("\0", "<0>").Replace("\n", "<n>")}”", FileNames.Clean(given) == want, FileNames.Clean(given));
        check("a very long name is cut and keeps its ending", FileNames.Clean(new string('x', 400) + ".pdf") is { Length: 124 } cutName && cutName.EndsWith(".pdf"), FileNames.Clean(new string('x', 400) + ".pdf").Length);
        check("what can run something is known, also in capitals", FileNames.Dangerous("a.EXE") && FileNames.Dangerous("b.docm") && FileNames.Dangerous("c.jpg.lnk") && !FileNames.Dangerous("d.jpg") && !FileNames.Dangerous("e.docx"), null);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "one.txt"), "");
        check("the same name again gets a number", Path.GetFileName(FileNames.Free(folder, "one.txt")) == "one (2).txt" && Path.GetFileName(FileNames.Free(folder, "two.txt")) == "two.txt", FileNames.Free(folder, "one.txt"));

        foreach (var rate in (int[])[12_000, 8_000, 5_000])
        {
            var weak = Over(1_500_000, 0, 1500, rate, 4);
            check($"a very slow line, {rate / 1000} KB a second: late is not lost", weak.Same && weak.Sent <= 18 && weak.Seconds < 1_500_000.0 / rate * 1.5, weak);
        }
        var crawl = Over(MB, 0, 500, 20_000, 8);
        check("a line of 20 KB a second is not taken for a dead one", crawl.Same && crawl.Lost == 0 && crawl.Seconds < 70, crawl);
        Both(check);

        Orders(check);

        // In front of the relay: a file never holds up anything else
        var box = new Outbox(8);
        for (byte i = 0; i < 4; i++) box.Add([4, i], 0, last: true);
        box.Add([0], 0);
        box.Add([3], 0, first: true);
        var order = Enumerable.Range(0, 3).Select(_ => box.Next(0).Packet![0]).ToArray();
        check("sound goes first, then orders, then the file", order.SequenceEqual(new byte[] { 3, 0, 4 }), string.Join(",", order));
    }
}
