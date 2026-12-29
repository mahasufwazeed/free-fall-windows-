using System.Text.Json;
using System.Text.RegularExpressions;

namespace Raptra.Core;

/// What Live did, from the lines the brain's start file prints (raptra_windows_live.py): for the log, and as steps for
/// the history. Typed words never get this far, only how many characters they were.
public static partial class LiveLog
{
    public const string Mark = "live-event ";

    /// `Step` is null for things that are not a step of their own.
    public sealed record Entry(string Kind, string Log, string? Step, bool Ok, double Ms);

    [GeneratedRegex("""@?"((?:[^"\\]|\\.)*)"(?=\s|$|,|;)""")] private static partial Regex Quoted();
    /// What was typed, looked for or sent is the user's own.
    static string Unquoted(string line) => System.Text.RegularExpressions.Regex.Replace(line, "\"[^\"]*(\"|$)", "\"…\"");
    static string Nice(string line) => Quoted().Replace(line, m => $"“{m.Groups[1].Value}”");
    static string Time(double ms) => ms < 950 ? $"{ms:0} ms" : $"{ms / 1000:0.0} s";

    public static Entry? Read(string line)
    {
        if (!line.StartsWith(Mark, StringComparison.Ordinal)) return null;
        JsonElement e;
        try { using var d = JsonDocument.Parse(line[Mark.Length..]); e = d.RootElement.Clone(); } catch (JsonException) { return null; }
        if (e.ValueKind != JsonValueKind.Object) return null;
        var ms = e.Num("ms") ?? 0;
        var error = e.StrOrNull("error") is { } x ? Notice.Ours(x) : null;
        var target = Nice($"\"{e.Str("target")}\"");
        switch (e.Str("event"))
        {
            case "start": return new("start", $"live: connected to {e.Str("provider")}", null, true, 0);
            case "end":
            {
                var errors = e.Items("errors").Select(x => x.ToString()).ToList();
                return new("end", $"live: ended after {e.Str("seconds")} s, {e.Str("tools")} tools used, {e.Str("failed")} did not work, {e.Str("missed")} searches found nothing{(errors.Count > 0 ? ". Errors: " + string.Join(" | ", errors) : "")}", null, true, 0);
            }
            case "find":
            {
                var how = e.Str("how") switch { "list" => $"found {e.Str("label")}{(e.Flag("again") ? ", as before" : "")}", "picture" => "found in the picture", _ => "not found" };
                return new("find", $"live: search {target}: {how} ({Time(ms)})", null, e.Str("how") != "none", ms);
            }
            case "picture": return new("picture", $"live: search {target} in the picture failed: {error} ({Time(ms)})", null, false, ms);
            case "list": return new("list", $"live: the window's controls could not be listed: {error} ({Time(ms)})", null, false, ms);
            case "check": return new("check", $"live: the yes/no check failed: {error}", null, false, 0);
            case "error": return new("error", $"live: error: {error}", null, false, 0);
            case "note": return new("note", $"live: {e.Str("text")}", null, true, 0);
            case "tool":
            {
                var ok = e.Flag("ok");
                var what = string.Join("; ", e.Items("what").Select(w => Nice(w.ToString())));
                var name = e.Str("name");
                var said = name switch
                {
                    "act" or "flow" => what.Length > 0 ? char.ToUpperInvariant(what[0]) + what[1..] : "Act",
                    "find" => $"Look for “{what}”", "check" => $"Check: {what}", "controls" => "Read the controls", "memory" => what.StartsWith("remember") ? "Remember something" : "Look into the memory",
                    "people" => what.Split(' ')[0] switch { "message" => "Write a message", "mail" => "Open a mail", "call" => "Call somebody", _ => "Look into the contacts" }, "draw" => "Draw on the screen", "say" => "Show a message",
                    "task" => what switch { "delegate" => "Hand over a task", "stop" => "Stop the task", _ => "Look at the tasks" }, _ => name,
                };
                if (e.StrOrNull("result") is { } answer) said += $" {answer}";
                var why = ok ? null : Nice(error ?? "it did not work");
                var part = !ok && e.Num("done") is > 0 and var n ? $" (after {n:0} that worked)" : "";
                return new("tool", $"live: {name}: {said}: {(ok ? "done" : $"FAILED{part}: {why}")} ({Time(ms)})", ok ? said : $"{said}: {why}", ok, ms);
            }
            case "mission": return Mission(e, error, ms);
            default: return null;
        }
    }

    /// A task with several parts: how it was planned and how each part went. Never what it is about.
    static Entry? Mission(JsonElement e, string? error, double ms) => e.Str("what") switch
    {
        "thought" => new("mission", $"task: {e.Str("why") switch { "start" => "planned", "repair" => "looked for another way", "check" => "checked the result", "answer" => "planned with your answer", _ => "planned the rest" }}: {(error is null ? $"{e.Str("answer")}{(e.Num("steps") is > 0 and var n ? $", {n:0} steps" : "")}" : $"FAILED: {error}")} ({Time(ms)})", null, error is null, ms),
        "step" => new("mission", $"task: step {e.Str("n")} of {e.Str("of")}: {e.Str("status")} after {e.Str("turns")} turns{(e.StrOrNull("why") is { } w ? $": {Unquoted(w)}" : "")}", null, e.Str("status") == "done", 0),
        "waiting" => new("mission", $"task: the model is busy, trying again in {e.Str("seconds")} s", null, true, 0),
        "repair" => new("mission", $"task: another way, {e.Str("steps")} new steps", null, true, 0),
        "end" => new("mission", $"task: {e.Str("state")} after {e.Str("seconds")} s, {e.Str("steps")} steps, {e.Str("turns")} turns, {e.Str("repairs")} repairs{(e.StrOrNull("text") is { } t ? $": {t}" : "")}", null, e.Str("state") == "done", 0),
        _ => null,
    };
}
