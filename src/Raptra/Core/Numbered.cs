using System.Text.RegularExpressions;

namespace Raptra.Core;

/// "Show numbers": everything that can be pressed gets a number, also what has no name, and "12" presses it. For hands that
/// cannot use a mouse, for icons nobody knows the name of, and for whoever is too far away.
public static class Numbered
{
    public const int Most = 250;
    /// One thing on the screen. `Rect` in pixels of the screen.
    public sealed record Tag(int N, RectD Rect, string Role, string Name);
    /// A click with its number: how, on which one.
    public sealed record Press(string How, int N);

    const RegexOptions R = RegexOptions.CultureInvariant;
    static readonly Regex Shows = new(@"^(?:(?:show|display|put|give|turn on|switch on)(?: me| up)? )?(?:the |all |all the )?numbers(?: on)?(?: (?:on )?(?:everything|every button|all buttons|the screen|the buttons))?$|^number (?:everything|all|the buttons|every button)$", R),
        Hides = new(@"^(?:hide|remove|clear|close|no|no more|turn off|switch off|take away) (?:the |all |all the )?numbers$|^numbers (?:off|away)$", R),
        Presses = new(@"^(?:(?<h>double[ -]?click|right[ -]?click|click|press|tap|open|choose|select|pick|take)(?: on)? )?(?:the )?(?:number |no\.? ?)?(?<n>[a-z0-9 -]+)$", R);

    /// True: show them. False: take them away. Null: about something else.
    public static bool? Wish(string s) => Shows.IsMatch(s) ? true : Hides.IsMatch(s) ? false : null;

    /// One to name as an example. Somebody will say just that one, so never what deletes or sends.
    public static int Example(IReadOnlyList<Tag> tags) => (tags.LastOrDefault(t => t.N <= 12 && !Risk.Press(t.Name)) ?? tags[0]).N;

    /// "12", "click twelve", "right click number 12". Only while there are numbers to see.
    public static Press? Read(string s) => Presses.Match(s) is { Success: true } m && Count(m.Groups["n"].Value.Trim()) is { } n and > 0
        ? new(m.Groups["h"].Value is var h && h.StartsWith("double") ? "double" : h.StartsWith("right") ? "right" : "", n) : null;

    static readonly Dictionary<string, int> Small = Enumerable.Range(0, 100).ToDictionary(Quick.Words);
    /// What a recogniser makes of a number that is said alone.
    static readonly Dictionary<string, int> Heard = new() { ["to"] = 2, ["too"] = 2, ["for"] = 4, ["won"] = 1, ["ate"] = 8, ["tree"] = 3, ["sex"] = 6, ["tenth"] = 10 };
    /// "112", "one hundred and twelve", "one twelve", "a hundred", "twenty-three".
    public static int? Count(string s)
    {
        s = Regex.Replace(s.Replace('-', ' '), @"\s+", " ").Trim();
        if (s.Length is > 0 and <= 3 && s.All(char.IsAsciiDigit)) return int.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
        if (Heard.TryGetValue(s, out var h) || Small.TryGetValue(s, out h)) return h;
        if (Regex.Match(s, @"^(?<a>a|one|two|three|four|five|six|seven|eight|nine) hundred(?:(?: and)? (?<b>.+))?$", R) is { Success: true } m)
            return (m.Groups["a"].Value == "a" ? 1 : Small[m.Groups["a"].Value]) * 100 is var a && !m.Groups["b"].Success ? a : Small.TryGetValue(m.Groups["b"].Value, out var b) && b > 0 ? a + b : null;
        // "one twelve" is 112, "one two" is 12
        if (s.Split(' ') is [var x, .. var rest] && Small.TryGetValue(x, out var first) && first is > 0 and < 10 && Small.TryGetValue(string.Join(' ', rest), out var then)) return then >= 10 ? first * 100 + then : first * 10 + then;
        return null;
    }
    /// How a number is said.
    public static string Words(int n) => n < 100 ? Quick.Words(n) : $"{Quick.Words(n / 100)} hundred{(n % 100 > 0 ? $" and {Quick.Words(n % 100)}" : "")}";

    static int Rank(string role) => role switch { "button" or "checkbox" or "radio" or "field" or "combobox" or "slider" or "password" => 0, "link" or "tab" or "menuitem" => 1, "row" or "cell" => 2, _ => 3 };
    /// What gets a number, in reading order. Two that lie on each other (a link and the button in it) are one thing.
    public static List<(int I, Tag Tag)> Of(IReadOnlyList<(RectD Rect, string Role, string Name)> all)
    {
        var kept = new List<int>();
        foreach (var i in Enumerable.Range(0, all.Count).OrderBy(i => Rank(all[i].Role)).ThenBy(i => all[i].Rect.W * all[i].Rect.H))
            if (kept.All(k => !Same(all[k], all[i]))) kept.Add(i);
        // Lines of text are never quite level: what is less than half its height apart stands in one line.
        var lines = new List<(double Y, double H, List<int> In)>();
        foreach (var i in kept.OrderBy(i => all[i].Rect.Y + all[i].Rect.H / 2))
        {
            var (y, h) = (all[i].Rect.Y + all[i].Rect.H / 2, all[i].Rect.H);
            if (lines.Count > 0 && y - lines[^1].Y < Math.Max(6, Math.Min(h, lines[^1].H) / 2)) lines[^1].In.Add(i); else lines.Add((y, h, [i]));
        }
        return [.. lines.SelectMany(l => l.In.OrderBy(i => all[i].Rect.X)).Take(Most).Select((i, n) => (i, new Tag(n + 1, all[i].Rect, all[i].Role, all[i].Name)))];
    }
    static bool Same((RectD Rect, string Role, string Name) a, (RectD Rect, string Role, string Name) b)
    {
        if (a.Rect.Intersect(b.Rect) is not { } both) return false;
        double shared = both.W * both.H, small = Math.Min(a.Rect.W * a.Rect.H, b.Rect.W * b.Rect.H), large = Math.Max(a.Rect.W * a.Rect.H, b.Rect.W * b.Rect.H);
        return shared > 0.8 * large || (shared > 0.9 * small && a.Name.Length > 0 && a.Name == b.Name);
    }

    /// Where the labels go: at the upper left corner of what they stand for, and never on each other. `size`: of the label of a number.
    public static List<RectD> Labels(IReadOnlyList<Tag> tags, Func<int, (double W, double H)> size, RectD area)
    {
        var o = new List<RectD>();
        foreach (var t in tags)
        {
            var (w, h) = size(t.N);
            // On something small it would hide what it is about, so it hangs over the edge.
            double x = t.Rect.X - (t.Rect.W < 2.5 * w ? w * 0.45 : 0), y = t.Rect.Y - (t.Rect.H < 2 * h ? h * 0.45 : 0);
            RectD At(double px, double py) => new(Math.Clamp(px, area.X, Math.Max(area.X, area.Right - w)), Math.Clamp(py, area.Y, Math.Max(area.Y, area.Bottom - h)), w, h);
            var at = At(x, y);
            foreach (var (dx, dy) in (ReadOnlySpan<(double, double)>)[(0, 0), (1, 0), (0, 1), (-1, 0), (0, -1), (1, 1), (2, 0), (0, 2)])
                if (At(x + dx * (w + 1), y + dy * (h + 1)) is var c && o.TrueForAll(b => b.Intersect(c) is null)) { at = c; break; }
            o.Add(at);
        }
        return o;
    }
}
