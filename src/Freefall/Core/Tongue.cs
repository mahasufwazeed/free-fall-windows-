using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Freefall.Core;

/// The language somebody talks to Freefall in, and Freefall's own short sentences in that language. What a model says is
/// asked for in it (freefall_windows_tongue.py). The words come from the list the phone uses, too: tongues.txt.
public static partial class Tongue
{
    sealed record Lists(Dictionary<string, (string Name, string Tag)> Names, Dictionary<string, (HashSet<string> Whole, string[] Begins)> Words, Dictionary<string, HashSet<string>> Latin,
        Dictionary<string, string> Answers, Dictionary<string, Dictionary<string, string>> Said);
    static readonly Lazy<Lists> All = new(Load);
    static Lists Load()
    {
        var o = new Lists([], [], [], [], []);
        using var r = new StreamReader(typeof(Tongue).Assembly.GetManifestResourceStream("tongues.txt")!, Encoding.UTF8);
        Dictionary<string, string>? of = null;
        while (r.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            if (line.StartsWith("= ")) { of = o.Said[Bare(line[2..])] = []; continue; }
            var p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            switch (p[0])
            {
                case "name": o.Names[p[1]] = (p[2], p[4]); break;
                case "words":
                    var (whole, begins) = o.Words.TryGetValue(p[1], out var had) ? had : ([], []);
                    foreach (var w in p.Skip(2).Where(w => w[^1] != '*')) whole.Add(Low(w));
                    o.Words[p[1]] = (whole, [.. begins, .. p.Skip(2).Where(w => w[^1] == '*').Select(w => Low(w[..^1]))]);
                    break;
                case "latin": o.Latin[p[1]] = [.. p.Skip(2)]; break;
                case "answer": foreach (var a in string.Join(' ', p.Skip(3)).Split('|')) o.Answers.TryAdd(Low(a), p[1] switch { "now" => "do it now", var x => x }); break;
                default: of![p[0]] = line[(p[0].Length + 1)..]; break;
            }
        }
        return o;
    }
    static string Low(string s) => s.Normalize(NormalizationForm.FormC).ToLowerInvariant().Replace('’', '\'').Replace("\u200c", "").Replace("\u200d", "");
    static string Bare(string s) => s.Trim().TrimEnd('.', '।');

    public static bool Knows(string? code) => code is not null && All.Value.Names.ContainsKey(code);
    /// As the model knows it: "Tamil".
    public static string Name(string code) => All.Value.Names.TryGetValue(code, out var n) ? n.Name : "English";
    public static string Tag(string code) => All.Value.Names.TryGetValue(code, out var n) ? n.Tag : "en-GB";

    /// "हाँ", "sí", "lass es": what the user means by it, in the words Quick knows. Tamil has its own table.
    public static string? Answer(string said) => All.Value.Answers.GetValueOrDefault(Regex.Replace(Low(said), @"[\s,.!¡?¿।]+", " ").Trim());

    static string? Script(char c) => c switch
    {
        >= '\u0B80' and <= '\u0BFF' => "ta", >= '\u0900' and <= '\u097F' => "hi", >= '\u0C00' and <= '\u0C7F' => "te", >= '\u0D00' and <= '\u0D7F' => "ml", >= '\u0C80' and <= '\u0CFF' => "kn",
        >= '\u0980' and <= '\u09FF' => "bn", >= '\u0A80' and <= '\u0AFF' => "gu", >= '\u0A00' and <= '\u0A7F' => "pa", >= '\u0D80' and <= '\u0DFF' => "si", >= '\u0E00' and <= '\u0E7F' => "th",
        (>= '\u0600' and <= '\u06FF') or (>= '\u0750' and <= '\u077F') or (>= '\uFB50' and <= '\uFEFC') => "ar", >= '\u0400' and <= '\u04FF' => "ru", >= '\u0590' and <= '\u05FF' => "he", >= '\u0370' and <= '\u03FF' => "el",
        >= '\u3040' and <= '\u30FF' => "ja", (>= '\uAC00' and <= '\uD7AF') or (>= '\u1100' and <= '\u11FF') => "ko", >= '\u4E00' and <= '\u9FFF' => "zh", _ => null,
    };
    static readonly string[] Others = ["es", "fr", "de", "it", "pt", "nl", "tr", "id", "vi", "pl"];

    static bool Has(string code, string word) => All.Value.Words.TryGetValue(code, out var l) && (l.Whole.Contains(word) || l.Begins.Any(word.StartsWith));

    /// The language of a request. Names, and what stands in quotes to be typed, do not count. `before`: the language until
    /// now, for a word or two that could be any.
    public static string Of(string said, string before = "en")
    {
        var s = Regex.Replace(Low(said), "[“\"«][^”\"»]*[”\"»]|https?://\\S+", " ");
        var words = Word().Matches(s).Select(m => m.Value).ToList();
        if (words.Count == 0) return before;
        var native = words.Select(w => w.Select(Script).FirstOrDefault(x => x is not null)).Where(x => x is not null).GroupBy(x => x!).OrderByDescending(g => g.Count()).FirstOrDefault();
        var latin = words.Where(w => w.All(c => Script(c) is null)).ToList();
        var english = latin.Count(w => Has("en", w));
        if (native is not null)
        {
            var code = native.Any(x => x == "ja") || words.Any(w => w.Any(c => Script(c) == "ja")) ? "ja" : native.Key;
            var own = words.Where(w => w.Any(c => Script(c) == native.Key)).ToList();
            if (code == "hi" && own.Count(w => Has("mr", w)) > own.Count(w => Has("hi", w))) code = "mr";
            if (code == "ar") code = s.Any(c => "ٹڈڑںےہھ".Contains(c)) ? "ur" : s.Any(c => "پچژگک".Contains(c)) ? "fa" : "ar";
            if (code == "ru" && s.Any(c => "іїєґ".Contains(c))) code = "uk";
            // “Search for இளையராஜா songs” is English, “next song play பண்ணு” is Tamil: a name decides nothing, a verb does.
            return own.Any(w => Has(code, w)) || english < own.Count ? code : "en";
        }
        foreach (var (code, list) in All.Value.Latin)
            if (latin.Count(list.Contains) is > 0 and var n && n >= latin.Count(w => Has("en", w) && !list.Contains(w))) return code;
        if (Tamil.Is(s)) return "ta";
        var best = Others.Select(c => (Code: c, N: latin.Count(w => Has(c, w)))).MaxBy(x => x.N);
        if (best.N > english || best.N > 0 && best.N == english && s.Any(c => c > 0x7F && char.IsLetter(c))) return best.Code;
        return english > 0 || latin.Count > 2 ? "en" : before;
    }
    [GeneratedRegex(@"[\p{L}\p{M}]+(?:'[\p{L}\p{M}]+)*")] private static partial Regex Word();

    /// One of Freefall's own texts in the user's language. What is not known stays as it is: names, numbers, and
    /// everything a model or the user wrote.
    public static string Put(string text, string code)
    {
        if (code == "en" || text.Length == 0) return text;
        if (text.Contains('\n')) return string.Join('\n', text.Split('\n').Select(l => Put(l, code)));
        if (Whole(text, code) is { } whole) return whole;
        // Several sentences: those that are known.
        var parts = Regex.Split(text, @"(?<=[.?!])\s+(?=[A-Z“])");
        return parts.Length < 2 ? text : string.Join(' ', parts.Select(p => Whole(p, code) is { } t ? t.Length > 0 && char.IsLetter(t[^1]) | char.GetUnicodeCategory(t[^1]) == UnicodeCategory.NonSpacingMark && p[^1] == '.' ? t + "." : t : p));
    }
    static string? Whole(string text, string code)
    {
        var t = Bare(text);
        if (code == "ta" && InTamil(t) is { } own) return own;
        return All.Value.Said.TryGetValue(t, out var of) && of.TryGetValue(code, out var said) ? text.Trim().EndsWith('.') ? said : Bare(said) : null;
    }
}
