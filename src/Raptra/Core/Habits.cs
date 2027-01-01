using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Raptra.Core;

/// What the user asks for again and again at the same time of day. It is found in the history on this PC, nobody else is asked,
/// and nothing happens by itself before the user has said yes.
public static class Habits
{
    /// One thing that was asked for: the lines that do it again, when it was, and the workflow it was, if it was one.
    public sealed record Deed(IReadOnlyList<string> Lines, DateTime At, string? Flow = null)
    {
        public string Key => Flow is { } f ? "flow " + Quick.Plain(f) : string.Join("; ", Lines.Select(Quick.Plain));
    }
    /// `Marks`: what is kept when the user says no. The words themselves are not in it.
    public sealed record Habit(IReadOnlyList<string> Lines, string? Flow, string Time, List<DayOfWeek> Days, int Seen, List<string> Marks)
    {
        public string What => Flow is { } f ? $"“{f}”" : string.Join(", then ", Lines);
        public string When => new Workflow { Timed = true, Time = Time, Days = Days }.When();
    }

    /// On so many days, so close together in time, in so many days.
    const int Least = 3, Around = 40, Back = 28;
    /// What follows within this time belongs together: the mail, then the calendar.
    static readonly TimeSpan Together = TimeSpan.FromMinutes(12);

    public static string Mark(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("raptra habit " + key)))[..16];

    /// The clearest one, or null. `no`: the marks of what the user does not want.
    public static Habit? Find(IEnumerable<Deed> deeds, DateTime now, ICollection<string> no)
    {
        var all = deeds.Where(d => d.Key.Length > 0 && d.At > now.AddDays(-Back) && d.At <= now).ToList();
        var found = all.GroupBy(d => d.Key).Select(g => (Key: g.Key, Of: g.ToList(), R: Regular([.. g.Select(d => d.At)], now))).Where(x => x.R is not null).Select(x => (x.Key, x.Of, R: x.R!.Value)).OrderBy(x => x.R.At).ToList();
        found.RemoveAll(x => no.Contains(Mark(x.Key)));
        if (found.Count == 0) return null;
        // A morning is often more than one thing. A workflow stays by itself: it has its own time.
        var best = found.MaxBy(x => x.R.Seen);
        List<(string Key, List<Deed> Of, (TimeSpan At, List<DayOfWeek> Days, int Seen) R)> chain = [best];
        if (best.Of[0].Flow is null)
            foreach (var next in found.Where(x => x.Key != best.Key && x.Of[0].Flow is null && x.R.Days.SequenceEqual(best.R.Days)).OrderBy(x => (x.R.At - best.R.At).Duration()))
                if (chain.Count < 6 && chain.Any(c => (c.R.At - next.R.At).Duration() <= Together)) chain.Add(next);
        chain = [.. chain.OrderBy(c => c.R.At)];
        var lines = chain.SelectMany(c => c.Of[0].Lines).Distinct().Take(Workflow.MaxSteps).ToList();
        var mark = Mark(string.Join("; ", chain.Select(c => c.Key)));
        var at = chain[0].R.At;
        // A little before, so that it is ready when it is wanted.
        var time = TimeSpan.FromMinutes(Math.Max(0, Math.Floor(at.TotalMinutes / 5) * 5));
        return new(lines, best.Of[0].Flow, $"{time.Hours:00}:{time.Minutes:00}", best.R.Days, chain.Min(c => c.R.Seen), [mark, .. chain.Select(c => Mark(c.Key))]);
    }

    static (TimeSpan At, List<DayOfWeek> Days, int Seen)? Regular(List<DateTime> times, DateTime now)
    {
        // The first time on each day counts: who opens the mail ten times a day has a habit in the morning.
        var days = times.GroupBy(t => t.Date).Select(g => g.Min()).OrderBy(t => t).ToList();
        if (days.Count < Least) return null;
        // The densest forty minutes of the day.
        List<DateTime> best = [];
        foreach (var from in days.Select(d => d.TimeOfDay))
            if (days.Where(d => d.TimeOfDay >= from && (d.TimeOfDay - from).TotalMinutes <= Around).ToList() is var near && near.Count > best.Count) best = near;
        if (best.Count < Least) return null;
        var (first, last) = (best[0].Date, best[^1].Date);
        var week = best.Select(b => b.DayOfWeek).Distinct().ToList();
        // One day of the week, for weeks.
        List<DayOfWeek> on = week.Count == 1 ? week : week.Exists(d => d is DayOfWeek.Saturday or DayOfWeek.Sunday) ? week.TrueForAll(d => d is DayOfWeek.Saturday or DayOfWeek.Sunday) ? [DayOfWeek.Saturday, DayOfWeek.Sunday] : [.. Workflow.Everyday] : [.. Workflow.Everyday.Take(5)];
        // It has to be the rule and not the exception, and it has to go on.
        var could = Enumerable.Range(0, (last - first).Days + 1).Count(i => on.Contains(first.AddDays(i).DayOfWeek));
        var since = Enumerable.Range(1, Math.Max(0, (now.Date - last).Days)).Count(i => on.Contains(last.AddDays(i).DayOfWeek));
        if (best.Count < could * 0.6 || since > (on.Count == 1 ? 1 : 2)) return null;
        var sorted = best.Select(b => b.TimeOfDay).Order().ToList();
        return (sorted[(sorted.Count - 1) / 2], on, best.Count);
    }

    /// Of one task of the history: what does it again? Null: nothing does, or it is nothing to do unseen.
    public static Deed? Of(TaskRecord t, Func<string, bool> can)
    {
        if (!t.Landed || t.Live) return null;
        var at = t.Started.ToLocalTime();
        if (t.Id.StartsWith("flow-", StringComparison.Ordinal)) return new([], at, t.Title);
        if (t.Id.StartsWith("rows-", StringComparison.Ordinal)) return null;
        List<string> lines = t.Id.StartsWith("direct-", StringComparison.Ordinal) ? t.Does is { Count: > 0 } d && d.TrueForAll(l => can(l)) ? d : [] : [Quick.WithoutYes(t.Title.Trim())];
        // Nothing that sends, deletes, buys or signs in: that wants a person each time.
        return lines.Count == 0 || lines.Exists(l => l.Length is < 3 or > 200 || Risk.Word(l) || Risk.HandsOnly(l) || Regex.IsMatch(l, @"^(?:continue|go on|yes|no|stop|again)\b", RegexOptions.IgnoreCase)) ? null : new(lines, at);
    }
}
