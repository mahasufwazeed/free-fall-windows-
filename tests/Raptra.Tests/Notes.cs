using System.Diagnostics;
using System.IO;
using Raptra.Core;

namespace Raptra.Tests;

/// The memory, unfinished tasks, workflows, and commands in Tamil.
static class Notes
{
    static string Folder(string name) { var d = Path.Combine(Paths.Data, "notes-" + name); if (Directory.Exists(d)) Directory.Delete(d, true); Directory.CreateDirectory(d); return d; }

    public static void Run(Action<string, bool, object?> check)
    {
        void Same(string name, object? want, object? got) => check(name, Equals(want, got), $"{got}, wanted {want}");
        string File1(string d) => Path.Combine(d, "memory.jsonl");
        string Copy(string d) => Path.Combine(d, "memory.copy.jsonl");

        // What is kept is there again, whatever happened to the program
        var dir = Folder("basic");
        var m = Memory.Load(dir);
        m.Tell("I use Edge");
        m.Record("send the invoice to Priya", true, "Sent it from Outlook", "outlook", ["Open Outlook", "Type 26 characters", "Click “Send”"]);
        m.Record("book a table for two", false, "The page did not open");
        m.Record("என் அம்மாவுக்கு போன் நம்பர் சேவ் பண்ணு", true, "Done");
        check("everything is on the disk within a second", m.Flush(1000), null);
        // No Dispose: as after a crash.
        var again = Memory.Load(dir);
        Same("all of it is there after a crash", 4, again.Count);
        check("with result, app and steps", again.Find("invoice") is [{ Result: "Sent it from Outlook", App: "outlook", How.Count: 3, Worked: true }, ..], again.Find("invoice").FirstOrDefault()?.Result);
        check("Tamil comes back letter by letter", again.Tasks[0].Text == "என் அம்மாவுக்கு போன் நம்பர் சேவ் பண்ணு", again.Tasks[0].Text);
        again.Record("Send the invoice to Priya", false, "Outlook was closed");
        check("the same request is one note", again.Count == 4 && again.Find("invoice")[0] is { Times: 2, Worked: true, How.Count: 3 }, again.Find("invoice")[0].Times);
        again.Dispose();

        // The end of the file cut off anywhere: only the last line may be missing
        var whole = File.ReadAllBytes(File1(dir));
        var lines = File.ReadAllLines(File1(dir)).Length;
        var worst = int.MaxValue;
        var last = System.Text.Encoding.UTF8.GetByteCount(File.ReadAllLines(File1(dir))[^1]) + 1;
        for (var cut = 1; cut <= last; cut += 7)
        {
            var d = Folder("cut");
            File.WriteAllBytes(File1(d), whole[..^cut]);
            using var x = Memory.Load(d);
            worst = Math.Min(worst, x.Count);
            x.Record("after the crash", true);
            x.Flush();
            using var y = Memory.Load(d);
            if (y.Count != x.Count || y.Find("after crash").Count == 0) worst = -1;
        }
        Same("a line cut off by a power cut costs nothing else, and the next one is safe", 4, worst);

        // A damaged line in the middle comes back from the copy
        dir = Folder("copy");
        using (var x = Memory.Load(dir)) { for (var i = 0; i < 20; i++) x.Record($"task number {i} about topic{i}", true, $"result {i}"); x.Flush(); }
        using (var x = Memory.Load(dir)) x.Flush(); // the first start of the day makes the copy
        check("there is a copy", File.Exists(Copy(dir)) && File.ReadAllLines(Copy(dir)).Length == 20, null);
        var bytes = File.ReadAllBytes(File1(dir));
        for (var i = bytes.Length / 2; i < bytes.Length / 2 + 300; i++) bytes[i] = 0;
        File.WriteAllBytes(File1(dir), bytes);
        using (var x = Memory.Load(dir))
        {
            check("damaged lines come back from the copy", x.Count == 20 && x.Repaired.Restored > 0 && x.Tasks.All(t => t.Result is not null), $"{x.Count}, {x.Repaired}");
            x.Flush();
            check("the damaged file is kept aside until it is whole again", File.ReadAllLines(File1(dir)).Length == 20, File.ReadAllLines(File1(dir)).Length);
        }
        File.Delete(File1(dir));
        using (var x = Memory.Load(dir)) Same("even without the file", 20, x.Count);

        // Forgotten means gone from every file
        using (var x = Memory.Load(dir))
        {
            x.Tell("My old address is Elm Street 5");
            x.Forget(x.Find("Elm Street").Select(n => n.Id));
            x.Flush();
            check("a forgotten thing is in no file", !Directory.GetFiles(dir).Any(f => File.ReadAllText(f).Contains("Elm Street")) && x.Find("elm").Count == 0, string.Join(",", Directory.GetFiles(dir).Select(Path.GetFileName)));
            x.Clear();
            x.Flush();
            check("forgetting everything leaves no file", Directory.GetFiles(dir).Length == 0, string.Join(",", Directory.GetFiles(dir).Select(Path.GetFileName)));
        }

        // The short lists of the older version
        dir = Folder("old");
        File.WriteAllText(Path.Combine(dir, "memory.json"), """{"Tasks":["newest task","older task"],"Preferences":["I prefer dark mode"]}""");
        using (var x = Memory.Load(dir)) { x.Flush(); check("notes of version 0.4 are taken over", x.Count == 3 && x.Tasks[0].Text == "newest task" && x.Facts[0].Text == "I prefer dark mode" && !File.Exists(Path.Combine(dir, "memory.json")), x.Count); }
        using (var x = Memory.Load(dir)) Same("for good", 3, x.Count);

        // While something holds the file, such as a virus scanner
        dir = Folder("busy");
        using (var x = Memory.Load(dir))
        {
            x.Record("first", true);
            x.Flush();
            using (File.Open(File1(dir), FileMode.Open, FileAccess.Read, FileShare.None)) { x.Record("second while locked", true); x.Record("third while locked", true); check("a locked file is waited for", !x.Flush(400), null); }
            check("and written as soon as it is free", x.Flush(5000), null);
        }
        using (var x = Memory.Load(dir)) Same("nothing was lost over it", 3, x.Count);

        // Held at the start already: nothing is written before the old notes are read
        var held = File.Open(File1(dir), FileMode.Open, FileAccess.Read, FileShare.None);
        var late1 = Memory.Load(dir);
        Same("an unreadable file is not taken for an empty one", 0, late1.Count);
        late1.Record("new while locked", true);
        late1.Forget(late1.Find("new locked").Select(n => n.Id));
        late1.Record("newer while locked", true);
        held.Dispose();
        check("it goes on when the file is free", late1.Flush(8000), null);
        check("with the old notes and the new one", late1.Count == 4 && Memory.Load(dir).Count == 4, late1.Count);
        late1.Dispose();

        // From many threads at once
        dir = Folder("threads");
        using (var x = Memory.Load(dir)) { Parallel.For(0, 400, i => { if (i % 4 == 0) x.Find($"job {i}"); else x.Record($"job {i} in parallel", true, $"r{i}"); }); check("parallel writing", x.Flush(20000), null); }
        using (var x = Memory.Load(dir)) check("loses nothing", x.Count == 300 && x.Repaired.Damaged == 0, $"{x.Count}, {x.Repaired}");

        // Finding what a request is about
        dir = Folder("find");
        using (var x = Memory.Load(dir))
        {
            x.Tell("My manager is called Anna");
            x.Tell("Write mails short and polite");
            x.Record("download the bank statement for March", true, "Saved in Downloads", "chrome", ["Open bank.example", "Click “Statements”"]);
            x.Record("make a table of the reports", true, "In Excel");
            x.Record("சென்னை வானிலை என்ன", true, "31 டிகிரி");
            for (var i = 0; i < 60; i++) x.Record($"small thing {i}", true);
            check("finds by meaning words", x.Find("bank statements April", 3, true).FirstOrDefault()?.Text.Contains("March") == true, x.Find("bank statements April").FirstOrDefault()?.Text);
            check("one report finds the reports", x.Find("the report").FirstOrDefault()?.Text.Contains("reports") == true, x.Find("the report").FirstOrDefault()?.Text);
            check("Tamil in another case of the noun", x.Find("சென்னையில் வானிலை", 3, true).FirstOrDefault()?.Result == "31 டிகிரி", x.Find("சென்னையில் வானிலை").FirstOrDefault()?.Text);
            check("nothing that only looks alike", x.Find("weather in Berlin", 3, true).Count == 0, x.Find("weather in Berlin", 3, true).FirstOrDefault()?.Text);
            var c = x.Context("download the bank statement for April");
            check("a request takes along the way that worked", c.Contains("Click “Statements”") && c.Contains("My manager is called Anna") && c.Contains("small thing 59"), c);
            check("and stays small", c.Length <= 3800 && x.Context("bank", 1900).Length <= 1900, c.Length);
        }

        // Fast, also with everything of many years in it
        dir = Folder("big");
        var words = "invoice report table flight mail photo budget song weather ticket meeting address calendar backup printer folder chart letter recipe map".Split(' ');
        using (var x = Memory.Load(dir))
        {
            var rnd = new Random(7);
            var sw = Stopwatch.StartNew();
            for (var i = 0; i < 20_000; i++) x.Record($"{words[rnd.Next(20)]} {words[rnd.Next(20)]} number {i} for client{rnd.Next(900)}", i % 9 != 0, $"result {i}");
            var one = sw.Elapsed.TotalMilliseconds / 20_000;
            check("recording never holds up the app", one < 5, $"{one:0.000} ms each");
            // The fastest of three rounds: whatever else a busy computer does can only make a round slower.
            var look = Enumerable.Range(0, 3).Min(_ => { sw.Restart(); for (var i = 0; i < 50; i++) x.Context($"make the {words[i % 20]} for client{i * 17}"); return sw.Elapsed.TotalMilliseconds / 50; });
            check("20,000 notes: what fits a request is found at once", look < 60, $"{look:0.0} ms");
            Console.WriteLine($"memory with {x.Count:N0} notes: {one:0.000} ms to record, {look:0.0} ms to look up");
            check("all of it is written", x.Flush(20000), null);
        }
        var open = Stopwatch.StartNew();
        using (var x = Memory.Load(dir)) { check("and opened quickly", x.Count == 20_000 && open.ElapsedMilliseconds < 4000, $"{open.ElapsedMilliseconds} ms, {x.Count}"); Console.WriteLine($"opened {x.Count:N0} notes in {open.ElapsedMilliseconds} ms"); }

        // Never kept
        dir = Folder("secret");
        using (var x = Memory.Load(dir))
        {
            check("no passwords, codes and cards", x.Tell("my password is hunter2") is null && x.Tell("the OTP is 123456") is null && x.Tell("கடவுச்சொல் abc") is null && x.Record("pay with 4111 1111 1111 1111", true) is { } card && !card.Text.Contains("4111"), null);
            check("a result with a secret is left out", x.Record("read my mail", true, "Your verification code is 993311") is { Result: null }, null);
        }

        // What is said to the memory
        void Talk(string said, string want) => check($"memory: “{said}”", (MemoryTalk.Parse(said) is { } t ? $"{t.What}:{t.About}" : "no") == want, MemoryTalk.Parse(said));
        Talk("Remember that I use Edge.", "Tell:I use Edge"); Talk("please remember that my manager is Anna", "Tell:my manager is Anna"); Talk("remember my flight is on Friday", "Tell:my flight is on Friday");
        Talk("remember to call Anna", "no"); Talk("what do you remember?", "Ask:"); Talk("What do you remember about Anna?", "Ask:Anna"); Talk("forget everything", "ForgetAll:"); Talk("forget about the old address", "Forget:the old address");
        Talk("forget it", "no"); Talk("what did I do yesterday?", "Did:yesterday"); Talk("open notepad", "no"); Talk("நான் எட்ஜ் யூஸ் பண்றேன் ஞாபகம் வை", "Tell:நான் எட்ஜ் யூஸ் பண்றேன்"); Talk("எல்லாத்தையும் மறந்துடு", "ForgetAll:"); Talk("நேத்து என்ன பண்ணேன்", "Did:yesterday");

        // Unfinished tasks
        var u = UnfinishedTasks.Load();
        u.Clear();
        u.Put(new() { Goal = "A", Steps = [new() { Text = "one", State = "done", Result = "12 €" }, new() { Text = "two" }], Notes = ["n"] });
        u.Put(new() { Goal = "B" });
        u.Put(new() { Goal = "A", State = "working", Steps = [new() { Text = "one", State = "done", Result = "12 €" }, new() { Text = "two", State = "active" }], Notes = ["n"] });
        u = UnfinishedTasks.Load();
        check("a task that ran when the PC went off can go on", u.Latest is { Goal: "A", State: "stopped", Done: 1, Steps: [{ Result: "12 €" }, { Text: "two" }], Notes: ["n"] }, u.Latest?.State);
        u.Drop(new() { Goal = "A" });
        Same("then the one before", "B", u.Latest?.Goal);
        u.Clear();
        check("nothing left, no file", u.Latest is null && !File.Exists(Paths.File("unfinished.json")), null);

        // Workflows
        var all = new Workflows();
        var w = new Workflow { Name = "Good morning", Steps = ["open Gmail", "volume 30"] };
        all.Put(w);
        check("workflows are kept, and found by their sound", Workflows.Load().Named("good MORNING!") is { Steps.Count: 2 }, null);
        File.WriteAllText(Paths.File("workflows.json"), "[{ broken");
        check("a broken file does not lose them", Workflows.Load().Named("Good morning") is not null && File.Exists(Paths.File("workflows.json.damaged")), null);
        all.Put(new() { Name = "மார்னிங்", Steps = ["volume 30"] });
        check("numbers and bullets are no steps", Workflow.Lines("1. open Gmail\n\n- volume 30\n2) say 3 things") is ["open Gmail", "volume 30", "say 3 things"], null);
        void Flow(string said, string want) => check($"workflow: “{said}”", (WorkflowTalk.Parse(said, all.Named) is { } t ? $"{t.What}:{t.Name}{(t.Time.Length > 0 ? $" {t.Time} {t.Days.Count}" : "")}{(t.Steps.Count > 0 ? $" {string.Join("|", t.Steps)}" : "")}" : "no") == want, WorkflowTalk.Parse(said, all.Named));
        Flow("run good morning", "Run:Good morning"); Flow("Raptra, run my good morning workflow please", "Run:Good morning"); Flow("start good morning", "Run:Good morning"); Flow("run something else", "no"); Flow("run", "no");
        Flow("run good morning every weekday at 8:30", "Timed:Good morning 08:30 5"); Flow("run good morning every day at 7 pm", "Timed:Good morning 19:00 7"); Flow("run good morning at 6:15 am every monday", "Timed:Good morning 06:15 1");
        Flow("save this as a workflow called invoices", "Save:invoices"); Flow("save that as my report workflow", "Save:report"); Flow("save this as report.docx", "no"); Flow("save this", "no");
        Flow("new workflow evening: pause the music; brightness 20, then lock the computer", "Create:evening pause the music|brightness 20|lock the computer"); Flow("show my workflows", "Show:");
        Flow("good morning ரன் பண்ணு", "Run:Good morning"); Flow("மார்னிங் ஒர்க்ஃப்ளோ ரன் பண்ணு", "Run:மார்னிங்"); Flow("மார்னிங் ரன் பண்ணு", "Run:மார்னிங்");
        foreach (var (t, want) in ((string, string?)[])[("8", "08:00"), ("8.30 pm", "20:30"), ("12 am", "00:00"), ("12:05pm", "12:05"), ("20:15", "20:15"), ("25:00", null), ("13 pm", null)]) Same($"time “{t}”", want, WorkflowTalk.Clock(t));
        var mon = new DateTime(2026, 12, 28, 8, 0, 0); // a Monday
        var late = TimeSpan.FromMinutes(10);
        w.SetTime("08:30", [.. Workflow.Everyday[..5]], mon);
        check("not before its time", !w.Due(mon.AddMinutes(29), late) && w.Next(mon) == mon.AddMinutes(30), w.Next(mon));
        check("at its time, and a little after", w.Due(mon.AddMinutes(30), late) && w.Due(mon.AddMinutes(39), late), null);
        check("not hours later", !w.Due(mon.AddHours(4), late) && w.Missed(mon.AddHours(4), late), null);
        w.Came = mon.Date;
        check("once a day", !w.Due(mon.AddMinutes(31), late) && !w.Missed(mon.AddHours(4), late) && w.Next(mon.AddHours(1)) == mon.AddDays(1).AddMinutes(30), w.Next(mon.AddHours(1)));
        check("not at the weekend", !w.Due(mon.AddDays(5).AddMinutes(31), late) && w.Next(mon.AddDays(4).AddHours(1)) == mon.AddDays(7).AddMinutes(30), w.Next(mon.AddDays(4).AddHours(1)));
        w.SetTime("07:00", [.. Workflow.Everyday], mon);
        check("a time that is over today means tomorrow", !w.Due(mon, TimeSpan.FromHours(3)) && !w.Missed(mon, late) && w.When() == "At 07:00, every day", w.When());
        string? Known(string n) => n is "gmail" ? "https://mail.google.com/" : n is "google calendar" ? "https://calendar.google.com/" : null;
        foreach (var (name, _, steps) in Workflows.Examples) check($"the example “{name}” needs no model", steps.All(x => Quick.Parse(x, new(false, false, false, Known, _ => null)) is { Count: > 0 }), null);
        var kept = Raptra.Agent.AppState.StepsOf(new() { Id = "9", Title = "t", Landed = true, Plan = ["open the shop", "close this window, do it now", "விண்டோவை மூடு, இப்பவே பண்ணு"] })!;
        check("a plan kept as a workflow carries no yes of its own", kept[0] == "open the shop" && kept[1] == "close this window" && Quick.Parse(kept[2], new(false, false, false, _ => null, _ => null)) is [{ What: Do.CloseWindow, Now: false }], string.Join(" | ", kept));
        foreach (var f in Directory.GetFiles(Paths.Data, "workflows*")) File.Delete(f);

        InTamil(check);
    }

    static void InTamil(Action<string, bool, object?> check)
    {
        string? Known(string n) => n switch { "notepad" => "Notepad", "chrome" => "Google Chrome", "youtube" => "https://www.youtube.com/", "whatsapp" => "WhatsApp", "gmail" => "https://mail.google.com/", "settings" => "Settings", _ => null };
        var plain = new Around(false, false, false, Known, n => n is "notepad" or "chrome" ? n : null);
        var web = plain with { Tabs = true, Browser = true };
        var asked = plain with { Asking = true };
        string Read(string text, Around at) => Quick.Parse(text, at) is { } q ? string.Join(" + ", q.Select(x => $"{x.What}{(x.Text.Length > 0 ? $":{x.Text}" : "")}{(x.N != 0 ? $" {x.N}" : "")}{(x.Now ? " now" : "")}")) : "model";
        void Is(string text, string want, Around? at = null) => check($"“{text}”", Read(text, at ?? plain) == want, $"{Read(text, at ?? plain)}, wanted {want} ({Tamil.English(text)})");

        Is("நோட்பேட் ஓபன் பண்ணு", "Open:Notepad"); Is("நோட்பேடை திற", "Open:Notepad"); Is("குரோம் ஓபன் பண்ணுங்க", "Open:Google Chrome"); Is("யூடியூப் ஓபன் பண்ணு", "Open:https://www.youtube.com/"); Is("வாட்ஸ்அப் திறக்கவும்", "Open:WhatsApp"); Is("Chrome open பண்ணு", "Open:Google Chrome");
        Is("நோட்பேட் க்ளோஸ் பண்ணு", "CloseApp:notepad"); Is("குரோமை மூடு", "CloseApp:chrome"); Is("விண்டோவை மூடு", "CloseWindow");
        Is("வால்யூம் 40 வை", "Volume 40"); Is("வால்யூமை 25 சதவீதம் வை", "Volume 25"); Is("சவுண்ட் கம்மி பண்ணு", "Quieter"); Is("சத்தத்தை குறை", "Quieter"); Is("வால்யூம் ஏத்து", "Louder"); Is("சவுண்டை கூட்டு", "Louder"); Is("மியூட் பண்ணு", "Mute"); Is("பிரைட்னஸ் 60 வை", "Brightness 60"); Is("பிரைட்னஸ் குறை", "Darker");
        Is("பாட்டு போடு", "Play"); Is("பாட்டை நிறுத்து", "Pause"); Is("அடுத்த பாட்டு", "NextTrack"); Is("கீழே போ", "Scroll 4"); Is("மேலே ஸ்க்ரோல் பண்ணு", "Scroll -4"); Is("ஸ்கிரீன்ஷாட் எடு", "Screenshot"); Is("டெஸ்க்டாப் காட்டு", "Desktop");
        Is("கம்ப்யூட்டரை லாக் பண்ணு", "Lock"); Is("லேப்டாப்பை ஷட்டவுன் பண்ணு", "ShutDown"); Is("சிஸ்டம் ரீஸ்டார்ட் பண்ணு", "Restart"); Is("பேட்டரி எவ்வளவு இருக்கு", "Battery"); Is("மணி என்ன", "Time"); Is("இன்னைக்கு என்ன தேதி", "Date");
        Is("அடுத்த டேப் போ", "Keys:ctrl+tab", web); Is("புது டேப் ஓபன் பண்ணு", "Keys:ctrl+t", web); Is("பின்னாடி போ", "Keys:alt+left", web); Is("காப்பி பண்ணு", "Keys:ctrl+c"); Is("சேவ் பண்ணு", "Keys:ctrl+s");
        Is("யூடியூப்ல இளையராஜா பாட்டு தேடு", "Search:https://www.youtube.com/results?search_query=" + Uri.EscapeDataString("இளையராஜா பாட்டு")); Is("கூகுள்ல சென்னை வானிலை தேடு", "Search:https://www.google.com/search?q=" + Uri.EscapeDataString("சென்னை வானிலை"));
        Is("சேவ் பட்டனை கிளிக் பண்ணு", "Click:save"); Is("சென்ட் கிளிக் பண்ணு", "Click:send"); Is("நிறுத்து", "Stop");
        // Shown once, and the numbers
        var watching = plain with { Learning = true }; var learned = plain with { Lesson = true }; var numbered = plain with { Numbers = true };
        Is("நான் செய்வதைப் பார்", "Learn"); Is("நான் பண்றதை பாரு", "Learn"); Is("naan panradha paaru", "Learn"); Is("முடிஞ்சுது", "Learned", watching); Is("முடிஞ்சுது", "model"); Is("mudinjidhu", "Learned", watching); Is("மறுபடியும் பண்ணு", "Again", learned); Is("marupadiyum pannu", "Again", learned);
        Is("Contacts-ல ஒவ்வொரு வரிசைக்கும் இதை பண்ணு", "Again:Contacts 1", learned); Is("contacts la ovvoru varisaikkum idha pannu", "Again:contacts 1", learned); Is("உறுப்பினர்கள்ல இருக்க எல்லா வரிசைக்கும் அதே மாதிரி பண்ணு", "Again:உறுப்பினர்கள் 1", learned);
        Is("ஒவ்வொரு வரிசைக்கும் இதை பண்ணு", "Again:this 1", learned); Is("இந்த டேபிள்ல ஒவ்வொரு வரிசைக்கும் இதை பண்ணு", "Again:this 1", learned); Is("Contacts-ல ஒவ்வொரு வரிசைக்கும் இதை பண்ணு", "model"); Is("இதுக்கு புது மெம்பர்னு பேர் வை", "Keep:புது மெம்பர்", learned);
        Is("எண்களைக் காட்டு", "Numbers"); Is("நம்பர் காட்டு", "Numbers"); Is("எண்களை மறை", "NoNumbers"); Is("பன்னிரண்டு", "Number 12", numbered); Is("12 கிளிக் பண்ணு", "Number 12", numbered); Is("பன்னிரண்டு", "model");
        // In Latin letters
        Is("volume kammi pannu", "Quieter"); Is("notepad open pannu", "Open:Notepad"); Is("chrome close pannunga", "CloseApp:chrome"); Is("volume 30 vai", "Volume 30"); Is("keezha po", "Scroll 4");
        // The user's yes and no
        Is("ஆமா", "Yes", asked); Is("இப்பவே பண்ணு", "Yes", asked); Is("இப்ப பண்ணு", "Yes", asked); Is("இப்போ பண்ணு", "Yes", asked); Is("சரி பண்ணு", "Yes", asked); Is("வேண்டாம்", "No", asked); Is("vendam", "No", asked); Is("விண்டோவை மூடு, இப்பவே பண்ணு", "CloseWindow now"); Is("சென்ட் கிளிக் பண்ணு இப்பவே பண்ணு", "Click:send now");
        check("an answer in Tamil is one", Quick.Answers("இப்பவே பண்ணு") && Quick.Answers("வேண்டாம்") && !Quick.Answers("நோட்பேட் ஓபன் பண்ணு"), null);
        check("go on", Tamil.Continues("தொடர்") && Tamil.Continues("விட்ட இடத்துல இருந்து தொடரு") && !Tamil.Continues("தொடர் நாடகம் போடு"), null);
        // Needs understanding
        foreach (var t in (string[])["அம்மாவுக்கு மெயில் அனுப்பு", "இந்த பக்கத்தை சுருக்கமா சொல்லு", "குரோம் ஓபன் பண்ணி ரயில் நேரம் தேடு", "ப்ரியாவுக்கு வாட்ஸ்அப்ல ஹாய் சொல்லு", "நாளைக்கு எனக்கு ஞாபகப்படுத்து", "இந்த எரர் என்ன", "என்னோட ரிப்போர்ட்டை ஓபன் பண்ணு", "எல்லா விண்டோவையும் மூடு", "பாட்டு எழுது", "வீடியோ எடிட் பண்ணு"])
            Is(t, "model");
        Is("ஆமா, குரோமையும் மூடு", "model", asked);

        // The list in Settings promises only what works
        var flows = new Workflows { All = { new() { Name = "good morning", Steps = ["mute"] } } };
        foreach (var (what, words) in Raptra.UI.SettingsWindow.OwnSayings)
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(words, "“(.+?)”"))
                check($"Settings, {what}: {m.Groups[1].Value}", m.Groups[1].Value is var s && (s == "continue the task" || PeopleTalk.Parse(s, n => n is "Anna" or "Ravi" or "Priya") is not null || Quick.Parse(s, plain with { Asking = true }) is { Count: 1 } || MemoryTalk.Parse(s) is not null || WorkflowTalk.Parse(s, flows.Named) is not null), null);
    }
}
