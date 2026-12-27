using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Freefall.Core;

namespace Freefall.Native;

/// A phone the user connected. Its secret is in the Windows credential store, not here.
public sealed class PhoneDevice
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public DateTime Added { get; set; } = DateTime.UtcNow;
    public DateTime? Seen { get; set; }
}

/// The PC's end of the line to the phones: who may talk, in which conversation, and that nothing is done twice.
/// What the phone wants is handed on; nothing is decided here.
public sealed class PhoneHost : IDisposable
{
    public enum Pair { Off, Showing, Asking, Joined, Refused, Late }
    /// This long after its last word a phone counts as gone. It says something every 12 seconds.
    const int Quiet = 40_000;
    /// A relay that lost a picture is not asked for this long, if there is another one.
    const int Poorly = 60_000;
    static readonly TimeSpan CodeLives = TimeSpan.FromMinutes(5);

    sealed class Peer
    {
        public required byte[] Secret;
        public required string In, Out;
        public PhoneDevice? Device; // null: the code on the screen
        public PhoneSession? Now;
        public Relay? Via, FilmVia, Poor; // the relay its last words came over first; the one its film goes over; the one that lost some of it
        public long PoorAt = -Poorly;
        public string Name = "";
        public long Heard = -Quiet;
        public readonly List<(PhoneSession Session, string Name)> Fresh = [];
        public readonly Queue<string> Hellos = [], Did = [];
        public long HelloAt; public int HelloCount;
        /// How many packets each relay brought, also those another one had brought before.
        public readonly Dictionary<string, int> Came = [];
        /// The relays the phone itself reaches, as it says.
        public string Reaches = "";
    }

    readonly Lock _gate = new();
    readonly List<Peer> _peers = [];
    readonly List<Relay> _relays = [];
    readonly Func<string> _state;
    readonly string _pc;
    string _relayText = "";
    Peer? _pairing;
    DateTime _pairUntil;
    (PhoneDevice Device, byte[] Secret)? _joining;

    /// A phone wants something. Anything but the state itself; already checked, and never the same one twice.
    public event Action<PhoneDevice, JsonElement>? Wants;
    /// It shows picture `n` of the film. The last value: one was missing before it.
    public event Action<PhoneDevice, uint, bool>? Seen;
    /// A piece of sound from its microphone, perhaps twice and not in order.
    public event Action<PhoneDevice, SoundPiece>? Heard;
    public event Action? Changed;
    /// For tests: how many messages a second the relays take. 0: what is known of them.
    public int PerSecond { get; init; }
    public Func<PhoneDevice, byte[], bool> Keep { get; init; } = (d, s) => KeyVault.Save($"phone-{d.Id}", Convert.ToBase64String(s));

    public PhoneHost(string pc, Func<string> state) => (_pc, _state) = (pc.Length > 40 ? pc[..40] : pc, state);

    // Who is there

    public Pair Pairing { get; private set; }
    public string? Code { get; private set; }
    public string AskingName { get; private set; } = "";
    /// The same four digits are on the phone.
    public string AskingDigits { get; private set; } = "";
    public TimeSpan PairLeft => _pairUntil - DateTime.UtcNow;
    public bool Connected(PhoneDevice d) { lock (_gate) return _peers.Any(p => p.Device?.Id == d.Id && Here(p)); }
    public bool AnyHere { get { lock (_gate) return _peers.Any(p => p.Device is not null && Here(p)); } }
    static bool Here(Peer p) => p.Now is not null && Environment.TickCount64 - p.Heard < Quiet;
    public List<(string Name, bool Up, string? Trouble)> Lines { get { lock (_gate) return [.. _relays.Select(r => (r.Address.Host, r.Up, r.Trouble))]; } }

    /// The relays are connected only while there is a phone to talk to, or one is being connected.
    public void Use(IEnumerable<PhoneDevice> phones, bool on, string relays)
    {
        lock (_gate)
        {
            var wanted = on ? phones.ToList() : [];
            _peers.RemoveAll(p => p.Device is { } d && !wanted.Any(w => w.Id == d.Id));
            foreach (var d in wanted.Where(w => !_peers.Any(p => p.Device?.Id == w.Id)))
                if (KeyVault.Read($"phone-{d.Id}") is { } kept && Convert.TryFromBase64String(kept, new byte[PhoneCrypto.SecretBytes], out var n) && n == PhoneCrypto.SecretBytes)
                    _peers.Add(New(Convert.FromBase64String(kept), d));
            Lined(relays);
        }
        Changed?.Invoke();
    }
    static Peer New(byte[] secret, PhoneDevice? d) => new() { Secret = secret, In = "freefall/" + PhoneCrypto.Topic(secret, "pc"), Out = "freefall/" + PhoneCrypto.Topic(secret, "phone"), Device = d, Name = d?.Name ?? "" };

    void Lined(string relays)
    {
        var want = _peers.Count > 0 ? RelayAddress.All(relays) : [];
        _relayText = relays;
        foreach (var r in _relays.Where(r => !want.Contains(r.Address)).ToList()) { r.Dispose(); _relays.Remove(r); }
        foreach (var a in want.Where(a => !_relays.Any(r => r.Address == a)))
        {
            var r = new Relay(a, PerSecond);
            r.Got += (topic, body) => Got(r, topic, body);
            r.Changed += () => Changed?.Invoke();
            _relays.Add(r);
        }
        foreach (var r in _relays) r.Listen(_peers.Select(p => p.In));
    }
    /// The network changed or the PC woke up.
    public void Again() { lock (_gate) foreach (var r in _relays) r.Again(); }

    // Connecting a phone

    public string StartPairing(string relays)
    {
        lock (_gate)
        {
            End();
            var secret = RandomNumberGenerator.GetBytes(PhoneCrypto.SecretBytes);
            _peers.Add(_pairing = New(secret, null));
            _pairUntil = DateTime.UtcNow + CodeLives;
            Code = new PairCode(secret, _pc, string.IsNullOrWhiteSpace(relays) ? "" : relays).ToString();
            Pairing = Pair.Showing;
            Lined(relays);
        }
        Changed?.Invoke();
        return Code;
    }
    public void StopPairing(Pair how = Pair.Off)
    {
        lock (_gate) { End(); Pairing = how; Lined(_relayText); }
        Changed?.Invoke();
    }
    void End()
    {
        if (_pairing is not null) _peers.Remove(_pairing);
        (_pairing, Code, _joining, AskingName, AskingDigits, Pairing) = (null, null, null, "", "", Pair.Off);
    }

    /// The user looked at the name and the digits. From here on the phone has a secret of its own, and the code is worth nothing.
    public PhoneDevice? Allow(bool yes)
    {
        lock (_gate)
        {
            if (_pairing is not { Now: not null } p || Pairing != Pair.Asking) return null;
            if (!yes) { Post(p, new() { ["t"] = "refused" }); End(); Pairing = Pair.Refused; }
            else
            {
                var d = new PhoneDevice { Id = RandomNumberGenerator.GetHexString(12, true), Name = AskingName, Seen = DateTime.UtcNow };
                var secret = RandomNumberGenerator.GetBytes(PhoneCrypto.SecretBytes);
                if (!Keep(d, secret)) return null;
                _peers.Add(New(secret, d));
                _joining = (d, secret);
                Pairing = Pair.Joined;
                // It fetches the rest with its next words, as often as it needs to. Then the code ends.
                _pairUntil = DateTime.UtcNow + TimeSpan.FromSeconds(60);
                foreach (var r in _relays) r.Listen(_peers.Select(x => x.In));
                Post(p, Joined());
                Changed?.Invoke();
                return d;
            }
        }
        Changed?.Invoke();
        return null;
    }
    JsonObject Joined() => new() { ["t"] = "paired", ["id"] = _joining!.Value.Device.Id, ["secret"] = PairCode.Base64(_joining.Value.Secret), ["pc"] = _pc };

    /// Once a second or so: ends a code that nobody used.
    public void Look()
    {
        if (_pairing is null || DateTime.UtcNow < _pairUntil) return;
        StopPairing(Pairing == Pair.Joined ? Pair.Joined : Pair.Late);
    }

    // The packets

    void Got(Relay via, string topic, byte[] body)
    {
        PhoneDevice? from = null;
        JsonDocument? said = null;
        (PhoneDevice From, SoundPiece Piece)? sound = null;
        var news = false;
        lock (_gate)
        {
            if (body.Length < 30 || _peers.FirstOrDefault(p => p.In == topic) is not { } p) return;
            if (body[0] == PhoneCrypto.Hello) { Welcome(p, body); return; }
            byte[]? plain = null;
            if (p.Now is { } now && now.Mine(body)) { p.Came[via.Address.Host] = p.Came.GetValueOrDefault(via.Address.Host) + 1; plain = now.Unpack(body); }
            else if (p.Fresh.FirstOrDefault(f => f.Session.Mine(body)) is { Session: { } fresh, Name: var name } && fresh.Unpack(body) is { } first)
            {
                // Only now it is certain that a phone with the secret is there, and not a copy of an old hello.
                if (p == _pairing && Pairing != Pair.Showing) return; // the first one counts
                (plain, p.Now, p.Name, news) = (first, fresh, name, true);
                p.Fresh.Clear();
            }
            if (plain is { Length: > 1 } && plain[0] == SoundPiece.Mark && p.Device is { } talks && SoundPiece.Read(plain) is { } piece)
            {
                news |= !Here(p);
                (p.Heard, sound) = (Environment.TickCount64, (talks, piece));
            }
            else
            {
                if (plain is not { Length: > 1 } || plain[0] != 0) return;
                try { said = JsonDocument.Parse(plain.AsMemory(1)); } catch (JsonException) { return; }
                news |= !Here(p);
                p.Heard = Environment.TickCount64;
                p.Via = via;
                var t = said.RootElement.ValueKind == JsonValueKind.Object ? said.RootElement.Text("t") : "";
                if (p.Device is null) { AtTheDoor(p); news = true; }
                else
                {
                    p.Device.Seen = DateTime.UtcNow;
                    if (t == "ping" && Clean(said.RootElement.Text("over")) is { Length: > 0 } over && over != p.Reaches && over != "A phone")
                    {
                        p.Reaches = over;
                        Log.Write($"phone: reaches {over} of {_relays.Count} relays");
                    }
                    if (t == "seen" && !news)
                    {
                        if (said.RootElement.TryGetProperty("n", out var num) && num.ValueKind == JsonValueKind.Number && num.TryGetUInt32(out var n)) Seen?.Invoke(p.Device, n, said.RootElement.TryGetProperty("whole", out var all) && all.ValueKind == JsonValueKind.True);
                        return;
                    }
                    if (_joining?.Device.Id == p.Device.Id) { End(); Pairing = Pair.Joined; Lined(_relayText); news = true; }
                    if (said.RootElement.Text("id") is { Length: > 0 and <= 40 } id)
                    {
                        var again = p.Did.Contains(id);
                        if (!again) { p.Did.Enqueue(id); if (p.Did.Count > 300) p.Did.Dequeue(); }
                        Post(p, new() { ["t"] = "got", ["id"] = id });
                        if (!again) from = p.Device;
                    }
                    if (t == "ping" && !news) Tell(p); // to one that just came the app sends what is true now
                    if (t == "bye") { p.Heard = -Quiet; news = true; }
                }
            }
        }
        if (news) Changed?.Invoke();
        if (sound is { } s) Heard?.Invoke(s.From, s.Piece);
        if (from is not null && said is not null) Wants?.Invoke(from, said.RootElement);
    }

    void Welcome(Peer p, byte[] hello)
    {
        // Both relays bring the same hello, and somebody might send an old one again.
        var print = Convert.ToHexString(SHA256.HashData(hello).AsSpan(0, 8));
        if (p.Hellos.Contains(print)) return;
        if (Environment.TickCount64 - p.HelloAt > 10_000) (p.HelloAt, p.HelloCount) = (Environment.TickCount64, 0);
        if (++p.HelloCount > 12) return;
        if (PhoneCrypto.Answer(p.Secret, hello, JsonSerializer.SerializeToUtf8Bytes(new { pc = _pc, v = 1 })) is not { } a) return;
        p.Hellos.Enqueue(print);
        if (p.Hellos.Count > 200) p.Hellos.Dequeue();
        try { using var about = JsonDocument.Parse(a.About); p.Fresh.Add((a.Session, Clean(about.RootElement.Text("name")))); } catch (JsonException) { return; }
        if (p.Fresh.Count > 4) p.Fresh.RemoveAt(0);
        Out(p, a.Packet);
    }
    static string Clean(string s) { s = new string([.. s.Where(c => !char.IsControl(c)).Take(40)]).Trim(); return s.Length == 0 ? "A phone" : s; }

    void AtTheDoor(Peer p)
    {
        if (Pairing == Pair.Joined) { Post(p, Joined()); return; }
        if (Pairing == Pair.Showing)
        {
            (Pairing, AskingName, AskingDigits) = (Pair.Asking, p.Name, Digits(p.Now!));
            _pairUntil = DateTime.UtcNow + TimeSpan.FromMinutes(2);
        }
        Post(p, new() { ["t"] = "wait", ["digits"] = AskingDigits });
    }
    public static string Digits(PhoneSession s) => (BinaryPrimitives.ReadUInt32BigEndian(SHA256.HashData([.. "freefall digits"u8, .. s.Id])) % 10000).ToString("0000");

    void Out(Peer p, byte[] packet, bool first = false, string? key = null) { foreach (var r in _relays) r.Send(p.Out, packet, first, key); }
    void Post(Peer p, JsonObject o, string? key = null) { if (p.Now is { } s) Out(p, s.Pack([0, .. Encoding.UTF8.GetBytes(o.ToJsonString())]), key: key); }
    void Tell(Peer p) { if (_state() is { Length: > 0 } s && p.Now is { } n) Out(p, n.Pack([0, .. Encoding.UTF8.GetBytes(s)]), key: "state"); }

    /// The state changed: every phone that is there hears it.
    public void Tell() { lock (_gate) foreach (var p in _peers) if (p.Device is not null && Here(p)) Tell(p); }
    /// `key`: of what still waits under this name only the newest goes out.
    public void Post(PhoneDevice to, JsonObject o, string? key = null) { lock (_gate) if (_peers.FirstOrDefault(p => p.Device?.Id == to.Id) is { } p) Post(p, o, key); }
    /// How many packets of this phone each relay brought since `CountAnew`.
    public string Came(PhoneDevice of) { lock (_gate) return _peers.FirstOrDefault(p => p.Device?.Id == of.Id) is { } p ? string.Join(", ", _relays.Select(r => $"{r.Address.Host} {p.Came.GetValueOrDefault(r.Address.Host)}")) : ""; }
    public void CountAnew(PhoneDevice of) { lock (_gate) _peers.FirstOrDefault(p => p.Device?.Id == of.Id)?.Came.Clear(); }
    public void Picture(PhoneDevice to, byte[] jpeg) { lock (_gate) if (_peers.FirstOrDefault(p => p.Device?.Id == to.Id) is { Now: { } n } p) Out(p, n.Pack([1, .. jpeg])); }

    /// A piece of the Live model's voice. Over every relay: a gap can be heard, and the phone takes each piece once.
    public void Sound(PhoneDevice to, byte[] piece) { lock (_gate) if (_peers.FirstOrDefault(p => p.Device?.Id == to.Id) is { Now: { } n } p) Out(p, n.Pack(piece), true); }

    /// A piece of the live picture. Over one relay only, the one that is quicker for this phone.
    public void Film(PhoneDevice to, byte[] piece)
    {
        lock (_gate)
        {
            if (_peers.FirstOrDefault(p => p.Device?.Id == to.Id) is not { Now: { } n } p) return;
            var packet = n.Pack(piece);
            // On two ways the pieces would overtake each other. Another way only with a whole picture.
            if (LiveView.Whole(piece) || p.FilmVia is null)
                p.FilmVia = p.Via is { } best && best == p.Poor && Environment.TickCount64 - p.PoorAt < Poorly && _relays.Find(r => r != best && r.Up) is { } other ? other : p.Via;
            if (p.FilmVia is { Up: true } r && _relays.Contains(r)) r.Send(p.Out, packet); else Out(p, packet);
        }
    }

    /// Something of the film got lost: the next whole picture tries the other relay.
    public void FilmLost(PhoneDevice of) { lock (_gate) if (_peers.FirstOrDefault(p => p.Device?.Id == of.Id) is { FilmVia: { } via } p) (p.Poor, p.PoorAt) = (via, Environment.TickCount64); }

    /// The phone is told, and its secret is gone.
    public void Remove(PhoneDevice d)
    {
        Post(d, new() { ["t"] = "gone" });
        KeyVault.Delete($"phone-{d.Id}");
    }

    public void Dispose() { lock (_gate) { foreach (var r in _relays) r.Dispose(); _relays.Clear(); _peers.Clear(); } }
}

static class PhoneJson
{
    public static string Text(this JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
}
