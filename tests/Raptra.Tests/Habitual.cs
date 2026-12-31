using Raptra.Core;

namespace Raptra.Tests;

/// It thinks ahead: what is a habit and what is not. Without a screen, on days that were made up.
static class Habitual
{
    public static void Run(Action<string, bool, object?> check)
    {
        // A Wednesday.
        var now = new DateTime(2026, 12, 30, 10, 0, 0);
        Habits.Deed D(string line, int daysAgo, string time) => new([line], now.Date.AddDays(-daysAgo) + TimeSpan.Parse(time));
        Habits.Deed F(string flow, int daysAgo, string time) => new([], now.Date.AddDays(-daysAgo) + TimeSpan.Parse(time), flow);
        Habits.Habit? Find(IEnumerable<Habits.Deed> d, params string[] no) => Habits.Find(d, now, no);
        string Say(Habits.Habit? h) => h is null ? "none" : $"{h.What} | {h.When} | {h.Seen}";
        List<Habits.Deed> mail = [D("Open Outlook", 0, "09:04"), D("Open Outlook", 1, "08:58"), D("open Outlook.", 2, "09:11"), D("Open Outlook", 5, "09:02"), D("Open Outlook", 1, "15:30")];
        check("the same at the same time on workdays", Say(Find(mail)) == "Open Outlook | At 09:00, Monday to Friday | 4", Say(Find(mail)));
        check("two days are none yet", Find(mail.Take(2)) is null, null);
        check("at any time of the day is none", Find([D("Open Word", 0, "09:00"), D("Open Word", 1, "13:00"), D("Open Word", 2, "17:30"), D("Open Word", 5, "20:00")]) is null, null);
        check("ten times on one day is none", Find(Enumerable.Range(0, 10).Select(i => D("Open Word", 1, $"09:{i:00}"))) is null, null);
        check("now and then is none", Find([D("Open Word", 0, "09:00"), D("Open Word", 9, "09:00"), D("Open Word", 20, "09:05")]) is null, null);
        check("what has ended is none", Find([D("Open Word", 9, "09:00"), D("Open Word", 12, "09:00"), D("Open Word", 13, "09:05"), D("Open Word", 14, "09:05")]) is null, null);
        check("weekends, too", Find([D("Play", 3, "10:00"), D("Play", 4, "10:10"), D("Play", 2, "10:05"), D("Play", 1, "10:05"), D("Play", 5, "10:05")])?.Days.Count == 7, Say(Find([D("Play", 3, "10:00"), D("Play", 4, "10:10"), D("Play", 2, "10:05"), D("Play", 1, "10:05")])));
        check("once a week, for weeks", Find([D("make the weekly report", 2, "16:03"), D("make the weekly report", 9, "16:10"), D("make the weekly report", 16, "15:58")]) is { Days: [DayOfWeek.Monday], Time: "16:00" }, Say(Find([D("make the weekly report", 2, "16:03"), D("make the weekly report", 9, "16:10"), D("make the weekly report", 16, "15:58")])));
        var morning = mail.Concat([D("Open Teams", 0, "09:06"), D("Open Teams", 1, "09:01"), D("Open Teams", 2, "09:14"), D("Open Teams", 5, "09:05"), D("what is new in my mail", 0, "09:07"), D("what is new in my mail", 1, "09:03"), D("what is new in my mail", 2, "09:15")]).ToList();
        var all = Find(morning);
        check("what comes together stays together, in its order", all?.Lines.SequenceEqual(["Open Outlook", "Open Teams", "what is new in my mail"]) == true && all.Seen == 3, Say(all));
        check("a no is a no, for all of it and each part", all is not null && Find(morning, [.. all.Marks]) is null, Say(Find(morning, [.. all?.Marks ?? []])));
        check("what is kept of a no are no words", all is not null && all.Marks.TrueForAll(m => m.Length == 16 && m.All(char.IsAsciiHexDigit)), null);
        check("a workflow that is run by hand each day", Find([F("Invoice entry", 0, "08:31"), F("Invoice entry", 1, "08:30"), F("Invoice entry", 2, "08:44"), D("Open Outlook", 0, "08:33"), D("Open Outlook", 1, "08:33"), D("Open Outlook", 2, "08:33")]) is { } w && (w.Flow == "Invoice entry") == (w.Lines.Count == 0), null);

        TaskRecord T(string id, string title, bool landed = true, params string[] does) => new() { Id = id, Title = title, Landed = landed, Does = does.Length > 0 ? [.. does] : null };
        bool Can(string l) => l.StartsWith("Open ");
        check("a command counts by what it did", Habits.Of(T("direct-3", "அவுட்லுக்கை திற", true, "Open Outlook"), Can)?.Lines is ["Open Outlook"], null);
        check("one that means something else tomorrow does not", Habits.Of(T("direct-3", "Press ctrl+tab", true, "Press ctrl+tab"), Can) is null, null);
        check("a request to the model counts by its words", Habits.Of(T("80", "what is new in my mail, do it now"), Can)?.Lines is ["what is new in my mail"], Habits.Of(T("80", "what is new in my mail, do it now"), Can)?.Key);
        foreach (var s in (string[])["send the report to Anna", "delete the old files", "pay the electricity bill", "log in to my bank", "yes", "continue"])
            check($"never by itself: “{s}”", Habits.Of(T("81", s), Can) is null, null);
        check("what did not work is no habit", Habits.Of(T("82", "open the report", false), Can) is null, null);
        check("neither are the rows of a table", Habits.Of(T("rows-4", "What you showed me: 3 rows"), Can) is null, null);
    }
}
