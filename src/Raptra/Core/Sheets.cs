using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace Raptra.Core;

/// Writes a table as an Excel file, without Excel: numbers are numbers, days are days, everything else is text and stays text,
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
