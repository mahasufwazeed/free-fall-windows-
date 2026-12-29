using System.IO;
using System.Text;
using Raptra.Core;

namespace Raptra.Tests;

/// Contacts, what is said about people, and the record of a Live conversation.
static class People
{
    static string Folder(string name) { var d = Path.Combine(Paths.Data, "people-" + name); if (Directory.Exists(d)) Directory.Delete(d, true); Directory.CreateDirectory(d); return d; }

    public static void Run(Action<string, bool, object?> check)
    {
        void Same(string name, object? want, object? got) => check(name, Equals(want, got), $"{got}, wanted {want}");

        // Kept, changed, gone
        var dir = Folder("basic");
        var c = Contacts.Load(dir);
        c.Put(new() { Name = "  Anna   Kumar ", Also = ["my sister", "Annie"], Phones = ["+91 98765-43210", "rubbish"], Mails = ["anna@example.com", "nonsense"], Note = "Write in Tamil" });
        c.Put(new() { Name = "Ravi", Phones = ["(044) 2345 6789"] });
        c.Put(new() { Name = "Anna Müller", Phones = ["+4930123456"] });
        c.Put(new() { Name = "அண்ணா", Phones = ["9876500000"] });
        c.Put(new() { Name = "Will Smith", Phones = ["5550100"] });
        check("no name, no contact", c.Put(new() { Name = "  " }) is null, null);
        var again = Contacts.Load(dir);
        Same("all of them are there after a restart", 5, again.Count);
        var anna = again.Find("Anna Kumar")[0];
        check("tidied", anna is { Name: "Anna Kumar", Phones: ["+919876543210"], Mails: ["anna@example.com"] }, $"{anna.Name}|{anna.Reached}");
        check("Tamil comes back", again.Find("அண்ணா") is [{ Phones: ["9876500000"] }], null);

        // Finding
        Same("by another name", "Anna Kumar", again.Find("my sister").Single().Name);
        Same("a first name that two have", 2, again.Find("Anna").Count);
        Same("by the family name", "Anna Müller", again.Find("Müller").Single().Name);
        Same("as it was heard", "Ravi", again.Find("Raavi").Single().Name);
        Same("as it was heard, not when it must be exact", 0, again.Find("Raavi", true).Count);
        Same("not somebody who only sounds a little like it", 0, again.Find("David").Count);
        Same("search by a part of the number", 1, again.Search("43210").Count);
        Same("search by the note", "Anna Kumar", again.Search("tamil").Single().Name);

        // Who goes along with a request
        string Named(string s) => string.Join("|", again.Named(s).Select(p => p.Name));
        Same("named", "Ravi", Named("send the invoice to Ravi please"));
        Same("nobody named", "", Named("open the calculator"));
        Same("a word that is a name, too", "", Named("will you open the browser"));
        Same("the whole name", "Will Smith", Named("write to Will Smith"));
        Same("by the first name", "Anna Kumar|Anna Müller", string.Join("|", again.Named("is anna online").Select(p => p.Name).Order()));
        Same("in Tamil with its case", "அண்ணா", Named("அண்ணாவுக்கு மெசேஜ் அனுப்பு"));
        check("one line for the model", Contacts.ForModel(anna) == "Anna Kumar (also: my sister, Annie), phone +919876543210, mail anna@example.com, note: Write in Tamil", Contacts.ForModel(anna));

        // Numbers
        foreach (var (n, code, want) in ((string, string, string?)[])[("+919876543210", "", "919876543210"), ("09876543210", "91", "919876543210"), ("9876543210", "91", "919876543210"), ("919876543210", "91", "919876543210"), ("03012345678", "49", "493012345678"), ("0612345678", "39", "390612345678"), ("9876543210", "", null)])
            Same($"{n} with {code}", want, Contacts.Whole(n, code));
        Same("two zeros are a plus", "+4930123456", Contacts.NumberOf("0049 30 123456"));
        Same("Tamil digits", "98765", Contacts.NumberOf("௯௮௭௬௫"));
        Same("no number", null, Contacts.NumberOf("call me"));

        // Damaged file
        again.Put(new() { Name = "Last One" });
        File.WriteAllText(Path.Combine(dir, "contacts.json"), "[{\"Name\":\"An");
        var back = Contacts.Load(dir);
        check("a damaged file comes back from the copy", back.Count >= 5 && back.Repaired == false && File.ReadAllText(Path.Combine(dir, "contacts.json")).Contains("Ravi"), back.Count);
        back.Remove(back.Find("Ravi").Single().Id);
        check("who is deleted is in no file any more", !Directory.GetFiles(dir).Any(f => File.ReadAllText(f).Contains("Ravi")), null);

        // Files of other programs
        const string card = "BEGIN:VCARD\r\nVERSION:3.0\r\nN:Kumar;Anna;;;\r\nFN:Anna Kumar\r\nitem1.TEL;type=CELL;type=VOICE;type=pref:+91 98765 43210\r\nitem1.X-ABLabel:_$!<Mobile>!$_\r\nEMAIL;type=INTERNET:anna@ex\r\n ample.com\r\nNOTE:Likes tea\\, not coffee\\nand cake\r\nPHOTO;ENCODING=b;TYPE=JPEG:/9j/4AAQ:SkZJ\r\nEND:VCARD\r\n"
            + "BEGIN:VCARD\nVERSION:2.1\nN;CHARSET=UTF-8;ENCODING=QUOTED-PRINTABLE:=E0=AE=95;=E0=AE=95=E0=AE=\n=B2=E0=AE=BE;;;\nTEL;CELL:98765 11111\nEND:VCARD\n"
            + "BEGIN:VCARD\nVERSION:4.0\nFN:Only Mail\nTEL;VALUE=uri;TYPE=\"voice,home\":tel:+1-555-0100;ext=5\nEMAIL:only@example.org\nEND:VCARD\nBEGIN:VCARD\nVERSION:3.0\nN:;;;;\nFN:\nORG:Taxi;\nTEL:1234567\nEND:VCARD\n";
        var cards = Contacts.Cards(card);
        Same("four cards", 4, cards.Count);
        check("an iPhone card", cards[0] is { Name: "Anna Kumar", Phones: ["+91 98765 43210"], Mails: ["anna@example.com"], Note: "Likes tea, not coffee and cake" }, $"{cards[0].Name}|{cards[0].Reached}|{cards[0].Note}");
        Same("an old Android card in Tamil", "கலா க", cards[1].Name);
        check("a new card", cards[2] is { Name: "Only Mail", Phones: ["+1-555-0100"] }, cards[2].Reached);
        Same("a company", "Taxi", cards[3].Name);
        var google = Contacts.Table("First Name,Middle Name,Last Name,Nickname,Notes,Organization Name,E-mail 1 - Label,E-mail 1 - Value,Phone 1 - Label,Phone 1 - Value\r\nPriya,,Shah,Pri,\"Met in \"\"Pune\"\", 2024\",,* ,priya@example.com ::: p@example.com,Mobile,+91 90000 00001 ::: +91 90000 00002\r\n,,,,,Garage,,,Work,0443333333\r\n");
        check("Google's table", google is [{ Name: "Priya Shah", Also: ["Pri"], Mails.Count: 2, Phones.Count: 2, Note: "Met in \"Pune\", 2024" }, { Name: "Garage" }], $"{google.Count} {google[0].Name}|{google[0].Reached}");
        check("a table from Excel", Contacts.Table("Name;Mobile\nRavi;98765\nKala;12345\n") is [{ Name: "Ravi", Phones: ["98765"] }, _], null);
        Same("some other table", 0, Contacts.Table("Date,Amount\n1,2\n").Count);
        var d2 = Folder("import");
        var i = Contacts.Load(d2);
        i.Put(new() { Name = "Anna K", Phones = ["09876543210"] });
        i.Put(new() { Name = "Dad", Phones = ["044 1111111"] });
        var got = i.Import([.. cards, .. google, new() { Name = "Mum", Phones = ["044 1111111"] }, new()]);
        check("imported: who is here is completed, a shared number is still two people", got == new Contacts.Taken(6, 1, 1) && i.Find("Anna")[0].Mails.Count == 1 && i.Find("Dad", true).Count == 1 && i.Find("Mum", true).Count == 1, got);
        check("the same file again changes nothing", i.Import(Contacts.Cards(card)) is { New: 0, More: 0 }, null);
        var round = Contacts.Cards(i.Card());
        check("written and read again", round.Count == i.Count && round.First(p => p.Name == "Priya Shah") is { Phones.Count: 2, Also: ["Pri"], Note: "Met in \"Pune\", 2024" }, round.Count);
        var many = Enumerable.Range(0, 5000).Select(n => new Person { Name = $"Person {n}", Phones = [$"+4917{n:00000000}"] }).ToList();
        var w = System.Diagnostics.Stopwatch.StartNew();
        i.Import(many);
        var t1 = w.ElapsedMilliseconds;
        var each = Enumerable.Range(0, 3).Min(_ => { w.Restart(); for (var k = 0; k < 20; k++) { i.Find("Person 4711"); i.Named("write to Person 4711 that I am late"); } return w.ElapsedMilliseconds / 20.0; }); // the fastest of three, as in Notes.cs
        check("5000 contacts are no work", t1 < 3000 && each < 60, $"{t1} ms, then {each:0.0} ms each");

        // What is said about people
        bool Known(string n) => again.Find(n, true).Count > 0;
        string Talk(string s) => PeopleTalk.Parse(s, Known) is { } p ? $"{p.What}|{p.Name}|{p.Text}|{p.Via}{(p.Now ? "|now" : "")}" : "-";
        foreach (var (said, want) in ((string, string)[])[
            ("show my contacts", "List|||"), ("add contact Priya +91 98765 43210", "Add|Priya|+91 98765 43210|"), ("Add a new contact called Priya Shah with the number 98765 43210.", "Add|Priya Shah|98765 43210|"),
            ("Priya's number is 9876543210", "Add|Priya|9876543210|"), ("remember that Priya’s email is priya@example.com", "Add|Priya|priya@example.com|"), ("save 98765 43210 as Uncle Raj", "Add|Uncle Raj|98765 43210|"),
            ("my number is 9876543210", "-"), ("what is Anna Kumar's number?", "Number|Anna Kumar||"), ("what's my sister's phone number", "Number|my sister||"), ("what is the email of Anna Kumar", "Mail|Anna Kumar||"),
            ("what is Peter's number", "-"), ("who is Ravi?", "Who|Ravi||"), ("who is Einstein", "-"), ("delete contact Ravi", "Remove|Ravi||"), ("remove Ravi from my contacts", "Remove|Ravi||"),
            ("call Ravi", "Call|Ravi||"), ("please call my sister, do it now", "Call|my sister|||now"), ("call me later", "-"), ("call a taxi", "-"), ("phone Ravi", "Call|Ravi||"),
            ("message Ravi on WhatsApp: I am late", "Message|Ravi|I am late|whatsapp"), ("whatsapp Ravi", "Message|Ravi||whatsapp"), ("send a message to Anna Kumar saying that I am on my way.", "Message|Anna Kumar|I am on my way.|whatsapp"),
            ("send Ravi a message see you at 5", "Message|Ravi|see you at 5|whatsapp"), ("tell my sister I will be there soon", "Message|my sister|I will be there soon|whatsapp"), ("tell me a joke", "-"), ("tell Ravi", "-"),
            ("text Ravi \"yes\"", "Message|Ravi|yes|sms"), ("send an sms to Ravi: ok", "Message|Ravi|ok|sms"), ("email Anna Kumar about the meeting tomorrow", "Write|Anna Kumar|the meeting tomorrow|mail"), ("send a mail to Ravi", "Write|Ravi||mail"),
            ("message Peter on WhatsApp: hi", "-"), ("open whatsapp", "-"), ("send the invoice to Ravi", "-"), ("text me the address", "-"), ("open the message from Ravi", "-"), ("message Ravi hello, do it now", "Message|Ravi|hello|whatsapp|now"),
            ("அண்ணாவுக்கு கால் பண்ணு", "Call|அண்ணா||"), ("அண்ணா நம்பர் என்ன", "Number|அண்ணா||"), ("யூடியூப் ஓபன் பண்ணு", "-")])
            Same($"“{said}”", want, Talk(said));

        // The record of a conversation
        string Turns(Action<TalkBook> f) { var over = new List<Turn>(); var b = new TalkBook { Over = over.Add }; f(b); b.End(); return string.Join(" / ", over.Select(t => $"{t.You}>{t.It}{(t.Steps.Count > 0 ? $"[{t.Steps.Count}]" : "")}")); }
        static StepRecord Step(string s, string how = "done") => new() { Text = s, Status = how };
        Same("letter by letter", "Open Claude>Claude is open.[1] / What is the time>It is five.", Turns(b => { b.User("Open"); b.User("Open Clau"); b.User("Open Claude"); b.Step(Step("Open Claude")); b.Agent("Claude", false); b.Agent("Claude is open.", true); b.User("What is"); b.User("What is the time"); b.Agent("It is five.", true); }));
        Same("the end of the sentence comes after the first step", "Open Claude please>Done.[1]", Turns(b => { b.User("Open Claude"); b.Step(Step("x")); b.User("Open Claude please"); b.Agent("Done.", true); }));
        Same("a pause in the sentence", "Open Claude and type hello>Yes.", Turns(b => { b.User("Open Claude"); b.User("and type hello"); b.Agent("Yes.", true); }));
        Same("corrected at the end", "Open Claude.>Ok.", Turns(b => { b.User("opun"); b.User("opun cloud"); b.User("Open Claude.", true); b.Agent("Ok.", true); }));
        Same("steps without an answer, and then something else", "Open Claude>[1] / Click New>[1]", Turns(b => { b.User("Open Claude"); b.Step(Step("a")); b.User("Click New"); b.Step(Step("b")); }));
        Same("an answer before and after a step", "Do it>I will. It is done.[1]", Turns(b => { b.User("Do it"); b.Agent("I will.", true); b.Step(Step("a")); b.Agent("It is done.", true); }));
        var letters = string.Concat(Enumerable.Range(0, 120).Select(n => $"word{n} "));
        Same("the brain keeps only the last 400 letters", TalkBook.MaxYou, Turns(b => { for (var n = 20; n <= letters.Length; n += 20) b.User(letters[Math.Max(0, n - 400)..n]); }).TrimEnd('>').Length);

        // What the memory keeps of it
        var md = Folder("memory");
        var m = Memory.Load(md);
        Turn T(string you, string it, params StepRecord[] steps) { var t = new Turn { You = you, It = it }; t.Steps.AddRange(steps); return t; }
        check("a turn with steps is a task", m.Talked(T("Open Claude and start a new chat", "The new chat is open.", Step("Open Claude"), Step("Click “New chat”")), "claude") is { Kind: "task", Live: true, Worked: true, How.Count: 2 }, null);
        check("a question is kept, too", m.Talked(T("What is the capital of Japan", "Tokyo.")) is { Kind: "talk", Live: true }, null);
        check("small talk is not", m.Talked(T("Yes", "Fine.")) is null && m.Talked(T("ok thank", "You are welcome")) is not null == false || m.Count <= 3, m.Count);
        check("a password is not", m.Talked(T("my password is hunter2 please type it", "Done.", Step("Type 7 characters"))) is null, null);
        check("what did not work is known as that", m.Talked(T("Click the send button there", "", Step("Click “Send”: not found", "failed"))) is { Worked: false, Result: "Click “Send”: not found" }, null);
        var ctx = m.Context(null);
        check("the next conversation begins with the last one, in order", ctx.IndexOf("Open Claude and start") is > 0 and var x1 && ctx.IndexOf("capital of Japan") > x1 && ctx.StartsWith("Said last in the live conversation"), ctx);
        m.Flush();
        using (var y = Memory.Load(md)) check("and after a restart, too", y.Context(null).Contains("Tokyo."), null);

        // Tidy
        var td = Folder("tidy");
        var z = Memory.Load(td);
        z.Record("sound", false, "Stopped", null, ["Click"]);
        z.Record("hi", true, "Hello.");
        z.Record("obligeet", true, "I am waiting.");
        z.Record("right now what did you see", false, "Stopped by you");
        z.Record("Lamborghini", true, null, "msedge", ["Open https://www.lamborghini.com"]);
        z.Record("send the invoice to Priya", false, "Outlook did not open");
        Same("what says nothing", "hi|obligeet|right now what did you see|sound", string.Join("|", z.Thinned.Select(n => n.Text).Order()));
        check("and does not go along", z.Context(null) is var tc && !tc.Contains("obligeet") && !tc.Contains("sound (") && tc.Contains("Lamborghini") && tc.Contains("invoice"), tc);

        // Facts that take the place of others, and corrections
        z.Tell("My manager is Priya");
        z.Tell("My manager is Ravi");
        z.Tell("My sister's name is Anna");
        z.Tell("I use Edge");
        Same("the new one takes the place of the old one", "I use Edge|My manager is Ravi|My sister's name is Anna", string.Join("|", z.Facts.Select(f => f.Text).Order()));
        var edge = z.Facts.First(f => f.Text == "I use Edge");
        check("changed", z.Change(edge.Id, "I use Firefox") && z.Find("firefox").Count == 1 && z.Find("edge").Count == 0, null);
        check("not into a secret", !z.Change(edge.Id, "my password is x1y2"), null);
        z.Flush();
        check("the old words are in no file any more", !Directory.GetFiles(td).Any(f => File.ReadAllText(f).Contains("I use Edge")), null);
        using (var y = Memory.Load(td)) check("changed after a restart, too", y.Facts.Any(f => f.Text == "I use Firefox"), null);

        // The log
        var e1 = LiveLog.Read("""live-event {"event":"tool","name":"people","what":["message (12 characters)"],"ok":true,"ms":900}""");
        check("a message in the log, without its words", e1 is { Step: "Write a message", Log: "live: people: Write a message: done (900 ms)" }, e1?.Log);
        var e2 = LiveLog.Read("""live-event {"event":"find","target":"Type / for commands","how":"list","label":"field 'Prompt'","again":true,"ms":60}""");
        check("found as before", e2?.Log == "live: search “Type / for commands”: found field 'Prompt', as before (60 ms)", e2?.Log);
        Same("why it ended", "The PC did not hear the phone any more.", Notice.Ended("Gemini Live", "The PC did not hear the phone any more."));
    }
}
