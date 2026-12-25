using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Freefall.Core;

/// Several things under one name, one line each: "open Gmail", "volume 30", "write today's date into my diary". Clear
/// commands are done at once on this PC, everything else by the model, in the order they stand.
public sealed class Workflow
{
    public const int MaxName = 40, MaxSteps = 20, MaxStep = 400;
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string Name { get; set; } = "";
    public List<string> Steps { get; set; } = [];

    /// Runs by itself at this time on these days, while Freefall is on.
    public bool Timed { get; set; }
    public string Time { get; set; } = "08:00";
    public List<DayOfWeek> Days { get; set; } = [];
    /// The last day its time came, whether it ran or not.
    public DateTime? Came { get; set; }

    public DateTime? Ran { get; set; }
    public bool Worked { get; set; }
    public string? Last { get; set; }

    [JsonIgnore] public TimeSpan At => TimeSpan.TryParseExact(Time, @"hh\:mm", CultureInfo.InvariantCulture, out var t) ? t : TimeSpan.FromHours(8);

    /// The next time after `now`, or null when it does not run by itself.
    public DateTime? Next(DateTime now)
    {
        if (!Timed || Days.Count == 0) return null;
        for (var d = 0; d <= 7; d++)
            if (now.Date.AddDays(d) + At is var t && t > now && Days.Contains(t.DayOfWeek)) return t;
        return null;
    }
    /// Its time has come, and it is not longer ago than `late`: a PC that was asleep at eight does not open windows at noon.
    public bool Due(DateTime now, TimeSpan late) => Timed && Days.Contains(now.DayOfWeek) && Came?.Date != now.Date && now.TimeOfDay >= At && now.TimeOfDay - At < late;
    public bool Missed(DateTime now, TimeSpan late) => Timed && Days.Contains(now.DayOfWeek) && Came?.Date != now.Date && now.TimeOfDay - At >= late;

    public void SetTime(string time, List<DayOfWeek> days, DateTime now)
    {
        (Time, Days, Timed) = (time, days, days.Count > 0);
        // A time that is over today means tomorrow, not now.
        Came = now.TimeOfDay > At ? now.Date : null;
    }

    public static readonly DayOfWeek[] Everyday = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];
    public string When()
    {
        if (!Timed || Days.Count == 0) return "Only when you ask";
        var days = Days.Count == 7 ? "every day" : Days.Count == 5 && !Days.Contains(DayOfWeek.Saturday) && !Days.Contains(DayOfWeek.Sunday) ? "Monday to Friday"
            : Days.Count == 2 && Days.Contains(DayOfWeek.Saturday) && Days.Contains(DayOfWeek.Sunday) ? "at weekends" : string.Join(", ", Everyday.Where(Days.Contains).Select(d => d.ToString()[..3]));
        return $"At {Time}, {days}";
    }

    /// From a text field: one step a line, without numbers and bullets in front.
    public static List<string> Lines(string text) => [.. text.Split('\n').Select(l => Regex.Replace(l.Trim(), @"^(?:\d+[.)]\s+|[-*•]\s+)", "").Trim()).Where(l => l.Length > 0).Take(MaxSteps).Select(l => l.Length > MaxStep ? l[..MaxStep] : l)];
}

public sealed class Workflows
{
    public List<Workflow> All { get; private set; } = [];
    static string FilePath => Paths.File("workflows.json");
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() }, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All) };

    public static Workflows Load()
    {
        var w = new Workflows();
        // The user's own work: when the file cannot be read, the last good one is used and the bad one is kept.
        foreach (var f in (string[])[FilePath, FilePath + ".last"])
            try
            {
                if (!File.Exists(f)) continue;
                w.All = [.. (JsonSerializer.Deserialize<List<Workflow>>(File.ReadAllText(f), Json) ?? []).Where(x => x.Name.Length > 0 && x.Steps.Count > 0)];
                return w;
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
            {
                Log.Write($"workflows: {Path.GetFileName(f)}: {e.Message}");
                try { File.Copy(f, FilePath + ".damaged", true); } catch (IOException) { }
            }
        return w;
    }
    public void Save()
    {
        try
        {
            Paths.WriteAtomic(FilePath, JsonSerializer.Serialize(All, Json));
            File.Copy(FilePath, FilePath + ".last", true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write($"workflows not saved: {e.Message}"); }
    }

    /// Two names are the same when they sound the same.
    static string Key(string name) => string.Join(' ', Memory.Words(name));
    public Workflow? Named(string name) => Key(name) is { Length: > 0 } k ? All.FirstOrDefault(w => Key(w.Name) == k) : null;
    public void Put(Workflow w) { var i = All.FindIndex(x => x.Id == w.Id); if (i < 0) All.Add(w); else All[i] = w; Save(); }
    public void Remove(Workflow w) { All.RemoveAll(x => x.Id == w.Id); Save(); }

    /// To begin with. Only commands Windows does itself, so they work without a model.
    public static readonly (string Name, string What, string[] Steps)[] Examples =
    [
        ("Good morning", "Sound to 30%, then your mail and your calendar", ["volume 30", "open Gmail", "open Google Calendar"]),
        ("Quiet time", "No sound, a dimmer screen, all windows out of the way", ["mute", "brightness 40", "show desktop"]),
        ("Good night", "Stops the music, dims the screen and locks the PC", ["pause the music", "brightness 20", "lock the computer"]),
    ];
}

/// What the user says about workflows. Understood on this PC, without a model.
public sealed partial record WorkflowTalk(WorkflowTalk.Wish What, string Name)
{
    public enum Wish { Run, Save, Create, Timed, Show }
    public List<string> Steps { get; init; } = [];
    public List<DayOfWeek> Days { get; init; } = [];
    public string Time { get; init; } = "";
    /// "Run" was said, or "workflow": the name alone may also be an app.
    public bool Sure { get; init; }

    const RegexOptions R = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    [GeneratedRegex(@"^(?:please\s+|freefall[,\s]+)*(?:show |open |list )?(?:my |the |all )*(?:workflows|routines)$|^(?:என் |என்னோட )?workflow(?:ஸ்|s|ஐ)?(?: @)? காட்டு$", R)] private static partial Regex Shows();
    [GeneratedRegex(@"^(?:please\s+|freefall[,\s]+)*(?<v>run|start|do|launch) (?:the |my )?(?<n>.+?)(?<w> workflow| routine)? (?:(?<d>every day|daily|every weekday|on weekdays|every (?:mon|tues|wednes|thurs|fri|satur|sun)day|at weekends|every weekend)(?: at (?<t>[\d:.]+ ?(?:am|pm|a\.m\.|p\.m\.)?))|at (?<t>[\d:.]+ ?(?:am|pm|a\.m\.|p\.m\.)?) (?<d>every day|daily|every weekday|on weekdays|every (?:mon|tues|wednes|thurs|fri|satur|sun)day|at weekends|every weekend))$", R)] private static partial Regex Times();
    [GeneratedRegex(@"^(?:please\s+|freefall[,\s]+)*(?<v>run|start|do|launch) (?:the |my )?(?<n>.+?)(?<w> workflow| routine)?(?: now| please)?$", R)] private static partial Regex Runs();
    [GeneratedRegex(@"^(?<n>.+?)(?<w> workflow)?(?:ஐ|யை)?(?: @)? (?:run பண்ணு|start பண்ணு|ஓட்டு)$", R)] private static partial Regex RunsTamil();
    [GeneratedRegex(@"^(?:please\s+)?(?:save|keep) (?:this|that|it|these steps|the last task) as (?:a |my )?(?:new )?(?:workflow|routine)(?: called| named|:)? (?<n>.+)$|^(?:please\s+)?(?:save|keep) (?:this|that|it|these steps|the last task) as (?:the |my )?(?<n>.+?) (?:workflow|routine)$|^(?:இதை |இத )(?<n>.+?)(?: ?ன்னு| ?னு| என்று)? workflow ?(?:வா|ஆ|ஆக)? ?save பண்ணு$", R)] private static partial Regex Saves();
    [GeneratedRegex(@"^(?:please\s+)?(?:new|create|make|add) (?:a |my )?(?:new )?(?:workflow|routine)(?: called| named)? (?<n>[^:\n]{1,60}):\s*(?<s>.+)$", R | RegexOptions.Singleline)] private static partial Regex Creates();
    [GeneratedRegex(@"\s*(?:;|\n|,?\s+(?:and )?then\s+)\s*", R)] private static partial Regex Between();

    static string Name1(string s) => s.Trim(' ', '"', '“', '”', '\'', '.', '!') is var n && n.Length > Workflow.MaxName ? n[..Workflow.MaxName].Trim() : n;

    public static WorkflowTalk? Parse(string said, Func<string, Workflow?> named)
    {
        var typed = said.Trim();
        if (typed.Length is 0 or > 4000) return null;
        if (Creates().Match(typed) is { Success: true } c)
        {
            var steps = Workflow.Lines(string.Join('\n', Between().Split(c.Groups["s"].Value)));
            return Name1(c.Groups["n"].Value) is { Length: > 0 } cn && steps.Count > 0 ? new(Wish.Create, cn) { Steps = steps } : null;
        }
        if (typed.Length > 200 || typed.Contains('\n')) return null;
        var s = typed.TrimEnd('.', '!', '?').Trim();
        var plain = Tamil.Is(s) ? Tamil.Plain(s) : s;
        if (Shows().IsMatch(plain)) return new(Wish.Show, "");
        if (Saves().Match(plain) is { Success: true } sv && Name1(sv.Groups["n"].Value) is { Length: > 0 } name) return new(Wish.Save, name);
        if (Times().Match(s) is { Success: true } t && named(Name1(t.Groups["n"].Value)) is { } tw && Clock(t.Groups["t"].Value) is { } at) return new(Wish.Timed, tw.Name) { Time = at, Days = On(t.Groups["d"].Value.ToLowerInvariant()), Sure = true };
        foreach (var m in (Match[])[Runs().Match(s), RunsTamil().Match(plain), RunsTamil().Match(s)])
            if (m.Success && (named(Name1(m.Groups["n"].Value)) ?? named(Name1(m.Groups["n"].Value + m.Groups["w"].Value))) is { } w)
                return new(Wish.Run, w.Name) { Sure = m.Groups["w"].Success || !m.Groups["v"].Success || m.Groups["v"].Value.Equals("run", StringComparison.OrdinalIgnoreCase) };
        return null;
    }

    static List<DayOfWeek> On(string d) => d switch
    {
        "every day" or "daily" => [.. Workflow.Everyday], "every weekday" or "on weekdays" => [.. Workflow.Everyday[..5]], "at weekends" or "every weekend" => [.. Workflow.Everyday[5..]],
        _ => [.. Workflow.Everyday.Where(x => d.EndsWith(x.ToString().ToLowerInvariant()))],
    };
    /// "8", "8:30", "8.30 pm", "20:15" as 24-hour time.
    public static string? Clock(string s)
    {
        var m = Regex.Match(s.Trim().ToLowerInvariant().Replace(".m.", "m").Replace(" ", ""), @"^(\d{1,2})(?:[:.](\d{2}))?(am|pm)?$");
        if (!m.Success) return null;
        var (h, min) = (int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 0);
        if (m.Groups[3].Success) { if (h is < 1 or > 12) return null; h = h % 12 + (m.Groups[3].Value == "pm" ? 12 : 0); }
        return h < 24 && min < 60 ? $"{h:00}:{min:00}" : null;
    }
}
