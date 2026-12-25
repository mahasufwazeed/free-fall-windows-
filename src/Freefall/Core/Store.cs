using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Freefall.Core;

public static class Paths
{
    static string? _root;
    /// Settings, history and memory. `FREEFALL_DATA` moves it (tests, portable use).
    public static string Data
    {
        get
        {
            if (_root is null)
            {
                var env = Environment.GetEnvironmentVariable("FREEFALL_DATA");
                _root = string.IsNullOrWhiteSpace(env)
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Freefall") : Path.GetFullPath(env);
                Directory.CreateDirectory(_root);
            }
            return _root;
        }
    }
    public static string File(string name) => Path.Combine(Data, name);

    public static void WriteAtomic(string path, string text)
    {
        var tmp = path + ".tmp";
        System.IO.File.WriteAllText(tmp, text);
        System.IO.File.Move(tmp, path, true);
    }
}

public enum BuddySpeed { Slow, Normal, Fast }
public enum Tolerance { Relaxed, Standard, Strict }

public sealed class Settings
{
    public int Version { get; set; } = 1;
    public bool Onboarded { get; set; }
    public Mode Mode { get; set; } = Mode.Background;
    public double Speed { get; set; } = 0.5;
    public bool ShowBuddy { get; set; } = true;
    public bool FollowCursor { get; set; } = true;
    public bool DrawingOn { get; set; } = true;
    public bool DrawingsVisible { get; set; } = true;
    public BuddySpeed BuddySpeed { get; set; } = BuddySpeed.Normal;
    public string Theme { get; set; } = "System";
    public bool ConfirmRisky { get; set; } = true;
    public int Countdown { get; set; } = 10;
    public bool DriveAllowed { get; set; }
    public Tolerance Tolerance { get; set; } = Tolerance.Standard;
    public string Provider { get; set; } = "Demo";
    public Dictionary<string, string> Models { get; set; } = [];
    public string BrainUrl { get; set; } = "ws://127.0.0.1:8765/v1/session";
    public bool AutoStartBrain { get; set; } = true;
    public bool PrivateMode { get; set; }
    public string PrivateApp { get; set; } = "";
    public bool ModelSeesFreefall { get; set; }
    public bool HidePasswordManagers { get; set; } = true;
    public bool MemoryOn { get; set; }
    public List<string>? Accepted { get; set; }
    public string TalkKeys { get; set; } = "Ctrl+Shift+Space";
    public string OpenKeys { get; set; } = "Ctrl+Alt+F";
    public string StopKeys { get; set; } = "";
    public string Microphone { get; set; } = "";
    /// Clear commands run at once on this PC, without a model.
    public bool FastCommands { get; set; } = true;
    /// Listens all the time for "Freefall, ..." on this PC.
    public bool HandsFree { get; set; }
    /// Off: Enter in a text field may send without a question, when nothing else about it is risky.
    public bool AskBeforeEnter { get; set; } = true;
    /// Whole sentences. "windows": recognised by Windows on this PC. "google" or "cloud" (OpenAI): through the brain.
    public string Speech { get; set; } = "windows";
    public string Language { get; set; } = "";
    public bool SpeakReplies { get; set; }
    public string Voice { get; set; } = "";
    public double VoiceRate { get; set; } = 0.5;
    public string LiveSpec { get; set; } = "gemini-live:gemini-live-1";
    public bool LiveSpeaks { get; set; } = true;
    public bool Headphones { get; set; }

    [JsonIgnore] public string Model
    {
        get => Models.TryGetValue(Provider, out var m) && !string.IsNullOrWhiteSpace(m) ? m : Providers.Named(Provider).DefaultModel;
        set => Models[Provider] = value.Trim();
    }
    /// Picks the model company for tasks. When it has a Live model too, Live goes along with it.
    public void Use(string provider) { Provider = provider; if (Providers.LiveOf(provider) is { } live) LiveSpec = live; }
    [JsonIgnore] public bool VoiceLocal => Speech is not ("cloud" or "google");
    /// Who writes down whole sentences: the brain's own name for it, or null for Windows itself.
    [JsonIgnore] public string? SpeechSpec => Speech switch { "cloud" => "openai:gpt-4o-mini-transcribe", "google" => "gemini:gemini-3.5-flash-lite", _ => null };
    [JsonIgnore] public string? SpeechKey => Speech switch { "cloud" => "OPENAI_API_KEY", "google" => "GEMINI_API_KEY", _ => null };
    [JsonIgnore] public Mode EffectiveMode => Providers.Effective(Mode, Provider, DriveAllowed);

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    static readonly Lock Gate = new();

    public static Settings Load()
    {
        try
        {
            var p = Paths.File("settings.json");
            if (File.Exists(p) && JsonSerializer.Deserialize<Settings>(File.ReadAllText(p), Json) is { } s)
            {
                s.Countdown = Math.Clamp(s.Countdown, 1, 30);
                s.Models ??= [];
                return s;
            }
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { Log.Write($"settings: {e.Message}"); }
        return new();
    }

    public void Save()
    {
        lock (Gate)
            try { Paths.WriteAtomic(Paths.File("settings.json"), JsonSerializer.Serialize(this, Json)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write($"settings not saved: {e.Message}"); }
    }

    public bool Covers(IEnumerable<string> recipients) => Accepted is not null && recipients.All(Accepted.Contains);
    public void Accept(IEnumerable<string> recipients) => Accepted = [.. (Accepted ?? []).Union(recipients).Order()];
}

public sealed class StepRecord
{
    public string Text { get; set; } = "";
    public string Status { get; set; } = "active"; // active, waiting, done, failed
    public double Ms { get; set; }
    [JsonIgnore] public string CmdId { get; set; } = "";
    [JsonIgnore] public DateTime Started { get; set; } = DateTime.UtcNow;
}

public sealed class TaskRecord
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public DateTime Started { get; set; } = DateTime.UtcNow;
    public DateTime? Ended { get; set; }
    public bool Landed { get; set; }
    public string? Answer { get; set; }
    public string? Problem { get; set; }
    public string ModeName { get; set; } = "";
    /// A Live conversation: it has steps, but nothing that could be run again.
    public bool Live { get; set; }
    public List<StepRecord> Steps { get; set; } = [];
    [JsonIgnore] public double Seconds => ((Ended ?? DateTime.UtcNow) - Started).TotalSeconds;
}

public sealed class History
{
    const int Keep = 200;
    public List<TaskRecord> Tasks { get; private set; } = [];
    static string FilePath => Paths.File("history.json");

    public static History Load()
    {
        var h = new History();
        try { if (File.Exists(FilePath)) h.Tasks = JsonSerializer.Deserialize<List<TaskRecord>>(File.ReadAllText(FilePath)) ?? []; }
        catch (Exception e) when (e is IOException or JsonException) { Log.Write($"history: {e.Message}"); }
        return h;
    }
    public void Add(TaskRecord t)
    {
        Tasks.Insert(0, t);
        if (Tasks.Count > Keep) Tasks.RemoveRange(Keep, Tasks.Count - Keep);
        Save();
    }
    public void Clear() { Tasks.Clear(); Save(); }
    public void Save()
    {
        try { Paths.WriteAtomic(FilePath, JsonSerializer.Serialize(Tasks)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write($"history not saved: {e.Message}"); }
    }
}

/// Recent tasks and stated preferences, on this PC only. Off until the user turns it on.
public sealed partial class Memory
{
    public const int MaxTasks = 12, MaxPreferences = 12, MaxEntry = 200, MaxContext = 1500;
    public List<string> Tasks { get; set; } = [];
    public List<string> Preferences { get; set; } = [];
    [JsonIgnore] public bool IsEmpty => Tasks.Count == 0 && Preferences.Count == 0;
    static string FilePath => Paths.File("memory.json");

    public static Memory Load()
    {
        try { if (File.Exists(FilePath)) return JsonSerializer.Deserialize<Memory>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException) { Log.Write($"memory: {e.Message}"); }
        return new();
    }

    public void Record(string task)
    {
        if (Clean(task) is not { } t) return;
        Push(Tasks, t, MaxTasks);
        if (Preference(task) is { } p && Clean(p) is { } c) Push(Preferences, c, MaxPreferences);
        try { Paths.WriteAtomic(FilePath, JsonSerializer.Serialize(this)); } catch (IOException e) { Log.Write($"memory not saved: {e.Message}"); }
    }
    static void Push(List<string> l, string t, int max)
    {
        l.RemoveAll(x => x.Equals(t, StringComparison.OrdinalIgnoreCase));
        l.Insert(0, t);
        if (l.Count > max) l.RemoveRange(max, l.Count - max);
    }
    public void Clear() { Tasks.Clear(); Preferences.Clear(); try { File.Delete(FilePath); } catch (IOException) { } }

    public string Context()
    {
        var lines = new List<string>();
        if (Preferences.Count > 0) lines.Add("Stated preferences: " + string.Join(" | ", Preferences));
        if (Tasks.Count > 0) lines.Add("Recent tasks (newest first): " + string.Join(" | ", Tasks));
        var s = string.Join('\n', lines);
        return s.Length > MaxContext ? s[..MaxContext] : s;
    }

    public static string? Preference(string text)
    {
        var t = text.Trim();
        foreach (var p in (string[])["remember that ", "remember: ", "remember "])
            if (t.StartsWith(p, StringComparison.OrdinalIgnoreCase)) return t[p.Length..];
        return ((string[])["i prefer ", "i always ", "i never ", "i like ", "i use ", "call me ", "always ", "never ", "my name is "])
            .Any(p => t.StartsWith(p, StringComparison.OrdinalIgnoreCase)) ? t : null;
    }

    [GeneratedRegex(@"^[A-Za-z0-9\-_./+=]{20,}$")] private static partial Regex LongToken();
    public static string? Clean(string text)
    {
        if (((string[])["password", "passcode", "api key", "secret", "token"]).Any(w => text.Contains(w, StringComparison.OrdinalIgnoreCase))) return null;
        var t = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Where(w => { var c = w.Trim('.', ',', ';', ':', '!', '?', '"', '\'', '(', ')'); return !(LongToken().IsMatch(c) && c.Any(char.IsDigit) && c.Any(char.IsLetter)); }));
        return t.Length == 0 ? null : t.Length > MaxEntry ? t[..MaxEntry] : t;
    }
}

/// A small local log. No typed text, no keys, no screen content.
/// Why Freefall ended, so that an end nobody asked for does not go unnoticed. While it runs there is a small note; an
/// end with a known reason takes the note away and writes the reason to the log.
public static class LastEnd
{
    static string Note => Paths.File("running.txt");
    static int _said;
    /// How it ended the time before, when that was not simply Quit.
    public static string? Before { get; private set; }

    public static void Begin(string version, DateTime? filesInstalled)
    {
        try
        {
            if (File.Exists(Note))
            {
                var was = File.ReadAllText(Note).Trim();
                var last = File.Exists(Log.FilePath) ? File.GetLastWriteTime(Log.FilePath) : File.GetLastWriteTime(Note);
                Before = was != version ? $"closed by the update from {was} to {version}"
                    : filesInstalled > File.GetLastWriteTimeUtc(Note) ? "closed by the setup program"
                    : DateTime.Now - TimeSpan.FromMilliseconds(Environment.TickCount64) > last ? $"the PC was restarted or lost power (last sign of life {last:yyyy-MM-dd HH:mm:ss})"
                    : $"ended without a reason: it crashed or another program ended it (last sign of life {last:yyyy-MM-dd HH:mm:ss})";
                Log.Write($"last time: {Before}");
            }
            File.WriteAllText(Note, version);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// The first reason counts.
    public static void Say(string why)
    {
        if (Interlocked.Exchange(ref _said, 1) != 0) return;
        Log.Write($"closing: {why}");
        try { File.Delete(Note); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

public static partial class Log
{
    /// The version of this program, as in the project file.
    public static readonly string AppVersion = typeof(Log).Assembly.GetName().Version?.ToString(3) ?? "?";

    static readonly Lock Gate = new();
    static readonly Queue<string> Recent = new();
    public static string FilePath => Paths.File("freefall.log");
    public static readonly HashSet<string> Secrets = [];

    [GeneratedRegex(@"\b(?:sk-[A-Za-z0-9_\-]{8,}|gsk_[A-Za-z0-9]{16,}|AIza[0-9A-Za-z_\-]{30,}|vck_[A-Za-z0-9_\-]{16,})|(?<=Bearer\s)[A-Za-z0-9._~+/=\-]{6,}|(?<=(?:key|token|secret|signature)=)[^&\s""']+", RegexOptions.IgnoreCase)]
    private static partial Regex KeyLike();

    public static string Redact(string s)
    {
        lock (Gate) foreach (var x in Secrets) if (x.Length >= 8) s = s.Replace(x, "[redacted]");
        return KeyLike().Replace(s, "[redacted]");
    }

    public static void Write(string line)
    {
        var s = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {Redact(line).ReplaceLineEndings(" ")}";
        lock (Gate)
        {
            Recent.Enqueue(s);
            while (Recent.Count > 400) Recent.Dequeue();
            try
            {
                var f = new FileInfo(FilePath);
                if (f.Exists && f.Length > 1_000_000) File.Move(FilePath, FilePath + ".1", true);
                File.AppendAllText(FilePath, s + Environment.NewLine);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
    public static string[] Tail(int n) { lock (Gate) return [.. Recent.TakeLast(n)]; }
}
