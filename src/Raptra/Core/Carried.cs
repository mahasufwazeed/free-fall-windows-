using System.IO;
using System.Text.RegularExpressions;

namespace Raptra.Core;

/// "Send this to my phone": what of this PC goes there. A clear order needs no model. Whatever is not found here is for the
/// model, which can look for it, select it and give the same order.
public static partial class Carried
{
    /// Carries it: what it is (as `Read` says it) and the window it is about. Null: there is nothing like that. The app sets it.
    public static volatile Func<string, nint, string?>? Out;

    const RegexOptions R = RegexOptions.CultureInvariant;
    static Regex Rx(string s) => new($"^(?:{s})$", R);
    const string Send = "(?:send|share|beam|transfer|copy|put|push|move|get|forward|drop)", The = "(?:the |my |this |that |these |those |a |an |all )?",
        Thing = "(?:files?|photos?|pictures?|images?|videos?|films?|documents?|pdfs?|items?)", Last = "(?:last|latest|newest|most recent)";
    static readonly Regex To = Rx($"{Send} (?<x>.+?) (?:over )?(?:to|on|onto|with) (?:my |the )?(?:phone|mobile|cell ?phone|mobile phone|smart ?phone|i ?phone|android(?: phone)?|tablet|i ?pad)"),
        ToFirst = Rx($"{Send} (?:my |the )?(?:phone|mobile|i ?phone) (?<x>.+)"), Me = Rx("(?:send|give|get|pass|show|share with) me (?<x>.+)|send (?<y>.+) (?:to me|here|over)"),
        Picked = Rx($"it|this|that|them|these|those|(?:the |my |this |that |these |those )?(?:selected |marked |highlighted )?{Thing}|(?:the |my )?selection|what (?:is|i have|i've|i) selected"),
        Screen = Rx($"{The}(?:screen ?shot|picture|photo|image|snapshot) of {The}(?:screen|display|monitor)|{The}screen ?shot|{The}screen|what is on {The}screen"),
        Copied = Rx($"{The}clipboard|{The}copied (?:text|link|file|picture|image)|what (?:i|i've|i have)(?: just)? copied|what(?:'s| is) (?:on|in) {The}clipboard"),
        Loaded = Rx($"{The}{Last} (?:download|downloaded file)|what i(?: just)? downloaded"),
        Path = new(@"^(?:[a-z]:[\\/]|\\\\[^\\]|/(?:users|volumes|home|private|tmp)/)", R | RegexOptions.IgnoreCase),
        /// Not one thing, but a job.
        Job = new(@"\b(?:and|then|from|about|after|before|until|which|if|that|so|because|when|every|each|into|message|messages|email|mail|text me|sms|notification|reminder)\b", R);

    /// What goes to the phone: "picked", "screen", "copied", "find …" or "path …". `s` in small letters, `said` as it was said.
    /// `phone`: it was said there, so "me" is the phone. Null: that is no such order.
    public static string? Read(string s, string said, bool phone)
    {
        var x = To.Match(s) is { Success: true } a ? a.Groups["x"] : ToFirst.Match(s) is { Success: true } b ? b.Groups["x"] : null;
        var me = x is null && phone;
        if (me) x = Me.Match(s) is { Success: true } m ? m.Groups["x"].Success ? m.Groups["x"] : m.Groups["y"] : null;
        if (x is null) return null;
        var what = x.Value.Trim(' ', '"', '“', '”', '\'');
        if (Path.IsMatch(what)) return "path " + (said.IndexOf(what, StringComparison.OrdinalIgnoreCase) is >= 0 and var i ? said.Substring(i, what.Length) : what);
        if (Screen.IsMatch(what)) return me && s.StartsWith("show", StringComparison.Ordinal) ? null : "screen";
        if (Copied.IsMatch(what)) return "copied";
        if (Loaded.IsMatch(what)) return "find newest download";
        if (Picked.IsMatch(what)) return "picked";
        what = Regex.Replace(what, "^(?:the |my |a |an |this |that )+", "");
        if (what.Length is 0 or > 90 || what.Split(' ').Length > 9 || Job.IsMatch(what)) return null;
        // "Give me the weather" is no file. With "me" it has to say that it is one.
        return !me || Asked(what) is { Ends.Count: > 0 } || Regex.IsMatch(what, $@"\b(?:{Thing}|download)\b") ? "find " + what : null;
    }

    /// For the step list, the answer and the log.
    public static string Said(string what) => what switch
    {
        "picked" => "what is selected", "screen" => "a picture of the screen", "copied" => "what you copied", _ when what.StartsWith("path ", StringComparison.Ordinal) => System.IO.Path.GetFileName(what[5..].TrimEnd('/', '\\')),
        "find newest download" => "the newest download", _ => $"“{what[(what.IndexOf(' ') + 1)..]}”",
    };

    // Looking for it by its name

    static readonly Dictionary<string, string[]> Kinds = new()
    {
        ["pdf pdfs"] = [".pdf"], ["photo photos picture pictures image images"] = [".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp", ".heic", ".tif", ".tiff"], ["video videos film films movie recording"] = [".mp4", ".mov", ".mkv", ".avi", ".wmv", ".m4v", ".webm"],
        ["document documents word doc docs letter"] = [".docx", ".doc", ".odt", ".rtf", ".pdf", ".txt", ".md", ".pages"], ["excel spreadsheet table sheet workbook"] = [".xlsx", ".xls", ".xlsm", ".csv", ".ods", ".numbers"],
        ["powerpoint presentation slides deck"] = [".pptx", ".ppt", ".odp", ".key"], ["song music audio sound mp3"] = [".mp3", ".m4a", ".wav", ".flac", ".ogg", ".aac"], ["zip archive"] = [".zip", ".rar", ".7z"], ["screenshot screenshots"] = [".png", ".jpg"],
    };
    static readonly Dictionary<string, string[]> Kind = Kinds.SelectMany(k => k.Key.Split(' ').Select(w => (w, k.Value))).ToDictionary(k => k.w, k => k.Value);
    static readonly HashSet<string> Known = [.. Kinds.Values.SelectMany(k => k)], Filler = ["the", "my", "a", "an", "file", "files", "called", "named", "of", "for", "with", "name", "one", "newest", "latest", "last", "recent", "most", "download", "downloads", "downloaded"],
        Never = [".lnk", ".url", ".tmp", ".crdownload", ".part", ".partial", ".ini", ".download"], Skip = ["node_modules", "library", "appdata", "$recycle.bin", "__pycache__", "venv"];
    sealed record Wish(List<string> Names, List<string> Kinds, List<string> Ends, bool Newest, bool Loads, bool File);
    static List<string> Words(string s) => [.. Regex.Matches(s.ToLowerInvariant().Normalize(), @"[\p{L}\p{M}]+|\p{N}+").Select(m => m.Value)];
    static Wish Asked(string what)
    {
        what = what.ToLowerInvariant();
        var ends = new List<string>();
        // "budget.xlsx" says its kind itself.
        if (Regex.Match(what, @"\.([a-z0-9]{2,5})$") is { Success: true } e && (Known.Contains(e.Value) || e.Value is ".exe" or ".apk" or ".json" or ".xml" or ".html" or ".epub" or ".ics" or ".vcf")) { ends.Add(e.Value); what = what[..e.Index]; }
        var all = Words(what);
        var kinds = ends.Count > 0 ? [] : all.Where(Kind.ContainsKey).ToList();
        if (kinds.Count > 0) ends.AddRange(kinds.SelectMany(k => Kind[k]).Distinct());
        return new([.. all.Where(w => !Filler.Contains(w) && !kinds.Contains(w))], kinds, ends, all.Any(w => w is "newest" or "latest" or "last" or "recent"), all.Any(w => w.StartsWith("download")), all.Any(w => w is "file" or "files") || ends.Count > 0);
    }

    /// The files that are meant, the best first. More than one: the user has to say which. None: nothing here is meant for sure.
    /// Folders that are near come before deep ones, and after `seconds` what was found counts.
    public static List<string> Find(string what, IEnumerable<string> roots, string? downloads = null, double seconds = 6)
    {
        var wish = Asked(what);
        if (wish.Names.Count == 0 && !wish.Newest) return [];
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var found = new List<(string Path, int Fit, DateTime At)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rows = new Queue<(string Folder, int Deep)>((wish.Loads && downloads is not null ? [downloads] : roots).Where(Directory.Exists).Select(f => (System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(f)), 0)));
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
        while (rows.TryDequeue(out var at) && clock.Elapsed.TotalSeconds < seconds && seen.Count < 40_000)
        {
            if (!seen.Add(at.Folder)) continue;
            try
            {
                foreach (var f in new DirectoryInfo(at.Folder).EnumerateFileSystemInfos("*", options))
                {
                    if (f is DirectoryInfo d) { if (at.Deep < 10 && !Skip.Contains(d.Name.ToLowerInvariant()) && d.Name[0] != '.' && d.LinkTarget is null) rows.Enqueue((d.FullName, at.Deep + 1)); continue; }
                    if (Fits(wish, f.Name) is > 0 and var fit) found.Add((f.FullName, fit, f.LastWriteTimeUtc));
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* a folder that went away, or is not the user's */ }
        }
        if (found.Count == 0) return [];
        var best = found.Max(f => f.Fit);
        var top = found.Where(f => f.Fit == best).OrderByDescending(f => f.At).Select(f => f.Path).ToList();
        // The exact name, or a word that says it is a file. Else “send my location” would find the file “Location services.txt”.
        if (best < 4 && !wish.File && !wish.Loads && wish.Names.Count < 2) return [];
        return wish.Newest || best == 4 ? top[..1] : top;
    }
    /// 4: exactly this name. 3: every word of it. 2: every word begins so. 0: another one.
    static int Fits(Wish w, string name)
    {
        var end = System.IO.Path.GetExtension(name).ToLowerInvariant();
        if (Never.Contains(end) || name.StartsWith("~$", StringComparison.Ordinal)) return 0;
        var has = Words(System.IO.Path.GetFileNameWithoutExtension(name));
        var kind = w.Ends.Count == 0 || w.Ends.Contains(end);
        // "The presentation" can also be a PDF that is called so.
        if (!kind && !(w.Kinds.Count > 0 && w.Kinds.All(has.Contains))) return 0;
        if (w.Names.Count == 0) return kind ? 3 : 0;
        if (has.SequenceEqual(w.Names) || has.SequenceEqual([.. w.Names, .. w.Kinds]) || has.SequenceEqual([.. w.Kinds, .. w.Names])) return 4;
        return w.Names.All(has.Contains) ? 3 : w.Names.All(n => n.Length > 2 && has.Any(h => h.StartsWith(n, StringComparison.Ordinal))) ? 2 : 0;
    }

    /// Where people keep what is theirs.
    public static IEnumerable<string> Places()
    {
        // A test never looks through the user's own.
        if (Environment.GetEnvironmentVariable("RAPTRA_PLACES") is { Length: > 0 } own) return [own];
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string?[] all = [Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), FileNames.Downloads(), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), Environment.GetEnvironmentVariable("OneDrive")];
        return all.Where(p => p is { Length: > 3 } && !string.Equals(p.TrimEnd('/', '\\'), home, StringComparison.OrdinalIgnoreCase)).Select(p => p!).Distinct(StringComparer.OrdinalIgnoreCase);
    }
}
