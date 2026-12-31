using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace Raptra.Core;

/// "Watch me": the user does something once, and Raptra can do it again, also for every row of a table. What was done is kept as
/// lines that a person can read: click “Save”, fill “Name” with “Anna”. Nothing is learned from the keys: what a field holds is
/// read when the user leaves it, and a password field never is.
public sealed class Lesson
{
    public const int Most = 20, Longest = 300;
    public List<string> Lines { get; } = [];
    /// What it saw and cannot do again, for the user to know.
    public List<string> Left { get; } = [];
    public DateTime Since { get; } = DateTime.Now;

    // The lines

    /// A control, by its name, or by what stands next to it when it has none or there are several.
    public sealed record Spot(string Name, string Near = "", bool Field = false)
    {
        public override string ToString() => (Name.Length > 0 ? $"“{Clean(Name)}”" : Field ? "the field" : "the button") + (Near.Length > 0 ? $" next to “{Clean(Near)}”" : "");
    }
    /// One line stays one line, and only the ends of a value are “ and ”.
    public static string Clean(string s) => s.Replace("\r\n", "\n").Replace('\r', '\n').Replace('\n', '⏎').Replace('“', '"').Replace('”', '"');
    static string Back(string s) => s.Replace('⏎', '\n');

    public static string Click(Spot s, string how = "") => $"{how switch { "double" => "double-click", "right" => "right-click", _ => "click" }} {s}";
    public static string Fill(Spot s, string value) => $"fill {s} with “{Clean(value)}”";
    public static string Add(Spot s, string value) => $"add “{Clean(value)}” to {s}";
    public static string Keys(string chord) => $"press {chord}";
    public static string Open(string app) => $"open “{Clean(app)}”";

    const string Q = "“(?<{0}>[^”]*)”";
    static readonly string At = $"(?:{Q.Replace("{0}", "n")}|the (?:field|button))(?: next to {Q.Replace("{0}", "near")})?";
    static readonly Regex Clicks = Rx($"(?<h>click|double-click|right-click) {At}"), Fills = Rx($"fill {At} with {Q.Replace("{0}", "v")}"), Adds = Rx($"add {Q.Replace("{0}", "v")} to {At}"), Opens = Rx($"open {Q.Replace("{0}", "n")}"), Chord = Rx("press (?<k>[a-z0-9]+(?:\\+[a-z0-9]+)+|f\\d\\d?|enter|escape)");
    static Regex Rx(string s) => new($"^(?:{s})$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// Such a line as a command. Null: it is not one.
    public static Quick? Read(string line, Func<string, string?> known)
    {
        line = line.Trim();
        if (Clicks.Match(line) is { Success: true } c && (c.Groups["n"].Length > 0 || c.Groups["near"].Length > 0))
            return new(Do.Click, c.Groups["n"].Value) { Value = c.Groups["h"].Value.ToLowerInvariant() switch { "double-click" => "double", "right-click" => "right", _ => "" }, Near = c.Groups["near"].Value, Shown = true };
        if (Fills.Match(line) is { Success: true } f) return new(Do.Fill, f.Groups["n"].Value) { Value = Back(f.Groups["v"].Value), Near = f.Groups["near"].Value, Shown = true };
        if (Adds.Match(line) is { Success: true } a) return new(Do.Fill, a.Groups["n"].Value, 1) { Value = Back(a.Groups["v"].Value), Near = a.Groups["near"].Value, Shown = true };
        if (Chord.Match(line) is { Success: true } k && k.Groups["k"].Value.ToLowerInvariant() is var keys && keys.Split('+').All(x => Core.Keys.TryVk(x, out _))) return new(Do.Keys, keys) { Shown = true };
        if (Opens.Match(line) is { Success: true } o && known(o.Groups["n"].Value) is { } app) return new(Do.Open, app) { Shown = true };
        return null;
    }

    /// The steps for the question before they are done many times. What sends or deletes is always among them, however long it is.
    public static string Told(IReadOnlyList<string> steps)
    {
        var named = steps.Where((l, i) => i < 8 || Risk.Word(l)).ToList();
        var risky = named.Where(l => Risk.Word(l)).Distinct().ToList();
        return $"{string.Join(", ", named)}{(steps.Count > named.Count ? $", and {steps.Count - named.Count} more" : "")}.{(risky.Count > 0 ? $" Raptra asks only this once, also before: {string.Join(", ", risky)}." : "")}";
    }

    // What the user says

    const RegexOptions R = RegexOptions.CultureInvariant;
    static readonly Regex Begins = new(@"^(?:watch (?:me|what i do|how i do (?:it|this|that)|and learn)(?: now| closely| once| and learn(?: it)?)?|learn (?:this|(?:it |this )?from me|how i do (?:it|this))|let me show you(?: once| something| how(?: (?:it'?s|it is) done| i do (?:it|this)| to do (?:it|this))?)?|(?:i'?ll|i will|i want to|i'?m going to) show you(?: once| something| how(?: (?:it'?s|it is) done| i do (?:it|this)| to do (?:it|this))?)?|show (?:it|you) once)$", R),
        Ends = new(@"^(?:(?:i'?m |i am |all )?(?:done|finished|ready)|that(?:'?s| is| was) (?:it|all|how (?:it'?s done|it is done|i do it|you do it))|stop watching|got it|the end|end)$", R),
        Drops = new(@"^(?:forget (?:it|that|this)|never ?mind|cancel(?: (?:it|that|this))?)$", R),
        Again = new(@"^(?:(?:do|repeat|run) (?:it|that|this|the same(?: thing)?)(?: again| once more)?|again|once more|(?:and )?again please|repeat)$", R),
        Rows = new(@"^(?:and |now )*(?:(?:do|repeat|run) )?(?:it|that|this|the same(?: thing)?|[“""']?(?<w>[^“”""]+?)[”""']?)?(?: again)?,? ?for (?:every|each|all(?: of)?(?: the)?)(?: other| remaining| single)? (?:rows?|lines?|persons?|people|customers?|clients?|entry|entries|names?|records?)(?: (?:in|of|from|on) (?:(?:the|my|this|that) )?(?:(?:excel|csv) )?(?:(?:file|table|list|sheet|spreadsheet)\b ?)?(?<f>.*?)(?: (?:file|table|list|sheet|spreadsheet))?)?$", R),
        RowsFirst = new(@"^for (?:every|each|all(?: the)?)(?: other| remaining)? (?:rows?|lines?|persons?|people|entry|entries|names?) (?:in|of|from|on) (?:(?:the|my|this|that) )?(?:(?:file|table|list|sheet)\b ?)?(?<f>.*?),? (?:do|repeat) (?:it|that|this|the same(?: thing)?)$", R),
        Names = new(@"^(?:call|name|save|keep) (?:it|that|this)(?: as)? [“""']?(?<n>[^“”""]{1,40}?)[”""']?$", R);

    /// `learning`: Raptra is watching. `has`: there is something it learned.
    public static Quick? Wish(string s, string said, bool learning, bool has, Func<string, bool> flow)
    {
        if (Begins.IsMatch(s)) return new(Do.Learn);
        if (learning && Ends.IsMatch(s)) return new(Do.Learned);
        if (learning && Drops.IsMatch(s)) return new(Do.Unlearn);
        if (has && !learning && Again.IsMatch(s)) return new(Do.Again);
        if (has && !learning && Names.Match(s) is { Success: true } n) return new(Do.Keep, As(said, n.Groups["n"].Value));
        if (!learning && (RowsFirst.Match(s) is { Success: true } m || (m = Rows.Match(s)).Success))
        {
            var w = m.Groups["w"].Value.Trim();
            if (w.Length == 0 ? has : flow(w)) return new(Do.Again, m.Groups["f"].Value.Trim() is var f && f.Length == 0 ? "this" : As(said, f), 1) { Value = w };
        }
        return null;
    }
    /// The words as they were written, not as they were compared.
    static string As(string said, string low) => said.IndexOf(low, StringComparison.OrdinalIgnoreCase) is var i and >= 0 ? said.Substring(i, low.Length) : low;

    // For every row of a table

    /// A place in a line that another row fills differently. `Like`: how the user wrote the one of the row that was shown.
    public sealed record Blank(int Column, string Like);
    /// The lines with blanks, and the row the user did.
    public sealed record Fit(List<string> Lines, List<Blank> Blanks, int Row, IReadOnlyList<string> Columns)
    {
        /// For people: fill “Name” with ‹Name›.
        public List<string> Shown => [.. Lines.Select(l => Put(l, b => $"‹{Columns[b.Column]}›"))];
        public List<string> For(IReadOnlyList<string> row) => [.. Lines.Select(l => Put(l, b => Clean(Shape(b.Like, row.ElementAtOrDefault(b.Column) ?? ""))))];
        /// Something that has to be there for a click is missing in this row.
        public bool Lacks(IReadOnlyList<string> row) => Lines.Where(l => !l.StartsWith("fill ") && !l.StartsWith("add ")).Any(l => l.Any(c => Is(c) && (row.ElementAtOrDefault(Blanks[c - First].Column) ?? "").Trim().Length == 0));
        string Put(string line, Func<Blank, string> with) => string.Concat(line.Select(c => Is(c) ? with(Blanks[c - First]) : c.ToString()));
        bool Is(char c) => c >= First && c - First < Blanks.Count;
    }
    const char First = '\uE000';

    /// Which row did the user do, and which of the values come from which column? Null: none of them is in the table.
    public static Fit? Match(IReadOnlyList<string> lines, Table t)
    {
        (int Score, int Row)? best = null;
        var values = lines.SelectMany(Values).ToList();
        for (var r = 0; r < t.Rows.Count; r++)
        {
            var row = t.Rows[r];
            var score = values.Sum(v => row.Any(c => Same(v.Text, c)) ? 100 + Math.Min(v.Text.Length, 40) : Parts(v.Text, row).Count > 0 ? 40 : 0);
            if (score > (best?.Score ?? 0)) best = (score, r);
        }
        if (best is not { } b) return null;
        List<Blank> blanks = [];
        var with = lines.Select(l => Blanked(l, t, t.Rows[b.Row], blanks)).ToList();
        return blanks.Count == 0 ? null : new(with, blanks, b.Row, t.Columns);
    }
    /// What the user chose or wrote: the values of the fields, and the names that were clicked.
    static List<(int At, string Text, string Name)> Values(string line)
    {
        var o = new List<(int, string, string)>();
        foreach (var rx in (Regex[])[Clicks, Fills, Adds])
        {
            if (rx.Match(line) is not { Success: true } m) continue;
            foreach (var g in ReferenceEquals(rx, Clicks) ? (string[])["n", "near"] : ["v", "near"])
                if (m.Groups[g] is { Success: true, Length: > 0 } v) o.Add((v.Index, Back(v.Value), g == "v" ? m.Groups["n"].Value : ""));
            break;
        }
        return o;
    }
    static string Blanked(string line, Table t, IReadOnlyList<string> row, List<Blank> blanks)
    {
        foreach (var (at, text, name) in Values(line).OrderByDescending(v => v.At))
        {
            var with = text;
            var all = Enumerable.Range(0, row.Count).Where(c => Same(text, row[c])).ToList();
            // Two columns can hold the same in this row. Then the one that is called like the field.
            if (all.Count > 0) with = Mark(all.Exists(c => Alike(name, t.Columns[c])) ? all.First(c => Alike(name, t.Columns[c])) : all[0], text);
            else foreach (var (c1, part) in Parts(text, row)) with = Regex.Replace(with, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(part)}(?![\p{{L}}\p{{N}}])", _ => Mark(c1, part), RegexOptions.IgnoreCase);
            if (with != text) line = line[..at] + Clean(with) + line[(at + text.Length)..];
        }
        return line;
        string Mark(int column, string like)
        {
            var i = blanks.FindIndex(b => b.Column == column && b.Like == like);
            if (i < 0) { i = blanks.Count; blanks.Add(new(column, like)); }
            return ((char)(First + i)).ToString();
        }
    }
    static bool Alike(string field, string column) => Quick.Plain(field) is var a && Quick.Plain(column) is var b && a.Length > 0 && b.Length > 0 && (a == b || $" {a} ".Contains($" {b} ") || $" {b} ".Contains($" {a} "));
    /// “Dear Anna Berg,” holds the cell “Anna Berg”. The longest first, so that “Anna Berg” is not taken for “Anna”.
    static List<(int Column, string Part)> Parts(string text, IReadOnlyList<string> row) =>
        [.. Enumerable.Range(0, row.Count).Select(c => (c, row[c].Trim())).Where(x => x.Item2.Length > 2 && x.Item2.Length < text.Length && Regex.IsMatch(text, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(x.Item2)}(?![\p{{L}}\p{{N}}])", RegexOptions.IgnoreCase)).OrderByDescending(x => x.Item2.Length)];

    /// The same thing, though it can be written in another way: 7,260.40 and 7260.4, 05.03.2026 and 2026-03-05.
    static bool Same(string shown, string cell)
    {
        (shown, cell) = (shown.Trim(), cell.Trim());
        if (cell.Length == 0 || shown.Length == 0) return false;
        if (string.Equals(shown, cell, StringComparison.OrdinalIgnoreCase)) return true;
        if (Sheets.Day(cell) is { } day) return Written(shown, day) is not null;
        return Sheets.Number(cell) is { } n && Amount(shown) is { } a && a.Value == n;
    }
    static readonly string[] Days = ["dd.MM.yyyy", "d.M.yyyy", "dd/MM/yyyy", "d/M/yyyy", "MM/dd/yyyy", "M/d/yyyy", "dd-MM-yyyy", "yyyy/MM/dd", "d MMMM yyyy", "MMMM d, yyyy", "d MMM yyyy", "MMM d, yyyy", "dd.MM.yy", "dd/MM/yy", "MM/dd/yy"];
    static string? Written(string shown, DateTime day)
    {
        // 05/05/2026 could be either way round: as this PC writes it.
        var month = CultureInfo.CurrentCulture.DateTimeFormat.ShortDatePattern is var p && p.IndexOf('M') < p.IndexOf('d');
        return (month ? Days.OrderByDescending(d => d.StartsWith('M')) : Days.AsEnumerable()).Append("yyyy-MM-dd").FirstOrDefault(d => day.ToString(d, CultureInfo.InvariantCulture).Equals(shown, StringComparison.OrdinalIgnoreCase));
    }
    static (decimal Value, char Point, char Group, int Places)? Amount(string s)
    {
        if (!Regex.IsMatch(s, @"^-?\d[\d.,' ]*$")) return null;
        var last = s.LastIndexOfAny(['.', ',']);
        // A mark with three digits behind it, or one that comes twice, parts the thousands.
        var point = last > 0 && s.Length - last - 1 != 3 && s.Count(c => c == s[last]) == 1 ? s[last] : '\0';
        var group = s.FirstOrDefault(c => !char.IsAsciiDigit(c) && c != '-' && c != point);
        var plain = string.Concat(s.Select(c => char.IsAsciiDigit(c) || c == '-' ? c.ToString() : c == point ? "." : ""));
        return decimal.TryParse(plain, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) ? (v, point, group, point == '\0' ? 0 : s.Length - last - 1) : null;
    }
    /// Another row's cell, written the way the user wrote the first.
    public static string Shape(string like, string cell)
    {
        cell = cell.Trim();
        if (Sheets.Day(cell) is { } day && Regex.IsMatch(like, @"\d"))
        {
            foreach (var d in Days) if (DateTime.TryParseExact(like.Trim(), d, CultureInfo.InvariantCulture, DateTimeStyles.None, out var was) && Written(like.Trim(), was) is { } how) return day.ToString(how, CultureInfo.InvariantCulture);
            return cell;
        }
        if (Sheets.Number(cell) is not { } n || Amount(like.Trim()) is not { } a || (a.Point == '\0' && a.Group == '\0')) return cell;
        var s = n.ToString(a.Places > 0 ? "#,##0." + new string('0', a.Places) : "#,##0.######", CultureInfo.InvariantCulture);
        return string.Concat(s.Select(c => c == ',' ? a.Group == '\0' ? "" : a.Group.ToString() : c == '.' ? (a.Point == '\0' ? '.' : a.Point).ToString() : c.ToString()));
    }

    /// Tables of that name in the user's folders, the newest first.
    public static List<string> Tables(string name, IEnumerable<string> roots)
    {
        var want = Bare(Path.GetFileName(name));
        if (Path.IsPathFullyQualified(name)) return File.Exists(name) && Sheets.Reads(name) ? [name] : [];
        var options = new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = true, MaxRecursionDepth = 3, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
        var all = roots.Where(Directory.Exists).SelectMany(r => { try { return Directory.EnumerateFiles(r, "*", options).Where(Sheets.Reads).Take(4000).ToList(); } catch (IOException) { return []; } }).Distinct().Select(f => (File: f, Name: Bare(Path.GetFileName(f)))).ToList();
        var fit = all.Where(f => f.Name == want).ToList();
        if (fit.Count == 0) fit = [.. all.Where(f => want.Length > 2 && $" {f.Name} ".Contains($" {want} "))];
        return [.. fit.Select(f => f.File).OrderByDescending(File.GetLastWriteTimeUtc)];
    }
    static string Bare(string file) => Quick.Plain(Regex.Replace(file, @"\.(?:xlsx|xlsm|csv|tsv)$", "", RegexOptions.IgnoreCase));
}

/// What stands in a table: the names of its columns, and its rows.
public sealed record Table(IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<string>> Rows);
