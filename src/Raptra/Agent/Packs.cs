using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.Agent;

/// "Go through all invoices in Downloads and make a table": every file gets a helper of its own, many at the same time. They
/// only read. The pack works beside everything else, and what it brings back is a table and an answer.
public sealed partial class AppState
{
    /// The one that is out, or the last one that came back.
    public Pack? Pack { get; private set; }
    CancellationTokenSource? _packStop;
    public bool PackOut => _packStop is not null;
    /// The model wants to send one out. The user is asked as soon as Raptra is free.
    Quick? _packWaits;
    PhoneDevice? _packFor;
    readonly Dictionary<string, TaskCompletionSource<JsonObject>> _packAsks = [];
    /// Drawing pages is work for this PC and not for the model.
    readonly SemaphoreSlim _packDraws = new(4);
    /// So many at the same time at the beginning, for a model of a company. One on this PC has enough to do with one.
    const int PackStart = 8;

    /// Null: no folder of that name is here. Then the model looks what is meant.
    async System.Threading.Tasks.Task<string?> SendPack(Quick q, StepView step, nint window, bool phone)
    {
        var order = PackOrder.From(q.Text);
        if (PackOut) throw new LineException("open_failed: the pack is already out. Wait until it is back, or say “stop the pack”");
        if (_session is not { Open: true } || !Missions) throw new LineException("open_failed: the pack needs a model, and none is connected. Open Settings > Models");
        var from = phone ? _orderFrom : _packFor;
        _packFor = null;
        List<string> folders = order.Where.Length > 0 ? await System.Threading.Tasks.Task.Run(() => PackOrder.Folders(order.Where, Carried.Places()))
            : FileDesk.Folder(window) is { } open ? [open] : throw new LineException("open_failed: no folder is open in front. Say which one, such as “in Downloads”");
        if (folders.Count == 0) return null;
        string Near(string f) => $"{Path.GetFileName(Path.GetDirectoryName(f))}/{Path.GetFileName(f)}";
        if (folders.Count > 1) throw new LineException($"open_failed: there are {folders.Count} folders called “{order.Where}”: {string.Join(", ", folders.Take(4).Select(Near))}. Say which one, such as “{Near(folders[0])}”");
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(folders[0]));
        var (files, closed, more) = await System.Threading.Tasks.Task.Run(() => PackOrder.In(folders[0], order.Kind));
        if (more) throw new LineException($"open_failed: there are more than {PackOrder.Most} files in “{name}”. Choose a folder with fewer");
        if (files.Count == 0) throw new LineException($"open_failed: there is nothing in “{name}” that the pack can read{(closed > 0 ? $". {closed} {(closed == 1 ? "file is" : "files are")} of an old or closed kind" : "")}");
        var who = Disclosure.Recipients(S.Provider, S.Model, null, null);
        // So many files at once are more than a look at the screen. Nothing of it leaves this PC with a model that runs here.
        if (who.Count > 0 && !q.Now)
        {
            if (Confirming is not null) throw new LineException("open_failed: Raptra waits for another answer first");
            if (!await AskDirect(q with { N = files.Count }, step, $"In “{name}”. What is in them goes to {Disclosure.List(who)}, one question for each file or a few more.")) throw new LineException("bad_command: " + Executor.NotAllowed);
            if (PackOut || _session is not { Open: true }) throw new LineException("open_failed: the model is not connected any more");
        }
        var stop = _packStop = new();
        var pack = Pack = new(order, folders[0], files, who.Count > 0 ? PackStart : 1) { From = from?.Id, Closed = closed, Asked = q.Now ? null : name };
        pack.Changed += () => On(() => { if (ReferenceEquals(Pack, pack)) Changed(nameof(Pack)); });
        _ = Lead(pack, stop);
        return $"The pack is out: {files.Count} {(files.Count == 1 ? "file" : "files")} in “{name}”, a helper for each. I tell you when it is back";
    }

    async System.Threading.Tasks.Task Lead(Pack p, CancellationTokenSource stop)
    {
        Log.Write($"pack: out with {p.Rows.Count} files, {p.Helpers} at a time");
        KeepAwake();
        Changed(nameof(Pack));
        TellPhones(true);
        string? wrong = null;
        try { await p.Go(AskPack, DrawPack, stop.Token); }
        catch (OperationCanceledException) { wrong = "Stopped by you"; }
        catch (InvalidOperationException e) { wrong = e.Message; }
        _session?.EndPack();
        foreach (var a in _packAsks.Values.ToList()) a.TrySetCanceled();
        _packAsks.Clear();
        // What was read before it was stopped is not lost.
        if (p.Rows.Exists(r => r.State == "done"))
            try { await System.Threading.Tasks.Task.Run(() => p.Save(PackPlace)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { wrong ??= "The table could not be saved in your documents"; Log.Write($"pack: not saved, {e.GetType().Name}"); }
        if (wrong is not null) p.End(wrong);
        (_packStop, var from) = (null, S.Phones.Find(d => d.Id == p.From));
        stop.Dispose();
        Log.Write($"pack: {(wrong is null ? "back" : "ended early")} after {(DateTime.Now - p.Since).TotalSeconds:0} s, {p.Rows.Count(r => r.State == "done")} read, {p.Rows.Count(r => r.State == "other")} of another kind, {p.Rows.Count(r => r.State == "failed")} not read, {p.Questions} questions, up to {p.Highest} at a time"); // never what is in them
        KeepAwake();
        var t = new TaskRecord { Id = $"{DirectId}{++_direct}", Title = p.Order.What, Started = p.Since.ToUniversalTime(), Ended = DateTime.UtcNow, Landed = wrong is null, Problem = wrong, Answer = p.Answer, ModeName = Mode.Title() };
        t.Steps = [new() { Text = $"The pack read {p.Rows.Count(r => r.State == "done")} of {p.Rows.Count} files", Status = wrong is null ? "done" : "failed" }];
        History.Add(t);
        Changed(nameof(Recent), nameof(Pack));
        if (wrong is not "Stopped by you") Alarms.Add(new() { Kind = "pack", Text = p.Short, At = DateTime.Now });
        // Asked on the phone, the table belongs there, too.
        if (from is not null && p.Table is { } table && File.Exists(table)) ToPhone([table], from);
        if (!IsBusy && !LiveOn && Question is null)
        {
            Steps.Clear();
            ClearPlan();
            (Task, Answer, Trouble) = (t, p.Answer, null);
            AnswerWanted?.Invoke();
        }
        TellPhones(true);
    }

    static string PackPlace => Environment.GetEnvironmentVariable("RAPTRA_PLACES") is { Length: > 0 } test ? Path.Combine(test, "Raptra") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments, Environment.SpecialFolderOption.Create), "Raptra");

    /// One question of the pack to the model. The brain answers it beside everything else that it does.
    async System.Threading.Tasks.Task<JsonObject> AskPack(string what, JsonObject about, CancellationToken stop)
    {
        var id = Guid.NewGuid().ToString("N")[..12];
        var pages = (about["pages"] as JsonArray)?.Select(p => p!.ToString()).ToList() ?? [];
        try
        {
            // The line can be gone for a moment. For longer it is no use.
            for (var i = 0; _session is not { Open: true }; i++) { if (i > 240) throw new InvalidOperationException("The model is not connected any more"); await System.Threading.Tasks.Task.Delay(250, stop); }
            var said = _packAsks[id] = new(TaskCreationOptions.RunContinuationsAsynchronously);
            _session.Pack(id, what, about);
            try { return await said.Task.WaitAsync(TimeSpan.FromSeconds(200), stop); }
            catch (TimeoutException) { throw new PackBusyException("The model did not answer in time"); }
            catch (System.Threading.Tasks.TaskCanceledException) when (!stop.IsCancellationRequested) { throw new PackBusyException("The model was not connected for a moment"); }
        }
        finally
        {
            _packAsks.Remove(id);
            foreach (var f in pages) try { File.Delete(f); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
    void ISessionHost.Packed(string id, JsonObject? said, string? error, bool busy) => On(() =>
    {
        if (!_packAsks.TryGetValue(id, out var a)) return;
        if (said is not null) a.TrySetResult(said); else a.TrySetException(busy ? new PackBusyException(error ?? "The model is busy") : new InvalidOperationException(error ?? "The model could not do it"));
    });
    /// A new connection knows nothing of the questions of the old one.
    void PackAsksAgain() { foreach (var a in _packAsks.Values.ToList()) a.TrySetCanceled(); }

    async System.Threading.Tasks.Task<(List<string>, int)> DrawPack(string file, int most)
    {
        await _packDraws.WaitAsync();
        try
        {
            var to = Path.Combine(Paths.Data, "incoming", $"pack-{Guid.NewGuid():N}");
            return await System.Threading.Tasks.Task.Run(() => { Directory.CreateDirectory(Path.GetDirectoryName(to)!); return FileDesk.Pages(file, to, most, PdfEdge); });
        }
        finally { _packDraws.Release(); }
    }

    public void StopPack()
    {
        if (_packStop is null) return;
        Log.Write("pack: stopped by the user");
        _packStop.Cancel();
    }
    /// Its card is not wanted any more.
    public void PutPackAway() { if (!PackOut) { Pack = null; Changed(nameof(Pack)); } }
    public void OpenPackTable()
    {
        if (Pack?.Table is not { } t) return;
        try { if (File.Exists(t)) FileDesk.Open(t); else Say(Status.Error, "The table is not there any more", 3); }
        catch (LineException e) { Say(Status.Error, Fit(e.Message[(e.Message.IndexOf(':') + 1)..].Trim()), 4); }
    }

    /// "How is the pack doing", "stop the pack".
    string Packed(Quick q)
    {
        if (q.What == Do.NoPack) { if (!PackOut) return "No pack is out"; StopPack(); return "The pack is called back"; }
        return Pack is null ? "No pack is out" : PackOut ? Pack.Line : $"The pack is back. {Pack.Answer}";
    }
    void LookAtPack()
    {
        if (_packWaits is not { } q || IsBusy || Talking || LiveOn && Confirming is not null || Confirming is not null || Question is not null || _locked) return;
        _packWaits = null;
        _ = RunDirect([q], false, true);
    }
    /// The model's own wish. Whatever a page made it want: the user is asked, and hears how many files it is about.
    string PackWanted(Quick q)
    {
        if (PackOut || _packWaits is not null) throw new LineException("open_failed: a pack is already out");
        (_packWaits, _packFor) = (q with { Now = false }, _viaPhone ? _orderFrom : null);
        return "The user is asked now whether the pack may read these files. It works by itself from there, and the user gets a table and an answer. There is nothing more to do for this: finish with done";
    }
}
