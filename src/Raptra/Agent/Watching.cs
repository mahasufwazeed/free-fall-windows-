using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.Agent;

/// "Tell me when the download is finished": Raptra keeps watch, and tells the PC and the phone. What tells a phone something
/// while nobody looks at it is here, too.
public sealed partial class AppState
{
    public Vigils Vigils { get; } = Vigils.Load(DateTime.Now);
    Watchman? _watchman;
    Watchman Watchman => _watchman ??= new(Vigils, new()
    {
        Battery = BatteryNow, Loads = LoadsNow, Running = SystemControl.RunningApp, Look = LookFor,
        Ask = (v, pictures) => { if (_session is not { Open: true } s) return false; s.Look(v.Id, v.What, v.Seen, pictures); return true; },
        Over = Happened, Changed = () => { Told(); Changed(nameof(Vigils)); TellPhones(true); KeepAwake(); },
    });
    /// The window that was in front when the user asked. It may lie under others by now.
    readonly Dictionary<string, nint> _watched = [];
    /// What is to be done now that it has happened. It waits until Raptra is free.
    readonly Queue<Vigil> _follow = new();

    static int? BatteryNow() => System.Text.RegularExpressions.Regex.Match(SystemControl.Run(new Quick(Do.Battery), 0), @"^\D{0,12}(\d{1,3}) ?%") is { Success: true } m ? int.Parse(m.Groups[1].Value) : null;
    static List<(string, DateTime, bool)> LoadsNow()
    {
        var o = new List<(string, DateTime, bool)>();
        try
        {
            foreach (var f in new DirectoryInfo(Environment.GetEnvironmentVariable("RAPTRA_PLACES") is { Length: > 0 } own ? own : FileNames.Downloads()).EnumerateFileSystemInfos())
                if ((f.Attributes & FileAttributes.Hidden) == 0 && !f.Name.StartsWith('.') && !f.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
                    // A download that was given up lies there for years.
                    if (!Vigils.Unfinished(f.Name) || DateTime.Now - f.LastWriteTime < TimeSpan.FromMinutes(10)) o.Add((f.Name, f.LastWriteTime > f.CreationTime ? f.LastWriteTime : f.CreationTime, Vigils.Unfinished(f.Name)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return o;
    }

    /// Begins to keep watch, ends it, or says what is watched.
    string Watched(Quick q, nint window, PhoneDevice? from)
    {
        var now = DateTime.Now;
        switch (q.What)
        {
            case Do.Watched:
                return Vigils.All.Count == 0 ? "I am not keeping watch for anything" : string.Join("\n", Vigils.All.Select(v => $"{v.Line}{(v.Seen.Length > 0 ? $" ({v.Seen})" : "")}"));
            case Do.NoWatch:
                var those = Vigils.All.Where(v => q.Text.Length == 0 || v.Line.Contains(q.Text, StringComparison.OrdinalIgnoreCase)).ToList();
                if (those.Count == 0) return "I am not keeping watch for that";
                foreach (var v in those) Unwatch(v.Id);
                return those.Count == 1 ? $"No longer keeping watch: {those[0].What}" : $"No longer keeping watch for {those.Count} things";
        }
        if (Vigils.All.Count >= Vigils.Most) return $"I already keep watch for {Vigils.Most} things. Say “stop watching” for one of them first";
        var made = Vigils.Make(q, now, BatteryNow(), LoadsNow().Any(f => f.Item3), SystemControl.RunningApp);
        if (made.Kind == "look")
        {
            if (Link != Link.Connected) return "I can only look at the screen when a model is connected. Open Settings > Models";
            if (window != 0) (_watched[made.Id], made.App) = (window, Processes.Name(WindowList.OwnerOf(window).Pid));
        }
        made.From = from?.Id;
        Vigils.Add(made);
        Log.Write($"watch: began ({made.Kind}{(made.Then.Length > 0 ? ", with an order after it" : "")}, until {made.Until:HH:mm})"); // never what it is about
        Told();
        Changed(nameof(Vigils));
        KeepAwake();
        TellPhones(true);
        var where = S.PhoneOn && S.Phones.Count > 0 ? "here and on your phone" : "here";
        return made.Then.Length > 0 ? $"I keep watch: {made.What}. Then I do this: {made.Then}" : $"I keep watch: {made.What}. I will tell you {where}";
    }
    public void Unwatch(string id) { if (id == "pack") { StopPack(); return; } _watched.Remove(id); if (Watchman.Forget(id)) Log.Write("watch: ended by the user"); }

    /// The screen as the model sees it for a task, and the window it is about when something lies over that.
    async System.Threading.Tasks.Task<(List<byte[]>?, string?)> LookFor(Vigil v)
    {
        if (_locked) return (null, "The PC is locked, so I cannot see it right now");
        if (_session is not { Open: true } s) return (null, "The model is not connected right now");
        var window = _watched.GetValueOrDefault(v.Id);
        try { return (await System.Threading.Tasks.Task.Run(() => s.Pictures(window)), null); }
        catch (Exception e) when (e is CaptureException or System.Runtime.InteropServices.COMException or System.ComponentModel.Win32Exception or UiaException or InvalidOperationException) { return (null, e is CaptureException ? e.Message : null); }
    }
    void ISessionHost.Saw(string id, string word, string text, string? error) => On(() => Watchman.Saw(id, word, T(text), error, DateTime.Now));

    void Happened(Vigil v, string text, bool happened)
    {
        _watched.Remove(v.Id);
        Log.Write($"watch: {(happened ? "it happened" : "ended without it")} ({v.Kind}, {v.Looks} looks, {(DateTime.Now - v.Since).TotalMinutes:0} min)");
        if (happened && v.Then.Length > 0)
        {
            _follow.Enqueue(v);
            foreach (var d in BellsFor(v.From)) Bells.Ring(d, "watch", T("What you waited for has happened"), $"{T(text)}. {T($"Now I do this: {v.Then}")}", TimeSpan.FromHours(24), Environment.TickCount64);
            return;
        }
        Alarms.Add(new() { Kind = "watch", Text = text, At = DateTime.Now });
    }
    void LookAtWatch()
    {
        Watchman.Tick(DateTime.Now);
        _bells?.Tick(Environment.TickCount64);
        if (_follow.Count == 0 || IsBusy || Talking || Confirming is not null || _locked) return;
        var v = _follow.Dequeue();
        Log.Write("watch: does what was to follow");
        if (S.Phones.Find(p => p.Id == v.From) is { } d) OrderFromPhone(d, v.Then, false, null); else Submit(v.Then, false);
    }

    // The bells

    Bells? _bells;
    Bells Bells => _bells ??= new((d, o, key) => Phones.Post(d, o, key), d => _phones?.Connected(d) == true, Push);
    /// The phone it was asked on. Asked on the PC: every phone, because the user may be anywhere by now.
    List<PhoneDevice> BellsFor(string? from) => !S.PhoneOn ? [] : S.Phones.Where(p => from is null || p.Id == from).ToList() is { Count: > 0 } some ? some : [.. S.Phones];

    void RingPhones(Alarm a, string text)
    {
        var title = a.Kind switch { "timer" => "Timer", "alarm" => "Alarm", "reminder" => "Reminder", "pack" => "The pack is back", _ => "What you waited for" };
        foreach (var d in BellsFor(null)) Bells.Ring(d, a.Kind, T(title), text, a.Kind is "timer" or "alarm" ? TimeSpan.FromMinutes(20) : TimeSpan.FromHours(24), Environment.TickCount64);
    }

    // Messages for a page that is closed

    string? _pushKey;
    /// Made once, when the first phone asks for it.
    string PushKey { get { if (_pushKey is null && (_pushKey = KeyVault.Read("push")) is null) KeyVault.Save("push", _pushKey = WebPush.NewKey()); return _pushKey!; } }
    readonly Dictionary<string, PushPlace?> _places = [];
    PushPlace? PlaceOf(PhoneDevice d)
    {
        if (_places.TryGetValue(d.Id, out var p)) return p;
        try { return _places[d.Id] = KeyVault.Read($"push-{d.Id}") is { } s ? PushPlace.Read(JsonDocument.Parse(s).RootElement) : null; }
        catch (JsonException) { return _places[d.Id] = null; }
    }
    void PushFromPhone(PhoneDevice d, JsonElement m)
    {
        var p = m.TryGetProperty("place", out var where) && where.ValueKind == JsonValueKind.Object ? PushPlace.Read(where) : null;
        if (p == PlaceOf(d)) return;
        _places[d.Id] = p;
        if (p is null) KeyVault.Delete($"push-{d.Id}"); else KeyVault.Save($"push-{d.Id}", JsonSerializer.Serialize(new { endpoint = p.Endpoint, p256dh = p.P256dh, auth = p.Auth }));
        Log.Write($"phone: {(p is null ? "takes no messages while it is closed" : $"takes messages while it is closed, over {new Uri(p.Endpoint).Host}")}");
    }
    /// Phones whose page is open but not on the screen: a browser on a phone stops it within seconds.
    readonly HashSet<string> _asleep = [];
    string _newsOf = "";
    /// A question, and the end of what was asked for on a phone, go to a page that nobody sees right now.
    void PushNews()
    {
        if (_orderFrom is not { } d || !S.PhoneOn || PlaceOf(d) is null) return;
        var (key, kind, title, text) = Confirming is { } c ? (c.Id, "question", "Raptra asks", c.Summary)
            : Question is { } q ? (q.Goal + q.Summary, "question", "Raptra has a question", q.Summary)
            : Task is { Ended: not null } t && _viaPhone ? (t.Id, "result", t.Landed ? "Done." : "That did not work.", Answer is { Length: > 0 } a ? a : t.Problem ?? t.Title) : ("", "", "", "");
        if (key.Length == 0 || key == _newsOf) return;
        _newsOf = key;
        if (_phones?.Connected(d) == true && !_asleep.Contains(d.Id)) return;
        Push(d, new() { ["t"] = "bell", ["id"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..16], ["kind"] = kind, ["title"] = T(title), ["text"] = Cut(T(text), 400), ["at"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() }, kind == "question" ? 120 : 24 * 3600);
    }
    async void Push(PhoneDevice d, JsonObject what, int seconds)
    {
        if (PlaceOf(d) is not { } to) return;
        var status = await WebPush.Send(PushKey, to, PairCode.Web, Encoding.UTF8.GetBytes(what.ToJsonString()), seconds);
        On(() =>
        {
            Log.Write($"phone: a message for the closed page, {(status is >= 200 and < 300 ? "sent" : status == 0 ? "nobody was reached" : $"not taken ({status})")}");
            // The page was removed there, or its browser gave it another address.
            if (status is 404 or 410) { _places[d.Id] = null; KeyVault.Delete($"push-{d.Id}"); }
        });
    }
}
