using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Raptra.Core;

/// Writes a table as an Excel file and reads one, without Excel: numbers are numbers, days are days, everything else is text and stays text,
/// also when it looks like a formula.
public static class Sheets
{
    /// `Links`: the file a row is about. The cell in the first column opens it.
    public static void Write(string path, string title, IReadOnlyList<string> columns, IReadOnlyList<IReadOnlyList<string>> rows, IReadOnlyList<string?>? links = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var made = path + ".part";
        File.Delete(made); // what an earlier one left behind
        using (var z = ZipFile.Open(made, ZipArchiveMode.Create))
        {
            void Put(string name, string xml) { using var w = new StreamWriter(z.CreateEntry(name).Open(), new UTF8Encoding(false)); w.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n" + xml); }
            const string S = "http://schemas.openxmlformats.org/spreadsheetml/2006/main", D = "http://schemas.openxmlformats.org/officeDocument/2006/relationships", P = "http://schemas.openxmlformats.org/package/2006/relationships", C = "application/vnd.openxmlformats-officedocument.spreadsheetml";
            Put("[Content_Types].xml", $"<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"{C}.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"{C}.worksheet+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"{C}.styles+xml\"/></Types>");
            Put("_rels/.rels", $"<Relationships xmlns=\"{P}\"><Relationship Id=\"rId1\" Type=\"{D}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            var last = $"{Letter(columns.Count - 1)}{rows.Count + 1}";
            Put("xl/workbook.xml", $"<workbook xmlns=\"{S}\" xmlns:r=\"{D}\"><sheets><sheet name=\"{Text(Tab(title))}\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            Put("xl/_rels/workbook.xml.rels", $"<Relationships xmlns=\"{P}\"><Relationship Id=\"rId1\" Type=\"{D}/worksheet\" Target=\"worksheets/sheet1.xml\"/><Relationship Id=\"rId2\" Type=\"{D}/styles\" Target=\"styles.xml\"/></Relationships>");
            // 0 text, 1 the head, 2 a day, 3 a number with cents, 4 a link
            Put("xl/styles.xml", $"<styleSheet xmlns=\"{S}\"><numFmts count=\"1\"><numFmt numFmtId=\"164\" formatCode=\"yyyy\\-mm\\-dd\"/></numFmts><fonts count=\"3\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"11\"/><color rgb=\"FFFFFFFF\"/><name val=\"Calibri\"/></font><font><u/><sz val=\"11\"/><color rgb=\"FF0563C1\"/><name val=\"Calibri\"/></font></fonts><fills count=\"3\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill><fill><patternFill patternType=\"solid\"><fgColor rgb=\"FF14181D\"/></patternFill></fill></fills><borders count=\"1\"><border/></borders><cellStyleXfs count=\"1\"><xf/></cellStyleXfs><cellXfs count=\"5\"><xf xfId=\"0\"/><xf xfId=\"0\" fontId=\"1\" fillId=\"2\" applyFont=\"1\" applyFill=\"1\"/><xf xfId=\"0\" numFmtId=\"164\" applyNumberFormat=\"1\"/><xf xfId=\"0\" numFmtId=\"4\" applyNumberFormat=\"1\"/><xf xfId=\"0\" fontId=\"2\" applyFont=\"1\"/></cellXfs></styleSheet>");
            var b = new StringBuilder($"<worksheet xmlns=\"{S}\" xmlns:r=\"{D}\"><sheetViews><sheetView workbookViewId=\"0\"><pane ySplit=\"1\" topLeftCell=\"A2\" activePane=\"bottomLeft\" state=\"frozen\"/></sheetView></sheetViews><cols>");
            for (var i = 0; i < columns.Count; i++) b.Append(CultureInfo.InvariantCulture, $"<col min=\"{i + 1}\" max=\"{i + 1}\" width=\"{Math.Clamp(rows.Select(r => r.ElementAtOrDefault(i)?.Length ?? 0).Append(columns[i].Length + 2).Max() + 2, 9, 60)}\" customWidth=\"1\"/>");
            b.Append("</cols><sheetData><row r=\"1\">");
            for (var i = 0; i < columns.Count; i++) b.Append($"<c r=\"{Letter(i)}1\" s=\"1\" t=\"inlineStr\"><is><t>{Text(columns[i])}</t></is></c>");
            b.Append("</row>");
            var to = new List<(string Cell, string File)>();
            for (var r = 0; r < rows.Count; r++)
            {
                b.Append($"<row r=\"{r + 2}\">");
                for (var i = 0; i < columns.Count; i++)
                {
                    var (v, at) = (rows[r].ElementAtOrDefault(i) ?? "", $"{Letter(i)}{r + 2}");
                    if (v.Length == 0) continue;
                    if (i == 0 && links?.ElementAtOrDefault(r) is { } file) { to.Add((at, file)); b.Append($"<c r=\"{at}\" s=\"4\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{Text(v)}</t></is></c>"); }
                    else if (Number(v) is { } n) b.Append(CultureInfo.InvariantCulture, $"<c r=\"{at}\"{(v.Contains('.') ? " s=\"3\"" : "")}><v>{n}</v></c>");
                    else if (Day(v) is { } day) b.Append(CultureInfo.InvariantCulture, $"<c r=\"{at}\" s=\"2\"><v>{(day - new DateTime(1899, 12, 30)).Days}</v></c>");
                    else b.Append($"<c r=\"{at}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{Text(v)}</t></is></c>");
                }
                b.Append("</row>");
            }
            b.Append($"</sheetData><autoFilter ref=\"A1:{last}\"/>");
            if (to.Count > 0) { b.Append("<hyperlinks>"); for (var i = 0; i < to.Count; i++) b.Append($"<hyperlink ref=\"{to[i].Cell}\" r:id=\"rId{i + 1}\"/>"); b.Append("</hyperlinks>"); }
            Put("xl/worksheets/sheet1.xml", b.Append("</worksheet>").ToString());
            if (to.Count > 0) Put("xl/worksheets/_rels/sheet1.xml.rels", $"<Relationships xmlns=\"{P}\">{string.Concat(to.Select((x, i) => $"<Relationship Id=\"rId{i + 1}\" Type=\"{D}/hyperlink\" Target=\"{Text(new Uri(x.File).AbsoluteUri)}\" TargetMode=\"External\"/>"))}</Relationships>");
        }
        File.Move(made, path, true);
    }

    // Reading

    public const int MostRows = 2000, MostColumns = 60;
    public static bool Reads(string file) => Path.GetExtension(file).ToLowerInvariant() is ".xlsx" or ".xlsm" or ".csv" or ".tsv" && !Path.GetFileName(file).StartsWith("~$", StringComparison.Ordinal);

    /// The first sheet. Days come as 2026-03-05 and numbers with a point, whatever the table shows. Throws InvalidDataException with a sentence for the user.
    public static Table Read(string path)
    {
        List<List<string>> all;
        try
        {
            // Excel keeps an open file to itself, but lets others read along.
            using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (f.Length > 40_000_000) throw new InvalidDataException("That table is too large");
            all = Path.GetExtension(path).ToLowerInvariant() is ".csv" or ".tsv" ? Plain(f) : Excel(f);
        }
        catch (Exception e) when (e is XmlException or FormatException or OverflowException or KeyNotFoundException or NullReferenceException) { throw new InvalidDataException("That table could not be read"); }
        all.RemoveAll(r => r.All(c => c.Trim().Length == 0));
        // The head: the first row that has as many cells as the ones below it. A title above it has only one.
        var wide = all.Count == 0 ? 0 : all.Take(12).Max(r => r.Count(c => c.Trim().Length > 0));
        var head = all.FindIndex(r => r.Count(c => c.Trim().Length > 0) >= Math.Max(1, wide * 0.6));
        if (head < 0 || all.Count - head < 2) throw new InvalidDataException("There are no rows in that table");
        if (all.Count - head - 1 > MostRows) throw new InvalidDataException($"There are more than {MostRows} rows in that table");
        var n = Math.Min(MostColumns, all.Skip(head).Max(r => r.Count));
        List<string> Whole(List<string> r) => [.. Enumerable.Range(0, n).Select(i => i < r.Count ? r[i].Trim() : "")];
        return new([.. Whole(all[head]).Select((c, i) => c.Length > 0 ? c : $"Column {Letter(i)}")], [.. all.Skip(head + 1).Select(Whole)]);
    }

    static List<List<string>> Plain(Stream f)
    {
        string text;
        using (var m = new MemoryStream())
        {
            f.CopyTo(m);
            var b = m.ToArray();
            // Excel saves a CSV in the old letters of the PC unless it is told otherwise.
            try { using var r = new StreamReader(new MemoryStream(b), new UTF8Encoding(false, true), true); text = r.ReadToEnd(); } catch (DecoderFallbackException) { text = Encoding.Latin1.GetString(b); }
        }
        var first = text.Split('\n', 2)[0];
        var by = ((char[])[';', ',', '\t', '|']).MaxBy(c => first.Count(x => x == c));
        List<List<string>> o = [[]];
        var cell = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted) { if (c != '"') cell.Append(c); else if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; } else quoted = false; }
            else if (c == '"' && cell.Length == 0) quoted = true;
            else if (c == by || c == '\n') { o[^1].Add(cell.ToString().TrimEnd('\r')); cell.Clear(); if (c == '\n') o.Add([]); if (o.Count > MostRows + 20) break; }
            else cell.Append(c);
        }
        o[^1].Add(cell.ToString().TrimEnd('\r'));
        return o;
    }

    static List<List<string>> Excel(Stream f)
    {
        using var z = new ZipArchive(f, ZipArchiveMode.Read);
        XDocument? Xml(string name)
        {
            if (z.GetEntry(name) is not { } e) return null;
            if (e.Length > 300_000_000) throw new InvalidDataException("That table is too large");
            using var s = e.Open();
            using var r = XmlReader.Create(s, new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            return XDocument.Load(r);
        }
        static string In(XElement e) => string.Concat(e.Descendants().Where(x => x.Name.LocalName == "t" && x.Parent?.Name.LocalName != "rPh").Select(x => x.Value));
        static IEnumerable<XElement> All(XContainer? x, string name) => x?.Descendants().Where(e => e.Name.LocalName == name) ?? [];
        static string? Of(XElement e, string name) => e.Attributes().FirstOrDefault(a => a.Name.LocalName == name)?.Value;
        var book = Xml("xl/workbook.xml") ?? throw new InvalidDataException("That is not an Excel table");
        var id = All(book, "sheet").Where(s => Of(s, "state") is null or "visible").Select(s => s.Attributes().First(a => a.Name.LocalName == "id" && a.Name.NamespaceName.Length > 0).Value).FirstOrDefault();
        var target = All(Xml("xl/_rels/workbook.xml.rels"), "Relationship").FirstOrDefault(r => Of(r, "Id") == id) is { } rel ? Of(rel, "Target")! : "worksheets/sheet1.xml";
        var sheet = Xml(target.StartsWith('/') ? target[1..] : "xl/" + target) ?? throw new InvalidDataException("That is not an Excel table");
        var words = All(Xml("xl/sharedStrings.xml"), "si").Select(In).ToList();
        var style = Xml("xl/styles.xml");
        var own = All(style, "numFmt").Where(x => Of(x, "formatCode") is { } c && Regex.IsMatch(Regex.Replace(c, @"""[^""]*""|\[[^\]]*\]|\\.", ""), "[dy]", RegexOptions.IgnoreCase)).Select(x => Of(x, "numFmtId")).ToHashSet();
        var days = All(style, "cellXfs").FirstOrDefault()?.Elements().Select(x => Of(x, "numFmtId") is { } n && (own.Contains(n) || int.Parse(n, CultureInfo.InvariantCulture) is >= 14 and <= 17 or 22 or (>= 27 and <= 36) or (>= 50 and <= 58))).ToList() ?? [];
        var from = All(book, "workbookPr").Any(p => Of(p, "date1904") is "1" or "true") ? new DateTime(1904, 1, 1) : new DateTime(1899, 12, 30);
        var o = new List<List<string>>();
        foreach (var row in All(sheet, "row"))
        {
            var r = new List<string>();
            foreach (var c in row.Elements().Where(e => e.Name.LocalName == "c"))
            {
                var at = Of(c, "r") is { } where ? where.TakeWhile(char.IsAsciiLetter).Aggregate(0, (n, x) => n * 26 + (char.ToUpperInvariant(x) - 'A' + 1)) - 1 : r.Count;
                if (at >= MostColumns) break;
                while (r.Count < at) r.Add("");
                var v = c.Elements().FirstOrDefault(e => e.Name.LocalName == "v")?.Value ?? "";
                r.Add(Of(c, "t") switch
                {
                    "s" => v.Length > 0 ? words[int.Parse(v, CultureInfo.InvariantCulture)] : "", "inlineStr" => In(c), "b" => v == "1" ? "true" : "false", "str" or "e" => v,
                    _ when v.Length == 0 => "",
                    _ when Of(c, "s") is { } s && days.ElementAtOrDefault(int.Parse(s, CultureInfo.InvariantCulture)) && double.Parse(v, CultureInfo.InvariantCulture) is >= 1 and < 200_000 and var d => from.AddDays(Math.Floor(d)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    // Excel keeps 0.1 + 0.2 as 0.30000000000000004.
                    _ => Math.Round(decimal.Parse(v, NumberStyles.Float, CultureInfo.InvariantCulture), 6).ToString("0.######", CultureInfo.InvariantCulture),
                });
            }
            o.Add(r);
            if (o.Count > MostRows + 20) break;
        }
        return o;
    }

    static string Letter(int i) => i < 26 ? $"{(char)('A' + i)}" : $"{(char)('A' + i / 26 - 1)}{(char)('A' + i % 26)}";
    /// What a number can be calculated with. "007", a phone number and an account number are text.
    public static decimal? Number(string v) => Regex.IsMatch(v, @"^-?(?:0|[1-9]\d{0,11})(?:\.\d{1,6})?$") ? decimal.Parse(v, CultureInfo.InvariantCulture) : null;
    public static DateTime? Day(string v) => v.Length == 10 && DateTime.TryParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d.Year is > 1900 and < 2200 ? d : null;
    /// Signs that no XML may hold would make the file unreadable.
    static string Text(string s) => string.Concat(s.Length > 32_000 ? s[..32_000] : s).Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;") is var t ? Regex.Replace(t, @"[\x00-\x08\x0B\x0C\x0E-\x1F\uFFFE\uFFFF]|[\uD800-\uDBFF](?![\uDC00-\uDFFF])|(?<![\uD800-\uDBFF])[\uDC00-\uDFFF]", "") : "";
    static string Tab(string s) => Regex.Replace(s, @"[\[\]:*?/\\']", " ").Trim() is { Length: > 0 } t ? t.Length > 31 ? t[..31].Trim() : t : "Table";
    /// A name for a file that every system takes.
    public static string FileName(string s) => Regex.Replace(string.Concat(s.Split(Path.GetInvalidFileNameChars())), @"[<>:""/\\|?*\x00-\x1F]", "").Trim(' ', '.') is { Length: > 0 } t ? t.Length > 60 ? t[..60].Trim() : t : "Table";
}
