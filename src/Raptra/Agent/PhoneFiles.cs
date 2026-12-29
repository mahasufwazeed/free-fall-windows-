using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.Agent;

/// A file that came from a phone. It waits aside until the order comes that it belongs to: what the user took back leaves no trace.
/// `Look`: a small picture of it that the phone made, because not every PC can open what a phone films.
public sealed record PhoneFile(string Id, string Path, string Name, string Type, long Size, DateTime At, string? Look = null, bool Kept = false);

/// The files on their way between this PC and the phones, in both directions. The rules are in Parcels.cs.
public sealed class PhoneFiles : IDisposable
{
    /// The usual relays are free for everybody, so a file has to end there. Over a relay of the user's own it may be large.
    public const long Free = 300_000_000, Own = 4_000_000_000;
    const long LookMost = 3_000_000, Spare = 500_000_000;
    const int Together = 60, Forgotten = 15 * 60_000, Patient = 24 * 3600_000, Unclaimed = 2 * 60;

    sealed class In(Receiving into, string of) { public readonly Receiving Into = into; public readonly string Of = of; public bool News; public long Told; }
    sealed class Out(PhoneDevice to, string id, FileStream from, string name)
    {
        public readonly PhoneDevice To = to;
        public readonly string Id = id, Name = name;
        public readonly FileStream From = from;
        public readonly long Size = from.Length, Began = Environment.TickCount64;
        public readonly Sending Way = new(from.Length);
        public long Offered = -10_000, Heard = Environment.TickCount64;
        public bool Wanted;
    }

    readonly Lock _gate = new();
    readonly Dictionary<(string Phone, string File), In> _in = [];
    readonly Dictionary<(string Phone, string File), PhoneFile> _done = [];
    readonly Dictionary<(string Phone, string File), string> _looks = [];
    readonly Queue<(string, string)> _order = [];
    readonly List<Out> _out = [];
    readonly Action<PhoneDevice, JsonObject, string?> _post;
    readonly Action<PhoneDevice, byte[], int> _piece;
    readonly Func<string> _folder;
    readonly Func<long> _most;
    readonly Timer _tick;
    readonly string _under;

    /// A file is there, whole.
    public event Action<PhoneDevice, PhoneFile>? Came;
    /// The phone took one back, or it was not taken.
    public event Action<PhoneDevice, string>? Never;
    /// One went to the phone. The last value: why it did not.
    public event Action<PhoneDevice, string, string?>? Went;
    /// Something moved on.
    public event Action? Changed;
    public Func<PhoneDevice, bool> Here { get; init; } = _ => true;

    public PhoneFiles(Action<PhoneDevice, JsonObject, string?> post, Action<PhoneDevice, byte[], int> piece, Func<string> folder, Func<long> most)
    {
        (_post, _piece, _folder, _most) = (post, piece, folder, most);
        _under = Path.Combine(Paths.Data, "incoming");
        // Left by a Raptra that ended in the middle.
        try { if (Directory.Exists(_under)) foreach (var f in Directory.EnumerateFiles(_under).Where(f => f.EndsWith(".part") || f.EndsWith(".look"))) File.Delete(f); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        // What goes wrong on a clock ends the whole app. A file is never worth that.
        _tick = new(_ => { try { Tick(); } catch (Exception e) when (e is not OutOfMemoryException) { if (e.GetType().Name is var s && s != _failed) Log.Write($"phone files: {_failed = s}: {e.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}"); } }, null, Timeout.Infinite, Timeout.Infinite);
    }

    string? _failed;

    /// What is on its way: the names, and how much of all of it is there.
    public (string Name, double Part, bool Leaves)? Moving
    {
        get
        {
            lock (_gate)
            {
                if (_out.FirstOrDefault() is { } o) return (o.Name, o.Way.Part, true);
                return _in.Values.Where(i => i.Of.Length == 0).MaxBy(i => i.Into.Heard) is { } n && Environment.TickCount64 - n.Into.Heard < 10_000 ? (n.Into.Name, n.Into.Part, false) : null;
            }
        }
    }
    public PhoneFile? Find(PhoneDevice d, string id) { lock (_gate) return _done.GetValueOrDefault((d.Id, id)) is { } f ? f with { Look = _looks.GetValueOrDefault((d.Id, id)) } : null; }

    // From the phone

    public void Said(PhoneDevice d, JsonElement m)
    {
        var f = m.Text("f");
        if (!FilePiece.Named(f)) return;
        switch (m.Text("t"))
        {
            case "file": Offered(d, f, m); break;
            case "filestop":
                lock (_gate)
                {
                    if (_in.Remove((d.Id, f), out var gone)) { gone.Into.Dispose(); Log.Write("phone: stopped sending a file"); }
                    if (_done.TryGetValue((d.Id, f), out var back) && !back.Kept) { _done.Remove((d.Id, f)); Away(back.Path); Log.Write("phone: took a file back"); }
                    if (_looks.Remove((d.Id, f), out var look) && look.Length > 0) Away(look);
                }
                Never?.Invoke(d, f);
                Changed?.Invoke();
                break;
            case "filegot": Taken(d, f, m); break;
            case "fileno":
                Out? no;
                lock (_gate) { no = _out.Find(o => o.Id == f && o.To.Id == d.Id); if (no is not null) Drop(no); }
                if (no is not null) Went?.Invoke(d, no.Name, m.Text("why") is { Length: > 0 and <= 200 } why ? why : "The phone did not take it.");
                break;
        }
    }

    void Offered(PhoneDevice d, string f, JsonElement m)
    {
        var (key, no) = ((d.Id, f), false);
        void No(string why) { Log.Write($"phone: a file was not taken: {why}"); no = true; _post(d, new() { ["t"] = "fileno", ["f"] = f, ["why"] = why }, null); }
        lock (_gate)
        {
            if (_done.ContainsKey(key) || _looks.ContainsKey(key)) { Tell(d, f, null); return; }
            if (_in.TryGetValue(key, out var had)) { had.Into.Heard = Environment.TickCount64; Tell(d, f, had); return; }
            foreach (var (k, old) in _done.Where(x => !x.Value.Kept && (DateTime.Now - x.Value.At).TotalMinutes > Unclaimed).ToList()) { _done.Remove(k); Away(old.Path); }
            if (!m.TryGetProperty("size", out var s) || s.ValueKind != JsonValueKind.Number || !s.TryGetInt64(out var size) || size < 0) return;
            var (of, most) = (m.Text("of"), _most());
            if (of.Length > 0 && !FilePiece.Named(of)) return;
            if (most <= 0) No("Files from the phone are switched off on the PC, in Settings > Phone.");
            else if (size > (of.Length > 0 ? LookMost : most)) No($"It is larger than {FileNames.Size(most)}, and that is the most over this connection.");
            else if (_in.Count >= Together) No("Too many files at once.");
            Receiving? into = null;
            if (!no) try
            {
                Directory.CreateDirectory(_under);
                if (new DriveInfo(Path.GetFullPath(_under)).AvailableFreeSpace < size + Spare) No("The PC has too little space left for it.");
                else into = new(Path.Combine(_under, f + (of.Length > 0 ? ".look" : ".part")), FileNames.Clean(m.Text("name")), m.Text("type") is { Length: <= 100 } type ? type : "", size) { Heard = Environment.TickCount64 };
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { No("The PC could not write it down."); }
            if (into is not null) { _in[key] = new(into, of); Tell(d, f, _in[key], true); }
        }
        if (no) { Never?.Invoke(d, f); return; }
        Awake();
        Finish(d, f);
        Changed?.Invoke();
    }

    public void Got(PhoneDevice d, byte[] piece)
    {
        if (FilePiece.Read(piece) is not { } p) return;
        lock (_gate)
        {
            if (!_in.TryGetValue((d.Id, p.File), out var i))
            {
                // Its last word did not hear that all is there.
                if (_done.ContainsKey((d.Id, p.File)) || _looks.ContainsKey((d.Id, p.File))) Tell(d, p.File, null);
                return;
            }
            i.Into.Heard = Environment.TickCount64;
            try { i.Into.Put(p.N, piece.AsSpan(FilePiece.Head)); }
            catch (IOException e)
            {
                Log.Write($"phone: a file could not be written: {e.GetType().Name}");
                _in.Remove((d.Id, p.File));
                i.Into.Dispose();
                _post(d, new() { ["t"] = "fileno", ["f"] = p.File, ["why"] = "The PC could not write it down." }, null);
                System.Threading.Tasks.Task.Run(() => Never?.Invoke(d, p.File));
                return;
            }
            // Also for one that was there already: its answer may have got lost.
            i.News = true;
        }
        Awake();
        Finish(d, p.File);
    }

    void Finish(PhoneDevice d, string f)
    {
        PhoneFile file;
        lock (_gate)
        {
            var key = (d.Id, f);
            if (!_in.TryGetValue(key, out var i) || !i.Into.Done) return;
            _in.Remove(key);
            i.Into.Close();
            if (i.Of.Length > 0) { _looks[key] = ""; _looks[(d.Id, i.Of)] = i.Into.Path; Keep(key); Tell(d, f, null); if (_done.TryGetValue((d.Id, i.Of), out var whole)) System.Threading.Tasks.Task.Run(() => Whole(d, whole)); return; }
            _done[key] = file = new(f, i.Into.Path, i.Into.Name, i.Into.Type, i.Into.Size, DateTime.Now);
            Keep(key);
            Tell(d, f, null);
        }
        Log.Write($"phone: a file came ({FileNames.Size(file.Size)}, {Path.GetExtension(file.Name).ToLowerInvariant()})"); // never the name
        Whole(d, file);
    }
    void Whole(PhoneDevice d, PhoneFile file) { Came?.Invoke(d, file); Changed?.Invoke(); }
    static void Away(string path) { try { File.Delete(path); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }

    /// Are all of these here, and what the phone made of them for the model?
    public bool All(PhoneDevice d, IEnumerable<string> ids) { lock (_gate) return ids.All(f => _done.ContainsKey((d.Id, f)) && !_in.Any(i => i.Key.Phone == d.Id && i.Value.Of == f)); }
    /// The order is there: from now on they are files of this PC, in the folder for them. `Wrong`: why one is not.
    public (List<PhoneFile> Files, string? Wrong) Take(PhoneDevice d, IEnumerable<string> ids)
    {
        var o = new List<PhoneFile>();
        lock (_gate)
            foreach (var f in ids.Distinct())
            {
                if (!_done.TryGetValue((d.Id, f), out var file)) return (o, "A file did not arrive");
                if (!file.Kept)
                    try
                    {
                        var folder = _folder();
                        Directory.CreateDirectory(folder);
                        var to = FileNames.Free(folder, file.Name);
                        File.Move(file.Path, to);
                        if (FileNames.Dangerous(to)) Warn(to);
                        _done[(d.Id, f)] = file = file with { Path = to, Name = Path.GetFileName(to), Kept = true };
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write($"phone: a file could not be moved: {e.GetType().Name}"); return (o, $"{file.Name} could not be saved in {_folder()}"); }
                o.Add(file with { Look = _looks.GetValueOrDefault((d.Id, f)) });
            }
        return (o, null);
    }
    void Keep((string, string) key)
    {
        _order.Enqueue(key);
        while (_order.Count > 300 && _order.TryDequeue(out var old)) { if (_done.Remove(old, out var gone) && !gone.Kept) Away(gone.Path); if (_looks.Remove(old, out var look) && look.Length > 0) Away(look); }
    }

    /// `i`: null when all of it is there.
    void Tell(PhoneDevice d, string f, In? i, bool begins = false)
    {
        var o = new JsonObject { ["t"] = "filegot", ["f"] = f };
        if (i is null) o["done"] = true;
        else
        {
            var (to, more) = i.Into.Has();
            (o["to"], o["more"]) = (to, new JsonArray([.. more.Select(n => (JsonNode)n)]));
            if (begins) o["new"] = true;
            (i.News, i.Told) = (false, Environment.TickCount64);
        }
        _post(d, o, begins ? null : "filegot " + f);
    }

    /// Windows and macOS then ask before they run it, as with anything from the internet. A photo or a letter from the user's own phone opens as it is.
    static void Warn(string path)
    {
        try
        {
            if (!Host.Mac) File.WriteAllText(path + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
            else System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("/usr/bin/xattr") { ArgumentList = { "-w", "com.apple.quarantine", $"0083;{DateTimeOffset.UtcNow.ToUnixTimeSeconds():x};Raptra;", path }, UseShellExecute = false })?.Dispose();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or NotSupportedException) { Log.Write($"phone: a file could not be marked: {e.GetType().Name}"); }
    }

    // To the phone

    /// Null: it is on its way. Otherwise why not.
    public string? Send(PhoneDevice? to, string path)
    {
        if (to is null) return "No phone is connected yet";
        FileStream from;
        try { from = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return $"{Path.GetFileName(path)} could not be read"; }
        if (from.Length > Math.Max(_most(), Free)) { from.Dispose(); return $"{Path.GetFileName(path)} is larger than {FileNames.Size(Math.Max(_most(), Free))}, and that is the most over this connection"; }
        lock (_gate)
        {
            if (_out.Count >= Together) { from.Dispose(); return "Too many files at once"; }
            _out.Add(new(to, Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(8)), from, FileNames.Clean(Path.GetFileName(path))));
        }
        Awake();
        Changed?.Invoke();
        return null;
    }
    public void StopSending()
    {
        List<Out> all;
        lock (_gate) { all = [.. _out]; foreach (var o in all) { _post(o.To, new() { ["t"] = "filestop", ["f"] = o.Id }, null); Drop(o); } }
        if (all.Count > 0) Changed?.Invoke();
    }
    void Drop(Out o) { _out.Remove(o); o.From.Dispose(); }

    void Taken(PhoneDevice d, string f, JsonElement m)
    {
        Out? went = null;
        lock (_gate)
        {
            if (_out.Find(o => o.Id == f && o.To.Id == d.Id) is not { } o) return;
            (o.Heard, o.Wanted) = (Environment.TickCount64, true);
            bool Is(string name) => m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
            if (Is("new") && o.Way.Part > 0) o.Way.FromStart();
            var to = m.TryGetProperty("to", out var t) && t.ValueKind == JsonValueKind.Number && t.TryGetInt32(out var n) ? n : 0;
            var more = m.TryGetProperty("more", out var a) && a.ValueKind == JsonValueKind.Array ? a.EnumerateArray().Take(64).Where(x => x.ValueKind == JsonValueKind.Number && x.TryGetInt32(out _)).Select(x => x.GetInt32()).ToList() : [];
            o.Way.Got(to, more, Is("done"), Environment.TickCount64);
            if (o.Way.Done) { went = o; Drop(o); }
            else Go(o);
        }
        if (went is null) return;
        Log.Write($"phone: got a file ({FileNames.Size(went.Size)}, {went.Size / 1024.0 / Math.Max(0.1, (Environment.TickCount64 - went.Began) / 1000.0):0} KB/s, {went.Way.Lost} pieces lost)");
        Went?.Invoke(d, went.Name, null);
        Changed?.Invoke();
    }
    void Go(Out o)
    {
        while (o.Way.Next(Environment.TickCount64) is { } n)
        {
            var b = new byte[FilePiece.Length(o.Size, n)];
            o.From.Position = (long)n * FilePiece.Size;
            // It got shorter meanwhile: what is missing stays empty, and the phone hears that it is not wanted.
            if (o.From.ReadAtLeast(b, b.Length, false) < b.Length) { _post(o.To, new() { ["t"] = "filestop", ["f"] = o.Id }, null); Drop(o); return; }
            _piece(o.To, FilePiece.Pack(o.Id, n, b), o.Way.Silent);
        }
    }

    // The clock

    bool _runs;
    /// Nobody is there: a look now and then is enough.
    bool _slow;
    void Awake() { lock (_gate) if (!_runs || _slow) { (_runs, _slow) = (true, false); _tick.Change(50, 100); } }
    long _shown;
    void Tick()
    {
        var now = Environment.TickCount64;
        List<(Out Which, string Why)> lost = [];
        lock (_gate)
        {
            foreach (var (key, i) in _in.ToList())
            {
                if (i.News && now - i.Told > 200) Tell(new() { Id = key.Phone }, key.File, i);
                if (now - i.Into.Heard > Forgotten) { _in.Remove(key); i.Into.Dispose(); Log.Write("phone: a file never came to its end"); }
            }
            // One after the other: two at once would only take from each other. The first one a phone took goes on.
            foreach (var o in _out.GroupBy(o => o.To.Id).Select(g => g.First()).ToList())
            {
                // A phone that is away gets it when it comes back, but not days later.
                if (!Here(o.To)) { (o.Wanted, o.Heard) = (false, now); if (now - o.Began > Patient) { Drop(o); lost.Add((o, $"{o.Name} did not get to your phone, because it was not there.")); } continue; }
                if (now - o.Heard > Forgotten) { Drop(o); lost.Add((o, $"{o.Name} did not get to your phone. Please send it again.")); continue; }
                // Offered until it is taken. Offered again, it is a small question: how far are you? An answer that got lost comes back at once that way.
                if (now - (o.Wanted ? Math.Max(o.Offered, o.Heard) : o.Offered) > (o.Way.All ? 1000 : 3000))
                {
                    o.Offered = now;
                    if (!o.Wanted) o.Way.Anew();
                    _post(o.To, new() { ["t"] = "file", ["f"] = o.Id, ["name"] = o.Name, ["size"] = o.Size }, "file " + o.Id);
                }
                if (o.Wanted) try { Go(o); } catch (IOException) { Drop(o); lost.Add((o, "It could not be read any more.")); }
            }
            if (_in.Count == 0 && _out.Count == 0) { _runs = false; _tick.Change(Timeout.Infinite, Timeout.Infinite); }
            else if (_slow != (_slow = _in.Count == 0 && !_out.Any(o => Here(o.To)))) _tick.Change(_slow ? 1000 : 50, _slow ? 1000 : 100);
        }
        foreach (var (o, why) in lost) Went?.Invoke(o.To, o.Name, why);
        if (now - _shown > 400 || lost.Count > 0) { _shown = now; Changed?.Invoke(); }
    }

    public void Dispose()
    {
        _tick.Dispose();
        lock (_gate) { foreach (var i in _in.Values) i.Into.Dispose(); foreach (var o in _out) o.From.Dispose(); _in.Clear(); _out.Clear(); }
    }
}
