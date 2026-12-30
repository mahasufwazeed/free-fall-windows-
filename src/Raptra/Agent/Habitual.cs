using Raptra.Core;
using Raptra.Native;

namespace Raptra.Agent;

/// "You open Outlook at nine on every workday. Shall Raptra do it?" Asked once a day at the most, in the deck, and never again after a no.
public sealed partial class AppState
{
    /// What the user could be spared. Null: nothing, or it was offered already today.
    public Habits.Habit? Habit { get; private set; }
    long _habitsAt = Environment.TickCount64 + 20_000;
    bool _seeking;

    /// Something was done, so there may be something to notice.
    void MayBeHabit() => _habitsAt = Math.Min(_habitsAt == 0 ? long.MaxValue : _habitsAt, Environment.TickCount64 + 3000);

    void LookForHabits()
    {
        if (_habitsAt == 0 || Environment.TickCount64 < _habitsAt || _seeking || IsBusy || Talking || LiveOn) return;
        _habitsAt = 0;
        if (!S.NoticeHabits || !S.Onboarded || Habit is not null || S.HabitAsked?.Date == DateTime.Now.Date) return;
        _ = Seek();
    }

    async System.Threading.Tasks.Task Seek()
    {
        _seeking = true;
        try
        {
            var (tasks, no, timed) = (History.Tasks.ToList(), S.NotHabits.ToHashSet(), Workflows.All.Where(w => w.Timed).Select(w => (w.Name, Lines: w.Steps.Select(Quick.Plain).ToHashSet())).ToList());
            var known = new Dictionary<string, bool>();
            // Only what means the same tomorrow: “next tab” does not.
            bool Can(string line) => known.TryGetValue(line, out var k) ? k : known[line] = Quick.Parse(line, new(false, false, false, Opener.Known, _ => null)) is [{ What: Do.Open or Do.Volume or Do.Brightness or Do.Mute or Do.Unmute or Do.Play or Do.Settings or Do.Desktop }];
            var found = await System.Threading.Tasks.Task.Run(() => Habits.Find(tasks.Select(t => Habits.Of(t, Can)).OfType<Habits.Deed>()
                // What runs by itself is no habit of the user's any more.
                .Where(d => !timed.Any(w => d.Flow is { } f ? Quick.Plain(f) == Quick.Plain(w.Name) : d.Lines.All(l => w.Lines.Contains(Quick.Plain(l))))).ToList(), DateTime.Now, no));
            if (found is null || Habit is not null || !S.NoticeHabits) return;
            Habit = found;
            S.HabitAsked = DateTime.Now.Date;
            Save();
            Log.Write($"habits: noticed one, {found.Seen} times, {found.Lines.Count} steps");
            Changed(nameof(Habit));
        }
        finally { _seeking = false; }
    }

    public void HabitsSwitched() { if (S.NoticeHabits) MayBeHabit(); else if (Habit is not null) { Habit = null; Changed(nameof(Habit)); } }
    public void TakeHabit()
    {
        if (Habit is not { } h) return;
        Habit = null;
        var w = h.Flow is { } f ? Workflows.Named(f) : null;
        if (h.Flow is not null && w is null) { Changed(nameof(Habit)); return; }
        if (w is null)
        {
            var hour = int.Parse(h.Time[..2]);
            var name = h.Lines.Count == 1 && h.Lines[0].Length <= Workflow.MaxName ? h.Lines[0] : hour switch { < 5 or >= 22 => "Night", < 11 => "Morning", < 14 => "Midday", < 18 => "Afternoon", _ => "Evening" };
            for (var n = 2; Workflows.Named(name) is not null; n++) name = $"{System.Text.RegularExpressions.Regex.Replace(name, @" \d+$", "")} {n}";
            Workflows.All.Add(w = new() { Name = name, Steps = [.. h.Lines] });
        }
        w.SetTime(h.Time, h.Days, DateTime.Now);
        SaveFlows();
        Log.Write("habits: taken over");
        Changed(nameof(Habit));
        Say(Status.Done, Fit($"“{w.Name}” runs {char.ToLowerInvariant(w.When()[0])}{w.When()[1..]}"), 4);
    }
    public void LeaveHabit()
    {
        if (Habit is not { } h) return;
        Habit = null;
        S.NotHabits = [.. S.NotHabits.Concat(h.Marks).Distinct().TakeLast(200)];
        Save();
        Log.Write("habits: not wanted");
        Changed(nameof(Habit));
    }
}
