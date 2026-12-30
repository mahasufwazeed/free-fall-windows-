using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Raptra.Core;

/// One file of a pack, and what its helper found in it.
public sealed class PackRow(string path)
{
    public string Path => path;
    public string Name => System.IO.Path.GetFileName(path);
    /// wait, out, done, other (it is no file of that kind), failed
    public string State = "wait";
    public Dictionary<string, string> Cells = [];
    public string Note = "";
    public int Tries;
}

/// The model is too busy for so many at once.
public sealed class PackBusyException(string why) : Exception(why);

/// Many files, one helper for each, several at the same time. First one look at the order: what has to be found in every file?
/// Then the helpers. What one did not find it looks for once more. What can be calculated is calculated here and not by a model.
/// At last the model answers the order from the table. The app does the asking, so all of this can be tried without a model.
public sealed class Pack(PackOrder order, string folder, List<string> files, int helpers)
{
    public PackOrder Order => order;
    public string Folder => folder;
    public List<PackRow> Rows { get; } = [.. files.Select(f => new PackRow(f))];
    public List<string> Columns { get; private set; } = [];
    public string Title { get; private set; } = "";
    /// plan, read, sum, done
    public string Stage { get; private set; } = "plan";
    public string Answer { get; private set; } = "";
    public string? Table { get; set; }
    /// Documents of a kind that nobody can read here.
    public int Closed { get; init; }
    public string? Asked { get; init; }
    public int Helpers { get; private set; } = Math.Max(1, helpers);
    /// The most that were allowed at the same time so far. A model that keeps up gets more of them, a busy one fewer.
    public int Highest { get; private set; } = Math.Max(1, helpers);
    const int MostHelpers = 32;
    /// The phone it was ordered on.
    public string? From { get; init; }
    public DateTime Since { get; } = DateTime.Now;
    public int Questions => Volatile.Read(ref _questions);
    int _questions; // the helpers ask side by side
    public int Read => Rows.Count(r => r.State is "done" or "other" or "failed");
    public int Out => Rows.Count(r => r.State == "out");
    public event Action? Changed;
    /// Where it stands, in one line.
    public string Line => Stage switch
    {
        "plan" => "Reading the order", "sum" => $"All {Rows.Count} are read. Putting it together",
        "read" => $"{Read} of {Rows.Count} read, {Out} {(Out == 1 ? "helper is" : "helpers are")} at it", _ => $"{Rows.Count(r => r.State == "done")} of {Rows.Count} files are in the table",
    };
    /// The first sentences of the answer, for a card that is shown for seconds.
    public string Short { get { var a = Answer.Replace('\n', ' '); if (a.Length <= 220) return a; var cut = a.LastIndexOf(". ", 220, StringComparison.Ordinal); return cut > 60 ? a[..(cut + 1)] : a[..220] + "…"; } }
    /// It ended before it was finished. What is in the table stays.
    public void End(string why)
    {
        foreach (var r in Rows.Where(r => r.State == "out")) r.State = "wait";
        var good = Rows.Count(r => r.State == "done");
        Answer = $"{why}.{(good > 0 ? $" {good} of {Rows.Count} files were read before, and they are in the table." : "")}";
        Stage = "done";
        Changed?.Invoke();
    }

    /// Asks the model one thing: "plan", "read" or "sum". Throws PackBusyException when it should be asked again later, and
    /// InvalidOperationException with a sentence for the user when it is of no use.
    public delegate Task<JsonObject> Asks(string what, JsonObject about, CancellationToken stop);
    /// The pages of a PDF as pictures: from which one on, how many at the most. And how many it has.
    public delegate Task<(List<string> Pages, int Count)> Draws(string file, int most);

    /// So many pages at the first look and at the second.
    const int Pages = 4, MorePages = 10, MostTries = 4;
    public static Func<int, CancellationToken, Task> Wait = (ms, stop) => Task.Delay(ms, stop);

    public async Task Go(Asks ask, Draws draw, CancellationToken stop)
    {
        var plan = await Patiently(() => Ask("plan", new() { ["order"] = order.What, ["count"] = Rows.Count, ["names"] = new JsonArray([.. Rows.Take(40).Select(r => (JsonNode)r.Name)]) }), stop);
        Columns = [.. (plan["columns"] as JsonArray ?? []).Select(c => c?.ToString().Trim() ?? "").Where(c => c.Length is > 0 and <= 60).Distinct(StringComparer.OrdinalIgnoreCase).Take(8)];
        if (Columns.Count == 0) throw new InvalidOperationException("The model did not say what to look for in the files. Try it with other words");
        Title = plan["title"]?.ToString().Trim() is { Length: > 0 and <= 80 } t ? t : System.IO.Path.GetFileName(folder);
        var look = plan["look"]?.ToString() ?? "";
        var belongs = plan["belongs"]?.ToString() ?? "";
        (Stage, var calm) = ("read", 0);
        Changed?.Invoke();

        var waiting = new Queue<PackRow>(Rows);
        var running = new List<(Task<string?> Task, PackRow Row)>();
        string? same = null;
        int alike = 0, good = 0;
        while (waiting.Count > 0 || running.Count > 0)
        {
            stop.ThrowIfCancellationRequested();
            while (running.Count < Helpers && waiting.TryDequeue(out var r)) { r.State = "out"; running.Add((One(r), r)); }
            Changed?.Invoke();
            await Task.WhenAny(running.Select(x => x.Task));
            var (over, row) = running.Find(x => x.Task.IsCompleted);
            running.RemoveAll(x => ReferenceEquals(x.Row, row));
            string? wrong;
            try { wrong = await over; }
            catch (PackBusyException e)
            {
                // Fewer at once, and this one again after a pause.
                Helpers = Math.Max(1, Helpers / 2);
                if (++row.Tries < MostTries) { row.State = "wait"; waiting.Enqueue(row); await Wait(Math.Min(20_000, 4000 << calm++), stop); continue; }
                wrong = e.Message;
            }
            if (wrong is null)
            {
                (same, alike, calm) = (null, 0, 0);
                if (helpers > 1 && ++good % 6 == 0 && Helpers < MostHelpers) Highest = Math.Max(Highest, ++Helpers);
                continue;
            }
            (row.State, row.Note) = ("failed", wrong);
            // The same trouble with one file after the other is not about the files.
            alike = wrong == same ? alike + 1 : 1;
            same = wrong;
            if (alike >= 5 && !Rows.Exists(r => r.State is "done" or "other")) throw new InvalidOperationException(wrong);
        }
        (Stage, var table) = ("sum", Rows.Where(r => r.State == "done").ToList());
        Changed?.Invoke();
        if (table.Count == 0) { Answer = Rows.All(r => r.State == "failed") ? $"None of the files could be read. {Rows[0].Note}" : "None of the files is what you are looking for."; Stage = "done"; return; }
        var said = await Patiently(() => Ask("sum", new() { ["order"] = order.What, ["table"] = AsText(60_000), ["facts"] = string.Join("\n", Facts()) }), stop);
        Answer = said["text"]?.ToString().Trim() is { Length: > 0 } a ? a : "The table is ready.";
        Stage = "done";
        Changed?.Invoke();

        // Also when an answer comes in just as it is stopped: after that no question leaves this PC.
        Task<JsonObject> Ask(string what, JsonObject about)
        {
            if (stop.IsCancellationRequested) { Drop(about); stop.ThrowIfCancellationRequested(); }
            Interlocked.Increment(ref _questions);
            return ask(what, about, stop);
        }

        async Task<string?> One(PackRow r)
        {
            try
            {
                var again = "";
                for (var look2 = 0; ; look2++)
                {
                    var about = new JsonObject { ["order"] = order.What, ["columns"] = new JsonArray([.. Columns.Select(c => (JsonNode)c)]), ["look"] = look, ["belongs"] = belongs, ["path"] = r.Path, ["name"] = r.Name, ["again"] = again };
                    var pages = 0;
                    if (r.Path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                    {
                        var (drawn, count) = await draw(r.Path, look2 == 0 ? Pages : MorePages);
                        if (drawn.Count == 0) return "It could not be opened. It may be damaged or have a password";
                        (about["pages"], about["count"], pages) = (new JsonArray([.. drawn.Select(p => (JsonNode)p)]), count, count);
                    }
                    var got = await Ask("read", about);
                    if (got["belongs"] is JsonValue b && b.TryGetValue(out bool yes) && !yes && look2 == 0) { (r.State, r.Note) = ("other", Tidy(got["note"]?.ToString())); return null; }
                    foreach (var c in Columns) if (Cell(got["row"] as JsonObject, c) is { Length: > 0 } v) r.Cells.TryAdd(c, v);
                    if (Tidy(got["note"]?.ToString()) is { Length: > 0 } n) r.Note = n;
                    var missing = Columns.Where(c => !r.Cells.ContainsKey(c)).ToList();
                    // A second look for what is missing: closer, and at more pages. Not when nearly nothing is there at all.
                    if (look2 > 0 || missing.Count == 0 || missing.Count == Columns.Count && pages <= Pages) break;
                    again = string.Join(", ", missing);
                }
                if (r.Cells.Count == 0) { (r.State, r.Note) = ("other", r.Note.Length > 0 ? r.Note : "Nothing of that is in it"); return null; }
                r.State = "done";
                return null;
            }
            catch (InvalidOperationException e) { return e.Message; }
        }
    }

    /// The pictures of the pages were made for one question only.
    public static void Drop(JsonObject about)
    {
        foreach (var f in about["pages"] as JsonArray ?? []) try { System.IO.File.Delete(f!.ToString()); } catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { }
    }

    /// The plan and the answer are one question each: they are asked again instead of losing everything.
    static async Task<JsonObject> Patiently(Func<Task<JsonObject>> ask, CancellationToken stop)
    {
        for (var i = 0; ; i++)
            try { return await ask(); }
            catch (PackBusyException e) { if (i == MostTries - 1) throw new InvalidOperationException(e.Message); await Wait(4000 << i, stop); }
    }
    static string Tidy(string? s) => Regex.Replace(s ?? "", @"\s+", " ").Trim() is var t && t.Length > 160 ? t[..160] + "…" : t;
    static string Cell(JsonObject? row, string column)
    {
        var v = row?.FirstOrDefault(p => p.Key.Trim().Equals(column, StringComparison.OrdinalIgnoreCase)).Value?.ToString().Trim() ?? "";
        if (v.Length > 600) v = v[..600] + "…";
        return v.ToLowerInvariant() is "null" or "none" or "n/a" or "not found" or "-" or "unknown" ? "" : Plain(v);
    }
    /// "1,234.50" and "1.234,50" are amounts. Whatever could be read in two ways stays as it is.
    static string Plain(string v)
    {
        if (Regex.IsMatch(v, @"^-?\d{1,3}(?:,\d{3})+\.\d{1,2}$")) return v.Replace(",", "");
        if (Regex.IsMatch(v, @"^-?\d{1,3}(?:\.\d{3})+,\d{1,2}$")) return v.Replace(".", "").Replace(',', '.');
        return Regex.IsMatch(v, @"^-?\d+,\d{2}$") ? v.Replace(',', '.') : v;
    }

    /// What this PC works out by itself: sums, first and last day, and rows that are there twice.
    public List<string> Facts()
    {
        var good = Rows.Where(r => r.State == "done").ToList();
        var o = new List<string> { $"{good.Count} of {Rows.Count} files are in the table" };
        if (Rows.Count(r => r.State == "other") is > 0 and var other) o.Add($"{other} are not of that kind");
        if (Rows.Count(r => r.State == "failed") is > 0 and var failed) o.Add($"{failed} could not be read");
        if (Closed > 0) o.Add($"{Closed} more files in the folder are of an old or closed kind and were not looked at");
        foreach (var c in Columns)
        {
            var values = good.Select(r => r.Cells.GetValueOrDefault(c, "")).Where(v => v.Length > 0).ToList();
            if (values.Count == 0) { o.Add($"{c}: not found in any file"); continue; }
            if (values.Count < good.Count) o.Add($"{c}: missing in {good.Count - values.Count}");
            if (values.Select(Sheets.Number).ToList() is var n && n.All(x => x is not null) && !Regex.IsMatch(c, @"\b(?:number|no|nr|id|year|page|pages|zip|code|account|phone)\b", RegexOptions.IgnoreCase))
            {
                // Euros and rupees are not added up.
                var money = Columns.Find(x => Regex.IsMatch(x, "currency|währung|நாணய|moneda|devise", RegexOptions.IgnoreCase));
                foreach (var g in good.Where(r => r.Cells.ContainsKey(c)).GroupBy(r => money is null ? "" : r.Cells.GetValueOrDefault(money, "")).OrderBy(g => g.Key))
                {
                    var all = g.Select(r => Sheets.Number(r.Cells[c])!.Value).ToList();
                    o.Add(string.Create(CultureInfo.InvariantCulture, $"{c}{(g.Key.Length > 0 ? $" in {g.Key}" : "")}: sum {all.Sum()}, smallest {all.Min()}, largest {all.Max()}, {all.Count} values"));
                }
            }
            else if (values.Select(Sheets.Day).ToList() is var d && d.All(x => x is not null)) o.Add($"{c}: from {d.Min():yyyy-MM-dd} to {d.Max():yyyy-MM-dd}");
        }
        foreach (var g in good.Where(r => r.Cells.Count > 1).GroupBy(r => string.Join('\u001f', Columns.Select(c => r.Cells.GetValueOrDefault(c, "").ToLowerInvariant()))).Where(g => g.Count() > 1).Take(10)) o.Add($"The same in every column: {string.Join(", ", g.Select(r => r.Name))}");
        return o;
    }

    /// The table for the model's last look. A long one is cut, and it is told so.
    public string AsText(int most)
    {
        var b = new StringBuilder(string.Join(" | ", Columns.Prepend("File")));
        var n = 0;
        foreach (var r in Rows.Where(r => r.State == "done"))
        {
            var line = "\n" + string.Join(" | ", Columns.Select(c => r.Cells.GetValueOrDefault(c, "").Replace('\n', ' ')).Prepend(r.Name)) + (r.Note.Length > 0 ? $" | note: {r.Note}" : "");
            if (b.Length + line.Length > most) { b.Append($"\n(and {Rows.Count(x => x.State == "done") - n} more rows that do not fit here)"); break; }
            b.Append(line);
            n++;
        }
        return b.ToString();
    }

    /// Puts the table into `to`, and says where it is.
    public string Save(string to)
    {
        var notes = Rows.Exists(r => r.Note.Length > 0 && r.State != "other");
        // The file comes first: its name opens it, so that anybody can check a row.
        string[] head = ["File", .. Columns, .. notes ? ["Note"] : Array.Empty<string>()];
        var rows = Rows.Where(r => r.State is "done" or "failed").ToList();
        var name = $"{Sheets.FileName(Title)} {DateTime.Now:yyyy-MM-dd}";
        var path = System.IO.Path.Combine(to, name + ".xlsx");
        for (var i = 2; File.Exists(path); i++) path = System.IO.Path.Combine(to, $"{name} ({i}).xlsx");
        Sheets.Write(path, Title, head, [.. rows.Select(r => (IReadOnlyList<string>)[r.Name, .. Columns.Select(c => r.Cells.GetValueOrDefault(c, "")), .. notes ? [r.State == "failed" ? $"Not read: {r.Note}" : r.Note] : Array.Empty<string>()])], [.. rows.Select(r => (string?)r.Path)]);
        return Table = path;
    }
}
