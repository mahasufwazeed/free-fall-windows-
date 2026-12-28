using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Text.Unicode;

namespace Raptra.Core;

/// One thing Raptra remembers: something the user told it ("fact"), a request and how it went ("task"), or a turn of a
/// Live conversation in which nothing was done ("talk").
public sealed class Note
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string Kind { get; set; } = "task";
    public string Text { get; set; } = "";
    /// What came out of it, in one or two sentences.
    public string? Result { get; set; }
    public string? App { get; set; }
    public bool Worked { get; set; } = true;
    /// The steps that led there, as in the step list. Never what was typed.
    public List<string>? How { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
    public int Times { get; set; } = 1;
    /// It was said in a Live conversation.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Live { get; set; }
    [JsonIgnore] public bool Fact => Kind == "fact";
}

/// Everything the user asked for and told Raptra, on this PC only. Nothing is thrown away because a list is full, and
/// a request takes along only what has to do with it.
///
/// The file is a journal: each change is one line with a checksum, added at the end and written through to the disk. A
/// crash or a power cut can damage the last line at most. A damaged line is left out, what it held comes back from the
/// daily copy, and the rest stays as it is.
public sealed partial class Memory : IDisposable
{
    public const int MaxNotes = 20_000, MaxText = 400, MaxResult = 600, MaxSteps = 14;
    readonly string _folder;
    readonly Lock _gate = new();
    readonly List<Note> _notes = [];
    readonly Dictionary<string, Note> _byId = [];
    string File1 => Path.Combine(_folder, "memory.jsonl");
    string Copy => Path.Combine(_folder, "memory.copy.jsonl");
    string Damaged => Path.Combine(_folder, "memory.damaged.jsonl");
    string Old => Path.Combine(_folder, "memory.json");

    /// Lines that could not be read when it was opened, and how many notes the daily copy gave back.
    public (int Damaged, int Restored) Repaired { get; private set; }

    static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) };
    sealed class Line { public string Op { get; set; } = "put"; public Note? Note { get; set; } public string? Id { get; set; } }

    Memory(string folder)
    {
        _folder = folder;
        new Thread(Writer) { IsBackground = true, Name = "raptra-memory" }.Start();
    }

    public static Memory Load(string? folder = null)
    {
        var m = new Memory(folder ?? Paths.Data);
        for (var i = 0; ; i++)
            try { m.Open(); return m; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (i < 8) { Thread.Sleep(60); continue; }
                // Something holds the file. It is read as soon as that lets go, and before anything is written: an empty
                // memory must never take the place of a full one.
                Log.Write($"memory: not readable yet, trying again: {e.Message}");
                m.Enqueue(m.Open);
                return m;
            }
    }

    // What is in it

    public bool IsEmpty { get { lock (_gate) return _notes.Count == 0; } }
    public int Count { get { lock (_gate) return _notes.Count; } }
    /// Newest first.
    public List<Note> Facts { get { lock (_gate) return [.. _notes.Where(n => n.Fact).OrderByDescending(n => n.At)]; } }
    public List<Note> Tasks { get { lock (_gate) return [.. _notes.Where(n => !n.Fact).OrderByDescending(n => n.At)]; } }

    /// Something the user said to remember, or a preference in a request. Null when it holds a secret.
    public Note? Tell(string fact)
    {
        if (Clean(fact, MaxText) is not { } t) return null;
        lock (_gate)
        {
            var n = _notes.FirstOrDefault(x => x.Fact && x.Text.Equals(t, StringComparison.OrdinalIgnoreCase));
            // "My manager is Ravi" takes the place of "My manager is Priya". Both together would be wrong.
            if (n is null && About(t) is { } about && _notes.LastOrDefault(x => x.Fact && About(x.Text) == about) is { } old) { Unindex(n = old); n.Text = t; Index(n); }
            if (n is null) Take(n = new() { Kind = "fact", Text = t }); else (n.At, n.Times) = (DateTime.UtcNow, n.Times + 1);
            Put(n);
            return n;
        }
    }

    [GeneratedRegex(@"^(?<a>(?:my|our|the) [\p{L}\p{M}\d' -]{2,40}?) (?:is|are|was) (?!not\b).+$", RegexOptions.IgnoreCase)] private static partial Regex Statement();
    /// What a sentence of the kind "my … is …" is about.
    static string? About(string fact) => Statement().Match(fact) is { Success: true } m ? string.Join(' ', Words(m.Groups["a"].Value)) : null;

    /// Other words for something that is kept. False when they hold a secret, or when it is gone.
    public bool Change(string id, string text)
    {
        if (Clean(text, MaxText) is not { } t) return false;
        lock (_gate)
        {
            if (_byId.GetValueOrDefault(id) is not { } n) return false;
            Unindex(n);
            n.Text = t;
            Index(n);
            // Written anew, so that the old words are gone from the journal and the copy as well.
            Enqueue(Rewrite);
            return true;
        }
    }

    /// Nothing can be learned from it: one word that led to nothing, or something that was stopped before it began.
    public static bool Thin(Note n) => !n.Fact && (n.Worked && n.How is { Count: > 0 } ? false
        : Words(n.Text).Count(w => !Small.Contains(w)) <= 1 || !n.Worked && n.Result is "Stopped" or "Stopped by you" or "You took over");
    public List<Note> Thinned { get { lock (_gate) return [.. _notes.Where(Thin)]; } }

    /// One turn of a Live conversation. "Yes", "hm" and "thank you" say nothing later on.
    public Note? Talked(Turn t, string? app = null)
    {
        var did = t.Steps.Where(s => s.Status == "done").Select(s => s.Text).ToList();
        if (t.You.Length == 0 || t.Steps.Count == 0 && (t.It.Length == 0 || Words(t.You).Count(w => !Small.Contains(w)) < 2)) return null;
        var n = Record(t.You, t.Worked, t.It.Length > 0 ? t.It : t.Worked ? null : t.Steps[^1].Text, app, did, t.Steps.Count == 0 ? "talk" : "task");
        if (n is null || n.Live) return n;
        lock (_gate) { n.Live = true; Put(n); }
        return n;
    }

    /// A request that ended. The same request again renews what is known about it.
    public Note? Record(string request, bool worked, string? result = null, string? app = null, IEnumerable<string>? how = null, string kind = "task")
    {
        if (Clean(request, MaxText) is not { } t) return null;
        if (Preference(request) is { } p) Tell(p);
        var steps = how?.Select(s => Clean(s, 90)).OfType<string>().ToList();
        if (steps is { Count: > MaxSteps }) steps.RemoveRange(MaxSteps, steps.Count - MaxSteps);
        lock (_gate)
        {
            var n = _notes.FirstOrDefault(x => !x.Fact && x.Text.Equals(t, StringComparison.OrdinalIgnoreCase));
            var known = n is not null;
            n ??= new() { Kind = kind, Text = t, Times = 0 };
            if (kind == "task") n.Kind = kind; // this time something was done
            // One bad day does not wipe out the way that worked before.
            if (worked || !known || !n.Worked) (n.Worked, n.How) = (worked, steps is { Count: > 0 } ? steps : n.How);
            (n.At, n.Times, n.App) = (DateTime.UtcNow, n.Times + 1, app ?? n.App);
            if (result is not null && Clean(result, MaxResult) is { } r) n.Result = r;
            if (!known) Take(n);
            Put(n);
            if (_notes.Count > MaxNotes) Drop(_notes.Where(x => !x.Fact).MinBy(x => (x.Kind != "talk", x.At))!);
            return n;
        }
    }

    /// Gone means gone: from the journal, the daily copy and anything kept from a repair.
    public void Forget(params IEnumerable<string> ids)
    {
        lock (_gate)
        {
            var gone = ids.Select(i => _byId.GetValueOrDefault(i)).OfType<Note>().ToList();
            foreach (var n in gone) Remove(n);
            if (gone.Count > 0) Enqueue(Rewrite);
        }
    }
    public void Clear()
    {
        lock (_gate) { _notes.Clear(); _byId.Clear(); _words.Clear(); _spelled.Clear(); Enqueue(Rewrite); }
    }

    void Take(Note n) { _notes.Add(n); _byId[n.Id] = n; Index(n); }
    void Remove(Note n) { _notes.Remove(n); _byId.Remove(n.Id); Unindex(n); }
    void Drop(Note n) { Remove(n); Append(new() { Op = "gone", Id = n.Id }); }
    void Put(Note n) => Append(new() { Note = n });

    // The file

    static readonly uint[] Table = [.. Enumerable.Range(0, 256).Select(i => { var c = (uint)i; for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1; return c; })];
    static uint Sum(ReadOnlySpan<byte> b) { var c = ~0u; foreach (var x in b) c = Table[(c ^ x) & 255] ^ (c >> 8); return ~c; }
    static string Written(Line l) { var j = JsonSerializer.Serialize(l, Json); return $"{Sum(Encoding.UTF8.GetBytes(j)):x8} {j}\n"; }
    static Line? Read(string s)
    {
        if (s.Length < 10 || s[8] != ' ' || !uint.TryParse(s.AsSpan(0, 8), NumberStyles.HexNumber, null, out var sum) || Sum(Encoding.UTF8.GetBytes(s[9..])) != sum) return null;
        try { return JsonSerializer.Deserialize<Line>(s[9..], Json); } catch (JsonException) { return null; }
    }
    static string Text(string path) { using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); using var r = new StreamReader(f, Encoding.UTF8); return r.ReadToEnd(); }
    static (List<Line> Good, int Bad) ReadFile(string path)
    {
        if (!File.Exists(path)) return ([], 0);
        var (good, bad, text) = (new List<Line>(), 0, Text(path));
        foreach (var s in text.Split('\n')) if (s.Length > 0) { if (Read(s) is { } l) good.Add(l); else bad++; }
        // A last line without its end: the next one would be glued to it.
        return (good, bad == 0 && text.Length > 0 && text[^1] != '\n' ? 1 : bad);
    }

    void Open()
    {
        var had = File.Exists(File1);
        var (lines, bad) = ReadFile(File1);
        var repair = bad > 0 || (!had && File.Exists(Copy));
        var back = repair ? ReadFile(Copy).Good : [];
        var notes = new Dictionary<string, Note>();
        foreach (var l in back.Concat(lines))
            if (l.Op == "gone") notes.Remove(l.Id ?? "");
            else if (l.Note is { Text.Length: > 0 } n) notes[n.Id] = n;
        lock (_gate) foreach (var n in notes.Values.OrderBy(n => n.At)) if (!_byId.ContainsKey(n.Id)) Take(n);
        if (repair)
        {
            var own = lines.Select(l => l.Note?.Id).ToHashSet();
            Repaired = (bad, notes.Keys.Count(id => !own.Contains(id)));
            Log.Write($"memory: {bad} damaged lines, {Repaired.Restored} notes taken from the daily copy, {notes.Count} in all");
            if (had) File.Copy(File1, Damaged, true);
            Enqueue(Rewrite);
        }
        else if (!had && File.Exists(Old)) Import();
        else if (lines.Count > 400 && lines.Count > notes.Count * 3) Enqueue(Rewrite); // mostly outdated lines
        else if (had && (!File.Exists(Copy) || DateTime.UtcNow - File.GetLastWriteTimeUtc(Copy) > TimeSpan.FromHours(20))) Enqueue(() => Replace(Copy, Text(File1)));
    }

    /// The short lists of version 0.4 and older.
    void Import()
    {
        try
        {
            using var d = JsonDocument.Parse(File.ReadAllText(Old));
            string[] List(string name) => d.RootElement.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array ? [.. a.EnumerateArray().Select(x => x.GetString() ?? "").Reverse()] : [];
            var at = File.GetLastWriteTimeUtc(Old).AddMinutes(-60);
            lock (_gate)
                foreach (var (kind, list) in new[] { ("fact", List("Preferences")), ("task", List("Tasks")) })
                    foreach (var t in list.Where(t => t.Length > 0)) { var n = new Note { Kind = kind, Text = t, At = at = at.AddSeconds(1) }; Take(n); }
            Log.Write($"memory: {_notes.Count} notes taken over from the older version");
            Enqueue(() => { Rewrite(); File.Delete(Old); });
        }
        catch (JsonException e) { Log.Write($"memory: the older file could not be read: {e.Message}"); }
    }

    /// The whole journal anew, with only what counts. The copy too: what was forgotten must not live on in it.
    void Rewrite()
    {
        string all;
        lock (_gate) all = string.Concat(_notes.Select(n => Written(new() { Note = n })));
        if (all.Length == 0) { foreach (var f in (string[])[File1, Copy, Damaged, Old]) File.Delete(f); return; }
        Replace(File1, all);
        Replace(Copy, all);
        File.Delete(Damaged);
    }
    static void Replace(string path, string text)
    {
        var tmp = path + ".tmp";
        using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None)) { f.Write(Encoding.UTF8.GetBytes(text)); f.Flush(true); }
        File.Move(tmp, path, true);
    }

    // Writing happens in order on a thread of its own. When the disk is busy, full or locked by a scanner, it tries again.
    // Lines that wait together are written together.
    readonly LinkedList<(byte[]? Line, Action? Job)> _todo = [];
    bool _end, _busy;
    void Append(Line l) => Enqueue((Encoding.UTF8.GetBytes(Written(l)), null));
    void Enqueue(Action a) => Enqueue((null, a));
    void Enqueue((byte[]?, Action?) x) { lock (_todo) { _todo.AddLast(x); Monitor.PulseAll(_todo); } }
    void Write(byte[] s)
    {
        using var f = new FileStream(File1, FileMode.Append, FileAccess.Write, FileShare.Read, 1, FileOptions.WriteThrough);
        var was = f.Length;
        try { f.Write(s); f.Flush(true); } catch (IOException) { try { f.SetLength(was); } catch (IOException) { } throw; } // half a line would spoil the next one
    }
    void Writer()
    {
        for (var tries = 0; ;)
        {
            Action? job;
            List<byte[]> lines;
            lock (_todo)
            {
                while (_todo.Count == 0) { if (_end) return; _busy = false; Monitor.PulseAll(_todo); Monitor.Wait(_todo); }
                (job, _busy) = (_todo.First!.Value.Job, true);
                lines = [.. _todo.TakeWhile(x => x.Line is not null).Take(2000).Select(x => x.Line!)];
            }
            try
            {
                Directory.CreateDirectory(_folder);
                if (job is not null) job(); else Write([.. lines.SelectMany(l => l)]);
                tries = 0;
                lock (_todo) for (var i = 0; i < Math.Max(1, lines.Count); i++) _todo.RemoveFirst();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (tries++ is 0 or 20) Log.Write($"memory not saved yet, trying again: {e.Message}");
                if (_end && tries > 3) return;
                Thread.Sleep(Math.Min(5000, 100 * tries));
            }
        }
    }
    /// Waits until everything is on the disk.
    public bool Flush(int ms = 3000)
    {
        var end = Environment.TickCount64 + ms;
        lock (_todo) { while (_todo.Count > 0 || _busy) { var left = end - Environment.TickCount64; if (left <= 0) return false; if (_todo.Count == 0) { _busy = false; break; } Monitor.Wait(_todo, (int)Math.Min(left, 20)); } }
        return true;
    }
    public void Dispose() { Flush(); lock (_todo) { _end = true; Monitor.PulseAll(_todo); } }

    // Finding what a request is about

    readonly Dictionary<string, HashSet<Note>> _words = [];
    readonly Dictionary<string, string[]> _spelled = [];
    public static bool IsSmall(string word) => Small.Contains(word);
    static readonly HashSet<string> Small = [.. "a an the and or of to in on at for from with by is are was be it its this that my me i you your he she we they do does did please can could would will what which who how when where there here then than so as if not no yes up out into about just now again open go get make ஒரு இந்த அந்த என் எனக்கு என்ன பண்ணு பண்ண செய் வேண்டும் வேணும் மற்றும் இருக்கு".Split(' ')];

    /// Whole words of any script. Tamil and Hindi vowel signs belong to their word.
    public static IEnumerable<string> Words(string text)
    {
        var w = new StringBuilder();
        foreach (var c in text.Normalize(NormalizationForm.FormKC).ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c) || CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark) w.Append(c);
            else if (w.Length > 0) { yield return w.ToString(); w.Clear(); }
        }
        if (w.Length > 0) yield return w.ToString();
    }
    /// The word, and its beginning: "reports" finds "report", and a Tamil noun is found in any of its cases.
    static IEnumerable<string> Terms(string text) => Words(text).Where(w => !Small.Contains(w) && (w.Length > 1 || !char.IsAscii(w[0]))).SelectMany(w => w.Length > 4 ? (string[])[w, "~" + w[..4]] : [w, "~" + w]).Distinct();

    void Index(Note n)
    {
        var t = _spelled[n.Id] = [.. Terms($"{n.Text} {n.App}")];
        foreach (var w in t) { if (!_words.TryGetValue(w, out var s)) _words[w] = s = []; s.Add(n); }
    }
    void Unindex(Note n) { if (_spelled.Remove(n.Id, out var t)) foreach (var w in t) if (_words.TryGetValue(w, out var s)) { s.Remove(n); if (s.Count == 0) _words.Remove(w); } }

    /// What has to do with these words, best first.
    public List<Note> Find(string words, int most = 8, bool strict = false)
    {
        lock (_gate)
        {
            var asked = Terms(words).ToList();
            var points = new Dictionary<Note, double>();
            double all = 0;
            foreach (var w in asked)
            {
                var hits = _words.GetValueOrDefault(w);
                var rare = Math.Log(1 + (_notes.Count + 1.0) / (1 + (hits?.Count ?? 0))) * (w[0] == '~' ? 0.6 : 1);
                all += rare;
                if (hits is not null) foreach (var n in hits) points[n] = points.GetValueOrDefault(n) + rare;
            }
            if (all == 0) return [];
            var now = DateTime.UtcNow;
            return [.. points.Where(p => !strict || p.Value / all >= 0.3)
                .OrderByDescending(p => p.Value / Math.Sqrt(4 + _spelled[p.Key.Id].Length) * (1 + 0.25 / (1 + (now - p.Key.At).TotalDays / 14)) * (p.Key.Fact ? 1.2 : 1)).Take(most).Select(p => p.Key)];
        }
    }

    /// What goes along with a request: what the user told Raptra, how similar requests went, and the last few.
    public string Context(string? request = null, int most = 3800)
    {
        var o = new StringBuilder();
        void Part(string head, IEnumerable<string> rows, int limit)
        {
            var (first, end) = (true, Math.Min(most, o.Length + limit));
            foreach (var r in rows)
            {
                var add = (first ? (o.Length > 0 ? "\n" : "") + head : "") + "\n- " + r;
                if (o.Length + add.Length > end) { if (first) return; continue; }
                o.Append(add);
                first = false;
            }
        }
        var near = request is null ? [] : Find(request, 12, strict: true);
        var facts = Facts;
        Part("The user told you:", near.Where(n => n.Fact).Concat(facts).Distinct().Take(40).Select(n => n.Text), most * 45 / 100);
        var like = near.Where(n => !n.Fact && !Thin(n)).Take(3).ToList();
        Part("Earlier tasks like this one:", like.Select(n => Row(n, true)), most * 40 / 100);
        List<Note> last, said;
        var since = DateTime.UtcNow.AddDays(-2);
        lock (_gate)
        {
            said = [.. _notes.Where(n => n.Live && n.At > since).OrderByDescending(n => n.At).Take(6)];
            last = [.. _notes.Where(n => n.Kind == "task").OrderByDescending(n => n.At).Where(n => !Thin(n)).Take(14)]; // the newest first: to judge all of them takes long
        }
        // In the order it was said, or "and then the other one" makes no sense.
        Part("Said last in the live conversation, oldest first:", said.Except(like).OrderBy(n => n.At).Select(n => $"{Short(n.Text, 160)}{(n.Result is { } r ? $" → {Short(r, 160)}" : "")} ({n.At.ToLocalTime():yyyy-MM-dd HH:mm})"), most * 30 / 100);
        Part("The latest tasks, newest first:", last.Except(like).Except(said).Take(6).Select(n => Row(n, false)), most);
        return o.ToString();
    }
    static string Short(string s, int most) => s.Length <= most ? s : s[..most] + "…";
    static string Row(Note n, bool full)
    {
        var s = $"{n.Text} ({(n.Worked ? "worked" : "did not work")}, {n.At.ToLocalTime():yyyy-MM-dd})";
        if (n.Result is { } r) s += $" Result: {(full || r.Length <= 90 ? r : r[..90] + "…")}";
        if (full && n.How is { Count: > 0 } h) s += $" {(n.Worked ? "Steps that worked" : "Steps tried")}: {string.Join(" › ", h)}";
        return s;
    }

    // What counts as a preference, and what is never kept

    public static string? Preference(string text)
    {
        var t = text.Trim();
        foreach (var p in (string[])["remember that ", "remember: ", "remember "])
            if (t.StartsWith(p, StringComparison.OrdinalIgnoreCase)) return t[p.Length..];
        return ((string[])["i prefer ", "i always ", "i never ", "i like ", "i use ", "call me ", "always ", "never ", "my name is ", "என் பெயர் "])
            .Any(p => t.StartsWith(p, StringComparison.OrdinalIgnoreCase)) ? t : null;
    }

    [GeneratedRegex(@"^[A-Za-z0-9\-_./+=]{20,}$")] private static partial Regex LongToken();
    [GeneratedRegex(@"\b(?:pass ?words?|passcode|pass ?phrase|api key|secret|token|pin (?:code|number)|otp|cvv|cvc|one[- ]time code|verification code)\b|கடவுச்சொல்|பாஸ்வேர்ட்|पासवर्ड", RegexOptions.IgnoreCase)] private static partial Regex Secret();
    /// Card and account numbers.
    [GeneratedRegex(@"\b\d(?:[ -]?\d){11,18}\b")] private static partial Regex LongNumber();
    public static string? Clean(string text, int most = 200)
    {
        if (Secret().IsMatch(text)) return null;
        var t = string.Join(' ', LongNumber().Replace(text, "…").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Where(w => { var c = w.Trim('.', ',', ';', ':', '!', '?', '"', '\'', '(', ')'); return !(LongToken().IsMatch(c) && !c.StartsWith("http") && c.Any(char.IsDigit) && c.Any(char.IsLetter)); }));
        return t.Length == 0 ? null : t.Length > most ? t[..most] : t;
    }
}

/// What the user says to the memory itself. Answered on this PC, without a model.
public sealed partial record MemoryTalk(MemoryTalk.Wish What, string About)
{
    public enum Wish { Tell, Ask, Forget, ForgetAll, Did }

    [GeneratedRegex(@"^(?:(?:please|hey|ok|raptra)[\s,]+)*(?:remember|keep in mind|note|don'?t forget)(?: that|:)\s+(?<t>.+)$|^(?:(?:please|raptra)[\s,]+)*remember\s+(?!to\b|when\b|how\b|the time\b)(?<t>.+)$|^(?<t>.+?)[\s,]*(?:-?ன்?னு |என்று |என்பதை )?(?:ஞாபகம் ?வ(?:ை|ச்சுக்கோ|ச்சிக்கோ|ைத்துக்கொள்)|நினைவில் ?(?:வை|வைத்துக்கொள்|வச்சுக்கோ))[.!]*$", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex Tells();
    [GeneratedRegex(@"^(?:what do you (?:remember|know)(?: about (?<t>.+?))?|do you remember (?<t>.+?)|what did i (?:tell|say to) you about (?<t>.+?)|(?<t>.+?) ?(?:பத்தி|பற்றி) (?:உனக்கு )?என்ன (?:ஞாபகம் (?:இருக்கு|இருக்கிறது)|தெரியும்))[?.!]*$", RegexOptions.IgnoreCase)] private static partial Regex Asks();
    [GeneratedRegex(@"^(?:please )?(?:forget (?:everything|it all|all of it)|clear (?:your |the )?memory|எல்லாத்தையும் மற(?:ந்துடு|ந்துவிடு))[.!]*$", RegexOptions.IgnoreCase)] private static partial Regex Wipes();
    [GeneratedRegex(@"^(?:please )?forget (?:that |about |what i (?:said|told you) about )?(?<t>.+?)[.!]*$|^(?<t>.+?) ?(?:பத்தி|பற்றி|-?ஐ)? ?மற(?:ந்துடு|ந்துவிடு)[.!]*$", RegexOptions.IgnoreCase)] private static partial Regex Forgets();
    [GeneratedRegex(@"^what did i (?:do|ask(?: for)?|ask you)(?: (?<t>today|yesterday|this week|last))?[?.!]*$|^(?<t>இன்னைக்கு|இன்று|நேத்து|நேற்று) (?:நான் )?என்ன (?:பண்ணேன்|செய்தேன்|கேட்டேன்)[?.!]*$", RegexOptions.IgnoreCase)] private static partial Regex Dids();

    public static MemoryTalk? Parse(string said)
    {
        var s = said.Trim().Replace('’', '\'');
        if (s.Length is 0 or > 500) return null;
        string T(Match m) => m.Groups["t"].Value.Trim(' ', ',', '.');
        if (Wipes().IsMatch(s)) return new(Wish.ForgetAll, "");
        if (Dids().Match(s) is { Success: true } d) return new(Wish.Did, T(d).ToLowerInvariant() switch { "yesterday" or "நேத்து" or "நேற்று" => "yesterday", "this week" => "week", "today" or "இன்னைக்கு" or "இன்று" => "today", _ => "" });
        if (Asks().Match(s) is { Success: true } a) return new(Wish.Ask, T(a));
        if (Tells().Match(s) is { Success: true } t && T(t).Length > 1) return new(Wish.Tell, T(t));
        if (Forgets().Match(s) is { Success: true } f && T(f) is { Length: > 1 } what && what.ToLowerInvariant() is not ("it" or "that" or "this")) return new(Wish.Forget, what);
        return null;
    }
}
