using System.Text.Json;
using Raptra.Agent;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.Tests;

/// The two locks: who gets through, what the words mean, and that nothing can be read through the blur. No window is opened.
static class Locking
{
    public static void Run(Action<string, bool, object?> check)
    {
        // Keyboard and mouse
        var l = new InputLock();
        const uint A = 0x41, Ctrl = 0xA2, Left = InputLock.Button + 1;
        check("without the lock every key gets through", !l.Keeps(Hand.Down, A, false) && !l.Keeps(Hand.Up, A, false) && !l.Keeps(Hand.Other, 0, false), null);
        l.Keeps(Hand.Down, Ctrl, false);
        l.Keeps(Hand.Down, Left, false);
        l.On = true;
        check("a key held when the lock comes can still go up", !l.Keeps(Hand.Up, Ctrl, false), null);
        check("so can the button that switched it on", !l.Keeps(Hand.Up, Left, false), null);
        check("then both are locked", l.Keeps(Hand.Down, Ctrl, false) && l.Keeps(Hand.Up, Ctrl, false) && l.Keeps(Hand.Down, Left, false) && l.Keeps(Hand.Up, Left, false), null);
        check("moving and the wheel are locked", l.Keeps(Hand.Other, 0, false), null);
        check("Raptra's own keys and clicks get through", !l.Keeps(Hand.Down, A, true) && !l.Keeps(Hand.Up, A, true) && !l.Keeps(Hand.Down, Left, true) && !l.Keeps(Hand.Other, 0, true), null);
        check("it counts what it kept away", l.Kept == 5, l.Kept);
        l.On = false;
        check("off again: every key gets through", !l.Keeps(Hand.Down, A, false) && !l.Keeps(Hand.Up, A, false) && !l.Keeps(Hand.Other, 0, false), null);
        l.Keeps(Hand.Down, A, false); l.On = true;
        check("a key that repeats while it is held is locked, too", l.Keeps(Hand.Down, A, false) && !l.Keeps(Hand.Up, A, false) && l.Keeps(Hand.Up, A, false), null);

        // Ctrl+Alt+Del and what comes after it
        check("a window of an administrator after Ctrl+Alt+Del makes Windows lock", Locks.Slips(true, true, 100_000, 95_000), null);
        check("not without Ctrl+Alt+Del", !Locks.Slips(true, true, 100_000, 0) && !Locks.Slips(true, true, 200_000, 95_000), null);
        check("not without the lock, and not for a normal window", !Locks.Slips(false, true, 100_000, 95_000) && !Locks.Slips(true, false, 100_000, 95_000), null);
        check("this PC shows no secure screen now", !Desk.Secure, null);
#if !MAC // nothing there runs with more rights than the user
        check("Raptra's own rights are known", Desk.Admin(Processes.Self) == Desk.Admins, Desk.Admins);
        foreach (var p in System.Diagnostics.Process.GetProcessesByName("explorer").Take(1)) check("Explorer is no administrator", !Desk.Admin((uint)p.Id), null);
        foreach (var p in System.Diagnostics.Process.GetProcessesByName("winlogon").Take(1)) check("Windows' own sign-in is one", Desk.Admin((uint)p.Id), null);
#endif

        // What the user says
        string Read(string s, bool asking = false) => Quick.Parse(s, new Around(false, false, asking, n => n is "notepad" ? "notepad" : null, _ => null)) is [{ What: Do.Guard } q] ? $"{q.Text} {(q.N == 1 ? "on" : "off")}" : "no";
        foreach (var (said, want) in ((string, string)[])[
            ("lock the display", "display on"), ("Lock display", "display on"), ("display lock", "display on"), ("display lock on", "display on"), ("turn on the display lock", "display on"), ("blur the display", "display on"), ("lock the monitor", "display on"),
            ("lock the keyboard and mouse", "input on"), ("lock keyboard and mouse", "input on"), ("Lock the keyboard", "input on"), ("lock the mouse", "input on"), ("keyboard and mouse lock", "input on"), ("keyboard mouse lock on", "input on"),
            ("lock both", "both on"), ("seal the PC", "both on"), ("Seal this PC.", "both on"), ("seal my laptop", "both on"), ("unseal the PC", "both off"), ("open the seal", "both off"), ("கம்ப்யூட்டர் சீல் பண்ணு", "both on"), ("சீலை எடு", "both off"), ("seal the deal", "no"), ("open the sealed box", "no"), ("lock the display, keyboard and mouse", "both on"), ("lock the display keyboard and mouse", "both on"), ("lock the display and the keyboard", "both on"), ("lock keyboard, mouse and display", "both on"),
            ("unlock the display", "display off"), ("unblur the display", "display off"), ("display lock off", "display off"), ("turn off the display lock", "display off"), ("unlock keyboard and mouse", "input off"), ("keyboard and mouse lock off", "input off"),
            ("unlock", "both off"), ("unlock both", "both off"), ("unlock the computer", "both off"), ("unlock the display, keyboard and mouse", "both off"),
            ("டிஸ்ப்ளே லாக் பண்ணு", "display on"), ("டிஸ்ப்ளேயை லாக் பண்ணு", "display on"), ("கீபோர்ட் மவுஸ் லாக் பண்ணு", "input on"), ("கீபோர்ட் மவுஸ் லாக் ஆன் பண்ணு", "input on"), ("ரெண்டையும் லாக் பண்ணு", "both on"), ("டிஸ்ப்ளே கீபோர்ட் மவுஸ் லாக் பண்ணு", "both on"),
            ("டிஸ்ப்ளே அன்லாக் பண்ணு", "display off"), ("கீபோர்ட் மவுஸ் அன்லாக் பண்ணு", "input off"), ("அன்லாக் பண்ணு", "both off"), ("display lock pannu", "display on"),
            // Not these locks
            ("lock the screen", "no"), ("lock my laptop", "no"), ("lock the computer", "no"), ("display on", "no"), ("display", "no"), ("keyboard", "no"), ("turn off the display", "no"), ("open display settings", "no"), ("mouse", "no"), ("lock the door", "no"), ("lock the display after ten minutes", "no"), ("blur the keyboard", "no")])
            check($"“{said}” is {want}", Read(said) == want, Read(said));
        check("“lock the screen” stays Windows' own lock", Quick.Parse("lock the screen", Around.Nothing) is [{ What: Do.Lock }] && Quick.Parse("கம்ப்யூட்டர் லாக் பண்ணு", Around.Nothing) is [{ What: Do.Lock }], null);
        foreach (var s in (string[])["system lock the display", "system lock both", "system seal the pc", "system unseal the pc", "system unlock", "system unlock both", "system unlock the display", "system unlock the keyboard and mouse", "system display lock off"]) check($"a model cannot say “{s}”", Quick.FromLine(s) is null, null);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 20; i++) Read(string.Concat(Enumerable.Repeat("keyboard and mouse, ", 19)) + "x");
        check("a long sentence takes no time", clock.ElapsedMilliseconds < 400, clock.ElapsedMilliseconds);
        foreach (var n in (int[])[0, 1]) foreach (var what in (string[])["display", "input", "both"]) { var said = new Quick(Do.Guard, what, n).Said; check($"“{said}” is known in Tamil", Tongue.Put(said, "ta") != said, null); }
        foreach (var x in (Locks[])[new(), new(true, false), new(false, true), new(true, true)]) check($"“{x.Say()}” is known in Tamil", Tongue.Put(x.Say(), "ta") != x.Say(), null);
        check("the display says how to unlock it", new Locks(true, true).Words().How.Contains("Ctrl+Alt+Del") && new Locks(true, false).Words() is { Title: "This display is locked", How: var how } && !how.Contains("Ctrl+Alt+Del"), null);

        // The blur: text of 60 pixels, as in a large headline, is gone
        const int w = 1920 / Blur.Smaller, h = 1080 / Blur.Smaller;
        var letters = new byte[w * h * 4];
        for (var y = 0; y < h; y++) for (var x = 0; x < w; x++) letters.AsSpan((y * w + x) * 4, 4).Fill((byte)(x / 2 % 2 == 0 && y / 3 % 2 == 0 ? 0 : 255)); // strokes of 32 pixels
        var soft = (byte[])letters.Clone();
        Blur.Soften(soft, w, h);
        double Spread(byte[] b) { var max = 0; for (var y = h / 4; y < h * 3 / 4; y++) for (var x = w / 4 + 1; x < w * 3 / 4; x++) max = Math.Max(max, Math.Abs(b[(y * w + x) * 4] - b[(y * w + x - 1) * 4])); return max; }
        check("strokes of 32 pixels are gone", Spread(letters) == 255 && Spread(soft) <= 6, $"{Spread(letters)} before, {Spread(soft)} after");
        var plain = new byte[w * h * 4];
        Array.Fill(plain, (byte)200);
        Blur.Soften(plain, w, h);
        check("a plain area keeps its colour, to the edge", plain.All(b => b is >= 199 and <= 201), null);
        var one = (byte[])soft.Clone();
        one[1000] += 2;
        check("a hint of a change needs no new picture, a real one does", !Blur.Differs(soft, one) && Blur.Differs(soft, plain), null);
    }
}
