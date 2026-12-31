using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Raptra.Core;

/// Something that has a time: a timer ("ten minutes"), an alarm ("seven o'clock") or a reminder ("call mum at five").
public sealed class Alarm
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    /// timer, alarm or reminder, or watch: something the user waited for has happened
    public string Kind { get; set; } = "timer";
    /// What the reminder is about, or the name of the timer.
    public string Text { get; set; } = "";
    /// When, in this PC's own time, so "seven o'clock" stays seven o'clock. A timer goes by the seconds instead.
    public DateTime At { get; set; }
    public int Seconds { get; set; }

    /// What is said when its time has come.
    public string Rings => Kind switch
    {
        "reminder" => $"Reminder: {Text}",
        "watch" or "pack" => Text,
        "alarm" => $"It is {At.ToString("t", CultureInfo.CurrentCulture)}",
        _ => $"{(Text.Length > 0 ? $"{char.ToUpperInvariant(Text[0])}{Text[1..]}" : "Timer")}: {Alarms.Span(Seconds)} {(Seconds is 1 or 60 or 3600 ? "is" : "are")} over",
    };
    public string Line(DateTime now) => Kind == "timer" ? $"{(Text.Length > 0 ? $"{Text}: " : "")}{Alarms.Span((int)Math.Ceiling(Math.Max(0, (At - now).TotalSeconds)))} left" : $"{Alarms.Moment(At, now)}{(Text.Length > 0 ? $": {Text}" : "")}";
}

/// All of them, kept in a file: a reminder for tomorrow survives a restart.
public sealed class Alarms
{
    public List<Alarm> All { get; private set; } = [];
    static string FilePath => Paths.File("alarms.json");
    public static Alarms Load()
    {
        var a = new Alarms();
        try { if (File.Exists(FilePath)) a.All = JsonSerializer.Deserialize<List<Alarm>>(File.ReadAllText(FilePath)) ?? []; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { Log.Write($"alarms: {e.Message}"); }
        return a;
    }
    public void Save() { try { Paths.WriteAtomic(FilePath, JsonSerializer.Serialize(All)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write($"alarms not saved: {e.Message}"); } }
    public void Add(Alarm a) { All.Add(a); All.Sort((x, y) => x.At.CompareTo(y.At)); Save(); }
    public int Remove(Predicate<Alarm> which) { var n = All.RemoveAll(which); if (n > 0) Save(); return n; }

    // Times as they are said

    static readonly CultureInfo C = CultureInfo.InvariantCulture;
    const RegexOptions R = RegexOptions.CultureInvariant;

    /// "1 hour 20 minutes"
    public static string Span(int s)
    {
        string P(int n, string u) => n == 0 ? "" : $"{n} {u}{(n == 1 ? "" : "s")} ";
        return (P(s / 3600, "hour") + P(s % 3600 / 60, "minute") + P(s % 60, "second")).Trim() is { Length: > 0 } t ? t : "0 seconds";
    }
    /// "today at 17:00"
    public static string Moment(DateTime at, DateTime now) =>
        $"{(at.Date == now.Date ? "today" : at.Date == now.Date.AddDays(1) ? "tomorrow" : at < now.AddDays(7) ? $"on {at.ToString("dddd", C)}" : $"on {at.ToString("d MMMM", C)}")} at {at.ToString("t", CultureInfo.CurrentCulture)}";

    const string Unit = "(?<u>hours?|hrs?|h|minutes?|mins?|min|m|seconds?|secs?|sec|s)";
    static readonly Regex Piece = new($@"^(?:(?:,|and) )?(?<n>\d+(?:\.\d+)?) ?{Unit},?(?: |$)", R);

    /// Half an hour, "1 hour and 20 minutes", "90 seconds": in seconds, or null when it is not only that.
    public static int? Seconds(string said)
    {
        var s = Reckon.Digits(said.Trim().Replace('-', ' '));
        s = Regex.Replace(s, @"\bhalf an hour\b|\b(?:a )?half hour\b", "30 minutes", R);
        s = Regex.Replace(s, @"\bthree quarters of an hour\b|\b3 quarters of an hour\b", "45 minutes", R);
        s = Regex.Replace(s, @"\b(?:a )?quarter of an hour\b", "15 minutes", R);
        s = Regex.Replace(s, @"\b(?:an?|1) (hour|minute) and a half\b", "1.5 $1", R);
        s = Regex.Replace(s, @"\b(\d+) and a half (hours|minutes)\b", "$1.5 $2", R);
        s = Regex.Replace(s, @"\ban? (?=hour|minute|second)", "1 ", R);
        double all = 0;
        var any = false;
        while (s.Length > 0)
        {
            if (Piece.Match(s) is not { Success: true } m) return null;
            all += double.Parse(m.Groups["n"].Value, C) * (m.Groups["u"].Value[0] switch { 'h' => 3600, 'm' => 60, _ => 1 });
            any = true;
            s = s[m.Length..];
        }
        return any && all is >= 1 and <= 360_000 ? (int)Math.Round(all) : null;
    }

    static readonly string[] Weekdays = ["sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday"];
    static readonly Regex Clock = new(@"^(?:at |by |for )?(?<h>\d{1,2})(?:[:. ](?<m>\d{2}))?(?: ?(?<ap>a\.?m\.?|p\.?m\.?))?(?: o'?clock)?(?: (?<part>in the morning|in the afternoon|in the evening|at night|tonight))?$", R),
        Past = new(@"^(?:at )?(?<w>half|quarter|\d{1,2}(?: minutes?)?) (?<d>past|to) (?<h>\d{1,2})(?: ?(?<ap>a\.?m\.?|p\.?m\.?))?(?: (?<part>in the morning|in the afternoon|in the evening|at night|tonight))?$", R),
        Day = new($@"^(?:on |next |this )?(?<d>today|tomorrow|tonight|{string.Join('|', Weekdays)})(?: (?<p>morning|afternoon|evening|night))?(?: |$)", R),
        DayLast = new($@"(?: |^)(?:on |next )?(?<d>today|tomorrow|tonight|{string.Join('|', Weekdays)})(?: (?<p>morning|afternoon|evening|night))?$", R);

    /// "in 20 minutes", "at 5", "tomorrow at half past nine", "on friday at 6 pm". Null when it is not a time and nothing else.
    public static DateTime? When(string said, DateTime now)
    {
        var s = Reckon.Digits(said.Trim().TrimEnd('.', ',')).Replace("a quarter", "quarter").Replace("this evening", "today evening").Replace("this afternoon", "today afternoon").Replace("this morning", "today morning");
        if (s.StartsWith("in ") && Seconds(s[3..]) is { } later) return now.AddSeconds(later);
        if (s.EndsWith(" from now") && Seconds(s[..^9]) is { } after) return now.AddSeconds(after);
        string day = "", part = "";
        if (Day.Match(s) is { Success: true } a) { (day, part) = (a.Groups["d"].Value, a.Groups["p"].Value); s = s[a.Length..].Trim(); }
        else if (DayLast.Match(s) is { Success: true, Index: > 0 } b) { (day, part) = (b.Groups["d"].Value, b.Groups["p"].Value); s = s[..b.Index].Trim(); }
        if (day == "tonight") (day, part) = ("today", "night");
        int h, m = 0;
        var half = "";
        if (s.Length == 0) { if (day.Length == 0) return null; h = part switch { "afternoon" => 15, "evening" => 18, "night" => 20, _ => 9 }; half = "fixed"; }
        else if (s is "noon" or "at noon" or "midday" or "at midday") (h, half) = (12, "fixed");
        else if (s is "midnight" or "at midnight") (h, half) = (24, "fixed");
        else
        {
            if (Past.Match(s) is { Success: true } p)
            {
                var w = p.Groups["w"].Value switch { "half" => 30, "quarter" => 15, var x => int.Parse(x.Split(' ')[0], C) };
                h = int.Parse(p.Groups["h"].Value, C);
                if (w > 59) return null;
                if (p.Groups["d"].Value == "to") { h = h == 1 ? 12 : h - 1; m = 60 - w; } else m = w;
                half = p.Groups["ap"].Value + p.Groups["part"].Value;
            }
            else if (Clock.Match(s) is { Success: true } c) { h = int.Parse(c.Groups["h"].Value, C); m = c.Groups["m"].Success ? int.Parse(c.Groups["m"].Value, C) : 0; half = c.Groups["ap"].Value + c.Groups["part"].Value; }
            else return null;
            if (h > 23 || m > 59) return null;
            if (half.Length == 0) half = part switch { "morning" => "a", "afternoon" or "evening" or "night" => "p", _ => "" };
            var late = half.StartsWith('p') || half.Contains("afternoon") || half.Contains("evening") || half.Contains("night");
            if (half.Length > 0) { if (h > 12) half = "fixed"; else { h = late ? h % 12 + 12 : h % 12; if (late && half.Contains("night") && h == 12) h = 24; half = "fixed"; } }
            else if (h is 0 or > 12) half = "fixed";
        }
        var date = now.Date;
        if (day == "tomorrow") date = date.AddDays(1);
        else if (Array.IndexOf(Weekdays, day) is >= 0 and var i) date = date.AddDays(((i - (int)now.DayOfWeek + 7) % 7) is var d && d == 0 ? 7 : d);
        // "At five" is the next five o'clock there is. Of another day it is the one people are awake at.
        if (half != "fixed")
        {
            if (date != now.Date) h = h < 7 ? h + 12 : h;
            else { var first = date.AddHours(h % 12).AddMinutes(m); while (first <= now) first = first.AddHours(12); return day == "today" && first.Date != date ? null : first; }
        }
        var at = date.AddHours(h).AddMinutes(m);
        if (at <= now) { if (day == "today") return null; at = at.AddDays(1); }
        return at;
    }

    // Requests

    static Regex Rx(string s) => new($"^(?:{s})$", R);
    static readonly Regex Timed = Rx("(?:(?:set|start|make|create|begin|put on|give me) )?(?:a |the |my |an |another )?(?:(?<n>[a-z]+(?: [a-z]+)?) )?timer (?:for |of |to )?(?<d>.+?)(?: (?:for|called|named) (?:the |my )?(?<n>[a-z][a-z ]{0,30}))?"),
        Named = Rx("(?:(?:set|start|make|create|begin|put on|give me) )?(?:a |the |my |an |another )?(?<d>.+?) (?<n>(?!(?:hour|h|minute|min|second|sec)s? )[a-z]+ )?timer(?: (?:for|called|named) (?:the |my )?(?<n>[a-z][a-z ]{0,30}))?"),
        Woken = Rx("(?:wake me(?: up)?|(?:set|make|create|put on) (?:an |the |my )?alarm|alarm) (?:for |at )?(?<w>.+)"),
        Remind = Rx("(?:remind me|(?:set|create|make|add) (?:a |an |the )?reminder) (?<r>.+)"),
        Left = Rx("(?:how (?:much time|long|many minutes)(?: is| do i have)? (?:left|remaining|to go)(?: (?:on|of|for|in) (?:the |my )?(?:[a-z]+ )?timers?)?|(?:show|list|read|what are|tell me)(?: me)?(?: all)? (?:my |the )?(?:timers|alarms|reminders)|(?:what|which) (?:timers|alarms|reminders) (?:do i have|are (?:set|running|on|there))|do i have any (?:timers|alarms|reminders)|(?:my )?(?:timers|alarms|reminders)|(?:check|show) (?:the |my )?timer|what(?:'s| is) (?:left )?on (?:the |my )?timer)"),
        Off = Rx("(?:cancel|stop|delete|remove|clear|end|turn off|switch off) (?:all )?(?:of )?(?:the |my |that |all (?:the |my )?)?(?:(?<n>[a-z]+) )?(?<k>timer|alarm|reminder)s?"),
        Again = Rx("snooze(?: (?:it|this|that|the alarm))?(?: for (?<d>.+))?");

    /// A timer, an alarm, a reminder, or a question about them. `text` is in small letters, `said` as it was said.
    public static Quick? Parse(string text, string said, DateTime now)
    {
        if (Left.IsMatch(text)) return new(Do.Alarms);
        if (Off.Match(text) is { Success: true } off && off.Groups["n"].Value is var which && which is not ("next" or "first" or "last")) return new(Do.NoAlarm, off.Groups["k"].Value + (which.Length > 0 && which != "all" ? " " + which : "")) { All = text.Contains("all ") || text.EndsWith('s') };
        if (Again.Match(text) is { Success: true } z) return !z.Groups["d"].Success ? new(Do.Snooze, "", 300) : Seconds(z.Groups["d"].Value) is { } more ? new(Do.Snooze, "", more) : null;
        if (Woken.Match(text) is { Success: true } w) return When(w.Groups["w"].Value, now) is { } up ? new(Do.Remind, "") { At = up } : Seconds(w.Groups["w"].Value.StartsWith("in ") ? w.Groups["w"].Value[3..] : "") is { } soon ? new(Do.Remind, "") { At = now.AddSeconds(soon) } : null;
        foreach (var rx in new[] { Timed, Named })
            if (rx.Match(text) is { Success: true } t && Seconds(t.Groups["d"].Value) is { } s)
                return new(Do.Timer, t.Groups["n"].Captures.Select(x => x.Value.Trim()).FirstOrDefault(x => x is not ("" or "new" or "second" or "quick")) ?? "", s);
        if (Remind.Match(text) is { Success: true } r && said.Length >= text.Length)
        {
            // The words of the user, not the small letters: "call Anna".
            var own = Regex.Replace(said.Trim().TrimEnd('.', '!', '?'), @"\s+", " ");
            var at = own.ToLowerInvariant().IndexOf(r.Groups["r"].Value, StringComparison.Ordinal);
            return at < 0 ? null : Split(own.Substring(at, r.Groups["r"].Length), now);
        }
        return null;
    }
    static readonly Regex About = new("^(?:to|about|that|of) (?=.)", R | RegexOptions.IgnoreCase);
    static Quick? Split(string rest, DateTime now)
    {
        var w = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // First what, then when: the longest end that is a time.
        if (About.IsMatch(rest))
        {
            for (var i = 2; i < w.Length; i++) if (When(string.Join(' ', w[i..]), now) is { } at) return new(Do.Remind, string.Join(' ', w[1..i]).TrimEnd(',')) { At = at };
            return w.Length > 1 ? new(Do.Remind, string.Join(' ', w[1..])) : null; // and when?
        }
        // First when, then what.
        for (var i = w.Length - 2; i > 0; i--)
            if (About.IsMatch(string.Join(' ', w[i..])) && When(string.Join(' ', w[..i]) is var x && x.StartsWith("for ") ? x[4..] : x, now) is { } at) return new(Do.Remind, string.Join(' ', w[(i + 1)..])) { At = at };
        return null;
    }
    /// The answer to "When should I remind you?".
    public static DateTime? JustWhen(string said, DateTime now) { var s = said.ToLowerInvariant().Trim(' ', '.', '!', '?'); return When(s, now) ?? (Seconds(s) is { } d ? now.AddSeconds(d) : null); }
}
