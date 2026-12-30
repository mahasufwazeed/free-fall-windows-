using System.IO;
using System.Text.RegularExpressions;

namespace Raptra.Core;

/// "Go through all invoices in Downloads and make a table": an order about many files at once. `Where`: the folder as it was
/// said, empty for the one in front. `Kind`: what they are called in the order. `What`: the whole order.
public sealed record PackOrder(string Where, string Kind, string What)
{
    /// More than that in one go is more likely a mistake than a wish.
    public const int Most = 1000;

    public string Text => $"{Where}\n{Kind}\n{What}";
    public static PackOrder From(string text) => text.Split('\n', 3) is [var a, var b, var c] ? new(a, b, c) : new("", "", text);

    const string Files = "files|documents|docs|papers|pdfs|pdf files|invoices|receipts|bills|photos|pictures|images|screenshots|scans|contracts|letters|cvs|resumes|résumés|applications|word files|word documents|excel files|excel sheets|spreadsheets|presentations|statements|bank statements|reports|notes|orders|quotes|offers|certificates|tickets|mails|emails|forms|payslips|recipes",
        Adjective = "(?:[a-zà-ÿ'-]+ ){0,2}?", All = "(?:(?:all|every|each|any)(?: of)?(?: (?:the|my|these|those))?|the|my|these|those)",
        Lies = "(?:(?:that are |which are |i have |lying )?(?:in|inside|from|under|of|within))", Folder = @"(?<f>""[^""]+""|“[^”]+”|[a-z]:\\.+?|~?/.+?|[\p{L}\p{M}\p{N}'._/\\ -]{2,60}?)",
        Then = @"(?:\s*(?:,|:|;| and | then | to | for | with | which | that | by | after | sorted | into |\?).*)?";
    const RegexOptions R = RegexOptions.CultureInvariant;
    static Regex Rx(string s) => new($"^(?:{s})$", R);
    static readonly Regex
        // "Go through all the invoices in Downloads and …"
        Goes = Rx($"(?:go through|look through|look at|look into|read|read through|check|scan|search|search through|process|analy[sz]e|summari[sz]e|sort through|work through|compare|review|extract .+? from|find .+? in) {All} (?<k>{Adjective}(?:{Files})) {Lies} {Folder}{Then}"),
        // "For every PDF in Downloads: …"
        Each = Rx($"(?:for|from|in) (?:each|every|all)(?: of the| the)? (?<k>{Adjective}(?:{Files}|file|document|pdf|invoice|receipt|bill|photo|picture|image|contract|letter|cv|resume|report)) {Lies} {Folder}{Then}"),
        // "Make a table of all invoices in Downloads with …"
        Table = Rx($"(?:make|create|build|write|give|get|show|i need|i want)(?: me)? (?:an? |the )?(?:[a-z]+ )?(?:table|list|overview|spreadsheet|excel|excel (?:file|sheet|table)|csv|summary|comparison|report) (?:of|from|with|about|out of|on|for) (?:.+? (?:of|from|in) )?{All} (?<k>{Adjective}(?:{Files})) {Lies} {Folder}{Then}"),
        // "Which of the contracts in Documents end this year?"
        Which = Rx($"(?:which|how many) of {All} (?<k>{Adjective}(?:{Files})) {Lies} {Folder}(?: (?:are|is|was|were|has|have|had|end|ends|expire|expires|mention|mentions|contain|contains|say|says|cost|costs|come|comes|belong|do|does|did|need|needs|show|shows) .*)"),
        // "Send the pack through Invoices: company, date, total"
        Sent = Rx($"(?:send|let|run)(?: out)? (?:the|your|a|my) pack (?:go |run )?(?:through|into|to|over|at) {Folder}(?:\\s*(?::|,| and | to | for | with )\\s*.+)"),
        Line = new(@"^pack (?:through|into|in) (?<f>""[^""]+""|“[^”]+”|[a-z]:[\\/][^:""]*|[^:]{2,200})\s*:\s*(?<w>.{3,})$", R | RegexOptions.Singleline);

    /// `s` in small letters, `said` as it was said. Null: this is no such order, or not for sure.
    public static PackOrder? Parse(string s, string said)
    {
        if (s.Length > 600 || !s.Contains(' ')) return null;
        foreach (var rx in (Regex[])[Goes, Each, Table, Which, Sent])
            if (rx.Match(s) is { Success: true } m && Place(m.Groups["f"].Value) is { } where)
                return new(As(said, where), m.Groups["k"].Value, said);
        return null;
    }
    /// The model's own line: open "system pack through Downloads/Invoices: company, date and total of each invoice".
    public static PackOrder? FromLine(string said) =>
        Line.Match(said.ToLowerInvariant()) is { Success: true } m && Place(m.Groups["f"].Value) is { } where ? new(As(said, where), "", said.Substring(m.Groups["w"].Index, m.Groups["w"].Length).Trim()) : null;

    static readonly Regex Stops = Rx("(?:stop|cancel|end|call back|call off|abort) (?:the |my )?pack|call the pack back"), How = Rx("(?:how is|how's|what is|what's|where is) (?:the |my )?pack(?: doing| up to| now)?|how far is (?:the |my )?pack|is (?:the |my )?pack (?:back|done|finished|ready)(?: yet)?");
    /// True: it is to end. False: how is it doing? Null: neither.
    public static bool? About(string s) => Stops.IsMatch(s) ? true : How.IsMatch(s) ? false : null;
    /// The model's wish to send one out: what it is told. Throws a LineException when that cannot be. The app sets it.
    public static volatile Func<Quick, string>? Begin;

    static string As(string said, string where) => said.IndexOf(where, StringComparison.OrdinalIgnoreCase) is >= 0 and var i ? said.Substring(i, where.Length) : where;
    /// The name of the folder without what is around it. Empty: the one in front. Null: that is none.
    static string? Place(string f)
    {
        f = f.Trim(' ', '"', '“', '”', '\'', '.', ',');
        if (Regex.IsMatch(f, "^(?:this|that|the|the open|the current) (?:folder|directory)$|^here$")) return "";
        f = Regex.Replace(f, "^(?:my |the |our )+", "");
        f = Regex.Replace(f, "^(?:folder|directory) (?:called |named )?", "");
        f = Regex.Replace(f, " (?:folder|directory)$", "");
        return f.Length < 2 || Regex.IsMatch(f, @"^(?:it|this|that|there|them|front|general|order|mind|time|case|english|tamil|german|detail|short|total|both|sight|view|inbox|mailbox|gmail|outlook|whatsapp|chrome|browser|internet|web|app|email|excel|word)$") ? null : f;
    }

    /// The endings that a word in the order stands for. Null: whatever can be read.
    public static string[]? Ends(string kind) => kind.Split(' ').Select(w => w switch
    {
        "pdf" or "pdfs" => [".pdf"],
        "photo" or "photos" or "picture" or "pictures" or "image" or "images" or "screenshot" or "screenshots" => Pictures,
        "word" => [".docx", ".docm", ".odt", ".rtf"],
        "excel" or "spreadsheets" => [".xlsx", ".xlsm", ".ods", ".csv", ".tsv"],
        "presentations" => [".pptx", ".pptm", ".odp"],
        _ => (string[]?)null,
    }).FirstOrDefault(e => e is not null);

    static readonly string[] Pictures = [".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp", ".tif", ".tiff", ".jfif"];
    static readonly HashSet<string> Readable = [.. Pictures, ".pdf", ".docx", ".docm", ".odt", ".rtf", ".xlsx", ".xlsm", ".ods", ".csv", ".tsv", ".pptx", ".pptm", ".odp", ".txt", ".md", ".htm", ".html", ".eml", ".vcf", ".ics"],
        // Documents that nobody can read here. They are counted, so that nobody believes they were looked at.
        Closed = [".doc", ".xls", ".ppt", ".heic", ".heif", ".pages", ".numbers", ".key", ".msg", ".epub", ".xps"],
        Skip = ["node_modules", "library", "appdata", "$recycle.bin", "__pycache__", "venv", "site-packages"];

    /// The files that are meant, in the order of their names, and how many documents there cannot be read here.
    public static (List<string> Files, int Unread, bool More) In(string folder, string kind)
    {
        var ends = Ends(kind);
        var files = new List<string>();
        var closed = 0;
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
        var rows = new Queue<(string Folder, int Deep)>([(folder, 0)]);
        while (rows.TryDequeue(out var at))
            try
            {
                foreach (var f in new DirectoryInfo(at.Folder).EnumerateFileSystemInfos("*", options).OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase))
                {
                    if (f is DirectoryInfo d) { if (at.Deep < 6 && d.Name[0] != '.' && d.LinkTarget is null && !Skip.Contains(d.Name.ToLowerInvariant())) rows.Enqueue((d.FullName, at.Deep + 1)); continue; }
                    var end = f.Extension.ToLowerInvariant();
                    if (f.Name.StartsWith("~$", StringComparison.Ordinal) || f is FileInfo { Length: 0 }) continue;
                    if (Closed.Contains(end)) { if (ends is null) closed++; continue; }
                    if (!Readable.Contains(end) || ends is not null && !ends.Contains(end)) continue;
                    if (files.Count == Most) return (files, closed, true);
                    files.Add(f.FullName);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* a folder that went away, or is not the user's */ }
        return (files, closed, false);
    }

    /// The folder of this name: one of the well-known ones, a whole path, "Invoices", or "Downloads/Invoices". Several of the same
    /// name: the nearest ones, and the user has to say which.
    public static List<string> Folders(string where, IEnumerable<string> roots, double seconds = 5)
    {
        var name = where.Trim().TrimEnd('/', '\\');
        if (name.StartsWith("~/", StringComparison.Ordinal)) name = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), name[2..]);
        if (Path.IsPathFullyQualified(name)) return Directory.Exists(name) && !TooWide(name) ? [Path.GetFullPath(name)] : [];
        var steps = Regex.Split(name, @"\s*[/\\]\s*").Where(p => p.Length > 0).ToArray();
        // "invoices in downloads" is said the other way round.
        if (steps.Length == 1 && Regex.Match(name, @"^(?<a>.+?)(?: folder)? (?:in|inside|under|on) (?:my |the )?(?<b>.+)$", RegexOptions.IgnoreCase) is { Success: true } m) steps = [m.Groups["b"].Value, m.Groups["a"].Value];
        if (steps.Length is 0 or > 6 || steps.Any(p => p is "." or "..")) return [];
        var all = roots.Where(Directory.Exists).ToList();
        List<string> at = Known(steps[0], all) is { } known ? [known] : Below(all, steps[0], seconds);
        foreach (var step in steps.Skip(1)) at = Below(at, step, seconds);
        return [.. at.Where(p => !TooWide(p))];
    }
    static string? Known(string name, List<string> roots)
    {
        name = name.ToLowerInvariant();
        // A root of that name first: that is also how a test keeps to its own.
        if (roots.Find(r => Same(Path.GetFileName(Path.TrimEndingDirectorySeparator(r)), name)) is { } r1) return r1;
        if (Environment.GetEnvironmentVariable("RAPTRA_PLACES") is { Length: > 0 }) return null;
        return Handed.Folder(name switch { "download" => "downloads", "my documents" => "documents", "photos" or "images" => "pictures", _ => name });
    }
    static bool Same(string a, string b) => Words(a).SequenceEqual(Words(b)) && Words(a).Count > 0;
    static List<string> Words(string s) => [.. Regex.Matches(s.ToLowerInvariant().Normalize(), @"[\p{L}\p{M}]+|\p{N}+").Select(m => m.Value)];
    static List<string> Below(List<string> roots, string name, double seconds)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var rows = new Queue<(string Folder, int Deep)>(roots.Select(r => (r, 0)));
        List<(string Path, int Deep, bool Exact)> found = [];
        var want = Words(name);
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (want.Count > 0 && rows.TryDequeue(out var at) && clock.Elapsed.TotalSeconds < seconds && seen.Count < 40_000)
        {
            if (!seen.Add(at.Folder) || found.Exists(f => f.Exact && f.Deep < at.Deep)) continue;
            try
            {
                foreach (var d in new DirectoryInfo(at.Folder).EnumerateDirectories("*", options))
                {
                    if (d.Name[0] == '.' || d.LinkTarget is not null || Skip.Contains(d.Name.ToLowerInvariant())) continue;
                    if (Same(d.Name, name)) found.Add((d.FullName, at.Deep, true)); else if (want.All(Words(d.Name).Contains)) found.Add((d.FullName, at.Deep, false));
                    if (at.Deep < 6) rows.Enqueue((d.FullName, at.Deep + 1));
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        var best = found.Exists(f => f.Exact) ? found.Where(f => f.Exact).ToList() : found;
        return best.Count == 0 ? [] : [.. best.Where(f => f.Deep == best.Min(x => x.Deep)).Select(f => f.Path)];
    }
    /// A whole disk, the system, or everything of a user is no folder to send a pack through.
    static bool TooWide(string path)
    {
        var p = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (Path.GetPathRoot(p) is { } root && Path.TrimEndingDirectorySeparator(root).Equals(p, StringComparison.OrdinalIgnoreCase)) return true;
        string[] own = [Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)];
        return own.Any(o => o.Length > 3 && (p.Equals(o, StringComparison.OrdinalIgnoreCase) || !o.Equals(own[0], StringComparison.OrdinalIgnoreCase) && p.StartsWith(o + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            && !(Environment.GetEnvironmentVariable("RAPTRA_PLACES") is { Length: > 0 } test && p.StartsWith(Path.GetFullPath(test), StringComparison.OrdinalIgnoreCase));
    }
}
