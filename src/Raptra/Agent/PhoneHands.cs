using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.Agent;

/// Orders that come with files from the phone. Clear ones are done here at once; for the rest the model gets to see the files.
public sealed partial class AppState
{
    const int MostFiles = 20, PdfPages = 20, PdfEdge = 1400;
    /// So long the next orders may still speak of what was sent.
    const int Remembered = 20 * 60_000;

    PhoneFiles? _files;
    public PhoneFiles Files => _files ??= NewFiles();
    PhoneFiles NewFiles()
    {
        var f = new PhoneFiles((d, o, key) => Phones.Post(d, o, key), (d, piece, other) => Phones.Parcel(d, piece, other), FileNames.FromPhone, FilesMost) { Here = d => Phones.Connected(d) };
        f.Came += (d, file) => { LookInto(file); On(() => { Together(); TellPhones(true); }); };
        f.Never += (d, id) => On(() => { if (_waits is { } w && w.From.Id == d.Id && w.Ids.Contains(id)) { _waits = null; _phoneNote = "Not all of the files came, so Raptra did not begin."; TellPhones(true); } });
        f.Went += (d, name, why) => On(() => { Log.Write($"phone: a file to it {(why is null ? "arrived" : "did not arrive: " + why)}"); Say(why is null ? Status.Done : Status.Error, Fit(why is null ? $"{name} is on your phone" : why), 4); });
        f.Changed += () => On(() => Changed(nameof(Files)));
        return f;
    }
    /// How large a file may be. Nothing: the user does not want any.
    long FilesMost() => !S.PhoneFiles ? 0 : S.PhoneRelay.Trim().Length > 0 ? PhoneFiles.Own : PhoneFiles.Free;

    /// An order whose files are still on their way.
    sealed record Waits(PhoneDevice From, string Text, bool Spoken, string? Lang, List<string> Ids, long Since, long? Live);
    Waits? _waits;
    /// What was sent last, for the orders after it.
    (List<PhoneFile> Files, long At) _handed = ([], -Remembered);
    /// Whether the order that begins now is about them.
    bool _withFiles;

    static List<string> FilesOf(JsonElement m) => m.TryGetProperty("files", out var a) && a.ValueKind == JsonValueKind.Array ? [.. a.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).Where(FilePiece.Named).Distinct().Take(MostFiles)] : [];

    /// They are all here now: the order begins.
    void Together()
    {
        if (_waits is not { } w || !Files.All(w.From, w.Ids)) return;
        _waits = null;
        WithFiles(w);
    }

    /// `live`: the round of the conversation with the Live model it belongs to.
    void OrderWithFiles(PhoneDevice d, string text, bool spoken, string? lang, List<string> ids, long? live = null)
    {
        Log.Write($"phone: asked for something about {ids.Count} files ({text.Length} characters)");
        _phoneNote = null;
        var w = new Waits(d, text.Length > 4000 ? text[..4000] : text, spoken, lang, ids, Environment.TickCount64, live);
        if (Files.All(d, ids)) WithFiles(w); else _waits = w;
    }

    async void WithFiles(Waits w)
    {
        var (files, wrong) = Files.Take(w.From, w.Ids);
        if (wrong is not null) { _phoneNote = wrong; TellPhones(true); return; }
        if (files.Count == 0) return;
        _handed = (files, Environment.TickCount64);
        Handed.Now = [.. files.Select(f => (f.Path, f.Name))];
        // Shown to the Live model without a word: it is to look at them.
        if (Handed.Read(w.Text) is { } hand && !(w.Live is not null && w.Text.Trim().Length == 0))
        {
            _tongue = w.Lang ?? (w.Text.Trim().Length > 0 ? Tongue.Of(w.Text, _tongue) : _tongue);
            if (w.Live is not null || w.Text.Trim().Length == 0 && IsBusy) Beside(files, hand); else Hands(files, hand);
            return;
        }
        // The pages of a PDF may still be drawn.
        await System.Threading.Tasks.Task.WhenAny(System.Threading.Tasks.Task.WhenAll(files.Select(f => _drawn.TryGetValue(f.Id, out var t) ? t : System.Threading.Tasks.Task.CompletedTask)), System.Threading.Tasks.Task.Delay(20_000));
        if (w.Live is { } round) { if (_call is { } c && c.Phone.Id == w.From.Id && c.Round == round && LiveOn && _session is { Open: true } s) { s.Files(FilesFor(files, true)); s.WriteLive(w.Text, false, true); } else _phoneNote = "That did not reach the Live model, because the conversation is over. Please send it again."; TellPhones(true); return; }
        _withFiles = true;
        try { OrderFromPhone(w.From, w.Text, w.Spoken, w.Lang); } finally { _withFiles = false; }
        TellPhones(true);
    }

    /// Something is going on, and it goes on. The files are put away, and a line says where.
    async void Beside(List<PhoneFile> files, (FileJob What, string Where) hand)
    {
        try { var said = await System.Threading.Tasks.Task.Run(() => Handle(files, hand)); Caption = T(said); _phoneNote = said; }
        catch (LineException e) { _phoneNote = Wrong(e); }
        TellPhones(true);
    }

    /// A clear order about the files, done without a model.
    async void Hands(List<PhoneFile> files, (FileJob What, string Where) hand)
    {
        var names = Handed.Names(files.Select(f => f.Name));
        var title = hand.What switch { FileJob.Open => $"Open {names}", FileJob.Copy => $"Copy {names}", FileJob.Print => $"Print {names}", FileJob.Move => $"Put {names} into {Title(hand.Where)}", _ => $"Keep {names}" };
        if (Running || Confirming is not null) Replace();
        var t = new TaskRecord { Id = $"{DirectId}{++_direct}", Title = title, ModeName = Mode.Title() };
        (Answer, Trouble) = (null, null);
        Steps.Clear();
        ClearPlan();
        Question = null;
        Task = t;
        Say(Status.Working, null);
        var step = new StepView { Text = title, State = "active", Record = new() { Text = title, CmdId = t.Id } };
        Steps.Add(step);
        string? wrong = null;
        var said = "";
        var clock = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            if (Mode == Mode.DryRun && hand.What != FileJob.Keep) said = $"Planned: {title}";
            else
            {
                // A program from outside runs only after a yes, wherever it comes from.
                if (hand.What == FileJob.Open && files.Find(f => FileNames.Dangerous(f.Name)) is { } risky && !await AskDirect(new Quick(Do.Open, risky.Name), step)) throw new LineException("bad_command: " + Executor.NotAllowed);
                if (!ReferenceEquals(Task, t) || t.Ended is not null) return;
                said = await System.Threading.Tasks.Task.Run(() => Handle(files, hand));
            }
        }
        catch (LineException e) { wrong = Wrong(e); }
        if (!ReferenceEquals(Task, t) || t.Ended is not null) return;
        (step.State, step.Record.Status, step.Record.Ms) = (wrong is null ? "done" : "failed", wrong is null ? "done" : "failed", clock.Elapsed.TotalMilliseconds);
        if (wrong is null) step.Time = $"{step.Record.Ms / 1000:0.0} s";
        Log.Write($"files: {hand.What}: {(wrong is null ? "done" : "failed")}, {files.Count} files, {clock.ElapsedMilliseconds} ms");
        if (wrong is null) { Answer = T(said); Speak(Answer); }
        Trouble = wrong;
        Finish(wrong is null, wrong);
        if (wrong is null) Say(Status.Done, Fit(said), 2.5);
        TellPhones(true);
    }
    static string Wrong(LineException e) => e.Message.StartsWith("open_failed: ") ? char.ToUpperInvariant(e.Message[13]) + e.Message[14..] : Describe.Failure(e.Message);
    static string Title(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    string Handle(List<PhoneFile> files, (FileJob What, string Where) hand)
    {
        var names = Handed.Names(files.Select(f => f.Name));
        switch (hand.What)
        {
            case FileJob.Open: foreach (var f in files.Take(6)) FileDesk.Open(f.Path); return $"{names} is open";
            case FileJob.Print: foreach (var f in files) FileDesk.Print(f.Path); return $"{names} went to the printer";
            case FileJob.Copy: FileDesk.Copy([.. files.Select(f => f.Path)]); return $"{names} is on the clipboard. Press Ctrl+V where it belongs";
            case FileJob.Move when Handed.Folder(hand.Where) is { } to:
                var moved = new List<PhoneFile>();
                try
                {
                    Directory.CreateDirectory(to);
                    foreach (var f in files) { var p = FileNames.Free(to, f.Name); File.Copy(f.Path, p); File.Delete(f.Path); moved.Add(f with { Path = p, Name = Path.GetFileName(p) }); }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new LineException($"open_failed: {names} could not be put into {Title(hand.Where)}"); }
                On(() => { _handed = (moved, Environment.TickCount64); Handed.Now = [.. moved.Select(f => (f.Path, f.Name))]; });
                return $"{Handed.Names(moved.Select(f => f.Name))} is in {Title(hand.Where)}";
            default: return $"{names} is in Downloads, in the folder Raptra";
        }
    }

    // What the model gets

    /// The pages of each PDF as pictures: begun when it arrives, so they are there when the order is.
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, System.Threading.Tasks.Task<(List<string> Files, int Pages)>> _drawn = new();
    void LookInto(PhoneFile f)
    {
        if (!Path.GetExtension(f.Name).Equals(".pdf", StringComparison.OrdinalIgnoreCase)) return;
        // From a copy of its own: the file moves when its order comes.
        var to = Path.Combine(Paths.Data, "incoming", "pages-" + f.Id);
        _drawn[f.Id] = System.Threading.Tasks.Task.Run(() =>
        {
            var copy = to + ".pdf";
            try { File.Copy(f.Path, copy, true); return FileDesk.Pages(copy, to, PdfPages, PdfEdge); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ([], 0); }
            finally { try { File.Delete(copy); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
        });
        // As many as may still be spoken of.
        while (_drawn.Count > 40 && _drawn.Keys.FirstOrDefault(k => k != f.Id && !_handed.Files.Any(h => h.Id == k)) is { } old && _drawn.TryRemove(old, out var gone)) _ = gone.ContinueWith(g => { if (g.IsCompletedSuccessfully) foreach (var p in g.Result.Files) try { File.Delete(p); } catch (IOException) { } });
    }

    /// `read`: the order is about them, so the model looks into them. Otherwise it only knows that they are there.
    JsonArray FilesFor(List<PhoneFile> files, bool read) => new([.. files.Where(f => File.Exists(f.Path)).Select(f => (JsonNode)new JsonObject
    {
        ["name"] = f.Name, ["path"] = f.Path, ["type"] = f.Type, ["size"] = f.Size, ["read"] = read, ["look"] = f.Look,
        ["pages"] = _drawn.TryGetValue(f.Id, out var d) && d.IsCompletedSuccessfully ? new JsonArray([.. d.Result.Files.Select(p => (JsonNode)p)]) : null,
        ["count"] = _drawn.TryGetValue(f.Id, out var n) && n.IsCompletedSuccessfully ? n.Result.Pages : 0,
    })]);
    /// With every request the brain hears which files it may be about, also when there are none any more.
    void TellFiles(Session s, string text)
    {
        if (!Missions) return;
        if (!_withFiles && Environment.TickCount64 - _handed.At > Remembered) { if (_handed.Files.Count > 0) { _handed = ([], -Remembered); Handed.Now = []; } s.Files([]); return; }
        if (_handed.Files.Count > 0) _handed.At = _withFiles ? Environment.TickCount64 : _handed.At;
        s.Files(FilesFor(_handed.Files, _withFiles || Handed.SpeaksOfIt(text)));
    }

    // The other way

    /// The phone the order comes from that begins now.
    PhoneDevice? _orderFrom;
    /// Pictures and texts that were made only to be sent.
    static string Outbox => Path.Combine(Paths.Data, "to-phone");

    /// "Send this to my phone". Null: nothing here is meant by that for sure, so the model looks for it.
    async System.Threading.Tasks.Task<string?> CarryOut(string what, nint window, bool phone)
    {
        var to = phone ? _orderFrom : null;
        return await System.Threading.Tasks.Task.Run(() => Carry(what, window, to));
    }
    string? Carry(string what, nint window, PhoneDevice? to, List<string>? these = null)
    {
        if (!S.PhoneOn || S.Phones.Count == 0) throw new LineException("open_failed: no phone is linked. Link one in Settings > Phone");
        if (what == "screen" && to is not null && !S.PhoneSees) throw new LineException("open_failed: showing the screen is switched off on the PC, in Settings > Phone");
        try { if (Directory.Exists(Outbox)) foreach (var f in new DirectoryInfo(Outbox).EnumerateFiles()) if (f.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-1)) f.Delete(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        List<string> files;
        if (these is not null) files = these;
        else if (what == "screen")
        {
            try { files = [Capturer.Save(Outbox)]; }
            catch (Exception e) when (e is CaptureException or IOException or System.Runtime.InteropServices.COMException or System.ComponentModel.Win32Exception) { throw new LineException("open_failed: " + (_locked ? "the PC is locked, so there is no picture of the screen" : "Windows did not allow a picture right now")); }
        }
        else if (what == "copied") { files = FileDesk.Copied(Outbox); if (files.Count == 0) throw new LineException("open_failed: there is nothing on the clipboard that can be sent"); }
        else if (what == "picked") { files = FileDesk.Selected(window); if (files.Count == 0) return null; }
        else if (what.StartsWith("path ", StringComparison.Ordinal)) files = [what[5..].Trim()];
        else
        {
            files = Carried.Find(what[(what.IndexOf(' ') + 1)..], Carried.Places(), FileNames.Downloads());
            if (files.Count == 0) return null;
            if (files.Count > 1) throw new LineException($"open_failed: there are {(files.Count > 5 ? "many" : files.Count)} files like that: {string.Join(", ", files.Take(5).Select(Path.GetFileName))}. Say the whole name, or say “the newest”");
        }
        if (files.Any(Directory.Exists)) throw new LineException("open_failed: a whole folder cannot go to the phone. Select the files in it");
        if (files.Find(f => !File.Exists(f)) is { } gone) throw new LineException($"open_failed: {Path.GetFileName(gone)} is not there");
        if (files.Count > MostFiles) throw new LineException($"open_failed: {MostFiles} files at once are the most");
        if (ToPhone(files, to) is { } wrong) throw new LineException("open_failed: " + char.ToLowerInvariant(wrong[0]) + wrong[1..]);
        Log.Write($"phone: {files.Count} files go to it");
        var names = Handed.Names(files.Select(f => Path.GetFileName(f)));
        return S.Phones.Any(d => _phones?.Connected(d) == true) ? $"{names} {(files.Count > 1 ? "go" : "goes")} to your phone now" : $"{names} will be on your phone as soon as you open Raptra there";
    }

    /// "Send to > My phone" in the Explorer starts Raptra a second time, with the files. It writes down which for the one that runs.
    public static bool ForPhone(string[] args)
    {
        if (args is not ["--to-phone", .. var files]) return false;
        Directory.CreateDirectory(Outbox);
        File.WriteAllLines(Path.Combine(Outbox, $"{Guid.NewGuid():N}.list"), files);
        return true;
    }
    public async void CarryListed()
    {
        try
        {
            var said = await System.Threading.Tasks.Task.Run(() =>
            {
                var files = new List<string>();
                foreach (var l in Directory.GetFiles(Outbox, "*.list")) { files.AddRange(File.ReadAllLines(l)); File.Delete(l); }
                return files.Count == 0 ? null : Carry("these", 0, null, files);
            });
            if (said is not null) Say(Status.Done, Fit(T(said)), 4);
        }
        catch (LineException e) { Say(Status.Error, Fit(T(Wrong(e))), 6); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write($"files: a list was not read: {e.GetType().Name}"); }
    }

    /// Files from this PC to every phone that is there. When none is, to the one that was here last: it gets them when it
    /// comes back. Null: they are on their way.
    public string? ToPhone(IEnumerable<string> paths, PhoneDevice? to = null)
    {
        var there = to is not null ? [to] : S.Phones.Where(d => _phones?.Connected(d) == true).ToList();
        if (there.Count == 0 && S.Phones.MaxBy(d => d.Seen ?? d.Added) is { } last) there.Add(last);
        if (there.Count == 0) return "No phone is linked. Link one in Settings > Phone";
        foreach (var p in paths) foreach (var d in there) if (Files.Send(d, p) is { } wrong) return wrong;
        return null;
    }
}
