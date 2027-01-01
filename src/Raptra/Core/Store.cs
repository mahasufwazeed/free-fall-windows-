using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Raptra.Core;

public static class Paths
{
    static string? _root;
    /// Settings, history and memory. `RAPTRA_DATA` moves it (tests, portable use).
    public static string Data
    {
        get
        {
            if (_root is null)
            {
                var env = Environment.GetEnvironmentVariable("RAPTRA_DATA");
                _root = string.IsNullOrWhiteSpace(env)
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Raptra") : Path.GetFullPath(env);
                Directory.CreateDirectory(_root);
            }
            return _root;
        }
    }
    public static string File(string name) => Path.Combine(Data, name);

    public static void WriteAtomic(string path, string text)
    {
        // On the disk before it takes the old one's place: after a power cut there is the old file or the new one, never half of one.
        // A virus scanner or a backup may hold either of them for a moment: then again, for about half a second.
        var tmp = path + ".tmp";
        for (var wait = 10; ; wait *= 2)
            try
            {
                using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None)) { f.Write(System.Text.Encoding.UTF8.GetBytes(text)); f.Flush(true); }
                System.IO.File.Move(tmp, path, true);
                return;
            }
            catch (Exception e) when (wait <= 320 && (e is UnauthorizedAccessException || e is IOException and not (DirectoryNotFoundException or PathTooLongException))) { Thread.Sleep(wait); }
    }
}

public enum CompanionSpeed { Slow, Normal, Fast }
public enum Tolerance { Relaxed, Standard, Strict }

public sealed class Settings
{
    public int Version { get; set; } = 1;
    public bool Onboarded { get; set; }
    /// Mac: the build of Raptra that macOS was asked for last.
    public string AllowedBuild { get; set; } = "";
    /// Mac: the user went on without allowing all of it. They are not stopped by the same page at every start.
    public bool FewerRights { get; set; }
    public Mode Mode { get; set; } = Mode.Background;
    public double Speed { get; set; } = 0.5;
    public bool ShowCompanion { get; set; } = true;
    public bool FollowCursor { get; set; } = true;
    public bool DrawingOn { get; set; } = true;
    public bool DrawingsVisible { get; set; } = true;
    public CompanionSpeed CompanionSpeed { get; set; } = CompanionSpeed.Normal;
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
    public bool ModelSeesRaptra { get; set; }
    public bool HidePasswordManagers { get; set; } = true;
    public bool MemoryOn { get; set; }
    /// The same request at the same time on several days: offer to do it. Found in the history here, no model is asked.
    public bool NoticeHabits { get; set; } = true;
    public DateTime? HabitAsked { get; set; }
    /// What the user does not want. Marks only, not the words.
    public List<string> NotHabits { get; set; } = [];
    /// The deck offers the memory once to those who had Raptra before it was any good.
    public bool MemoryOffered { get; set; }
    /// The number, the address and the note of somebody go to the model when a request names them.
    public bool PeopleOn { get; set; } = true;
    /// For numbers without a country. Empty: that of the region Windows is set to.
    public string CountryCode { get; set; } = "";
    /// How long one task may go on by itself before it stops and waits.
    public int TaskMinutes { get; set; } = 20;
    public List<string>? Accepted { get; set; }
    public string TalkKeys { get; set; } = "Ctrl+Shift+Space";
    public string OpenKeys { get; set; } = "Ctrl+Alt+R";
    public string StopKeys { get; set; } = "";
    public string Microphone { get; set; } = "";
    /// Clear commands run at once on this PC, without a model.
    public bool FastCommands { get; set; } = true;
    /// Listens all the time for "Raptra, ..." on this PC.
    public bool HandsFree { get; set; }
    /// Hands free: a soft tone when it listens, the answer out loud, and then a moment to go on without the name.
    public bool CallSound { get; set; } = true;
    public bool CallAloud { get; set; } = true;
    public bool CallFollow { get; set; } = true;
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
    /// The user's phones may ask for things. Off until one is connected.
    public bool PhoneOn { get; set; }
    public List<Native.PhoneDevice> Phones { get; set; } = [];
    /// Another relay than the usual two: "host:port", several with commas.
    public string PhoneRelay { get; set; } = "";
    public bool PhoneSees { get; set; } = true;
    /// Files may come from the phone.
    public bool PhoneFiles { get; set; } = true;
    public bool PhoneAwake { get; set; }
    /// Plugged in, the PC does not fall asleep while a phone is connected with it. The display may go dark.
    public bool PhoneMains { get; set; } = true;
    /// Whether Raptra starts with the PC was decided: by the user, or once by the first phone.
    public bool StartDecided { get; set; }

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
                s.TaskMinutes = Math.Clamp(s.TaskMinutes, 5, 120);
                s.Models ??= [];
                s.Phones ??= [];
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
    /// What was said in a Live conversation, while the memory was on.
    public List<Turn>? Talk { get; set; }
    /// The steps of the plan that worked, when it had one.
    public List<string>? Plan { get; set; }
    /// A direct command in Raptra's own words, whatever language it was said in. What was typed is not in them.
    public List<string>? Does { get; set; }
    /// The words of a direct command, to make a workflow of it. They can hold typed text, so they are not written down.
    [JsonIgnore] public string? Asked { get; set; }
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
    /// What was said in Live conversations belongs to the memory, and so does a title made of it. That there was one stays.
    public void ForgetTalks()
    {
        foreach (var t in Tasks.Where(t => t.Talk is not null)) (t.Talk, t.Title) = (null, t.Title.StartsWith("Live on the phone") ? "Live conversation, on the phone" : "Live conversation");
        Save();
    }
    public void Save()
    {
        try { Paths.WriteAtomic(FilePath, JsonSerializer.Serialize(Tasks)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write($"history not saved: {e.Message}"); }
    }
}

/// Why Raptra ended, so that an end nobody asked for does not go unnoticed. While it runs there is a small note; an
/// end with a known reason takes the note away and writes the reason to the log.
public static class LastEnd
{
    static string Note => Paths.File("running.txt");
    /// Why it ends, as it was said first.
    public static string? Why { get; private set; }
    /// The same in one word, for the phones: off, out, update, quit, end (macOS does not say which of the two).
    public static string Word => Why switch { null => "quit", var w when w.Contains("or Quit") => "end", var w when w.Contains("shutting down") => "off", var w when w.Contains("signed out") => "out", var w when w.Contains("pdate") || w.Contains("installer") => "update", _ => "quit" };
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
        Why = why;
        Log.Write($"closing: {why}");
        try { File.Delete(Note); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

/// A small local log. No typed text, no keys, no screen content.
public static partial class Log
{
    /// The version of this program, as in the project file.
    public static readonly string AppVersion = typeof(Log).Assembly.GetName().Version?.ToString(3) ?? "?";

    static readonly Lock Gate = new();
    static readonly Queue<string> Recent = new();
    public static string FilePath => Paths.File("raptra.log");
    public static readonly HashSet<string> Secrets = [];

    [GeneratedRegex(@"\b(?:sk-[A-Za-z0-9_\-]{8,}|gsk_[A-Za-z0-9]{16,}|AIza[0-9A-Za-z_\-]{30,}|vck_[A-Za-z0-9_\-]{16,})|(?<=Bearer\s)[A-Za-z0-9._~+/=\-]{6,}|(?<=(?:key|token|secret|signature)=)[^&\s""']+", RegexOptions.IgnoreCase)]
    private static partial Regex KeyLike();

    public static string Redact(string s)
    {
        lock (Gate) foreach (var x in Secrets) if (x.Length >= 8) s = s.Replace(x, "[redacted]");
        return KeyLike().Replace(s, "[redacted]");
    }

    /// An error of Raptra's own: what it is and where it came from. No paths and no values.
    public static string Fault(Exception e) => $"{e.GetType().Name}: {e.Message}{(System.Text.RegularExpressions.Regex.Matches(e.StackTrace ?? "", @"\bRaptra\.[\w.<>`+|]+") is { Count: > 0 } at ? $" in {string.Join(" < ", at.Take(3).Select(m => m.Value))}" : "")}";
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
