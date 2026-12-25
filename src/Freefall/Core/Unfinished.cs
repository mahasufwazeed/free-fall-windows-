using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Freefall.Core;

/// One step of a plan, in the brain's words. States: waiting, active, done, failed.
public sealed class PlanStep
{
    public string Text { get; set; } = "";
    /// The same in the user's language, when that is another one.
    public string Say { get; set; } = "";
    [JsonIgnore] public string Shown => Say.Length > 0 ? Say : Text;
    public string Until { get; set; } = "";
    public string State { get; set; } = "waiting";
    public string Result { get; set; } = "";
}

/// A task that is still going on, or stopped before it was finished: enough to go on from there.
public sealed class Unfinished
{
    public string Goal { get; set; } = "";
    /// working, done, asked, failed, paused, stopped
    public string State { get; set; } = "working";
    /// The question, or why it stopped.
    public string Summary { get; set; } = "";
    public List<PlanStep> Steps { get; set; } = [];
    public List<string> Notes { get; set; } = [];
    public DateTime At { get; set; } = DateTime.UtcNow;
    /// Part of a workflow: its name, and what comes after this task.
    public string? Workflow { get; set; }
    public List<string> Then { get; set; } = [];
    /// The user wrote these steps: nobody has to plan them.
    [JsonIgnore] public bool Fresh { get; set; }
    [JsonIgnore] public int Done => Steps.Count(s => s.State == "done");
    [JsonIgnore] public string Title => Workflow ?? Goal;
}

/// Written after each step, so that "continue" works after a stop, a crash or a restart of the PC.
public sealed class UnfinishedTasks
{
    const int Keep = 5;
    static readonly TimeSpan Old = TimeSpan.FromDays(7);
    static string FilePath => Paths.File("unfinished.json");
    List<Unfinished> _all = [];

    public static UnfinishedTasks Load()
    {
        var u = new UnfinishedTasks();
        try { if (File.Exists(FilePath)) u._all = [.. (JsonSerializer.Deserialize<List<Unfinished>>(File.ReadAllText(FilePath)) ?? []).Where(x => DateTime.UtcNow - x.At < Old)]; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { Log.Write($"unfinished tasks: {e.Message}"); }
        // What was running when Freefall ended.
        foreach (var x in u._all.Where(x => x.State == "working")) (x.State, x.Summary) = ("stopped", "Freefall ended in the middle of it");
        return u;
    }

    public Unfinished? Latest => _all.FirstOrDefault(x => DateTime.UtcNow - x.At < Old);

    public void Put(Unfinished m)
    {
        m.At = DateTime.UtcNow;
        _all.RemoveAll(x => Same(x, m));
        _all.Insert(0, m);
        if (_all.Count > Keep) _all.RemoveRange(Keep, _all.Count - Keep);
        Save();
    }
    public void Drop(Unfinished m) { if (_all.RemoveAll(x => Same(x, m)) > 0) Save(); }
    public void Clear() { _all.Clear(); Save(); }
    static bool Same(Unfinished a, Unfinished b) => a.Workflow is null ? b.Workflow is null && a.Goal == b.Goal : a.Workflow == b.Workflow;

    void Save()
    {
        try { if (_all.Count == 0) File.Delete(FilePath); else Paths.WriteAtomic(FilePath, JsonSerializer.Serialize(_all)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write($"unfinished task not saved: {e.Message}"); }
    }
}
