using System.Globalization;
using System.IO;
using System.IO.Compression;
using Raptra.Core;

namespace Raptra.Tests;

/// Show it once: what is meant, the lines that are kept, tables, and which value came from which column. Without a screen.
static class Lessons
{
    public static void Run(Action<string, bool, object?> check)
    {
        var at = Path.Combine(Path.GetTempPath(), $"raptra-lesson-{Guid.NewGuid():N}");
        Directory.CreateDirectory(at);
        try { Words(check); Lines(check); Tables(check, at); Rows(check); }
        finally { Directory.Delete(at, true); }
    }

    static void Words(Action<string, bool, object?> check)
    {
        var plain = Around.Nothing with { Known = n => n.ToLowerInvariant() == "word" ? "Word" : null };
        var learning = plain with { Learning = true };
        var has = plain with { Lesson = true, Flow = n => n.ToLowerInvariant() == "invoice entry" };
        Quick? Q(string s, Around a) => Quick.Parse(s, a) is [var q] ? q : null;
        foreach (var s in (string[])["watch me", "Watch what I do.", "watch how I do it", "Learn this from me", "let me show you", "let me show you how it's done", "I'll show you once", "please watch me", "நான் செய்யறதை பாரு"])
            check($"it watches: “{s}”", Q(s, plain) is { What: Do.Learn, System: false }, Q(s, plain)?.What);
        foreach (var s in (string[])["done", "That's it.", "I'm done", "finished", "that was all", "stop watching", "முடிஞ்சுது"])
            check($"it has seen it: “{s}”", Q(s, learning) is { What: Do.Learned } && Q(s, plain) is not { What: Do.Learned }, Q(s, learning)?.What);
        check("“forget it” while it watches", Q("forget it", learning) is { What: Do.Unlearn } && Q("forget it", has) is not { What: Do.Unlearn }, null);
        foreach (var s in (string[])["do it again", "again", "Repeat that", "do the same again", "once more", "மறுபடியும் செய்"])
            check($"once more: “{s}”", Q(s, has) is { What: Do.Again, N: 0 } && Q(s, plain) is null, Q(s, has)?.What);
        void Table(string s, string file, string flow = "") => check($"for a table: “{s}”", Q(s, has) is { What: Do.Again, N: 1 } q && q.Text == file && q.Value == flow, Q(s, has));
        Table("do that for every row in Contacts.xlsx", "Contacts.xlsx"); Table("Do the same for each row of the table Customers 2026", "Customers 2026"); Table("for every row in contacts do that", "contacts");
        Table("repeat it for all the rows in my file Members", "Members"); Table("do this for every other row", "this"); Table("do it for each person in Guests", "Guests"); Table("now do that for every line in the Orders list", "Orders");
        Table("run invoice entry for every row in Bills.csv", "Bills.csv", "invoice entry");
        foreach (var s in (string[])["make a chart for every row in the table", "send an email for every person in Guests", "translate it for all people in Germany and Austria then send it", "read it again to me", "what is it for"])
            check($"a job for the model: “{s}”", Q(s, has) is not { What: Do.Again }, Q(s, has));
        check("“call it Invoice Entry” keeps it, as it was written", Q("Call it Invoice Entry", has) is { What: Do.Keep, Text: "Invoice Entry" }, Q("Call it Invoice Entry", has)?.Text);
        check("nothing starts it but the user", Quick.FromLine("system watch me") is null, null);
    }

    static void Lines(Action<string, bool, object?> check)
    {
        Quick? Read(string l) => Quick.Parse(l, Around.Nothing with { Known = n => n == "Word" ? n : null }) is [var q] ? q : null;
        void Same(string line, Do what, string name, string value = "", string near = "", int n = 0) => check(line.Replace("\n", "↵"), Read(line) is { Shown: true } q && q.What == what && q.Text == name && q.Value == value && q.Near == near && q.N == n, Read(line));
        Same(Lesson.Click(new("Save")), Do.Click, "Save");
        Same(Lesson.Click(new("Report 7"), "double"), Do.Click, "Report 7", "double");
        Same(Lesson.Click(new("Edit", "Anna Berg"), "right"), Do.Click, "Edit", "right", "Anna Berg");
        Same(Lesson.Click(new("", "Search")), Do.Click, "", "", "Search");
        Same(Lesson.Fill(new("Name"), "Anna, and then Berg"), Do.Fill, "Name", "Anna, and then Berg");
        Same(Lesson.Fill(new("", "Email", true), "a@b.example"), Do.Fill, "", "a@b.example", "Email");
        Same(Lesson.Fill(new("Notes"), "one\ntwo “quoted”"), Do.Fill, "Notes", "one\ntwo \"quoted\"");
        Same(Lesson.Fill(new("City"), ""), Do.Fill, "City");
        Same(Lesson.Add(new("Notes"), " paid, do it now"), Do.Fill, "Notes", " paid, do it now", "", 1);
        Same(Lesson.Open("Word"), Do.Open, "Word");
        check("a shortcut", Read(Lesson.Keys("ctrl+s")) is { What: Do.Keys, Text: "ctrl+s" } && Read(Lesson.Keys("enter")) is { What: Do.Keys, Text: "enter" }, Read(Lesson.Keys("ctrl+s")));
        check("no line says what was typed when it is shown or logged", Read(Lesson.Fill(new("Name"), "secret words"))?.Said == "Write into “Name”", Read(Lesson.Fill(new("Name"), "secret words"))?.Said);
        check("a control without a name is told by its neighbour", Read(Lesson.Click(new("", "Search")))?.Said == "Click the button next to “Search”", Read(Lesson.Click(new("", "Search")))?.Said);
    }

    static void Tables(Action<string, bool, object?> check, string at)
    {
        string F(string n, string text) { var p = Path.Combine(at, n); File.WriteAllText(p, text); return p; }
        var own = Path.Combine(at, "Members 2026.xlsx");
        Sheets.Write(own, "Members", ["Name", "Born", "Paid"], [["Anna Berg", "1990-03-05", "7260.40"], ["Ben & Co", "1985-11-30", "12"], ["=1+1", "", ""]]);
        var t = Sheets.Read(own);
        check("an Excel table is read as it was written", string.Join("|", t.Columns) == "Name|Born|Paid" && string.Join("/", t.Rows.Select(r => string.Join("|", r))) == "Anna Berg|1990-03-05|7260.4/Ben & Co|1985-11-30|12/=1+1||", string.Join("/", t.Rows.Select(r => string.Join("|", r))));
        // As Excel itself writes it: shared words, gaps, a title above the head, a hidden first sheet.
        var real = Path.Combine(at, "Guests.xlsx");
        using (var z = ZipFile.Open(real, ZipArchiveMode.Create))
        {
            void Put(string n, string x) { using var w = new StreamWriter(z.CreateEntry(n).Open()); w.Write(x); }
            const string S = "xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"", D = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            Put("xl/workbook.xml", $"<workbook {S} xmlns:r=\"{D}\"><sheets><sheet name=\"old\" sheetId=\"1\" state=\"hidden\" r:id=\"rId1\"/><sheet name=\"Guests\" sheetId=\"2\" r:id=\"rId7\"/></sheets></workbook>");
            Put("xl/_rels/workbook.xml.rels", $"<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"x\" Target=\"worksheets/sheet1.xml\"/><Relationship Id=\"rId7\" Type=\"x\" Target=\"/xl/worksheets/sheet9.xml\"/></Relationships>");
            Put("xl/sharedStrings.xml", $"<sst {S}><si><t>Guest list</t></si><si><t>Name</t></si><si><t>City</t></si><si><r><t>Anna </t></r><r><t>Berg</t></r></si><si><t>Table</t></si><si><t xml:space=\"preserve\"> Bonn </t></si></sst>");
            Put("xl/styles.xml", $"<styleSheet {S}><numFmts count=\"2\"><numFmt numFmtId=\"170\" formatCode=\"dd.mm.yy;@\"/><numFmt numFmtId=\"171\" formatCode=\"[Red]0.00&quot; day&quot;\"/></numFmts><cellXfs count=\"4\"><xf numFmtId=\"0\"/><xf numFmtId=\"170\"/><xf numFmtId=\"14\"/><xf numFmtId=\"171\"/></cellXfs></styleSheet>");
            Put("xl/worksheets/sheet9.xml", $"<worksheet {S}><sheetData><row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c></row><row r=\"3\"><c r=\"A3\" t=\"s\"><v>1</v></c><c r=\"B3\" t=\"s\"><v>2</v></c><c r=\"D3\" t=\"s\"><v>4</v></c></row><row r=\"4\"><c r=\"A4\" t=\"s\"><v>3</v></c><c r=\"B4\" t=\"s\"><v>5</v></c><c r=\"C4\" s=\"1\"><v>46086</v></c><c r=\"D4\" s=\"3\"><v>0.30000000000000004</v></c></row></sheetData></worksheet>");
        }
        t = Sheets.Read(real);
        check("one from Excel itself: the visible sheet, the head below a title, a gap in it", string.Join("|", t.Columns) == "Name|City|Column C|Table" && string.Join("|", t.Rows.Single()) == "Anna Berg|Bonn|2026-03-05|0.3", string.Join("|", t.Columns) + " / " + string.Join("|", t.Rows[0]));
        t = Sheets.Read(F("Bills.csv", "Company;Total\r\n\"Berg; Sons \"\"North\"\"\";12,50\r\n\"two\nlines\";3\r\n\r\n"));
        check("a CSV with semicolons, quotes and line breaks", t.Rows.Count == 2 && t.Rows[0][0] == "Berg; Sons \"North\"" && t.Rows[0][1] == "12,50" && t.Rows[1][0] == "two\nlines", string.Join("/", t.Rows.Select(r => string.Join("|", r))));
        File.WriteAllBytes(Path.Combine(at, "old.csv"), [.. "Name,City\nJ"u8, 0xFC, .. "rgen,K"u8, 0xF6, .. "ln"u8]);
        check("a CSV in the old letters of Windows", Sheets.Read(Path.Combine(at, "old.csv")).Rows[0] is ["Jürgen", "Köln"], string.Join("|", Sheets.Read(Path.Combine(at, "old.csv")).Rows[0]));
        string Wrong(string p) { try { Sheets.Read(p); return ""; } catch (InvalidDataException e) { return e.Message; } }
        check("what is no table says so", Wrong(F("no.csv", "just one line")) == "There are no rows in that table" && Wrong(F("no.xlsx", "PK nonsense")).Length > 0, Wrong(Path.Combine(at, "no.xlsx")));
        Directory.CreateDirectory(Path.Combine(at, "sub")); File.Copy(own, Path.Combine(at, "sub", "Members old.xlsx")); F("~$Guests.xlsx", "x");
        string Found(string n) => string.Join(",", Lesson.Tables(n, [at]).Select(Path.GetFileName));
        check("a table is found by its name", Found("guests") == "Guests.xlsx" && Found("Members 2026.xlsx") == "Members 2026.xlsx" && Found("bills") == "Bills.csv" && Found("nothing") == "", $"{Found("guests")} {Found("Members 2026.xlsx")} {Found("bills")}");
        check("two that could be meant are both named", Found("members").Split(',').Length == 2, Found("members"));
    }

    static void Rows(Action<string, bool, object?> check)
    {
        var was = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-GB");
        try
        {
            var t = new Table(["Name", "City", "Born", "Total", "Old city"], [["Ben Ode", "Kiel", "1985-11-30", "12", "Kiel"], ["Anna Berg", "Bonn", "1990-03-05", "7260.4", "Bonn"], ["Zoë Lang", "", "2001-01-09", "1234567.891", "Ulm"]]);
            List<string> did = [Lesson.Open("Members"), Lesson.Click(new("New")), Lesson.Fill(new("Full name"), "anna berg"), Lesson.Fill(new("City *"), "Bonn"), Lesson.Fill(new("Birthday"), "05/03/1990"), Lesson.Fill(new("Amount"), "7,260.40"),
                Lesson.Fill(new("Letter"), "Dear Anna Berg,\nwelcome to Bonn"), Lesson.Fill(new("Kind"), "standard"), Lesson.Click(new("Edit", "Anna Berg")), Lesson.Click(new("Save"))];
            var f = Lesson.Match(did, t);
            check("it finds the row that was shown", f?.Row == 1, f?.Row);
            if (f is null) return;
            var shown = f.Shown;
            check("each value has its column, and the rest stays", shown[2] == "fill “Full name” with “‹Name›”" && shown[3] == "fill “City *” with “‹City›”" && shown[4] == "fill “Birthday” with “‹Born›”" && shown[5] == "fill “Amount” with “‹Total›”" && shown[7] == did[7] && shown[1] == did[1] && shown[9] == did[9], string.Join(" / ", shown));
            check("a value inside a text, and what stands next to a button", shown[6] == "fill “Letter” with “Dear ‹Name›,⏎welcome to ‹City›”" && shown[8] == "click “Edit” next to “‹Name›”", $"{shown[6]} / {shown[8]}");
            var other = f.For(t.Rows[0]);
            check("another row, written the same way", other[2] == "fill “Full name” with “Ben Ode”" && other[4] == "fill “Birthday” with “30/11/1985”" && other[5] == "fill “Amount” with “12.00”" && other[6] == "fill “Letter” with “Dear Ben Ode,⏎welcome to Kiel”", string.Join(" / ", other));
            other = f.For(t.Rows[2]);
            check("large numbers, and an empty cell empties the field", other[5] == "fill “Amount” with “1,234,567.89”" && other[3] == "fill “City *” with “”", $"{other[5]} {other[3]}");
            check("every line of another row is one that can be read", f.For(t.Rows[0]).Skip(1).All(l => Lesson.Read(l, _ => null) is not null), null);
            check("a row without the name of what is clicked is left out", f.Lacks(["", "Kiel", "", "", ""]) && !f.Lacks(t.Rows[2]), null);
            List<string> many = [.. Enumerable.Range(1, 10).Select(i => $"fill “Field {i}” with “x”"), "click “Send”", "click “Close”"];
            check("a long lesson: what sends is always named in the question", Lesson.Told(many) is var told && told.Contains("“Field 8” with “x”, click “Send”, and 3 more.") && told.EndsWith("also before: click “Send”."), Lesson.Told(many));
            check("a harmless one: nothing more than its steps", Lesson.Told(["fill “Name” with ‹Who›", "click “Save”"]) == "fill “Name” with ‹Who›, click “Save”.", Lesson.Told(["fill “Name” with ‹Who›", "click “Save”"]));
            check("nothing of it in the table: it says so instead of guessing", Lesson.Match([Lesson.Fill(new("Name"), "Carla"), Lesson.Click(new("Save"))], t) is null, null);
            check("a table cannot smuggle in a line of its own", f.For(["x” do evil “", "a\nclick “Delete”", "", "", ""]) is var bad && bad.Count == did.Count && Lesson.Read(bad[2], _ => null) is { What: Do.Fill, Value: "x\" do evil \"" } && Lesson.Read(bad[3], _ => null) is { What: Do.Fill, Value: "a\nclick \"Delete\"" }, null);
            void Like(string like, string cell, string is_) => check($"{cell} like {like}", Lesson.Shape(like, cell) == is_, Lesson.Shape(like, cell));
            Like("7.260,40", "1234.5", "1.234,50"); Like("7260.40", "12", "12.00"); Like("7 260,40", "9999.99", "9 999,99"); Like("12", "7260.4", "7260.4"); Like("5 March 1990", "2001-01-09", "9 January 2001"); Like("05.03.1990", "2001-01-09", "09.01.2001"); Like("Anna", "Ben", "Ben");
        }
        finally { CultureInfo.CurrentCulture = was; }
    }
}
