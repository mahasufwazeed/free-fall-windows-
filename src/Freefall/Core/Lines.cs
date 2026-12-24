using System.Globalization;
using System.Text;

namespace Freefall.Core;

/// The command lines the brain sends in `computer.commands`: the same grammar as
/// the brain's own parser and the Mac app, so a line means here exactly what the
/// brain's safety gate checked.
public enum MouseButton { Left, Right, Middle }

public enum Verb
{
    Move, Click, Double, Drag, Scroll, Type, Press, Hold, Release, Wait,
    PressElement, TypeElement, FocusElement, Open, Copy, Draw, Clear, Point, None,
}

public sealed class LineException(string message) : Exception(message);

public sealed record Line(Verb Verb)
{
    public long X { get; init; }
    public long Y { get; init; }
    public long X2 { get; init; }
    public long Y2 { get; init; }
    public MouseButton Button { get; init; }
    public int Count { get; init; } = 1;
    public string Text { get; init; } = "";
    public IReadOnlyList<string> Keys { get; init; } = [];
    public int Ms { get; init; }
    public int N { get; init; }
    public DrawSpec? Draw { get; init; }
    public string Word { get; init; } = "";

    public bool IsElement => Verb is Verb.PressElement or Verb.TypeElement or Verb.FocusElement;
    public bool IsOverlay => Verb is Verb.Draw or Verb.Clear or Verb.Point;
    public bool PostsInput => Verb is not (Verb.None or Verb.Wait) && !IsOverlay;

    /// The frame-pixel point a pointer line acts on.
    public (long X, long Y)? At => Verb switch
    {
        Verb.Move or Verb.Click or Verb.Double or Verb.Drag or Verb.Scroll or Verb.Point => (X, Y),
        _ => null,
    };
}

public static class LineParser
{
    public const int MaxTypeChars = 2000, MaxWaitMs = 10_000, MaxOpenChars = 200, MaxElement = 100_000;

    static bool IsWord(char c) => char.IsLetterOrDigit(c) || c == '_';
    /// Every space the brain also counts as one, such as the wide space of Chinese and Japanese text.
    static bool IsSpace(char c) => char.IsWhiteSpace(c) || c is >= '\x1c' and <= '\x1f';
    static string Trimmed(string s)
    {
        int a = 0, b = s.Length;
        while (a < b && IsSpace(s[a])) a++;
        while (b > a && IsSpace(s[b - 1])) b--;
        return s[a..b];
    }
    static string[] Tokens(string s) => string.Concat(s.Select(c => IsSpace(c) || c == ',' ? ' ' : c > 127 && char.IsDigit(c) ? (char)('0' + (int)char.GetNumericValue(c)) : c)).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// A whole or decimal number in the 32-bit range, rounded half to even. No exponents.
    public static bool TryNumber(string t, out long value)
    {
        value = 0;
        var u = t.StartsWith('-') ? t[1..] : t;
        var dot = u.IndexOf('.');
        var whole = dot < 0 ? u : u[..dot];
        var part = dot < 0 ? "0" : u[(dot + 1)..];
        if (whole.Length == 0 || part.Length == 0 || !whole.All(char.IsAsciiDigit) || !part.All(char.IsAsciiDigit)) return false;
        if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return false;
        if (d < int.MinValue || d > int.MaxValue) return false;
        value = (long)Math.Round(d, MidpointRounding.ToEven);
        return true;
    }

    static long Int(string[] toks, int i)
    {
        if (i >= toks.Length) throw new LineException("missing number");
        return TryNumber(toks[i], out var v) ? v : throw new LineException("not a number");
    }

    public static bool IsQuoted(string s) => s.Length >= 2 && s[0] is '"' or '\'' && s.Length >= 2 && s[0] == s[^1];

    /// Quoted text (with \\ \" \' \n \t escapes) or the text as written. An unknown
    /// escape stays as it is, so what is typed is exactly what the brain checked.
    public static string Unquote(string raw)
    {
        var s = raw.Trim();
        if (s.Length == 0 || s[0] is not ('"' or '\'')) return s;
        bool escaped = false, closed = false;
        foreach (var c in s.AsSpan(1))
        {
            if (!escaped && c == s[0]) { closed = true; break; }
            escaped = !escaped && c == '\\';
        }
        if (!closed) throw new LineException("unterminated string");
        if (!IsQuoted(s)) return s;
        var o = new StringBuilder(s.Length);
        for (var i = 1; i < s.Length - 1; i++)
        {
            if (s[i] != '\\') { o.Append(s[i]); continue; }
            if (i + 1 >= s.Length - 1) { o.Append('\\'); break; }
            var c = s[++i];
            switch (c)
            {
                case 'n': o.Append('\n'); break;
                case 't': o.Append('\t'); break;
                case '"' or '\'' or '\\': o.Append(c); break;
                default: o.Append('\\').Append(c); break;
            }
        }
        return o.ToString();
    }

    static string Typed(string text)
    {
        if (text.Length == 0) throw new LineException("type needs text");
        return text.EnumerateRunes().Count() > MaxTypeChars ? throw new LineException("text too long") : text;
    }

    /// `cmd+shift+t`, `ctrl + t`, `cmd++` (cmd and "+").
    static string[] Combo(string rest)
    {
        if (!rest.Contains('+'))
            return Tokens(rest) is [var k, ..] ? [k.ToLowerInvariant()] : throw new LineException("missing key");
        var text = string.Concat(rest.Where(c => !IsSpace(c))).ToLowerInvariant();
        var keys = text.Split('+').ToList();
        if (text.EndsWith("++")) { keys.RemoveRange(keys.Count - 2, 2); keys.Add("+"); }
        if (keys.Any(k => k.Length == 0)) throw new LineException("empty key in combo");
        return [.. keys];
    }

    static string Canonical(string v) => v switch
    {
        "doubleclick" or "double_click" or "dblclick" => "double",
        "rightclick" or "right_click" => "click",
        "mouse_move" or "hover" => "move",
        "key" or "hotkey" or "keypress" => "press",
        "sleep" => "wait",
        "finish" => "done",
        "write" => "type",
        "point_at" => "point",
        _ => DrawParser.Aliases.GetValueOrDefault(v, v),
    };

    public static Line Parse(string raw, int width = 0, int height = 0)
    {
        var line = Trimmed(raw);
        var end = 0;
        while (end < line.Length && (char.IsAsciiLetter(line[end]) || line[end] == '_')) end++;
        var word = line[..end];
        var rest = line[end..];
        if (rest.Length > 0 && IsWord(rest[0]))
            throw new LineException($"unknown verb {line.Split(' ')[0]}");
        var lower = word.ToLowerInvariant();
        var right = lower is "rightclick" or "right_click";
        var verb = Canonical(lower);
        rest = Trimmed(rest);
        if (verb == "focus" || (verb is "press" or "click" or "type" && rest.StartsWith('#')))
            return Element(verb, right, rest);
        var quoted = rest.StartsWith(':') ? rest[1..] : rest;
        var t = Tokens(rest);
        switch (verb)
        {
            case "move": return new(Verb.Move) { X = Int(t, 0), Y = Int(t, 1) };
            case "point":
                return new(Verb.Point) { X = Int(t, 0), Y = Int(t, 1), Text = Label(rest) };
            case "click":
            {
                var (button, count) = (right ? MouseButton.Right : MouseButton.Left, 1);
                foreach (var o in t.Skip(2))
                    switch (o.ToLowerInvariant())
                    {
                        case "left": button = MouseButton.Left; break;
                        case "right": button = MouseButton.Right; break;
                        case "middle": button = MouseButton.Middle; break;
                        case "x1": count = 1; break;
                        case "x2": count = 2; break;
                        case "x3": count = 3; break;
                        default: throw new LineException($"unknown click option {o}");
                    }
                return new(Verb.Click) { X = Int(t, 0), Y = Int(t, 1), Button = button, Count = count };
            }
            case "double": return new(Verb.Double) { X = Int(t, 0), Y = Int(t, 1), Count = 2 };
            case "drag": return new(Verb.Drag) { X = Int(t, 0), Y = Int(t, 1), X2 = Int(t, 2), Y2 = Int(t, 3) };
            case "scroll": return new(Verb.Scroll) { X = Int(t, 0), Y = Int(t, 1), X2 = Int(t, 2), Y2 = Int(t, 3) };
            case "copy": return new(Verb.Copy) { X = Int(t, 0), Y = Int(t, 1), X2 = Int(t, 2), Y2 = Int(t, 3) };
            case "type": return new(Verb.Type) { Text = Typed(Unquote(quoted)) };
            case "press": return new(Verb.Press) { Keys = Combo(rest) };
            case "hold" or "release":
            {
                if (t.Length == 0) throw new LineException("missing key");
                var key = t[0].ToLowerInvariant();
                if (key == "mouse")
                {
                    var b = t.Length > 1 ? t[1].ToLowerInvariant() : "left";
                    if (b is not ("left" or "right" or "middle")) throw new LineException($"unknown mouse button \"{b}\"");
                    key = $"mouse_{b}";
                }
                return new(verb == "hold" ? Verb.Hold : Verb.Release) { Keys = [key] };
            }
            case "wait":
            {
                var ms = Int(t, 0);
                return ms is >= 0 and <= MaxWaitMs ? new(Verb.Wait) { Ms = (int)ms } : throw new LineException("wait out of range");
            }
            case "open":
            {
                var target = Unquote(quoted);
                if (string.IsNullOrWhiteSpace(target) || target.Length > MaxOpenChars || target.Any(char.IsControl))
                    throw new LineException("open needs an app or folder name");
                return new(Verb.Open) { Text = target.Trim() };
            }
            case "clear": return new(Verb.Clear);
            case "inspect" or "say" or "done" or "note" or "task": return new(Verb.None) { Word = verb };
            case "": throw new LineException("empty line");
        }
        if (DrawParser.IsShape(verb)) return new(Verb.Draw) { Draw = DrawParser.Parse(verb, rest) };
        throw new LineException($"unknown verb {verb}");
    }

    static string Label(string rest)
    {
        var q = rest.IndexOfAny(['"', '\'']);
        if (q < 0) return "";
        try { return Unquote(rest[q..]); } catch (LineException) { return ""; }
    }

    /// `press #N`, `click #N`, `type #N "text"`, `focus #N`.
    static Line Element(string verb, bool right, string rest)
    {
        if (!rest.StartsWith('#')) throw new LineException("missing #N");
        var i = 1;
        while (i < rest.Length && char.IsAsciiDigit(rest[i])) i++;
        var tail = rest[i..];
        if (!int.TryParse(rest.AsSpan(1, i - 1), out var n) || n is < 1 or > MaxElement || (tail.Length > 0 && IsWord(tail[0])))
            throw new LineException("bad element id");
        tail = tail.Trim();
        if (verb == "type")
            return IsQuoted(tail)
                ? new(Verb.TypeElement) { N = n, Text = Typed(Unquote(tail)) }
                : throw new LineException("type #N needs quoted text");
        if (right || tail.Length > 0) throw new LineException($"{verb} #N takes no options");
        return new(verb == "focus" ? Verb.FocusElement : Verb.PressElement) { N = n };
    }

    /// A line for logs and history: typed text is never written down.
    public static string Redacted(string line)
    {
        try
        {
            var l = Parse(line);
            return l.Verb switch
            {
                Verb.Type => $"type ({l.Text.EnumerateRunes().Count()} characters)",
                Verb.TypeElement => $"type #{l.N} ({l.Text.EnumerateRunes().Count()} characters)",
                _ => line.Trim(),
            };
        }
        catch (LineException) { return line.TrimStart().StartsWith("type", StringComparison.OrdinalIgnoreCase) ? "type (text hidden)" : line.Trim(); }
    }
}
