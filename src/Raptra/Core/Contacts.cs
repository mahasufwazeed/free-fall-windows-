using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Raptra.Core;

/// Somebody the user knows.
public sealed class Person
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string Name { get; set; } = "";
    /// Other words for the same person: "Mum", "my sister", "Annie".
    public List<string> Also { get; set; } = [];
    public List<string> Phones { get; set; } = [];
    public List<string> Mails { get; set; } = [];
    public string Note { get; set; } = "";
    public DateTime At { get; set; } = DateTime.UtcNow;
    [JsonIgnore] public string? Phone => Phones.FirstOrDefault();
    [JsonIgnore] public string? Mail => Mails.FirstOrDefault();
    [JsonIgnore] public string Reached => string.Join(" · ", Phones.Concat(Mails));
}

/// The user's own address book, on this PC only. A person goes along with a request only when the request names them.
public sealed partial class Contacts
{
    public const int Most = 20_000, MaxName = 100, MaxNote = 400;
    readonly Lock _gate = new();
    readonly string _file;
    List<Person> _all = [];
    /// The file could not be read when the program started, and the copy took its place.
    public bool Repaired { get; private set; }

    Contacts(string folder) => _file = Path.Combine(folder, "contacts.json");
    string Copy => _file + ".copy";

    public static Contacts Load(string? folder = null)
    {
        var c = new Contacts(folder ?? Paths.Data);
        foreach (var f in (string[])[c._file, c.Copy])
        {
            if (!File.Exists(f)) { if (f == c._file && !File.Exists(c.Copy)) break; c.Repaired = f == c._file; continue; }
            try
            {
                c._all = [.. (JsonSerializer.Deserialize<List<Person>>(File.ReadAllText(f)) ?? []).Where(p => p is { Name.Length: > 0 })];
                foreach (var p in c._all) (p.Also, p.Phones, p.Mails, p.Note) = (p.Also ?? [], p.Phones ?? [], p.Mails ?? [], p.Note ?? "");
                if (c.Repaired) { Log.Write($"contacts: the file was damaged, {c._all.Count} came back from the copy"); c.Save(); }
                return c;
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { Log.Write($"contacts: {e.GetType().Name}"); c.Repaired = true; }
        }
        return c;
    }

    /// The file as it was becomes the copy. Someone who was removed must not live on in it.
    bool Save(bool gone = false)
    {
        try
        {
            var text = JsonSerializer.Serialize(_all, Json);
            if (!gone && !Repaired && File.Exists(_file)) File.Copy(_file, Copy, true);
            Paths.WriteAtomic(_file, text);
            if (gone || !File.Exists(Copy)) File.Copy(_file, Copy, true);
            Repaired = false;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write($"contacts not saved: {e.Message}"); return false; }
    }
    static readonly JsonSerializerOptions Json = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public int Count { get { lock (_gate) return _all.Count; } }
    public List<Person> All { get { lock (_gate) return [.. _all.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)]; } }

    /// New, or changed when the Id is known. Null: it has no name.
    public Person? Put(Person p)
    {
        Tidy(p);
        if (p.Name.Length == 0) return null;
        lock (_gate)
        {
            var i = _all.FindIndex(x => x.Id == p.Id);
            if (i >= 0) _all[i] = p; else { if (_all.Count >= Most) return null; _all.Add(p); }
            p.At = DateTime.UtcNow;
            return Save() ? p : null;
        }
    }
    public bool Remove(string id) { lock (_gate) return _all.RemoveAll(p => p.Id == id) > 0 && Save(true); }
    public void Clear() { lock (_gate) { _all.Clear(); Split.Clear(); Save(true); } }

    static void Tidy(Person p)
    {
        static string One(string s, int most) { var t = string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)); return t.Length > most ? t[..most] : t; }
        p.Name = One(p.Name, MaxName);
        p.Note = One(p.Note, MaxNote);
        p.Also = [.. p.Also.Select(a => One(a, MaxName)).Where(a => a.Length > 0 && !a.Equals(p.Name, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).Take(12)];
        p.Phones = [.. p.Phones.Select(NumberOf).OfType<string>().Distinct().Take(12)];
        p.Mails = [.. p.Mails.Select(m => m.Trim().TrimEnd('.', ',')).Where(IsMail).Distinct(StringComparer.OrdinalIgnoreCase).Take(12)];
    }

    // Numbers and addresses

    [GeneratedRegex(@"^[^\s@<>""',;]+@[^\s@<>""',;]+\.[^\s@<>""',;]{2,}$")] private static partial Regex MailLike();
    public static bool IsMail(string s) => s.Length <= 254 && MailLike().IsMatch(s);
    /// As it is dialled: digits, and a plus in front when it has its country. Null when it is no number.
    public static string? NumberOf(string s)
    {
        var o = new StringBuilder();
        foreach (var c in s.Normalize(NormalizationForm.FormKC).Trim())
        {
            if (c == '+' && o.Length == 0) o.Append(c);
            else if (char.IsDigit(c)) o.Append((char)('0' + CharUnicodeInfo.GetDecimalDigitValue(c)));
            else if (!(char.IsWhiteSpace(c) || c is '-' or '(' or ')' or '.' or '/' or '\u2011' or '\u2013' or '\u202A' or '\u202C')) return null;
        }
        var t = o.ToString();
        if (t.StartsWith("00")) t = "+" + t[2..];
        var digits = t.TrimStart('+').Length;
        return digits is >= 3 and <= 15 ? t : null;
    }
    /// The whole number with its country, as WhatsApp needs it. Null when the country is not known.
    public static string? Whole(string number, string code)
    {
        if (number.StartsWith('+')) return number[1..];
        code = new([.. code.Where(char.IsDigit)]);
        if (code.Length == 0 || number.Length < 6) return null;
        // 0 98765 43210 and 98765 43210 are the same number. Italy keeps its zero.
        var own = code == "39" ? number : number.TrimStart('0');
        return own.StartsWith(code) && own.Length >= code.Length + 9 ? own : code + own;
    }
    static readonly Dictionary<string, string> Codes = "IN 91 LK 94 SG 65 MY 60 AE 971 SA 966 QA 974 KW 965 OM 968 BH 973 US 1 CA 1 GB 44 IE 353 AU 61 NZ 64 DE 49 AT 43 CH 41 FR 33 BE 32 NL 31 LU 352 ES 34 PT 351 IT 39 GR 30 PL 48 CZ 420 SK 421 HU 36 RO 40 BG 359 HR 385 SI 386 RS 381 DK 45 SE 46 NO 47 FI 358 EE 372 LV 371 LT 370 UA 380 TR 90 IL 972 EG 20 MA 212 DZ 213 TN 216 ZA 27 NG 234 KE 254 GH 233 ET 251 TZ 255 UG 256 PK 92 BD 880 NP 977 MM 95 TH 66 VN 84 KH 855 PH 63 ID 62 HK 852 TW 886 CN 86 JP 81 KR 82 BR 55 AR 54 CL 56 CO 57 PE 51 MX 52"
        .Split(' ').Chunk(2).ToDictionary(x => x[0], x => x[1]);
    /// The country code of the region Windows is set to.
    public static string CodeHere() { try { return Codes.GetValueOrDefault(RegionInfo.CurrentRegion.TwoLetterISORegionName, ""); } catch (ArgumentException) { return ""; } }

    // Finding somebody

    static readonly HashSet<string> Around = ["my", "the", "mr", "mrs", "ms", "dr", "என்", "என்னோட", "என்னுடைய"];
    static string[] Parts(string s) => [.. Memory.Words(s).Where(w => !Around.Contains(w))];

    /// The names of the contacts in parts. Every request asks for all of them, and they seldom change.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string[]> Split = new();
    static string[] Of(string name)
    {
        if (Split.TryGetValue(name, out var has)) return has;
        if (Split.Count > 4 * Most) Split.Clear(); // to count takes long, so only when one is added
        return Split[name] = Parts(name);
    }

    /// How well a name fits. 1: it is the name. 0: somebody else.
    static double Fits(string[] asked, Person p)
    {
        double best = 0;
        foreach (var name in p.Also.Prepend(p.Name))
        {
            var has = Of(name);
            if (asked.Length == 0 || has.Length == 0) continue;
            if (asked.SequenceEqual(has)) return 1;
            // "Anna" for Anna Kumar, "Kumar" as well, but better by the first name.
            if (asked.All(has.Contains)) { best = Math.Max(best, asked[0] == has[0] ? 0.9 : 0.8); continue; }
            // As it was heard: Aana, Anna's, Priyah
            if (asked.Length <= has.Length && Sounds(asked, has)) best = Math.Max(best, asked.Length == has.Length ? 0.6 : 0.5);
        }
        return best;
    }
    static bool Sounds(string[] asked, string[] has) { for (var i = 0; i < asked.Length; i++) if (!Near(asked[i], has[i])) return false; return true; }
    static bool Near(string a, string b)
    {
        if (a == b) return true;
        if (Math.Min(a.Length, b.Length) < 4 || a[0] != b[0]) return false;
        var most = Math.Max(a.Length, b.Length) >= 7 ? 2 : 1;
        if (Math.Abs(a.Length - b.Length) > most) return false;
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var (left, diagonal) = (i, i - 1);
            row[0] = i;
            for (var k = 1; k <= b.Length; k++) (diagonal, row[k]) = (row[k], left = Math.Min(Math.Min(left, row[k]) + 1, diagonal + (a[i - 1] == b[k - 1] ? 0 : 1)));
        }
        return row[b.Length] <= most;
    }

    /// Everybody who is meant equally well by this name. `strict`: only as it is written.
    public List<Person> Find(string name, bool strict = false)
    {
        var asked = Parts(name);
        if (asked.Length == 0) return [];
        lock (_gate)
        {
            var some = _all.Select(p => (P: p, F: Fits(asked, p))).Where(x => x.F >= (strict ? 0.8 : 0.5)).ToList();
            if (some.Count == 0) return [];
            var best = some.Max(x => x.F);
            return [.. some.Where(x => x.F >= best - 0.001).Select(x => x.P).OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
        }
    }
    /// For the search field: any part of the name, the number, the address or the note.
    public List<Person> Search(string text)
    {
        var t = text.Trim();
        if (t.Length == 0) return All;
        var digits = new string([.. t.Where(char.IsDigit)]);
        return [.. All.Where(p => p.Also.Prepend(p.Name).Append(p.Note).Concat(p.Mails).Any(x => x.Contains(t, StringComparison.CurrentCultureIgnoreCase)) || digits.Length >= 3 && p.Phones.Any(n => n.Contains(digits)))];
    }

    /// The people a request names, for the model. Only whole names as they are written: "will" is a word, too.
    public List<Person> Named(string request, int most = 3)
    {
        var words = Parts(request);
        var small = Memory.Words(request).ToHashSet();
        if (words.Length == 0) return [];
        lock (_gate)
            return [.. _all.Select(p => (P: p, F: p.Also.Prepend(p.Name).Max(n =>
                {
                    var has = Of(n);
                    if (has.Length == 0) return 0;
                    if (Runs(words, has)) return 2 + has.Length;
                    return has.Length > 1 && has[0].Length > 2 && small.Contains(has[0]) && !Memory.IsSmall(has[0]) ? 1 : 0;
                }))).Where(x => x.F > 0).OrderByDescending(x => x.F).Take(most).Select(x => x.P)];
    }
    static bool Runs(string[] words, string[] part)
    {
        for (var i = 0; i + part.Length <= words.Length; i++)
        {
            var k = 0;
            // A Tamil name carries its case: அண்ணாவுக்கு
            while (k < part.Length && (words[i + k] == part[k] || k == part.Length - 1 && part[k] is { Length: >= 3 } w && w[0] > 0x900 && words[i + k].StartsWith(w, StringComparison.Ordinal))) k++;
            if (k == part.Length) return true;
        }
        return false;
    }
    /// One line for the model.
    public static string ForModel(Person p) => p.Name + (p.Also.Count > 0 ? $" (also: {string.Join(", ", p.Also)})" : "") + (p.Phones.Count > 0 ? $", phone {string.Join(", ", p.Phones.Take(3))}" : "")
        + (p.Mails.Count > 0 ? $", mail {string.Join(", ", p.Mails.Take(3))}" : "") + (p.Note.Length > 0 ? $", note: {p.Note}" : "");

    // From and to files

    /// How many are new, how many were completed, and how many held nothing to use.
    public sealed record Taken(int New, int More, int Left);

    public Taken Import(IEnumerable<Person> people)
    {
        int fresh = 0, more = 0, left = 0;
        lock (_gate)
        {
            // By number and address, or by the name when that one has neither. Two different people can share a name.
            var by = new Dictionary<string, Person>(StringComparer.OrdinalIgnoreCase);
            void Know(Person p) { foreach (var k in p.Phones.Select(Tail).Concat(p.Mails)) by.TryAdd(k, p); by.TryAdd("name:" + p.Name, p); }
            foreach (var p in _all) Know(p);
            foreach (var p in people)
            {
                Tidy(p);
                if (p.Name.Length == 0) p.Name = p.Mail ?? p.Phone ?? "";
                if (p.Name.Length == 0) { left++; continue; }
                var same = p.Phones.Select(Tail).Concat(p.Mails).Select(k => by.GetValueOrDefault(k)).FirstOrDefault(x => x is not null && Alike(x, p));
                if (same is null && by.GetValueOrDefault("name:" + p.Name) is { } n && (n.Phones.Count + n.Mails.Count == 0 || p.Phones.Count + p.Mails.Count == 0)) same = n;
                if (same is null) { if (_all.Count >= Most) { left++; continue; } _all.Add(p); Know(p); fresh++; continue; }
                var was = (same.Phones.Count, same.Mails.Count, same.Also.Count, same.Note.Length);
                foreach (var x in p.Phones) if (same.Phones.All(y => Tail(y) != Tail(x))) same.Phones.Add(x);
                same.Mails.AddRange(p.Mails);
                same.Also.AddRange(p.Also);
                if (same.Note.Length == 0) same.Note = p.Note;
                Tidy(same);
                Know(same);
                if (was != (same.Phones.Count, same.Mails.Count, same.Also.Count, same.Note.Length)) more++;
            }
            if (fresh + more > 0) Save();
        }
        return new(fresh, more, left);
    }
    /// A family shares one number at home: the same person only when a part of the name is the same, too.
    static bool Alike(Person a, Person b) => Parts(string.Join(' ', a.Also.Prepend(a.Name))).Intersect(Parts(string.Join(' ', b.Also.Prepend(b.Name)))).Any();
    static string Tail(string number) => number.Length > 9 ? "…" + number[^9..] : number;

    public static List<Person> Read(string file)
    {
        var text = Decode(File.ReadAllBytes(file));
        return text.Contains("BEGIN:VCARD", StringComparison.OrdinalIgnoreCase) ? Cards(text) : Table(text);
    }
    static string Decode(byte[] b)
    {
        using var r = new StreamReader(new MemoryStream(b), new UTF8Encoding(false, true), true);
        try { return r.ReadToEnd(); } catch (DecoderFallbackException) { return Encoding.Latin1.GetString(b); }
    }

    /// .vcf, as iPhones, Android and mail programs write it (versions 2.1 to 4.0).
    public static List<Person> Cards(string text)
    {
        var all = new List<Person>();
        Person? p = null;
        string? family = null;
        var lines = new List<string>();
        foreach (var raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            // A long line goes on in the next one: with a space in front, or after "=" in the old kind.
            if (lines.Count > 0 && raw.Length > 0 && raw[0] is ' ' or '\t') lines[^1] += raw[1..];
            else if (lines.Count > 0 && lines[^1].EndsWith('=') && lines[^1].Contains("QUOTED-PRINTABLE", StringComparison.OrdinalIgnoreCase)) lines[^1] = lines[^1][..^1] + raw;
            else lines.Add(raw);
        }
        foreach (var line in lines)
        {
            var at = Colon(line);
            if (at <= 0) continue;
            var head = line[..at].Split(';');
            var name = head[0][(head[0].LastIndexOf('.') + 1)..].ToUpperInvariant(); // item1.TEL
            var value = line[(at + 1)..];
            if (name == "BEGIN") { (p, family) = (new(), null); continue; }
            if (p is null) continue;
            if (head.Any(h => h.Contains("QUOTED-PRINTABLE", StringComparison.OrdinalIgnoreCase))) value = Quoted(value);
            switch (name)
            {
                case "FN": p.Name = Plain(value); break;
                case "N": var n = Pieces(value); family = string.Join(' ', new[] { n.ElementAtOrDefault(1), n.ElementAtOrDefault(2), n.ElementAtOrDefault(0) }.Where(x => !string.IsNullOrWhiteSpace(x))); break;
                case "NICKNAME": p.Also.AddRange(Plain(value).Split(',')); break;
                case "TEL": p.Phones.Add(value.StartsWith("tel:", StringComparison.OrdinalIgnoreCase) ? value[4..].Split(';')[0] : Plain(value)); break;
                case "EMAIL": p.Mails.Add(Plain(value)); break;
                case "NOTE": p.Note = Plain(value); break;
                case "ORG" when p.Name.Length == 0 && family is null or "": family = Plain(value.TrimEnd(';').Replace(';', ' ')); break;
                case "END": if (p.Name.Trim().Length == 0) p.Name = family ?? ""; all.Add(p); p = null; break;
            }
        }
        return all;
    }
    /// The colon after the name of the field. One inside quotes belongs to a parameter.
    static int Colon(string s) { var q = false; for (var i = 0; i < s.Length; i++) { if (s[i] == '"') q = !q; else if (s[i] == ':' && !q) return i; } return -1; }
    static string Plain(string s) => Regex.Replace(s, @"\\(.)", m => m.Groups[1].Value is "n" or "N" ? " " : m.Groups[1].Value).Trim();
    static List<string> Pieces(string s) => [.. Regex.Split(s, @"(?<!\\);").Select(Plain)];
    static string Quoted(string s)
    {
        var b = new List<byte>();
        for (var i = 0; i < s.Length; i++)
            if (s[i] == '=' && i + 2 < s.Length && byte.TryParse(s.AsSpan(i + 1, 2), NumberStyles.HexNumber, null, out var x)) { b.Add(x); i += 2; }
            else b.AddRange(Encoding.UTF8.GetBytes(s[i].ToString()));
        return Encoding.UTF8.GetString([.. b]);
    }

    /// .csv, as Google and Outlook write it, or any table whose first line names its columns.
    public static List<Person> Table(string text)
    {
        var rows = Csv(text);
        if (rows.Count < 2) return [];
        var head = rows[0].Select(h => h.Trim().ToLowerInvariant()).ToList();
        List<int> Of(Func<string, bool> f) => [.. head.Select((h, i) => (h, i)).Where(x => f(x.h)).Select(x => x.i)];
        var full = Of(h => h is "name" or "full name" or "display name" or "contact" or "contact name");
        var parts = new[] { Of(h => h is "first name" or "given name"), Of(h => h is "middle name" or "additional name"), Of(h => h is "last name" or "family name" or "surname") }.SelectMany(x => x.Take(1)).ToList();
        var nick = Of(h => h is "nickname" or "nick name");
        var tel = Of(h => (h.Contains("phone") || h.Contains("mobile") || h is "number" or "tel" or "whatsapp") && !h.Contains("type") && !h.Contains("label") && !h.Contains("fax"));
        var mail = Of(h => (h.Contains("e-mail") || h.Contains("email") || h == "mail") && !h.Contains("type") && !h.Contains("label") && !h.Contains("display"));
        var note = Of(h => h is "notes" or "note");
        var firm = Of(h => h is "company" or "organization name" or "organization 1 - name");
        if (full.Count + parts.Count + tel.Count + mail.Count == 0) return [];
        var all = new List<Person>();
        foreach (var r in rows.Skip(1))
        {
            IEnumerable<string> At(List<int> of) => of.Select(i => r.ElementAtOrDefault(i)?.Trim() ?? "").Where(x => x.Length > 0);
            var p = new Person { Name = At(full).FirstOrDefault() ?? string.Join(' ', At(parts)), Note = At(note).FirstOrDefault() ?? "" };
            if (p.Name.Length == 0) p.Name = At(firm).FirstOrDefault() ?? "";
            p.Also.AddRange(At(nick));
            // Google puts several of one kind into one field: a ::: b
            p.Phones.AddRange(At(tel).SelectMany(x => x.Split(":::")));
            p.Mails.AddRange(At(mail).SelectMany(x => x.Split(":::")).Select(x => x.Trim()));
            if (p.Name.Length + p.Phones.Count + p.Mails.Count > 0) all.Add(p);
        }
        return all;
    }
    static List<List<string>> Csv(string text)
    {
        var first = text.AsSpan(0, Math.Max(0, text.IndexOf('\n')) is 0 ? text.Length : text.IndexOf('\n'));
        var by = first.Count(';') > first.Count(',') ? ';' : first.Count('\t') > first.Count(',') ? '\t' : ',';
        var rows = new List<List<string>>();
        var (row, cell, quoted) = (new List<string>(), new StringBuilder(), false);
        void Cell() { row.Add(cell.ToString()); cell.Clear(); }
        void Row() { Cell(); if (row.Any(c => c.Length > 0)) rows.Add(row); row = []; }
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted) { if (c != '"') cell.Append(c); else if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; } else quoted = false; }
            else if (c == '"' && cell.Length == 0) quoted = true;
            else if (c == by) Cell();
            else if (c == '\n') Row();
            else if (c != '\r') cell.Append(c);
        }
        if (cell.Length > 0 || row.Count > 0) Row();
        return rows;
    }

    /// For a phone or another program.
    public string Card()
    {
        static string Safe(string s) => s.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\n", "\\n");
        var o = new StringBuilder();
        foreach (var p in All)
        {
            var words = p.Name.Split(' ');
            o.Append("BEGIN:VCARD\r\nVERSION:3.0\r\nN:").Append(words.Length > 1 ? $"{Safe(words[^1])};{Safe(string.Join(' ', words[..^1]))}" : $";{Safe(p.Name)}").Append(";;;\r\nFN:").Append(Safe(p.Name)).Append("\r\n");
            if (p.Also.Count > 0) o.Append("NICKNAME:").Append(string.Join(',', p.Also.Select(Safe))).Append("\r\n");
            foreach (var n in p.Phones) o.Append("TEL;TYPE=CELL:").Append(n).Append("\r\n");
            foreach (var m in p.Mails) o.Append("EMAIL;TYPE=INTERNET:").Append(m).Append("\r\n");
            if (p.Note.Length > 0) o.Append("NOTE:").Append(Safe(p.Note)).Append("\r\n");
            o.Append("END:VCARD\r\n");
        }
        return o.ToString();
    }
}

/// What the user says about people. Whoever is not in the contacts is left to the model, as before.
public sealed partial record PeopleTalk(PeopleTalk.Wish What, string Name, string Text = "", string Via = "", bool Now = false)
{
    public enum Wish { List, Who, Number, Mail, Add, Remove, Call, Message, Write }

    const RegexOptions I = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    const string Way = @"(?<v>\+?[\d(][\d\s\-().]{4,}\d|[^\s@]+@[^\s@]+\.[^\s@]+)", Num = @"(?:(?:phone|mobile|whatsapp|cell|telephone|contact) )?(?:number|phone|mobile|cell)", Post = @"(?:e-?mail|mail)(?: (?:address|id))?";
    [GeneratedRegex(@"^(?:(?:please|hey|ok|okay|can you|could you|raptra)[\s,]+)+", I)] private static partial Regex Polite();
    [GeneratedRegex(@"^(?:show|open|list|see)(?: me)?(?: all)?(?: my| the)? contacts(?: list)?$|^(?:my contacts|who is in my contacts)$", I)] private static partial Regex Lists();
    [GeneratedRegex(@"^(?:add|save|create|store|make)(?: a| the)?(?: new)? contacts?(?: for| called| named)?:? (?<n>.+?)[,:]?(?: with)?(?: the)?(?: (?:" + Num + "|" + Post + @"))?(?: is| as)?[,:]? " + Way + "$", I)] private static partial Regex Adds();
    [GeneratedRegex(@"^(?:save |remember (?:that )?|note (?:that )?|set |store )?(?<n>.+?)'s? (?:" + Num + "|" + Post + @") (?:is|as|to|=)?:? ?" + Way + "$", I)] private static partial Regex Has();
    [GeneratedRegex(@"^(?:save|add|store) (?<v>\+?[\d(][\d\s\-().]{4,}\d|[^\s@]+@[^\s@]+\.[^\s@]+) (?:as|for|to|under) (?:contact )?(?<n>.+)$", I)] private static partial Regex Saves();
    [GeneratedRegex(@"^(?:what(?:'s| is| are)|tell me|show me|show|give me|find|do you (?:know|have)) (?<n>.+?)'s? (?:(?<p>" + Num + ")s?|(?<m>" + Post + @")(?:es)?|contact(?: details| info)?|details)$|^(?:what(?:'s| is)|tell me|show me|give me) the (?:(?<p>" + Num + ")|(?<m>" + Post + @")) (?:of|for) (?<n>.+)$", I)] private static partial Regex Wants();
    [GeneratedRegex(@"^who(?:'s| is) (?<n>.+)$", I)] private static partial Regex Who();
    [GeneratedRegex(@"^(?:delete|remove|forget) (?:the |my )?contacts? (?:of |for |called |named )?(?<n>.+)$|^(?:delete|remove) (?<n>.+?) from (?:my |the )?contacts$", I)] private static partial Regex Drops();
    [GeneratedRegex(@"^(?:make a (?:phone )?call to|call up|call|phone|ring|dial|give a call to) (?<n>.+?)(?: (?:on|by|with) (?:the |my )?(?:phone|mobile))?$", I)] private static partial Regex Calls();
    [GeneratedRegex(@"^(?:send )?(?:a |an )?(?<a>whatsapp|text|sms|message|msg)(?: message| msg)?(?: to)? (?<r>.+)$|^(?<a>tell|write to) (?<r>.+)$|^send (?<r>.+?) (?:a |an )?(?<a>whatsapp|text|sms|message|msg)(?: message| msg)?(?<t> .+)?$", I)] private static partial Regex Sends();
    [GeneratedRegex(@"^(?:send |write )?(?:a |an )?(?:e-?mail|mail)(?: to)? (?<r>.+)$", I)] private static partial Regex Mails();
    [GeneratedRegex(@"^(?<n>.+?)(?:க்கு|கு) (?:(?:ஒரு )?(?:போன்|ஃபோன்|கால்|call|phone)(?: பண்ணு| செய்| போடு| pannu)+)(?:ங்க)?$", I)] private static partial Regex CallsTamil();
    [GeneratedRegex(@"^(?<n>.+?)(?:வோட|ோட|யோட|ின்|வின்|'s)? (?:போன் |ஃபோன் |மொபைல் )?(?:நம்பர்|நம்பரை|எண்|number)(?: என்ன| சொல்லு| குடு| காட்டு)+$", I)] private static partial Regex WantsTamil();
    [GeneratedRegex(@"^(?<via>(?: ?,? ?(?:on|via|by|through|using|in) (?<a>whatsapp|sms|text(?: message)?|messages|e-?mail|mail))?)(?:(?: ?[,:] ?| )(?:saying(?: that)?|and (?:say|tell (?:him|her|them))(?: that)?|that|about)? ?[:,]? ?(?<t>.+))?$", I)] private static partial Regex Rest();
    [GeneratedRegex(@"[\s,.]+(?:and |then |just )*do it(?: right)? now[.!]*$", I)] private static partial Regex AtOnce();

    /// `known`: whether somebody has exactly this name. A command to a person counts only when they are in the contacts.
    public static PeopleTalk? Parse(string said, Func<string, bool> known)
    {
        var s = Regex.Replace(said.Trim().Replace('’', '\'').Replace('‘', '\''), @"\s+", " ");
        if (s.Length is 0 or > 1200) return null;
        s = Polite().Replace(s, "");
        var bare = s.TrimEnd('.', '!', '?', ' ');
        if (Lists().IsMatch(bare)) return new(Wish.List, "");
        // With a number or an address in it, it is something to keep, also about somebody new.
        foreach (var r in (Regex[])[Adds(), Saves(), Has()])
            if (r.Match(bare) is { Success: true } a && NameIn(a) is { Length: > 1 and <= Contacts.MaxName } who && who.ToLowerInvariant() is not ("my" or "it" or "that" or "this" or "the" or "your")
                && a.Groups["v"].Value is var v && (Contacts.IsMail(v) || Contacts.NumberOf(v) is { } num && num.TrimStart('+').Length >= 5)) return new(Wish.Add, who, v);
        if (Drops().Match(bare) is { Success: true } d) return new(Wish.Remove, NameIn(d));
        if (Wants().Match(bare) is { Success: true } w && known(NameIn(w))) return new(w.Groups["p"].Success ? Wish.Number : w.Groups["m"].Success ? Wish.Mail : Wish.Who, NameIn(w));
        if (WantsTamil().Match(bare) is { Success: true } wt && Case(NameIn(wt), known) is { } nt) return new(Wish.Number, nt);
        if (Who().Match(bare) is { Success: true } q && known(NameIn(q))) return new(Wish.Who, NameIn(q));
        var now = AtOnce().IsMatch(s);
        if (now) s = AtOnce().Replace(s, "");
        bare = s.TrimEnd('.', '!', '?', ' ');
        if (Calls().Match(bare) is { Success: true } c && known(NameIn(c))) return new(Wish.Call, NameIn(c), Now: now);
        if (CallsTamil().Match(bare) is { Success: true } ct && Case(NameIn(ct), known) is { } nc) return new(Wish.Call, nc, Now: now);
        if (Mails().Match(s) is { Success: true } m && To(m.Groups["r"].Value, known) is { } e) return new(Wish.Write, e.Name, e.Text, "mail", now);
        if (Sends().Match(s) is not { Success: true } t || To(t.Groups["r"].Value + t.Groups["t"].Value, known) is not { } to) return null;
        var via = (to.Via.Length > 0 ? to.Via : t.Groups["a"].Value).ToLowerInvariant();
        if (via.Contains("mail")) return new(Wish.Write, to.Name, to.Text, "mail", now);
        // "Tell Anna" without a word to tell is no message.
        return via is "tell" && to.Text.Length == 0 ? null : new(Wish.Message, to.Name, to.Text, via is "sms" or "text" or "text message" or "messages" ? "sms" : "whatsapp", now);
    }
    static string NameIn(Match m) => m.Groups["n"].Value.Trim(' ', ',', ':', '"', '“', '”');
    /// அண்ணாவுக்கு: the name without what the case put between.
    static string? Case(string name, Func<string, bool> known) => known(name) ? name : ((string[])["வு", "வ", "யு", "ய", "ு"]).Select(x => name.EndsWith(x) ? name[..^x.Length] : "").FirstOrDefault(n => n.Length > 1 && known(n));

    /// The longest beginning that is somebody's name, and what comes after it.
    static (string Name, string Text, string Via)? To(string rest, Func<string, bool> known)
    {
        var words = rest.Trim().Split(' ');
        for (var n = Math.Min(5, words.Length); n > 0; n--)
        {
            var name = string.Join(' ', words[..n]);
            var clean = name.TrimEnd(',', ':');
            if (clean.Length < 2 || !known(clean)) continue;
            var after = name[clean.Length..] + (n < words.Length ? " " + string.Join(' ', words[n..]) : "");
            if (Rest().Match(after) is not { Success: true } r) return (clean, after.Trim(), "");
            return (clean, r.Groups["t"].Value.Trim().Trim('"', '“', '”'), r.Groups["a"].Value);
        }
        return null;
    }
}
