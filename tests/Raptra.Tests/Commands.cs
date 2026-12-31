using System.IO;
#if !MAC
using System.Windows;
#endif
using Raptra.Core;
using Raptra.Native;

namespace Raptra.Tests;

/// Direct commands: what counts as one, what must go to the model, and whether Windows really does it.
static class Commands
{
    static string Here([System.Runtime.CompilerServices.CallerFilePath] string file = "") => file;

    public static void Run(Action<string, bool, object?> check)
    {
        string[] apps = ["notepad", "google chrome", "calculator", "file explorer", "microsoft word"];
        string? Known(string n) => n switch { "chrome" => "Google Chrome", "word" => "Microsoft Word", "youtube" => "https://www.youtube.com/", "downloads" => "downloads", "example.com" => "https://example.com", _ => apps.Contains(n) ? n : null };
        var plain = new Around(false, false, false, Known, n => n is "notepad" or "chrome" ? n : null);
        var web = plain with { Tabs = true, Browser = true };
        var asked = plain with { Asking = true };
        string Read(string text, Around at) => Quick.Parse(text, at) is { } q ? string.Join(" + ", q.Select(x => $"{x.What}{(x.Text.Length > 0 ? $":{x.Text}" : "")}{(x.N != 0 ? $" {x.N}" : "")}{(x.Now ? " now" : "")}")) : "model";
        void Is(string text, string want, Around? at = null) => check($"“{text}”", Read(text, at ?? plain) == want, $"{Read(text, at ?? plain)}, wanted {want}");

        // At once
        Is("volume 40", "Volume 40"); Is("Set the volume to forty percent.", "Volume 40"); Is("volume twenty five percent", "Volume 25"); Is("turn the volume up", "Louder"); Is("Mute", "Mute"); Is("unmute the sound", "Unmute");
        Is("brightness 80%", "Brightness 80"); Is("set brightness to half", "Brightness 50"); Is("Please turn it down", "Quieter"); Is("pause the music", "Pause"); Is("next song", "NextTrack");
        Is("minimise this window", "Minimise"); Is("minimize", "Minimise"); Is("maximise", "Maximise"); Is("move this window to the left", "SnapLeft"); Is("show desktop", "Desktop"); Is("take a screenshot", "Screenshot");
        Is("lock my laptop", "Lock"); Is("shut down the computer", "ShutDown"); Is("restart the pc", "Restart"); Is("how much battery is left", "Battery"); Is("what time is it?", "Time"); Is("What's the date?", "Date");
        Is("open bluetooth settings", "Settings:bluetooth"); Is("wi-fi settings", "Settings:wifi"); Is("open Notepad", "Open:notepad"); Is("Can you open Chrome please", "Open:Google Chrome"); Is("go to example.com", "Open:https://example.com");
        Is("open the downloads folder", "Open:downloads"); Is("close notepad", "CloseApp:notepad"); Is("close this window", "CloseWindow"); Is("scroll down", "Scroll 4"); Is("scroll up a little", "Scroll -1"); Is("page down", "Scroll 7");
        Is("copy that", "Keys:ctrl+c"); Is("undo", "Keys:ctrl+z"); Is("press escape", "Keys:escape"); Is("press Enter", "Keys:enter"); Is("hit the tab key", "Keys:tab"); Is("press the space bar", "Keys:space"); Is("save", "Keys:ctrl+s"); Is("click Save", "Click:save"); Is("press the send button", "Click:send"); Is("click on new message", "Click:new message");
        Is("next tab", "Keys:ctrl+tab", web); Is("go back", "Keys:alt+left", web); Is("reload the page", "Keys:f5", web); Is("search for cheap flights", "Search:https://www.google.com/search?q=cheap%20flights", web);
        Is("search youtube for lo-fi beats", "Search:https://www.youtube.com/results?search_query=lo-fi%20beats"); Is("google the weather in Lahore", "Search:https://www.google.com/search?q=the%20weather%20in%20lahore");
        Is("type hello world", "Type:hello world"); Is("type \"Meet me at 5, then call Anna\"", "Type:Meet me at 5, then call Anna"); Is("stop", "Stop");
        Is("open notepad and type hello", "Open:notepad + Type:hello"); Is("open chrome then new tab", "Open:Google Chrome + Keys:ctrl+t"); Is("volume 30, then pause the music", "Volume 30 + Pause"); Is("mute and lock the computer", "Mute + Lock");

        // The user's yes: to a question, and given with the command
        Is("do it now", "Yes", asked); Is("Yes, do it now.", "Yes", asked); Is("go ahead", "Yes", asked); Is("just do it", "Yes", asked); Is("yes", "Yes", asked); Is("please proceed", "Yes", asked); Is("proceed immediately", "Yes", asked); Is("do it right now", "Yes", asked);
        Is("no", "No", asked); Is("don't", "No", asked); Is("cancel", "No", asked); Is("never mind", "No", asked);
        Is("close this window, do it now", "CloseWindow now"); Is("Shut down the computer. Do it now.", "ShutDown now"); Is("click send do it now", "Click:send now"); Is("restart the pc and do it now", "Restart now");
        Is("do it now", "model"); Is("yes", "model"); Is("delete everything in this folder, do it now", "model");

        foreach (var (field, app, sends) in ((string, string, bool)[])[("Type a message", "chrome", true), ("Reply to Anna", "msedge", true), ("", "WhatsApp.Root", true), ("Search", "chrome", false), ("Address and search bar", "chrome", false), ("Text editor", "notepad", false), ("City", "firefox", false), ("Ask anything", "chrome", true)])
            check($"Enter in “{field}” of {app} {(sends ? "asks" : "does not ask")}", Risk.EnterSends(field, app) == sends, null);

        // Which control a spoken name means
        UiNode Ui(string role, string name, double x = 0, double y = 0) => new() { Role = role, Name = name, Enabled = true, Rect = new(x, y, 80, 20) };
        List<UiNode> form = [Ui("text", "Name", 0, 0), Ui("field", "Name *", 100, 0), Ui("button", "Save", 0, 50), Ui("text", "Save", 5, 52), Ui("button", "Save as...", 100, 50), Ui("button", "OK", 0, 100), Ui("button", "OK", 0, 200), Ui("link", "Help", 0, 300), Ui("text", "Total", 0, 400)];
        foreach (var (name, want) in ((string, int)[])[("name", 1), ("save", 2), ("save as", 4), ("help", 7), ("ok", -1), ("total", 8), ("send", -1)])
            check($"“click {name}” means the right control", Raptra.Agent.Executor.Named(form, name) is var n && (want < 0 ? n is null : n == form[want]), Raptra.Agent.Executor.Named(form, name)?.Name);

        // The list in Settings promises only what works
        var all = new Around(true, true, true, n => n, n => n);
        foreach (var (what, words) in Raptra.UI.SettingsWindow.Sayings)
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(words, "“(.+?)”"))
                check($"Settings, {what}: {m.Groups[1].Value}", Quick.Parse(m.Groups[1].Value, all) is { Count: 1 }, null);

        // And so does the website: which steps of its workflows the PC does alone, and what its manual says that it understands
        var site = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Here())!, "..", "..", "website");
        if (File.Exists(System.IO.Path.Combine(site, "index.html")))
        {
            var steps = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(System.IO.Path.Combine(site, "index.html")), "<li data-by=\"(pc|model)\">(.+?)</li>");
            check("The website shows workflows", steps.Count > 10, steps.Count);
            foreach (System.Text.RegularExpressions.Match m in steps) check($"Website, workflows: {m.Groups[2].Value}: {m.Groups[1].Value}", Quick.Parse(m.Groups[2].Value, all) is { Count: > 0 } == (m.Groups[1].Value == "pc"), Read(m.Groups[2].Value, all));
            var manual = File.ReadAllText(System.IO.Path.Combine(site, "manual.html")); var from = manual.IndexOf("id=\"words\""); var words = manual[from..manual.IndexOf("</table>", from)];
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(words, "“(.+?)”")) check($"Website, manual: {m.Groups[1].Value}", Quick.Parse(m.Groups[1].Value, all) is { Count: 1 }, Read(m.Groups[1].Value, all));
        }

        // Needs understanding, so not for here
        foreach (var t in (string[])["write an email to my manager", "open the latest email from Anna", "close all the windows except the browser", "summarise this page", "what is this error about", "reply to Anna that I am late", "type a reply to Anna",
            "open the settings and turn on dark mode", "delete the second row in this table", "play the video from the beginning and make it full screen", "turn on the lights", "open that thing from yesterday", "find the cheapest flight to London", "volume of the box",
            "the next song on the album is my favourite", "I think you should stop", "click the first result", "open unknownapp", "close unknownapp", "next tab", "send it", "set the volume to loud", "volume 400", "open notepad and write a poem about the sea", ""])
            Is(t, "model");
        Is("send the file to Bob", "model", asked); Is("yes and also close chrome", "model", asked);

        // The same for the model
        string? Line(string n) => Quick.FromLine(n) is { } q ? $"{q.What}{(q.Text.Length > 0 ? ":" + q.Text : "")}{(q.N != 0 ? $" {q.N}" : "")}" : null;
        foreach (var (n, want) in ((string, string?)[])[("system volume 40", "Volume 40"), ("System Lock", "Lock"), ("system shut down", "ShutDown"), ("system settings bluetooth", "Settings:bluetooth"), ("system screenshot", "Screenshot"), ("system sleep", "Sleep"), ("system maximise", "Maximise"),
            ("system open notepad", null), ("system type hello", null), ("system close chrome", null), ("system format c:", null), ("volume 40", null), ("system do it now", null)])
            check($"open \"{n}\"", Line(n) == want, Line(n));
        check("what ends something asks", ((Do[])[Do.CloseWindow, Do.CloseApp, Do.Sleep, Do.ShutDown, Do.Restart, Do.SignOut]).All(d => new Quick(d).Asks) && !new Quick(Do.Volume).Asks, null);
        check("typed text stays out of the log", !new Quick(Do.Type, "hunter2").Said.Contains("hunter2"), null);

        // A yes that was only heard
        foreach (var t in (string[])["click 10 20 (button \"Pay now\")", "press enter (field \"Password\")", "click 1 2 (button \"Sign in\")", "click 1 2 (button \"Buy\")", "click 1 2 (button \"Send $20\")", "click 1 2 (button \"signInButton\")", "click 1 2 (button \"Place order\")",
            "click 1 2 (button \"OK\") Pay 40 EUR to Bob?", "press enter (the focused element is a secure field)", "type \"1234\" (field \"PIN\")", "click 1 2 (button \"Купить\")", "click 1 2 (button \"Sign document\")", "click 1 2 (button \"Transfer\")"])
            check($"needs a click: {t}", Risk.HandsOnly(t), null);
        foreach (var t in (string[])["click 10 20 (button \"Send\")", "click 1 2 (button \"Delete\")", "press enter (field \"Message\")", "click 1 2 (button \"Remove from list\")", "click 1 2 (button \"Post\")", "Close the window", "click 1 2 (button \"Sign out\")", "click 1 2 (button \"Design\")"])
            check($"a spoken yes will do: {t}", !Risk.HandsOnly(t), null);

        // Names on the screen
        check("a control's name as it is said", Quick.Plain("&Save as…\tCtrl+S") == "save as" && Quick.Plain("Paste (Ctrl+V)") == "paste" && Quick.Plain("+ New") == "new", $"{Quick.Plain("&Save as…\tCtrl+S")}|{Quick.Plain("Paste (Ctrl+V)")}|{Quick.Plain("+ New")}");
    }

#if !MAC
    /// The real Windows controls, on a window of our own. Sound and brightness end as they were.
    public static void Pc(Action<string, bool, object?> check)
    {
        string Do1(Do d, int n = 0, nint h = 0) { try { return SystemControl.Run(new(d, "", n), h); } catch (LineException e) { return e.Message; } }
        try
        {
            var (was, muted) = (SystemControl.Volume, SystemControl.Muted);
            try
            {
                var other = was > 50 ? was - 3 : was + 3;
                check("volume is set", Do1(Do.Volume, other) == $"Volume {other}%" && SystemControl.Volume == other, SystemControl.Volume);
                check("mute", Do1(Do.Mute) == "Sound off" && SystemControl.Muted, null);
                check("unmute", Do1(Do.Unmute) == "Sound on" && !SystemControl.Muted, null);
            }
            finally { Do1(Do.Volume, was); Do1(muted ? Do.Mute : Do.Unmute); }
            check("volume is as it was", SystemControl.Volume == was && SystemControl.Muted == muted, SystemControl.Volume);
        }
        catch (LineException e) { Console.WriteLine($"no sound device here: {e.Message}"); }
        var light = SystemControl.BrightnessNow() ?? -1;
        if (light >= 0)
        {
            var other = light > 50 ? light - 10 : light + 10;
            try { Do1(Do.Brightness, other); Thread.Sleep(300); check("brightness is set", Math.Abs((SystemControl.BrightnessNow() ?? -1) - other) <= 5, $"{SystemControl.BrightnessNow()}, was {light}, wanted {other}"); }
            finally { Do1(Do.Brightness, light); Thread.Sleep(300); }
        }
        if (SystemControl.BrightnessNow() is { } lit) check("brightness is as it was", light == lit, lit);
        else Console.WriteLine($"no brightness control here: {Do1(Do.Brightness, 50)}");
        check("battery, time, date, network", Do1(Do.Battery).Contains("attery") && Do1(Do.Time).StartsWith("It is") && Do1(Do.Date).StartsWith("Today is") && Do1(Do.Network).Length > 5, $"{Do1(Do.Battery)} / {Do1(Do.Network)}");

        var ready = new ManualResetEventSlim();
        Window? w = null;
        nint h = 0;
        var media = new List<int>();
        var ui = new Thread(() =>
        {
            w = new Window { Title = "Raptra window test", Width = 500, Height = 300, Left = 200, Top = 200, ShowActivated = false, Content = "Test of Raptra's window commands" };
            w.Show();
            h = new System.Windows.Interop.WindowInteropHelper(w).Handle;
            System.Windows.Interop.HwndSource.FromHwnd(h).AddHook((nint _, int m, nint _, nint l, ref bool done) => { if (m == 0x0319) { media.Add((int)(l >> 16) & 0xFFF); done = true; return 1; } return 0; });
            ready.Set();
            System.Windows.Threading.Dispatcher.Run();
        });
        ui.SetApartmentState(ApartmentState.STA);
        ui.IsBackground = true;
        ui.Start();
        ready.Wait(5000);
        Thread.Sleep(200);
        RectD At() { Win32.GetWindowRect(h, out var r); return new(r.Left, r.Top, r.Width, r.Height); }
        check("maximise", Do1(Do.Maximise, 0, h).EndsWith("maximised"), At());
        var back = Do1(Do.Restore, 0, h);
        Thread.Sleep(300); // the animation
        check("restore", back.EndsWith("restored") && At().W < 1200, At());
        check("minimise", Do1(Do.Minimise, 0, h).EndsWith("minimised") && Win32.IsIconic(h), null);
        Do1(Do.Restore, 0, h);
        var work = Displays.At(300, 300).Work;
        check("left half", Do1(Do.SnapLeft, 0, h).EndsWith("on the left") && Math.Abs(At().X - work.X) < 20 && Math.Abs(At().W - work.W / 2) < 40, At());
        check("right half", Do1(Do.SnapRight, 0, h).EndsWith("on the right") && Math.Abs(At().X - work.X - work.W / 2) < 20, At());
        SystemControl.Media(46, h); SystemControl.Media(47, h); SystemControl.Media(11, h);
        check("media keys arrive", media.SequenceEqual([46, 47, 11]), string.Join(",", media));
        check("close", Do1(Do.CloseWindow, 0, h).EndsWith("closed") && !Win32.IsWindow(h), null);
        check("a closed window is said plainly", Do1(Do.Maximise, 0, h).Contains("no window is open"), Do1(Do.Maximise, 0, h));
        w?.Dispatcher.InvokeShutdown();

        var dir = Path.Combine(Path.GetTempPath(), "raptra-shot-" + Environment.ProcessId);
        try { var f = Capturer.Save(dir); var all = Displays.All(); check("a screenshot is a full-size picture", System.Windows.Media.Imaging.BitmapFrame.Create(new Uri(f), System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).PixelWidth == (int)(all.Max(d => d.Bounds.Right) - all.Min(d => d.Bounds.X)), new FileInfo(f).Length); }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        // Names that leave no doubt
        check("knows apps by their names", Opener.Known("notepad") is { } np && np.Contains("otepad", StringComparison.OrdinalIgnoreCase) && Opener.Known("youtube") is not null && Opener.Known("github.com/a") == "https://github.com/a" && Opener.Known("the thing from yesterday") is null, $"{Opener.Known("notepad")} / {Opener.Known("youtube")} / {Opener.Known("the thing from yesterday")}");
    }
#endif
}
