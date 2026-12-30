using System.IO;
using System.IO.Compression;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Raptra.Core;

namespace Raptra.Tests;

/// Many files at once: what is meant, which files, who reads what when, and the table that comes out. Without a model.
static class Packs
{
    public static void Run(Action<string, bool, object?> check)
    {
        Orders(check);
        check("who gets to read the files is known without a Live model", Disclosure.Recipients("OpenRouter", "x", null) is ["OpenRouter"] && Disclosure.Recipients("Local", "x", null, null).Count == 0, null);
        var at = Path.Combine(Path.GetTempPath(), $"raptra-pack-{Guid.NewGuid():N}");
        var was = Environment.GetEnvironmentVariable("RAPTRA_PLACES");
        Environment.SetEnvironmentVariable("RAPTRA_PLACES", at);
        Pack.Wait = (_, _) => Task.CompletedTask;
        try { Files(check, at); Table(check, at); Work(check, at).Wait(); }
        finally { Environment.SetEnvironmentVariable("RAPTRA_PLACES", was); try { Directory.Delete(at, true); } catch (IOException) { } }
    }

    static void Orders(Action<string, bool, object?> check)
    {
        Quick? Q(string s) => Quick.Parse(s, Around.Nothing) is [var q] ? q : null;
        void Means(string said, string where, string kind) => check($"“{said}”", Q(said) is { What: Do.Pack } q && PackOrder.From(q.Text) is var o && o.Where.Equals(where, StringComparison.OrdinalIgnoreCase) && o.Kind == kind && said.StartsWith(o.What[..10], StringComparison.OrdinalIgnoreCase), Q(said)?.Text);
        Means("Go through all invoices in Downloads and make a table with company, date and total", "Downloads", "invoices");
        Means("go through all the PDFs in my Invoices 2026 folder and tell me the total", "Invoices 2026", "pdfs");
        Means("Look at every photo in Pictures/Trip and write down what is on it".Replace("every photo", "all photos"), "Pictures/Trip", "photos");
        Means("make a table of all receipts in Downloads", "Downloads", "receipts");
        Means("Create an Excel list of all the bank statements in the folder Bank", "Bank", "bank statements");
        Means("Which of the contracts in Documents end next year?", "Documents", "contracts");
        Means("for every invoice in Downloads: company, date, total", "Downloads", "invoice");
        Means("summarise all documents in this folder", "", "documents");
        Means("let the pack go through Applications: name, years of experience, languages", "Applications", "");
        Means(@"go through all files in C:\Users\me\Papers and find the ones about tax", @"C:\Users\me\Papers", "files");
        foreach (var s in (string[])["go through my emails in Gmail and delete the ads", "open Downloads", "make a table in Word", "read the message from Anna", "look at the photo in the chat", "go through the list and tick every second box", "summarise this page", "delete all files in Downloads", "find the invoice from May"])
            check($"no pack: “{s}”", Q(s) is not { What: Do.Pack }, Q(s)?.Text);
        check("“do it now” is the yes beforehand", Quick.Parse("go through all invoices in Downloads and add them up, do it now", Around.Nothing) is [{ What: Do.Pack, Now: true } n] && !n.Text.Contains("do it now"), null);
        check("“stop the pack”", Q("stop the pack") is { What: Do.NoPack }, null);
        check("“how is the pack doing”", Q("how is the pack doing?") is { What: Do.Packed }, null);
        var line = Quick.FromLine("system pack through Downloads/Invoices: company, date and total of each invoice");
        check("the model's own line", line is { What: Do.Pack, Now: false } && PackOrder.From(line.Text) is { Where: "Downloads/Invoices", What: "company, date and total of each invoice" }, line?.Text);
        check("its line cannot say yes for the user", Quick.FromLine(Quick.WithoutYes("system pack through Downloads: all of it, do it now")) is { Now: false }, null);
        check("the question names the number and no folder", (line! with { N = 47 }).Said == "Let the pack read 47 files", (line with { N = 47 }).Said);
    }

    static void Files(Action<string, bool, object?> check, string at)
    {
        void Put(string p, string text = "x") { p = Path.Combine(at, p); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllText(p, text); }
        foreach (var n in (string[])["Downloads/b.pdf", "Downloads/a.pdf", "Downloads/c.docx", "Downloads/old.doc", "Downloads/~$c.docx", "Downloads/setup.exe", "Downloads/photo.JPG", "Downloads/Invoices/may.pdf", "Downloads/node_modules/x/readme.md", "Downloads/.secret/key.txt", "Documents/Work/Invoices/june.pdf", "Documents/Contracts 2026/one.pdf"]) Put(n);
        Put("Downloads/empty.pdf", "");
        string[] roots = [Path.Combine(at, "Downloads"), Path.Combine(at, "Documents")];
        string All(string f, string kind) { var r = PackOrder.In(Path.Combine(at, f), kind); return $"{string.Join(",", r.Files.Select(x => Path.GetRelativePath(at, x).Replace('\\', '/')[(f.Length + 1)..]))} closed {r.Unread}"; }
        check("everything that can be read, by name, also in folders below", All("Downloads", "invoices") == "a.pdf,b.pdf,c.docx,photo.JPG,Invoices/may.pdf closed 1", All("Downloads", "invoices"));
        check("only PDFs when PDFs are asked for", All("Downloads", "pdfs") == "a.pdf,b.pdf,Invoices/may.pdf closed 0", All("Downloads", "pdfs"));
        check("only photos", All("Downloads", "photos") == "photo.JPG closed 0", All("Downloads", "photos"));
        string Where(string s) => string.Join(",", PackOrder.Folders(s, roots).Select(f => Path.GetRelativePath(at, f).Replace('\\', '/')));
        check("a folder by its name", Where("downloads") == "Downloads" && Where("contracts 2026") == "Documents/Contracts 2026", Where("contracts 2026"));
        check("the nearest one of that name", Where("Invoices") == "Downloads/Invoices", Where("Invoices"));
        check("the one in another", Where("Documents/Invoices") == "Documents/Work/Invoices" && Where("invoices in documents") == "Documents/Work/Invoices", Where("Documents/Invoices") + " " + Where("invoices in documents"));
        check("part of a name when it is the only one", Where("contracts") == "Documents/Contracts 2026", Where("contracts"));
        check("a whole path", Where(Path.Combine(at, "Documents", "Work")) == "Documents/Work", null);
        check("none of that name is none", Where("holiday") == "" && Where("../Documents") == "" && Where(Path.Combine(at, "nowhere")) == "", null);
        var root = Path.GetPathRoot(at)!;
        check("never a whole disk, and never everything of the user", PackOrder.Folders(root, roots).Count == 0 && PackOrder.Folders(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), roots).Count == 0, null);
        for (var i = 0; i < PackOrder.Most + 5; i++) Put($"Many/{i:0000}.txt");
        var many = PackOrder.In(Path.Combine(at, "Many"), "files");
        check("too many are said to be too many", many.More && many.Files.Count == PackOrder.Most, many.Files.Count);
    }

    static void Table(Action<string, bool, object?> check, string at)
    {
        var p = Path.Combine(at, "Raptra", "t.xlsx");
        Sheets.Write(p, "Invoices: May/June [all]", ["File", "Company", "Date", "Total", "No"], [["a & b.pdf", "=HYPERLINK(\"http://x\")", "2026-05-03", "1234.50", "007"], ["ü.pdf", "Müller <GmbH>\u0001", "3 May", "12", "+49 30 1"]], [Path.Combine(at, "a & b.pdf"), null]);
        using var z = ZipFile.OpenRead(p);
        XDocument X(string n) { using var s = z.GetEntry(n)!.Open(); return XDocument.Load(s); }
        var broken = z.Entries.Where(e => { try { X(e.FullName); return false; } catch (System.Xml.XmlException) { return true; } }).Select(e => e.FullName).ToList();
        check("every part of the Excel file is well formed", broken.Count == 0 && z.Entries.Count == 7, string.Join(",", broken));
        XNamespace m = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var cells = X("xl/worksheets/sheet1.xml").Descendants(m + "c").ToDictionary(c => (string)c.Attribute("r")!, c => ((string?)c.Attribute("t") ?? "n") + " " + c.Value);
        check("text stays text, also when it looks like a formula", cells["B2"] == "inlineStr =HYPERLINK(\"http://x\")" && !X("xl/worksheets/sheet1.xml").Descendants(m + "f").Any(), cells["B2"]);
        check("amounts are numbers, days are days", cells["D2"] == "n 1234.50" && cells["C2"] == "n 46145" && cells["D3"] == "n 12", cells["D2"] + " " + cells["C2"]);
        check("007, a phone number and “3 May” stay as they are", cells["E2"] == "inlineStr 007" && cells["E3"] == "inlineStr +49 30 1" && cells["C3"] == "inlineStr 3 May", cells["E2"]);
        check("signs that would break the file are gone", cells["B3"] == "inlineStr Müller <GmbH>", cells["B3"]);
        check("the name of a file opens it", X("xl/worksheets/_rels/sheet1.xml.rels").ToString().Contains("a%20&amp;%20b.pdf"), X("xl/worksheets/_rels/sheet1.xml.rels").ToString());
        check("a sheet may be called so", ((string)X("xl/workbook.xml").Descendants(m + "sheet").Single().Attribute("name")!) is { Length: <= 31 } n && !n.Any("[]:*?/\\".Contains), null);
        check("numbers with one meaning only", Sheets.Number("1.5") == 1.5m && Sheets.Number("1,5") is null && Sheets.Number("1e5") is null && Sheets.Day("2026-02-30") is null, null);
    }

    static JsonObject Plan(params string[] columns) => new() { ["title"] = "Invoices", ["columns"] = new JsonArray([.. columns.Select(c => (JsonNode)c)]), ["look"] = "the total", ["belongs"] = "invoices" };
    static JsonObject Row(params (string, string)[] cells) { var r = new JsonObject(); foreach (var (k, v) in cells) r[k] = v; return new() { ["belongs"] = true, ["row"] = r, ["note"] = "" }; }

    static async Task Work(Action<string, bool, object?> check, string at)
    {
        List<string> Names(int n, string end = ".txt") => [.. Enumerable.Range(1, n).Select(i => Path.Combine(at, $"f{i:000}{end}"))];
        var order = new PackOrder("Downloads", "invoices", "add up all invoices in Downloads");
        Pack.Draws none = (_, _) => throw new InvalidOperationException("nothing to draw here");
        int now = 0, most = 0, done = 0;
        string? facts = null, table = null;
        var p = new Pack(order, at, Names(120), 8);
        await p.Go(async (what, about, stop) =>
        {
            if (what == "plan") return Plan("Company", "Total", "Currency");
            if (what == "sum") { (facts, table) = (about["facts"]!.ToString(), about["table"]!.ToString()); return new() { ["text"] = "Together 7,260 euros." }; }
            most = Math.Max(most, Interlocked.Increment(ref now));
            await Task.Delay(5, stop);
            Interlocked.Decrement(ref now);
            var i = Interlocked.Increment(ref done);
            return Row(("company", $"Firm {i}"), ("TOTAL", "1.000,50".Replace("1.000", i % 2 == 0 ? "1.000" : "120")), ("Currency", "EUR"));
        }, none, default);
        check("every file has its helper", p.Rows.All(r => r.State == "done" && r.Cells.Count == 3) && p.Questions == 122, $"{p.Rows.Count(r => r.State == "done")} done, {p.Questions} questions");
        check("many work at the same time, and more while the model keeps up", most > 8 && most <= p.Highest && p.Highest <= 32, $"{most} at once, {p.Highest} allowed");
        check("amounts are written in one way", p.Rows.All(r => r.Cells["Total"] is "1000.50" or "120.50"), p.Rows[0].Cells["Total"]);
        check("the sum is worked out here and handed to the model", facts!.Contains("Total in EUR: sum 67260.00") && table!.Split('\n').Length == 121, facts);
        check("and the answer is the model's", p.Answer == "Together 7,260 euros." && p.Stage == "done", p.Answer);
        var saved = p.Save(Path.Combine(at, "Raptra"));
        check("the table has a name to find it by, and a second one another", Path.GetFileName(saved).StartsWith("Invoices 20") && p.Save(Path.Combine(at, "Raptra")) != saved && File.Exists(saved), saved);

        // Too much for the model
        var busy = 0; most = now = 0;
        p = new(order, at, Names(40), 8);
        await p.Go(async (what, _, stop) =>
        {
            if (what != "read") return what == "plan" ? Plan("Total") : new() { ["text"] = "ok" };
            most = Math.Max(most, Interlocked.Increment(ref now));
            await Task.Delay(3, stop);
            var over = now > 3;
            Interlocked.Decrement(ref now);
            if (over && busy < 12) { busy++; throw new PackBusyException("busy"); }
            return Row(("Total", "1"));
        }, none, default);
        check("a busy model gets fewer at once, and no file is lost", busy > 0 && p.Rows.All(r => r.State == "done"), $"{busy} times busy, {p.Rows.Count(r => r.State != "done")} lost");

        // A second look, pages, and files of another kind
        var drawn = new List<int>();
        p = new(order, at, Names(3, ".pdf"), 2);
        await p.Go((what, about, _) => Task.FromResult(what switch
        {
            "plan" => Plan("Company", "Total"), "sum" => new JsonObject { ["text"] = "ok" },
            _ when about["name"]!.ToString() == "f002.pdf" => new() { ["belongs"] = false, ["row"] = new JsonObject(), ["note"] = "A holiday photo" },
            _ => about["again"]!.ToString() == "" ? Row(("Company", "Firm"), ("Total", "n/a")) : about["again"]!.ToString() == "Total" && about["pages"]!.AsArray().Count == 10 ? Row(("Company", "Another"), ("Total", "5")) : Row(),
        }), (f, n) => { lock (drawn) drawn.Add(n); return Task.FromResult((Enumerable.Range(1, n).Select(i => $"{f}-{i}.jpg").ToList(), 12)); }, default);
        check("what is missing is looked for once more, on more pages", p.Rows[0].Cells["Total"] == "5" && drawn.Count(n => n == 10) == 2, string.Join(",", drawn));
        check("what was found the first time stays", p.Rows[0].Cells["Company"] == "Firm", null);
        check("a file of another kind is not in the table", p.Rows[1] is { State: "other", Note: "A holiday photo" } && p.Facts().Contains("1 are not of that kind"), string.Join(" / ", p.Facts()));

        // One broken file, and a model that cannot do it at all
        p = new(order, at, Names(4), 2);
        await p.Go((what, about, _) => what == "read" && about["name"]!.ToString() == "f003.txt" ? throw new InvalidOperationException("It could not be read") : Task.FromResult(what switch { "plan" => Plan("Total"), "sum" => new JsonObject { ["text"] = "ok" }, _ => Row(("Total", "2")) }), none, default);
        check("one broken file does not end it", p.Rows[2] is { State: "failed", Note: "It could not be read" } && p.Rows.Count(r => r.State == "done") == 3, p.Rows[2].Note);
        p = new(order, at, Names(200), 8);
        string? why = null;
        try { await p.Go((what, _, _) => what == "plan" ? Task.FromResult(Plan("Total")) : throw new InvalidOperationException("The key is not valid"), none, default); } catch (InvalidOperationException e) { why = e.Message; }
        check("a key that is not valid ends it at once", why == "The key is not valid" && p.Questions < 30, $"{why} after {p.Questions}");
        p.End(why!);
        check("and says why", p is { Stage: "done", Answer: "The key is not valid." }, p.Answer);

        // Called back
        using var stop = new CancellationTokenSource();
        p = new(order, at, Names(50), 4);
        var over2 = 0;
        try { await p.Go((what, _, _) => { if (what == "read" && ++over2 == 20) stop.Cancel(); return Task.FromResult(what == "plan" ? Plan("Total") : Row(("Total", "1"))); }, none, stop.Token); } catch (OperationCanceledException) { p.End("Stopped by you"); }
        check("called back, what was read is kept", p.Rows.Count(r => r.State == "done") is >= 19 and < 30 && p.Answer.Contains("they are in the table") && p.Out == 0, p.Answer);

        check("called back, nobody asks again", over2 == 20 && p.Questions == 21, (over2, p.Questions));

        // Stopped just as an answer comes in that lacks something, and just as the last one comes in
        foreach (var (rows, last) in new[] { (3, false), (1, true) })
        {
            using var halt = new CancellationTokenSource();
            p = new(order, at, Names(rows), 1);
            var heard = new List<string>();
            try { await p.Go((what, _, _) => { heard.Add(what); if (what == "read") halt.Cancel(); return Task.FromResult(what == "plan" ? Plan("Company", "Total") : last ? Row(("Company", "A"), ("Total", "1")) : Row(("Total", "1"))); }, none, halt.Token); } catch (OperationCanceledException) { p.End("Stopped by you"); }
            check(last ? "stopped at the last file: no answer is asked for" : "stopped: no second look at the same file", heard.SequenceEqual(["plan", "read"]), string.Join(" ", heard));
        }
        // Stopped while the pages of a PDF are drawn: their pictures do not stay behind
        {
            using var halt = new CancellationTokenSource();
            var page = Path.Combine(Path.GetTempPath(), $"raptra-page-{Guid.NewGuid():N}.jpg");
            p = new(order, at, [Path.Combine(at, "a.pdf")], 1);
            var reads = 0;
            try { await p.Go((what, _, _) => { if (what == "read") reads++; return Task.FromResult(Plan("Total")); }, (_, _) => { File.WriteAllText(page, "x"); halt.Cancel(); return Task.FromResult((new List<string> { page }, 1)); }, halt.Token); } catch (OperationCanceledException) { p.End("Stopped by you"); }
            check("stopped while a PDF is opened: it is not sent, and its pictures are gone", reads == 0 && !File.Exists(page), reads);
            File.Delete(page);
        }

        // What it works out by itself
        p = new(order, at, Names(3), 1);
        await p.Go((what, about, _) => Task.FromResult(what switch { "plan" => Plan("Company", "Date", "Total", "Invoice number", "Currency"), "sum" => new JsonObject { ["text"] = "ok" }, _ => about["name"]!.ToString() == "f003.txt" ? Row(("Company", "B"), ("Date", "2026-01-02"), ("Total", "3"), ("Invoice number", "9"), ("Currency", "INR")) : Row(("Company", "A"), ("Date", "2026-03-04"), ("Total", "10.5"), ("Invoice number", "7"), ("Currency", "EUR")) }), none, default);
        var f = p.Facts();
        check("sums for each currency, never across them", f.Contains("Total in EUR: sum 21.0, smallest 10.5, largest 10.5, 2 values") && f.Contains("Total in INR: sum 3, smallest 3, largest 3, 1 values"), string.Join(" / ", f));
        check("numbers of invoices are not added up", !f.Any(x => x.StartsWith("Invoice number")), null);
        check("the first and the last day", f.Contains("Date: from 2026-01-02 to 2026-03-04"), null);
        check("a file that is there twice", f.Contains("The same in every column: f001.txt, f002.txt"), null);
        check("one on this PC works alone", p.Highest == 1, p.Highest);
    }
}
