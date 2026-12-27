using System.Globalization;
using System.Text.RegularExpressions;

namespace Freefall.Core;

/// Numbers as they are said, sums and units: "what is fifteen percent of 240", "5 miles in kilometres". Worked out here,
/// without a model.
public static class Reckon
{
    const RegexOptions R = RegexOptions.CultureInvariant;
    static readonly CultureInfo C = CultureInfo.InvariantCulture;
    static readonly Dictionary<string, int> Small = new()
    {
        ["zero"] = 0, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["ten"] = 10, ["eleven"] = 11, ["twelve"] = 12, ["thirteen"] = 13, ["fourteen"] = 14,
        ["fifteen"] = 15, ["sixteen"] = 16, ["seventeen"] = 17, ["eighteen"] = 18, ["nineteen"] = 19, ["twenty"] = 20, ["thirty"] = 30, ["forty"] = 40, ["fourty"] = 40, ["fifty"] = 50, ["sixty"] = 60, ["seventy"] = 70, ["eighty"] = 80, ["ninety"] = 90,
    };
    static readonly Dictionary<string, long> Big = new() { ["hundred"] = 100, ["thousand"] = 1000, ["million"] = 1_000_000, ["billion"] = 1_000_000_000 };

    /// "two hundred and forty minutes" is "240 minutes". Words that are no numbers stay as they are.
    public static string Digits(string s)
    {
        var w = Regex.Replace(s.ToLowerInvariant(), "(?<=[a-z])-(?=[a-z])", " ").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var o = new List<string>();
        for (var i = 0; i < w.Length;)
        {
            var mark = w[i].Length > 0 && w[i][^1] is ',' or ':' ? w[i][^1..] : "";
            if (!Small.ContainsKey(w[i].TrimEnd(',', ':')) && !(w[i] == "a" && i + 1 < w.Length && Big.ContainsKey(w[i + 1].TrimEnd(',')))) { o.Add(w[i++]); continue; }
            long all = 0, part = 0;
            var last = 100; // what the word before was worth: after "twenty" comes "five", not "thirty"
            var any = false;
            for (mark = ""; i < w.Length && mark.Length == 0; i++)
            {
                var x = w[i].TrimEnd(',', ':');
                if (x == "a" && !any) { part = 1; any = true; last = 0; }
                else if (Small.TryGetValue(x, out var n) && (n < 10 ? last >= 20 : n < 100 && last >= 100)) { part += n; last = n; any = true; }
                else if (x == "hundred" && any && part is > 0 and < 100) { part *= 100; last = 100; }
                else if (x != "hundred" && Big.TryGetValue(x, out var b) && any) { all += part * b; part = 0; last = 100; }
                else if (x == "and" && any && last == 100 && i + 1 < w.Length && Small.ContainsKey(w[i + 1].TrimEnd(',', ':')) && (part >= 100 || all > 0)) continue;
                else break;
                mark = w[i][x.Length..];
            }
            var text = (all + part).ToString(C);
            // "three point five"
            if (mark.Length == 0 && i + 1 < w.Length && w[i] == "point" && Small.TryGetValue(w[i + 1].TrimEnd(','), out var d1) && d1 < 10)
            {
                text += ".";
                for (i++; i < w.Length && Small.TryGetValue(w[i].TrimEnd(','), out var d) && d < 10; i++) text += d;
            }
            o.Add(text + mark);
        }
        return string.Join(' ', o);
    }

    static readonly (string Names, string Shown, string Kind, double Per, double From)[] Units =
    [
        ("millimet(?:er|re)s?|mm", "mm", "length", 0.001, 0), ("centimet(?:er|re)s?|cm", "cm", "length", 0.01, 0), ("kilomet(?:er|re)s?|km", "km", "length", 1000, 0), ("met(?:er|re)s?|m", "m", "length", 1, 0),
        ("inch(?:es)?", "inches", "length", 0.0254, 0), ("feet|foot|ft", "feet", "length", 0.3048, 0), ("yards?", "yards", "length", 0.9144, 0), ("miles?", "miles", "length", 1609.344, 0),
        ("kilograms?|kilos?|kgs?", "kg", "weight", 1, 0), ("milligrams?|mg", "mg", "weight", 1e-6, 0), ("grams?|g", "g", "weight", 0.001, 0), ("pounds?|lbs?", "pounds", "weight", 0.45359237, 0), ("ounces?|oz", "ounces", "weight", 0.028349523125, 0), ("tons?|tonnes?", "tonnes", "weight", 1000, 0),
        ("millilit(?:er|re)s?|ml", "ml", "volume", 0.001, 0), ("lit(?:er|re)s?|l", "litres", "volume", 1, 0), ("gallons?", "gallons (US)", "volume", 3.785411784, 0), ("cups?", "cups (US)", "volume", 0.2365882365, 0),
        ("(?:degrees? )?(?:celsius|centigrade)|°c", "°C", "heat", 1, 0), ("(?:degrees? )?fahrenheit|°f", "°F", "heat", 5 / 9.0, 32),
        ("seconds?", "seconds", "time", 1, 0), ("minutes?", "minutes", "time", 60, 0), ("hours?", "hours", "time", 3600, 0), ("days?", "days", "time", 86400, 0), ("weeks?", "weeks", "time", 604800, 0),
        ("kilobytes?|kb", "KB", "data", 1e3, 0), ("megabytes?|mb", "MB", "data", 1e6, 0), ("gigabytes?|gb", "GB", "data", 1e9, 0), ("terabytes?|tb", "TB", "data", 1e12, 0),
    ];
    static readonly Regex Convert1 = new(@"^(?:convert |change )?(?<n>-?\d[\d,]*(?:\.\d+)?) ?(?<a>[a-z°][a-z° ]*?) (?:in|to|into|as) (?<b>[a-z°][a-z° ]*)$", R), Convert2 = new(@"^how many (?<b>[a-z°][a-z° ]*?) (?:are |is )?(?:there )?in (?<n>-?\d[\d,]*(?:\.\d+)?|an?) ?(?<a>[a-z°][a-z° ]*)$", R),
        Asks = new(@"^(?:what(?:'s| is| are)|how much (?:is|are)|calculate|compute|work out|solve)\s+", R);

    static string Say(double v) => Math.Abs(v) >= 1e15 || (v != 0 && Math.Abs(v) < 1e-6) ? v.ToString("0.######e+0", C) : Math.Round(v, Math.Abs(v) >= 1000 ? 2 : Math.Abs(v) >= 1 ? 4 : 6).ToString("#,##0.######", C);

    /// The answer as one line, "15 × 7 = 105", or null when it is not a sum.
    public static string? Answer(string said)
    {
        var s = Digits(said.Trim().TrimEnd('?', '.', '!', '=').Replace('−', '-').Replace("what's", "what is"));
        var asked = Asks.Match(s) is { Success: true } a ? a.Length : 0;
        s = s[asked..].Trim();
        if (s.Length is 0 or > 120) return null;
        if (Measured(s) is { } m) return m;
        return Sum(s, asked > 0);
    }

    static string? Measured(string s)
    {
        if ((Convert2.Match(s) is { Success: true } x ? x : Convert1.Match(s)) is not { Success: true } m) return null;
        (string Names, string Shown, string Kind, double Per, double From)? Of(string n) => Units.Where(u => Regex.IsMatch(n.Trim(), $"^(?:{u.Names})$", R)).Select(u => ((string, string, string, double, double)?)u).FirstOrDefault();
        if (Of(m.Groups["a"].Value) is not { } from || Of(m.Groups["b"].Value) is not { } to || from.Kind != to.Kind || from.Shown == to.Shown) return null;
        var n = m.Groups["n"].Value is "a" or "an" ? 1 : double.Parse(m.Groups["n"].Value.Replace(",", ""), C);
        var other = (n - from.From) * from.Per / to.Per + to.From;
        return $"{Say(n)} {Unit(from.Shown, n)} = {Say(other)} {Unit(to.Shown, other)}";
    }
    /// One mile, two miles.
    static string Unit(string shown, double n) => Math.Round(n, 6) != 1 ? shown : shown switch { "inches" => "inch", "feet" => "foot", _ => Regex.Replace(shown, @"(?<=[a-z]{3})s(?= |$)", "", R) };

    static readonly (Regex Rx, string To)[] Signs =
    [
        (new(@"(?<=\d),(?=\d{3}\b)", R), ""), (new(@"\b(?:multiplied by|times)\b|(?<=\d) ?[x×] ?(?=\d)", R), " * "), (new(@"\b(?:divided by|over)\b|÷", R), " / "), (new(@"\bplus\b", R), " + "), (new(@"\bminus\b|\bless\b", R), " - "),
        (new(@"\b(?:the )?square root of\b|√", R), " sqrt "), (new(@"\b(?:to the power of|to the)\b", R), " ^ "), (new(@"\bsquared\b", R), " ^ 2 "), (new(@"\bcubed\b", R), " ^ 3 "),
        (new(@"(?:percent|per cent|%) of\b", R), " %* "), (new(@"\b(?:percent|per cent)\b", R), "%"), (new(@"\bhalf of\b", R), " 0.5 * "),
    ];
    static string? Sum(string s, bool asked)
    {
        var plain = s;
        foreach (var (rx, to) in Signs) s = rx.Replace(s, to);
        if (!Regex.IsMatch(s, @"^[\d.\s+\-*/^()%]*(?:sqrt[\d.\s+\-*/^()%]*)*$", R) || !s.Any(char.IsAsciiDigit)) return null;
        // "24/7" and a phone number are no sums, unless someone asks for them.
        var signs = Regex.Matches(s, @"%\*|[+\-*/^]|sqrt", R).Count;
        if (signs == 0 || (!asked && !Regex.IsMatch(plain, @"[a-z×÷√]|\d\s+[+\-*/^]\s+\d|\d[+*]\d", R))) return null;
        var t = Regex.Matches(s, @"\d+(?:\.\d+)?|\.\d+|%\*|sqrt|[+\-*/^()%]", R).Select(m => m.Value).ToList();
        var at = 0;
        var byZero = false;
        double? v;
        try { v = Plus(); } catch (FormatException) { return null; }
        if (at < t.Count || v is not { } r || double.IsNaN(r)) return null;
        var shown = Regex.Replace(string.Join(' ', t), @"\( ", "(").Replace(" )", ")").Replace("%*", "% of").Replace(" %", "%").Replace("*", "×").Replace("/", "÷").Replace("sqrt ", "√").Replace(" ^ ", "^");
        shown = Regex.Replace(shown, @"\d+(?:\.\d+)?", m => double.Parse(m.Value, C) is var n && n >= 10000 ? Say(n) : m.Value);
        return byZero ? "Nothing can be divided by zero" : double.IsInfinity(r) ? "That number is too large" : $"{shown} = {Say(r)}";

        string Next() => at < t.Count ? t[at] : "";
        double Plus()
        {
            var l = Times();
            while (Next() is "+" or "-")
            {
                var sign = t[at++] == "+" ? 1 : -1;
                // "200 plus 10 %" is ten percent more, as on a pocket calculator.
                var more = at + 1 < t.Count && t[at + 1] == "%" && (at + 2 >= t.Count || t[at + 2] is "+" or "-" or ")");
                l += sign * (more ? l * Times() : Times());
            }
            return l;
        }
        double Times() { var l = Power(); while (Next() is "*" or "/" or "%*") l = t[at++] switch { "*" => l * Power(), "%*" => l / 100 * Power(), _ => Over(l, Power()) }; return l; }
        double Over(double l, double r) { byZero |= r == 0; return l / r; }
        double Power() { var l = One(); if (Next() != "^") return l; at++; return Math.Pow(l, Power()); }
        double One()
        {
            var x = Next();
            at++;
            if (x == "-") return -One();
            if (x == "sqrt") return Math.Sqrt(One());
            if (x == "(") { var v = Plus(); if (Next() != ")") throw new FormatException(); at++; return v; }
            var n = double.TryParse(x, NumberStyles.AllowDecimalPoint, C, out var d) ? d : throw new FormatException();
            if (Next() == "%") { at++; return n / 100; }
            return n;
        }
    }

    /// For the voice: "15 times 7 is 105".
    public static string Aloud(string line) => Regex.Replace(line.Replace("×", " times ").Replace("÷", " divided by ").Replace("√", "the square root of ").Replace("^2", " squared").Replace("^", " to the power of ").Replace(" - ", " minus ").Replace("% of", " percent of").Replace(" = ", " is ").Replace("°C", " degrees Celsius").Replace("°F", " degrees Fahrenheit"), " {2,}", " ").Trim();
}
