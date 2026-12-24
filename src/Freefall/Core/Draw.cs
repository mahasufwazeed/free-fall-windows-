using System.Text;
using System.Text.RegularExpressions;

namespace Freefall.Core;

public enum DrawShape { Box, Highlight, Circle, Ellipse, Line, Arrow, Stroke, Step, Label, Card, Text, Pen, Marker, Erase, Answer }

public sealed record DrawSpec(DrawShape Shape)
{
    public int[] Nums { get; init; } = [];
    public int? Element { get; init; }
    public int? Step { get; init; }
    public string? Text { get; init; }
    public string? Id { get; init; }
    public string? Color { get; init; }
    public bool Keep { get; init; }
    public string? Icon { get; init; }
    public int? Width { get; init; }
    public int? Speed { get; init; }
    public bool Straight { get; init; }
}

public static class DrawLimits
{
    public const int MaxLabel = 120, MaxCard = 600, MaxAnswer = 4000, MaxStep = 99, MaxWidth = 24;
    public const int MinSpeed = 50, MaxSpeed = 4000, MaxOnScreen = 24, MaxKept = 8, MaxStrokePoints = 48, MaxInkMoves = 64;
    public const double LifeSeconds = 6.0;
    public static readonly Dictionary<string, string> Colors = new()
    {
        ["red"] = "#FF453A", ["orange"] = "#FF6233", ["yellow"] = "#FFD60A", ["green"] = "#30D158", ["mint"] = "#63E6E2",
        ["teal"] = "#40C8E0", ["cyan"] = "#64D2FF", ["blue"] = "#0A84FF", ["indigo"] = "#5E5CE6", ["purple"] = "#BF5AF2",
        ["pink"] = "#FF375F", ["brown"] = "#AC8E68", ["gray"] = "#8E8E93", ["white"] = "#FFFFFF", ["black"] = "#1C1C1E",
    };
}

/// Drawing lines (`box`, `arrow`, `step`, `card`, `pen`, `answer`...): never post
/// input, only paint on Freefall's own overlay.
public static partial class DrawParser
{
    public static readonly Dictionary<string, string> Aliases = new()
    {
        ["rect"] = "box", ["rectangle"] = "box", ["oval"] = "ellipse", ["polyline"] = "stroke",
        ["highlighter"] = "marker", ["badge"] = "step", ["eraser"] = "erase", ["callout"] = "card",
    };

    public static bool IsShape(string verb) => Enum.TryParse<DrawShape>(verb, true, out _) && !char.IsDigit(verb[0]);

    [GeneratedRegex(@"\b(?:enter|type|give|send|share|tell|provide|paste|input|write|re-?enter|confirm|submit|say|read out|what(?:'s| is))\b[^.\n]{0,30}?\b(?:password|passcode|passphrase|pin|(?:verification|security|one[- ]time|2fa|login|sms|authentication) code)s?\b", RegexOptions.IgnoreCase)]
    private static partial Regex SecretRequest();
    [GeneratedRegex(@"\[([^\]\n]*)\]\(([^)\n]*)\)")] private static partial Regex MdLink();
    [GeneratedRegex(@"^[A-Za-z0-9_-]{1,24}$")] private static partial Regex IdPattern();
    [GeneratedRegex(@"^#(?:[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$")] private static partial Regex HexColor();

    static bool TakesElement(DrawShape s) => s is DrawShape.Box or DrawShape.Highlight or DrawShape.Circle or DrawShape.Ellipse
        or DrawShape.Arrow or DrawShape.Step or DrawShape.Label or DrawShape.Card or DrawShape.Answer;
    static bool NeedsText(DrawShape s) => s is DrawShape.Label or DrawShape.Card or DrawShape.Text or DrawShape.Answer;
    static bool TakesLabel(DrawShape s) => s is DrawShape.Box or DrawShape.Highlight or DrawShape.Circle or DrawShape.Ellipse
        or DrawShape.Arrow or DrawShape.Step;

    static List<string> Tokens(string s)
    {
        var o = new List<string>();
        var i = 0;
        while (true)
        {
            while (i < s.Length && s[i] is ' ' or '\t' or ',' or '\n') i++;
            if (i >= s.Length) return o;
            var j = i;
            if (s[i] is '"' or '\'')
            {
                for (j = i + 1; j < s.Length && s[j] != s[i]; j++) if (s[j] == '\\') j++;
                if (j >= s.Length) throw new LineException("unterminated quoted string");
                o.Add(s[i..(j + 1)]);
                i = j + 1;
            }
            else
            {
                while (j < s.Length && !" \t\n,\"'".Contains(s[j])) j++;
                o.Add(s[i..j]);
                i = j;
            }
        }
    }

    static string CleanText(string raw, DrawShape shape)
    {
        var t = LineParser.Unquote(raw);
        var name = shape.ToString().ToLowerInvariant();
        var multi = shape is DrawShape.Card or DrawShape.Answer;
        var s = multi ? t.Trim() : string.Join(' ', t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var limit = shape switch { DrawShape.Card => DrawLimits.MaxCard, DrawShape.Answer => DrawLimits.MaxAnswer, _ => DrawLimits.MaxLabel };
        if (NeedsText(shape) && s.Length == 0) throw new LineException($"{name} needs text");
        if (s.Length > limit) throw new LineException($"{name} text longer than {limit} chars");
        if (s.Any(c => char.IsControl(c) && !(multi && c is '\n' or '\t'))) throw new LineException($"{name} text has control characters");
        s = MdLink().Replace(s, "$1");
        return SecretRequest().IsMatch(s)
            ? throw new LineException($"{name} text asks for a password or code: Freefall never asks for one on screen") : s;
    }

    public static DrawSpec Parse(string verb, string rest)
    {
        var shape = Enum.Parse<DrawShape>(verb, true);
        List<string> toks;
        if (shape == DrawShape.Answer)
        {
            if (rest.StartsWith(':')) rest = rest[1..].Trim();
            var plain = rest.Length > 0 && rest[0] is not ('"' or '\'' or '#') && !(char.IsAsciiDigit(rest[0]) || rest[0] == '-');
            toks = plain ? ["\"" + rest.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""] : Tokens(rest);
        }
        else toks = Tokens(rest);
        var i = 0;
        var spec = new DrawSpec(shape);
        if (shape == DrawShape.Step)
        {
            if (toks.Count == 0 || !LineParser.TryNumber(toks[0], out var k) || k is < 1 or > DrawLimits.MaxStep)
                throw new LineException("step needs K X Y or K #N");
            spec = spec with { Step = (int)k };
            i = 1;
        }
        var nums = new List<int>();
        if (i < toks.Count && toks[i].StartsWith('#') && int.TryParse(toks[i].AsSpan(1), out var n) && n >= 1 && toks[i].Length <= 7 && TakesElement(shape))
        {
            spec = spec with { Element = n };
            i++;
        }
        else while (i < toks.Count && LineParser.TryNumber(toks[i], out var v)) { nums.Add((int)v); i++; }
        if (i < toks.Count && LineParser.IsQuoted(toks[i]))
        {
            if (!TakesLabel(shape) && !NeedsText(shape)) throw new LineException($"{verb} takes no text");
            var text = CleanText(toks[i++], shape);
            spec = spec with { Text = text.Length == 0 ? null : text };
        }
        for (; i < toks.Count; i++) spec = Option(spec, verb, toks[i]);
        if (NeedsText(shape) && spec.Text is null) throw new LineException($"{verb} needs text");
        if (spec.Element is null) CheckGeometry(spec, verb, nums);
        return spec with { Nums = [.. nums] };
    }

    static DrawSpec Option(DrawSpec s, string verb, string o)
    {
        var eq = o.IndexOf('=');
        var key = (eq < 0 ? o : o[..eq]).ToLowerInvariant();
        var value = eq < 0 ? "" : o[(eq + 1)..];
        if (o.StartsWith('@') || (key == "id" && eq > 0))
        {
            var id = o.StartsWith('@') ? o[1..] : value;
            return IdPattern().IsMatch(id) ? s with { Id = id } : throw new LineException($"bad id '{o}': 1-24 letters, digits, - or _");
        }
        if (key == "keep" && eq < 0) return s with { Keep = true };
        if (key == "straight" && eq < 0 && s.Shape == DrawShape.Arrow) return s with { Straight = true };
        if ((key is "color" or "colour" && eq > 0) || (eq < 0 && DrawLimits.Colors.ContainsKey(key)))
        {
            var c = (eq > 0 ? value : key).ToLowerInvariant();
            if (DrawLimits.Colors.TryGetValue(c, out var hex)) return s with { Color = hex };
            if (!HexColor().IsMatch(c)) throw new LineException($"unknown color '{c}': use a name (red, orange, yellow, green, mint, teal...) or #RRGGBB");
            if (c.Length == 9 && Convert.ToInt32(c[7..], 16) < 0x40) throw new LineException($"color '{c}' is nearly invisible: alpha at least 40");
            return s with { Color = c };
        }
        if (key == "icon" && eq > 0) return s with { Icon = value };
        if (key == "width" && eq > 0)
            return LineParser.TryNumber(value, out var w) && w is >= 1 and <= DrawLimits.MaxWidth
                ? s with { Width = (int)w } : throw new LineException($"width must be 1-{DrawLimits.MaxWidth}");
        if (key == "speed" && eq > 0)
        {
            long v = value.ToLowerInvariant() switch { "slow" => 300, "normal" => 700, "fast" => 1600, _ => LineParser.TryNumber(value, out var p) ? p : 0 };
            return v is >= DrawLimits.MinSpeed and <= DrawLimits.MaxSpeed ? s with { Speed = (int)v } : throw new LineException("speed must be slow, normal, fast or 50-4000");
        }
        throw new LineException($"unknown {verb} option '{o}'");
    }

    static void CheckGeometry(DrawSpec s, string verb, List<int> n)
    {
        var c = n.Count;
        var ok = s.Shape switch
        {
            DrawShape.Box or DrawShape.Highlight or DrawShape.Ellipse => c == 4 && n[2] > 0 && n[3] > 0,
            DrawShape.Line or DrawShape.Arrow => c == 4,
            DrawShape.Circle => c == 3 && n[2] > 0,
            DrawShape.Label or DrawShape.Card or DrawShape.Text or DrawShape.Step => c == 2,
            DrawShape.Stroke => c % 2 == 0 && c is >= 4 and <= 2 * DrawLimits.MaxStrokePoints,
            DrawShape.Pen or DrawShape.Marker => c % 2 == 0 && c is >= 4 and <= 2 + 2 * DrawLimits.MaxInkMoves,
            DrawShape.Erase => (c == 0 && s.Id is not null) || c == 4,
            DrawShape.Answer => c is 0 or 2,
            _ => false,
        };
        if (!ok) throw new LineException(s.Shape switch
        {
            DrawShape.Circle => "circle needs X Y R",
            DrawShape.Line or DrawShape.Arrow => $"{verb} needs X1 Y1 X2 Y2",
            DrawShape.Label or DrawShape.Card or DrawShape.Text => $"{verb} needs X Y \"text\"",
            DrawShape.Erase => "erase needs @id or X Y W H",
            DrawShape.Stroke => "stroke needs 2-48 points: X1 Y1 X2 Y2 ...",
            DrawShape.Pen or DrawShape.Marker => $"{verb} needs X Y then 1-64 moves DX DY",
            _ => $"{verb} needs X Y W H or #N",
        });
    }
}
