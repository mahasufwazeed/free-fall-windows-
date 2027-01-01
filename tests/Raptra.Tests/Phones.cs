// The line to the phone: encryption, the QR code, a relay of our own to test with, and a phone made of code.
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Raptra.Agent;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.Tests;

/// Just enough of an MQTT relay: who listens to a topic gets what is posted there.
sealed class FakeRelay : IDisposable
{
    readonly TcpListener _in;
    readonly List<(TcpClient C, Stream S, HashSet<string> Topics)> _all = [];
    /// Everything that went through, as a curious relay would see it.
    public readonly List<(string Topic, byte[] Body)> Seen = [];
    public readonly string Address;
    public volatile bool Deaf;
    /// Like the free relay of EMQX: so many messages of one client in a second, and what is more is gone without a word.
    public volatile int PerSecond;
    public int Joined;
    /// What it keeps for whoever comes later, as the real ones do.
    public readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte[]> Kept = new();
    public int Clients { get { lock (_all) return _all.Count; } }

    public FakeRelay(int port = 0)
    {
        _in = new(IPAddress.Loopback, port);
        _in.Start();
        Address = $"tcp://127.0.0.1:{((IPEndPoint)_in.LocalEndpoint).Port}";
        _ = Task.Run(async () => { try { while (true) { var c = await _in.AcceptTcpClientAsync(); new Thread(() => Serve(c)) { IsBackground = true }.Start(); } } catch (Exception e) when (e is SocketException or ObjectDisposedException) { } });
    }

    void Serve(TcpClient c)
    {
        (TcpClient C, Stream S, HashSet<string> Topics) me = default;
        var (second, count) = (0L, 0);
        try
        {
            using var _ = c;
            var s = Door(c.GetStream());
            me = (c, s, []);
            byte[] Take(int n) { var b = new byte[n]; s.ReadExactly(b); return b; }
            while (true)
            {
                var kind = Take(1)[0];
                var n = 0;
                for (var shift = 0; ; shift += 7) { var d = Take(1)[0]; n |= (d & 127) << shift; if (d < 128) break; }
                var body = Take(n);
                switch (kind >> 4)
                {
                    case 1: lock (_all) { _all.Add(me); Joined++; s.Write([0x20, 2, 0, 0]); } break;
                    case 3:
                        var now = Environment.TickCount64 / 1000;
                        if (now != second) (second, count) = (now, 0);
                        if (PerSecond > 0 && ++count > PerSecond) break;
                        var (topic, rest) = Split(body, 0);
                        if ((kind & 1) != 0) { if (rest.Length == 0) Kept.TryRemove(topic, out byte[]? _); else Kept[topic] = rest; }
                        Post(topic, rest, (byte)(kind & 0xFE)); break;
                    case 8: lock (_all) { var to = Split(body, 2).Item1; me.Topics.Add(to); s.Write([0x90, 3, body[0], body[1], 0]); if (Kept.TryGetValue(to, out var kept)) s.Write(Framed(to, kept, 0x31)); } break;
                    case 10: lock (_all) { me.Topics.Remove(Split(body, 2).Item1); s.Write([0xB0, 2, body[0], body[1]]); } break;
                    case 12: if (!Deaf) lock (_all) s.Write([0xD0, 0]); break;
                    case 14: return;
                }
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or System.Net.WebSockets.WebSocketException or InvalidOperationException) { }
        finally { lock (_all) _all.Remove(me); }
    }
    /// A web page may only come through a web socket: the same packets in it.
    static Stream Door(NetworkStream s)
    {
        if (!Peeks(s, (byte)'G')) return s;
        var ask = new StringBuilder();
        while (!ask.ToString().EndsWith("\r\n\r\n")) { var b = s.ReadByte(); if (b < 0 || ask.Length > 8000) throw new IOException("no request"); ask.Append((char)b); }
        var key = System.Text.RegularExpressions.Regex.Match(ask.ToString(), @"(?i)sec-websocket-key:\s*(\S+)").Groups[1].Value;
        var yes = Convert.ToBase64String(System.Security.Cryptography.SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
        s.Write(Encoding.ASCII.GetBytes($"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {yes}\r\nSec-WebSocket-Protocol: mqtt\r\n\r\n"));
        return System.Net.WebSockets.WebSocketStream.Create(System.Net.WebSockets.WebSocket.CreateFromStream(s, true, "mqtt", Timeout.InfiniteTimeSpan), System.Net.WebSockets.WebSocketMessageType.Binary);
    }
    static bool Peeks(NetworkStream s, byte want) { var one = new byte[1]; return s.Socket.Receive(one, SocketFlags.Peek) == 1 && one[0] == want; }
    static (string, byte[]) Split(byte[] b, int at) { var n = b[at] << 8 | b[at + 1]; return (Encoding.UTF8.GetString(b, at + 2, n), b[(at + 2 + n)..]); }

    public void Post(string topic, byte[] body, byte kind = 0x30)
    {
        lock (_all)
        {
            Seen.Add((topic, body));
            if (Deaf) return;
            var packet = Framed(topic, body, kind);
            foreach (var (_, to, topics) in _all) if (topics.Contains(topic)) try { to.Write(packet); } catch (Exception e) when (e is IOException or InvalidOperationException or System.Net.WebSockets.WebSocketException) { }
        }
    }
    static byte[] Framed(string topic, byte[] body, byte kind)
    {
        var t = Encoding.UTF8.GetBytes(topic);
        byte[] all = [(byte)(t.Length >> 8), (byte)t.Length, .. t, .. body];
        var head = new List<byte> { kind };
        for (var n = all.Length; ;) { var d = n % 128; n /= 128; head.Add((byte)(n > 0 ? d | 128 : d)); if (n == 0) break; }
        return [.. head, .. all];
    }
    /// The line breaks for everybody.
    public void Break() { lock (_all) foreach (var (c, _, _) in _all) c.Close(); }
    public void Dispose() { _in.Stop(); Break(); }
}

/// The phone's side, as the Android app does it.
sealed class CodePhone : IDisposable
{
    readonly Relay _relay;
    readonly byte[] _secret;
    readonly ECDiffieHellman _key;
    readonly byte[] _hello;
    public PhoneSession? Session;
    public readonly List<JsonElement> Got = [];
    /// What the PC left at the relay.
    public readonly List<JsonElement> Notes = [];
    public readonly List<byte[]> Pictures = [];
    /// The pieces of the live view, and when they came. It says at once that it shows them, like the app.
    public readonly List<(byte[] Packet, long At)> Film = [];
    /// The Live model's voice.
    public readonly List<(SoundPiece Piece, long At)> Voice = [];
    readonly InOrder _voice = new();
    /// Files, for the end of the line that knows them.
    public Action<JsonElement>? Filed;
    public Action<byte[]>? Piece;
    public string Out => "freefall/" + PhoneCrypto.Topic(_secret, "pc");

    public CodePhone(string relay, byte[] secret, string name)
    {
        _secret = secret;
        (_hello, _key) = PhoneCrypto.SayHello(secret, JsonSerializer.SerializeToUtf8Bytes(new { name }));
        _relay = new(RelayAddress.Read(relay)!);
        _relay.Listen(["freefall/" + PhoneCrypto.Topic(secret, "phone")]);
        _relay.Got += (_, b) =>
        {
            if (b.Length == 0) return;
            if (b[0] == PhoneCrypto.Note) { if (PhoneCrypto.ReadNote(_secret, b) is { } note) lock (Got) Notes.Add(JsonDocument.Parse(note).RootElement.Clone()); return; }
            if (b[0] == PhoneCrypto.Welcome) { if (Session is null && PhoneCrypto.Welcomed(_secret, _key, b) is { } w) Session = w.Session; return; }
            if (Session?.Unpack(b) is not { } plain) return;
            if (plain[0] == 2) { lock (Got) Film.Add((plain, Environment.TickCount64)); Say(new() { ["t"] = "seen", ["n"] = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(plain.AsSpan(1)) }); return; }
            if (SoundPiece.Read(plain) is { } s) { // twice, or not in order
                lock (Got) foreach (var x in _voice.Take(s, Environment.TickCount64)) Voice.Add((x, Environment.TickCount64)); return; }
            if (plain[0] == 4) { Piece?.Invoke(plain); return; }
            if (plain[0] == 0 && Filed is { } f && JsonDocument.Parse(plain.AsMemory(1)).RootElement.Clone() is var j && j.Text("t").StartsWith("file")) { f(j); return; }
            lock (Got) if (plain[0] == 1) Pictures.Add(plain[1..]); else Got.Add(JsonDocument.Parse(plain.AsMemory(1)).RootElement.Clone());
        };
    }
    public static bool Until(Func<bool> f, double seconds = 4) { var end = Environment.TickCount64 + seconds * 1000; while (!f()) { if (Environment.TickCount64 > end) return false; Thread.Sleep(15); } return true; }
    public bool Join(double seconds = 4)
    {
        if (!Until(() => _relay.Up, seconds)) return false;
        Thread.Sleep(60);
        _relay.Send(Out, _hello);
        if (!Until(() => Session is not null, seconds)) return false;
        Ping();
        return true;
    }
    /// After the PC was started again: the same hello, as the app says it when nobody answers.
    public void Again() { Session = null; _relay.Send(Out, _hello); Until(() => Session is not null, 2); if (Session is not null) Ping(); }
    public void Sound(SoundPiece p) { for (var i = 0; i < 2; i++) _relay.Send(Out, Session!.Pack(p.ToBytes())); }
    public void Parcel(byte[] piece) => _relay.Send(Out, Session!.Pack(piece));
    /// While nobody has answered the hello yet, there is nobody to ask.
    public void Ping() { if (Session is not null) Say(new() { ["t"] = "ping" }); }
    public byte[] Say(JsonObject o) { var p = Session!.Pack([0, .. Encoding.UTF8.GetBytes(o.ToJsonString())]); _relay.Send(Out, p); return p; }
    public string Do(string text, bool spoken = true) { var id = Guid.NewGuid().ToString("N"); Say(new() { ["t"] = "do", ["id"] = id, ["text"] = text, ["spoken"] = spoken }); return id; }
    public JsonElement? Last(string t) { lock (Got) return Got.Where(g => g.Text("t") == t).Select(g => (JsonElement?)g).LastOrDefault(); }
    public string Line => $"{(_relay.Up ? "up" : "down")} {_relay.Trouble}";
    public void Dispose() => _relay.Dispose();
}

static class Phones
{
    /// `qr <text> <file>`: the code as a picture of 0 and 1, for another program to read.
    public static int Code(string text, string file)
    {
        var q = Qr.Make(text);
        var n = q.GetLength(0);
        File.WriteAllLines(file, Enumerable.Range(0, n).Select(y => string.Concat(Enumerable.Range(0, n).Select(x => q[y, x] ? '1' : '0'))));
        return 0;
    }
    /// `relay <port>`: runs until it is stopped.
    public static int Serve(int port) { using var r = new FakeRelay(port); Console.WriteLine($"relay {r.Address}"); Thread.Sleep(Timeout.Infinite); return 0; }

    /// `host [relays] [picture.jpg]`: a PC without a Raptra, to try the Android app with. It allows every phone and plays
    /// what a PC would say: a task with steps, a question before "delete", an answer. "Remove this phone" does that.
    /// A PC without a Raptra, for a phone anywhere in the world: FarTest.kt with the same word in RAPTRA_FAR. Over the real relays.
    public static int Far(string word, double minutes)
    {
        Narrow();
        var dev = new PhoneDevice { Id = "far", Name = "Far" };
        void Log(string s) => Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {s}");
        KeyVault.Save("phone-far", Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(word))));
        try
        {
            var done = 0;
            using var host = new PhoneHost("TEST-PC", () => $$"""{"t":"state","pc":"TEST-PC","line":"Did {{done}}"}""");
            host.Wants += (_, o) => { if (o.Text("t") != "do") return; done++; Log($"asked: {o.Text("text")}"); host.Tell(); };
            var before = "";
            host.Changed += () => { var now = $"here {host.Connected(dev)} [{string.Join(", ", host.Lines.Select(l => $"{l.Name} {(l.Up ? "up" : l.Trouble)}"))}]"; if (now != before) Log(before = now); };
            host.Use([dev], true, "");
            Thread.Sleep(TimeSpan.FromMinutes(minutes));
            return done > 0 ? 0 : 1;
        }
        finally { KeyVault.Delete("phone-far"); }
    }

    /// RAPTRA_ONLY=443: as if this PC's network let nothing else through.
    static void Narrow() { if (int.TryParse(Environment.GetEnvironmentVariable("RAPTRA_ONLY"), out var only)) Relay.Swallowed = (_, port) => port != only; }

    public static int Host(string relays, string? picture)
    {
        Narrow();
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        var state = new JsonObject { ["t"] = "state", ["pc"] = "TEST-PC", ["version"] = "1.0.0", ["live"] = true, ["hotspot"] = Environment.GetEnvironmentVariable("RAPTRA_HOTSPOT") is not null, ["mode"] = "Shadow", ["status"] = "idle", ["line"] = "Ready", ["busy"] = false, ["locked"] = false, ["ready"] = true, ["note"] = null, ["sees"] = true };
        var gate = new Lock();
        var askedAt = 0L;
        string Now() { lock (gate) { if (state["question"] is JsonObject q) q["left"] = Math.Max(0, 60 - (int)((Environment.TickCount64 - askedAt) / 1000)); return Said(state).ToJsonString(); } }
        // As the real one: its own words in the language of the request.
        var tongue = "en";
        JsonObject Said(JsonObject state)
        {
            var o = (JsonObject)state.DeepClone();
            void Put(JsonNode? at, params string[] names) { if (at is JsonObject x) foreach (var n in names) if (x[n] is JsonValue v && v.TryGetValue(out string? t)) x[n] = Raptra.Core.Tongue.Put(t, tongue); }
            o["lang"] = tongue;
            o["news"] = (string?)o["line"] is not ("Done" or "Ready" or "Thinking" or "Working" or "Needs a look" or "Waiting for you" or "Stopped");
            Put(o, "line", "asks"); Put(o["task"], "problem"); Put(o["question"], "ask", "why");
            foreach (var part in (string[])["steps", "plan"]) if (o[part] is JsonArray all) foreach (var x in all) Put(x, "text");
            return o;
        }
        // It knows its phone after a restart, like the real one.
        const string known = "host-phone.json";
        using var host = new PhoneHost("TEST-PC", Now) { Keep = (d, s) => { File.WriteAllText(known, JsonSerializer.Serialize(d)); return KeyVault.Save($"phone-{d.Id}", Convert.ToBase64String(s)); } };
        var old = File.Exists(known) ? JsonSerializer.Deserialize<PhoneDevice>(File.ReadAllText(known)) : null;
        void Set(Action<JsonObject> f) { lock (gate) f(state); host.Tell(); }
        void Log(string s) => Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {s}");
        var answer = new System.Collections.Concurrent.BlockingCollection<bool>();
        var stop = false;
        static JsonArray Steps(params (string, string)[] s) => new([.. s.Select(x => (JsonNode)new JsonObject { ["text"] = x.Item1, ["state"] = x.Item2, ["time"] = x.Item2 == "done" ? "0.8 s" : "" })]);
        var turn = 0;
        void Play(string text)
        {
            stop = false;
            var me = Interlocked.Increment(ref turn); // a new request replaces the one that runs
            void If(Action<JsonObject> change) { if (me == turn) Set(change); }
            bool Has(params string[] w) => w.Any(x => text.Contains(x, StringComparison.OrdinalIgnoreCase));
            // What a real PC sends for a short command, a mistake, a question of the model and a plan
            void Over(bool landed, string line, string? problem = null, string? asks = null, string? says = null)
            {
                If(s => { s["busy"] = false; s["line"] = line; s["task"] = new JsonObject { ["id"] = Guid.NewGuid().ToString("N"), ["title"] = text, ["ended"] = true, ["landed"] = landed, ["problem"] = problem }; s["steps"] = Steps((text, landed ? "done" : "failed")); s["answer"] = says; s["asks"] = asks; s.Remove("question"); s.Remove("plan"); });
                Log($"over, landed {landed}");
            }
            if (Has("volume", "வால்யூம்", "आवाज")) { Over(true, "Volume 40%"); return; }
            if (Has("save")) { Over(false, "Needs a look", "There is no single “save” to click"); return; }
            if (Has("which")) { Over(false, "Waiting for you", asks: "Which Anna do you mean?"); return; }
            if (Has("tamil")) { Over(true, "Done", says: "காலை வணக்கம்"); return; }
            If(s => { s.Remove("asks"); s.Remove("plan"); });
            if (Has("plan"))
            {
                for (var i = 0; i < 2 && !stop; i++)
                {
                    If(s => { s["busy"] = true; s["line"] = "Working"; s["task"] = new JsonObject { ["id"] = "plan", ["title"] = text, ["ended"] = false, ["landed"] = false }; s["answer"] = null; s["plan"] = Steps(("Open the mail", i == 0 ? "active" : "done"), ("Write to Anna", i == 0 ? "later" : "active")); });
                    Thread.Sleep(6000);
                }
                Over(true, "Done", says: "The mail to Anna is written.");
                return;
            }
            var task = new JsonObject { ["id"] = Guid.NewGuid().ToString("N"), ["title"] = text, ["ended"] = false, ["landed"] = false, ["seconds"] = 0 };
            If(s => { s["busy"] = true; s["line"] = "Thinking"; s["task"] = task; s["steps"] = Steps(); s["answer"] = null; s.Remove("question"); });
            Thread.Sleep(1200);
            If(s => { s["line"] = "Working"; s["steps"] = Steps(("Open Chrome", "done"), ("Type 18 characters", "active")); });
            Thread.Sleep(1500);
            var ok = true;
            if (Has("delete", "send", "டெலிட்", "அனுப்பு"))
            {
                while (answer.TryTake(out _)) { }
                askedAt = Environment.TickCount64;
                If(s => { s["line"] = "Waiting for you"; s["question"] = new JsonObject { ["id"] = "q" + Guid.NewGuid().ToString("N")[..6], ["ask"] = "Press “Delete account”?", ["why"] = "This cannot be undone.", ["hands"] = false, ["left"] = 60 }; });
                Log("asks");
                var yes = false;
                for (var n = 0; n < 600 && me == turn && !answer.TryTake(out yes, 100); n++) { }
                ok = yes;
                if (me != turn) return;
                Log($"answered {ok}");
                If(s => s.Remove("question"));
            }
            for (var i = 0; i < (text.Contains("long") ? 40 : 3) && !stop; i++) Thread.Sleep(500);
            If(s => { s["busy"] = false; s["line"] = ok && !stop ? "Done" : "Stopped"; var t = task.DeepClone(); t["ended"] = true; t["landed"] = ok && !stop; if (!ok || stop) t["problem"] = "Stopped by you"; s["task"] = t; s["steps"] = Steps(("Open Chrome", "done"), ("Type 18 characters", ok ? "done" : "failed")); if (ok && !stop) s["answer"] = "There are 3 trains to Madurai tonight. The first one leaves at 20:40."; });
            Log($"over, landed {ok && !stop}");
        }
        // A screen where something happens: the picture, a square that wanders, and a line for each step
        LiveView? view = null;
        var lineWas = 0;
        var tick = 0;
        (PixelCanvas?, int, int) Screen(int edge, bool must)
        {
#if MAC
            var c = new PixelCanvas(1280, 720);
            var (w, h) = (c.W, c.H);
            Live.Page(c, 5);
#else
            var from = new System.Windows.Media.Imaging.BitmapImage(new Uri(Path.GetFullPath(picture!)));
            var bits = new System.Windows.Media.Imaging.FormatConvertedBitmap(from, System.Windows.Media.PixelFormats.Bgr32, null, 0);
            int w = Math.Max(1280, bits.PixelWidth), h = Math.Max(720, bits.PixelHeight);
            var c = new PixelCanvas(w, h);
            Live.Fill(c, 0, 0, w, h, 0x604020);
            unsafe { bits.CopyPixels(new System.Windows.Int32Rect(0, 0, bits.PixelWidth, bits.PixelHeight), (nint)(c.Bits + (((h - bits.PixelHeight) / 2) * w + (w - bits.PixelWidth) / 2) * 4), w * h * 4 - (((h - bits.PixelHeight) / 2) * w + (w - bits.PixelWidth) / 2) * 4, w * 4); }
#endif
            var busy = Now().Contains("\"busy\":true");
            var t = busy ? ++tick : tick;
            Live.Fill(c, 40 + t * 6 % (w - 120), h - 60, 40, 40, 0x20A0FF);
            return (c, 60 + t * 6 % (w - 120), h - 40);
        }
        var trips = new List<long>();
        var sent = new System.Collections.Concurrent.ConcurrentDictionary<uint, long>();
        host.Seen += (_, n, whole) => { view?.Seen(n, whole); if (sent.TryRemove(n, out var at)) lock (trips) trips.Add(Environment.TickCount64 - at); if (whole) Log($"one is missing before {n}"); };
        // As one from before the live view
        if (Environment.GetEnvironmentVariable("HOST_OLD") is not null) state.Remove("live");
        // The Live model. What it does stands in the file host.cmd, line by line: say <file of samples, 24 000 a second>,
        // you <words>, it <words>, hush, ask, step <words>, end <why>. What it hears is written to heard-<n>.pcm.
        var agents = Environment.GetEnvironmentVariable("HOST_AGENTS") ?? "Gemini Live,OpenAI Realtime";
        VoiceLine? voice = null;
        (InOrder In, List<short> Heard, int N, long Round, string You, string It) call = (new(), [], 0, 0, "", "");
        void Talk(bool on, string? why = null, string? step = null) => Set(s => s["talk"] = new JsonObject
        {
            ["name"] = agents.Split(',')[0], ["company"] = "Google", ["agents"] = new JsonArray([.. agents.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => (JsonNode)x)]), ["on"] = on, ["starting"] = false, ["round"] = on ? call.Round : 0, ["last"] = call.Round, ["here"] = false, ["why"] = why,
            ["step"] = step is null ? null : new JsonObject { ["text"] = step, ["state"] = "done", ["time"] = "0.4 s" },
        });
        if (Environment.GetEnvironmentVariable("HOST_OLD") is null) Talk(false);
        // Its shortcuts are the real apps of this PC, but nothing is opened: "Calculator" is, one with a V is gone, one with a Z
        // never answers. HOST_APPS=old: it knows neither these nor written words.
        var offers = Environment.GetEnvironmentVariable("HOST_OLD") is null && Environment.GetEnvironmentVariable("HOST_APPS") != "old";
        if (offers) (state["apps"], state["writes"]) = (true, true);
        // Its locks. HOST_LOCK=no: it refuses. HOST_LOCK=old: it knows none yet.
        var locks = Environment.GetEnvironmentVariable("HOST_LOCK") ?? "";
        void Lock(bool display, bool input, string? note = null) => Set(s => s["lock"] = new JsonObject { ["display"] = display, ["input"] = input, ["note"] = note });
        if (locks != "old") Lock(false, false);
        // Files. HOST_FILES=old: it knows none. Otherwise how many bytes one may have; 0 is switched off.
        var room = Environment.GetEnvironmentVariable("HOST_FILES") is { } r1 ? long.TryParse(r1, out var r2) ? r2 : -1 : PhoneFiles.Free;
        if (Environment.GetEnvironmentVariable("HOST_OLD") is not null) room = -1;
        if (room >= 0) state["files"] = room;
        PhoneDevice? last = old;
        using var files = new PhoneFiles((d, o, key) => host.Post(d, o, key), (d, p, other) => host.Parcel(d, p, other), () => Path.Combine(Paths.Data, "got"), () => room) { Here = d => host.Connected(d) };
        host.Filed += (d, m) => { last = d; if (room >= 0) files.Said(d, m); };
        host.Piece += (d, p) => { if (room >= 0) files.Got(d, p); };
        files.Went += (_, name, why) => Log($"went to the phone: {name} {why}");
        var never = new System.Collections.Concurrent.ConcurrentDictionary<string, bool>();
        files.Never += (_, f) => { never[f] = true; Log($"never came: {f}"); };
        // What it keeps watch for, and the bells. The real ones, with a push service of the test when HOST_PUSH is set.
        PushPlace.Anywhere = Environment.GetEnvironmentVariable("HOST_PUSH") is not null;
        var pushKey = WebPush.NewKey();
        var places = new System.Collections.Concurrent.ConcurrentDictionary<string, PushPlace>();
        var watched = new JsonArray();
        void Watch() => Set(s => s["watch"] = watched.DeepClone());
        if (Environment.GetEnvironmentVariable("HOST_OLD") is null) { state["watch"] = new JsonArray(); state["push"] = WebPush.Public(pushKey); }
        var bells = new Bells((d, o, key) => host.Post(d, o, key), d => host.Connected(d), (d, o, seconds) => { if (places.TryGetValue(d.Id, out var to)) _ = Task.Run(async () => Log($"pushed: {await WebPush.Send(pushKey, to, PairCode.Web, Encoding.UTF8.GetBytes(o.ToJsonString()), seconds)}")); });
        using var ringing = new System.Threading.Timer(_ => { lock (bells) bells.Tick(Environment.TickCount64); }, null, 500, 500);
        /// Waits for the files of an order, writes down what came, and goes on.
        bool With(PhoneDevice d, JsonElement m, Action then)
        {
            var ids = m.TryGetProperty("files", out var a) ? a.EnumerateArray().Select(x => x.GetString()!).ToList() : [];
            if (ids.Count == 0) return false;
            _ = Task.Run(() =>
            {
                for (var end = Environment.TickCount64 + 90_000; !files.All(d, ids) && !ids.Any(never.ContainsKey) && Environment.TickCount64 < end; Thread.Sleep(50)) if (state["waits"] is null) Set(s => s["waits"] = ids.Count(f => !files.All(d, [f])));
                Set(s => s.Remove("waits"));
                if (ids.Any(never.ContainsKey)) return;
                var (got, wrong) = files.Take(d, ids);
                foreach (var f in got) Log($"file {f.Name} | {f.Size} | {Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f.Path)))} | {(f.Look is null ? "no look" : $"look {new FileInfo(f.Look).Length}")}");
                Log(wrong is null ? $"all {got.Count} files, with “{m.Text("text")}”" : $"files: {wrong}");
                then();
            });
            return true;
        }
        void HangUp(string? why) { voice?.Dispose(); voice = null; Talk(false, why); Log($"talk is over, {call.In.Lost} lost"); }
        // A voice order. What is "heard" stands in the file host.heard, or it is "volume 40".
        (InOrder In, List<short> Heard, long Round) letter = (new(), [], 0);
        state["hears"] = Environment.GetEnvironmentVariable("HOST_OLD") is null;
        host.Heard += (d, p) =>
        {
            lock (answer)
            {
                if (letter.Round > 0 && p.Round == (byte)letter.Round) { foreach (var q in letter.In.Take(p, Environment.TickCount64)) if (q.Kind is SoundKind.Fine) letter.Heard.AddRange(Mulaw.Unpack(q.Body)); return; }
                if (voice is null || p.Round != (byte)call.Round) return;
                foreach (var q in call.In.Take(p, Environment.TickCount64))
                {
                    if (q.Kind == SoundKind.Hush) { Log("a tap: silence"); voice.Skip(); }
                    if (q.Kind == SoundKind.Sound) { if (call.Heard.Count == 0) Log($"hears something{(voice.Speaking ? ", while it speaks" : "")}"); call.Heard.AddRange(Adpcm.Unpack(q.Body)); }
                    if (q.Kind != SoundKind.Quiet || call.Heard.Count == 0) continue;
                    var all = call.Heard.ToArray();
                    call.Heard.Clear();
                    File.WriteAllBytes($"heard-{++call.N}.pcm", System.Runtime.InteropServices.MemoryMarshal.AsBytes<short>(all).ToArray());
                    Log($"heard {call.N}: {all.Length / 16000.0:0.0} s, loudness {Math.Sqrt(all.Average(x => (double)x * x)):0}");
                }
            }
        };
        File.WriteAllText("host.cmd", "");
        _ = Task.Run(() =>
        {
            for (var done = 0; ; Thread.Sleep(50))
            {
                string[] lines;
                try { lines = File.ReadAllText("host.cmd").Split('\n'); } catch (IOException) { continue; }
                for (; done < lines.Length - 1; done++)
                {
                    var (what, rest) = lines[done].Trim().Split(' ', 2) is [var x, var y] ? (x, y) : (lines[done].Trim(), "");
                    Log($"does {what}");
                    PhoneDevice Mine() => JsonSerializer.Deserialize<PhoneDevice>(File.ReadAllText(known))!;
                    void Words() => host.Post(old!, new() { ["t"] = "words", ["round"] = call.Round, ["you"] = call.You, ["it"] = call.It });
                    switch (what)
                    {
                        case "say": voice?.Play(File.ReadAllBytes(rest)); break;
                        case "you": call.You = rest; Words(); break;
                        case "it": call.It = rest; Words(); break;
                        case "hush": voice?.Hush(); break;
                        case "step": Talk(true, null, rest); break;
                        case "send": Log($"sends {files.Send(last, rest) ?? "it"}"); break;
                        case "end": HangUp(rest); break;
                        case "sees": lock (watched) if (watched.Count > 0) watched[0]!["seen"] = rest; Watch(); break;
                        case "happens": lock (watched) if (watched.Count > 0) watched.RemoveAt(0); Watch(); lock (bells) bells.Ring(last!, "watch", "What you waited for", rest, TimeSpan.FromHours(1), Environment.TickCount64); break;
                        // As the real one when Windows shuts down, sleeps, or Raptra is closed: a last word, and nobody is there. And back.
                        case "leaves": host.Farewell(rest); host.Use([Mine()], true, "tcp://127.0.0.1:1"); break;
                        case "returns": host.Back(); host.Use([Mine()], true, relays); break;
                        case "ask": askedAt = Environment.TickCount64; Set(s => { s["line"] = "Waiting for you"; s["question"] = new JsonObject { ["id"] = "q" + Guid.NewGuid().ToString("N")[..6], ["ask"] = "Press “Delete account”?", ["why"] = "This cannot be undone.", ["hands"] = false, ["left"] = 60, ["again"] = 0 }; }); break;
                    }
                }
            }
        });
        host.Wants += (d, m) =>
        {
            Log($"wants {m.GetRawText()}");
            if (m.Text("t") == "live" && picture is not null)
            {
                if (!m.GetProperty("on").GetBoolean()) { if (view is { } v) lock (trips) { trips.Sort(); Log($"live is over: the first after {v.FirstSeen} ms, {v.LostOnes} lost, line {v.Speed / 1000} KB/s, {v.Pictures} pictures, {v.Bytes / 1024} KB, there and back in {(trips.Count > 0 ? trips[trips.Count / 2] : 0)} ms, 9 of 10 in {(trips.Count > 0 ? trips[trips.Count * 9 / 10] : 0)} ms"); trips.Clear(); } lineWas = view?.Speed ?? lineWas; view?.Dispose(); view = null; return; }
                var soft = m.TryGetProperty("soft", out var so) && so.ValueKind == JsonValueKind.True;
                var (edge, rate) = (m.GetProperty("edge").GetInt32(), m.GetProperty("rate").GetInt32() * 1000);
                if (view is { Alive: true }) { view.Keep(edge, rate); if (m.GetProperty("whole").GetBoolean()) view.Again(); } else view = new LiveView(Screen, p => { sent[System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(p.AsSpan(1))] = Environment.TickCount64; host.Film(d, p); }, why => host.Post(d, new() { ["t"] = "noscreen", ["why"] = why }), edge, rate, soft, lineWas) { Lost = () => { Log("one got lost"); host.FilmLost(d); } };
                return;
            }
            var text = m.Text("text");
            switch (m.Text("t"))
            {
                case "do" when Raptra.Core.Quick.Parse(text, Raptra.Core.Around.Nothing) is [{ What: Raptra.Core.Do.Watch } w]:
                    last = d;
                    lock (watched) watched.Add(new JsonObject { ["id"] = Guid.NewGuid().ToString("N")[..12], ["what"] = w.Text, ["seen"] = "", ["until"] = DateTimeOffset.UtcNow.AddHours(6).ToUnixTimeMilliseconds() });
                    Watch();
                    Set(s => s["answer"] = $"I keep watch: {w.Text}. I will tell you here and on your phone");
                    break;
                case "do" when text.Contains("remove this phone", StringComparison.OrdinalIgnoreCase): KeyVault.Delete($"phone-{d.Id}"); File.Delete(known); host.Remove(d); break;
                case "do" when Now().Contains("\"question\":") && Raptra.Core.Quick.Parse(text, Raptra.Core.Around.Nothing with { Asking = true }) is [{ What: Raptra.Core.Do.Yes or Raptra.Core.Do.No } q]: answer.Add(q.What == Raptra.Core.Do.Yes); Set(s => s.Remove("question")); break;
                case "do" when With(d, m, () => { tongue = Raptra.Core.Tongue.Of(text, tongue); if (text.Trim().Length == 0) Set(s => { s["line"] = "Done"; s["task"] = new JsonObject { ["id"] = Guid.NewGuid().ToString("N"), ["title"] = "Keep the files", ["ended"] = true, ["landed"] = true }; s["answer"] = "They are in Downloads, in the folder Raptra"; }); else Play(text); }): break;
                case "do": tongue = m.TryGetProperty("lang", out var lang) ? lang.GetString()! : Raptra.Core.Tongue.Of(text, tongue); _ = Task.Run(() => Play(text)); break;
                case "answer": answer.Add(m.GetProperty("yes").GetBoolean()); Set(s => { s.Remove("question"); if (voice is not null) s["line"] = "Live on your phone"; }); break;
                case "lock":
                    if (locks == "no") Lock(false, false, "This Windows cannot hide the display and still show it to the phone. That needs Windows 10 version 2004 or newer.");
                    else if (locks != "old") Lock(m.GetProperty("display").GetBoolean(), m.GetProperty("input").GetBoolean());
                    break;
                case "talk":
                    var round = m.GetProperty("round").GetInt64();
                    if (!m.GetProperty("on").GetBoolean()) { if (voice is not null && call.Round == round) HangUp(null); break; }
                    if (round <= call.Round) break;
                    old = d;
                    lock (answer) call = (new(), [], call.N, round, "", "");
                    voice?.Dispose();
                    voice = new((byte)round, x => host.Sound(d, x));
                    _ = Task.Run(() => { Thread.Sleep(700); Talk(true); Log("talks"); });
                    break;
                case "voice":
                    if (m.GetProperty("on").GetBoolean()) { lock (answer) letter = (new(), [], m.GetProperty("round").GetInt64()); break; }
                    if (m.TryGetProperty("drop", out var drop) && drop.GetBoolean()) { letter.Round = 0; break; }
                    _ = Task.Run(() =>
                    {
                        for (var i = 0; i < 40 && letter.In.Came < m.GetProperty("n").GetInt32(); i++) Thread.Sleep(50);
                        var all = letter.Heard.ToArray();
                        Log($"an order of {all.Length / 16000.0:0.0} s, loudness {(all.Length == 0 ? 0 : Math.Sqrt(all.Average(x => (double)x * x))):0}");
                        File.WriteAllBytes("order.pcm", System.Runtime.InteropServices.MemoryMarshal.AsBytes<short>(all).ToArray());
                        letter.Round = 0;
                        var words = File.Exists("host.heard") ? File.ReadAllText("host.heard").Trim() : "volume 40";
                        if (all.Length < 4000) words = "";
                        var sure = !words.StartsWith('?');
                        host.Post(d, new() { ["t"] = "heard", ["text"] = words.TrimStart('?'), ["sure"] = sure });
                        if (words.Length > 0 && sure && !With(d, m, () => Play(words))) Play(words);
                    });
                    break;
                case "agent": agents = string.Join(",", agents.Split(',').OrderBy(x => x != m.Text("name"))); Talk(voice is not null); break;
                case "reply":
                    var clear = Raptra.Core.Quick.Parse(text, Raptra.Core.Around.Nothing with { Asking = true }) is [{ What: Raptra.Core.Do.Yes or Raptra.Core.Do.No }];
                    Log($"to the question: {text}, {(clear ? "clear" : "not clear")}");
                    Set(s => { if (clear) { s.Remove("question"); s["line"] = "Live on your phone"; } else if (s["question"] is JsonObject q) q["again"] = (int)q["again"]! + 1; });
                    break;
                case "apps" when offers: _ = Task.Run(() => { var all = Native.Opener.List(); host.Post(d, new() { ["t"] = "apps", ["apps"] = new JsonArray([.. all.Select(a => (JsonNode)new JsonArray(a.Id, a.Name))]) }); }); break;
                case "icons" when offers:
                    var (of, size) = (m.GetProperty("of").EnumerateArray().Select(x => x.GetString()!).ToList(), m.GetProperty("edge").GetInt32());
                    _ = Task.Run(() =>
                    {
                        var icons = Native.AppIcons.Of([.. of.Select(x => Native.Opener.ById(x)?.Path ?? "none")], size);
                        var o = new JsonObject();
                        for (var i = 0; i < of.Count; i++) o[of[i]] = icons[i] is { } png ? Convert.ToBase64String(png) : "";
                        host.Post(d, new() { ["t"] = "icons", ["edge"] = size, ["icons"] = o });
                    });
                    break;
                case "open" when offers:
                    var app = Native.Opener.ById(m.Text("app"));
                    Log($"would open {app?.Name ?? "nothing"}");
                    if (app is { } a && a.Name.Contains('Z', StringComparison.OrdinalIgnoreCase)) break;
                    var gone = app is null || app.Name.Contains('V');
                    _ = Task.Run(() => { Thread.Sleep(900); host.Post(d, new() { ["t"] = "opened", ["app"] = m.Text("app"), ["ok"] = !gone, ["said"] = gone ? "That app is not on the PC any more. Take it off your shortcuts." : $"{app!.Name} is open" }); });
                    break;
                case "say" when offers:
                    Log($"written: {text}");
                    if (voice is null || m.GetProperty("round").GetInt64() != call.Round) { Set(s => s["note"] = "That did not reach the Live model, because the conversation is over. Please send it again."); break; }
                    voice.Hush();
                    With(d, m, () => { });
                    (call.You, call.It) = (text, "");
                    host.Post(d, new() { ["t"] = "words", ["round"] = call.Round, ["you"] = text, ["it"] = "" });
                    _ = Task.Run(() => { Thread.Sleep(800); call.It = "You wrote: " + text; host.Post(d, new() { ["t"] = "words", ["round"] = call.Round, ["you"] = text, ["it"] = call.It }); });
                    break;
                case "stop": stop = true; answer.Add(false); break;
                case "bellgot": lock (bells) bells.Got(d, m.Text("id")); break;
                case "unwatch": lock (watched) for (var i = watched.Count - 1; i >= 0; i--) if (watched[i]!["id"]!.GetValue<string>() == m.Text("id")) watched.RemoveAt(i); Watch(); break;
                case "push": if (m.TryGetProperty("place", out var pl) && PushPlace.Read(pl) is { } place) { places[d.Id] = place; Log($"takes messages at {place.Endpoint}"); } else { places.TryRemove(d.Id, out var _); Log("takes no messages"); } break;
                case "leave": KeyVault.Delete($"phone-{d.Id}"); File.Delete(known); host.Remove(d); break;
                case "clear": Set(s => { s.Remove("task"); s.Remove("answer"); s.Remove("steps"); s["line"] = "Ready"; }); break;
                case "screen": if (picture is not null) host.Picture(d, File.ReadAllBytes(picture)); else host.Post(d, new() { ["t"] = "noscreen", ["why"] = "There is no picture here." }); break;
            }
        };
        var was = "";
        host.Changed += () => { var now = $"{host.Pairing} {host.AskingName} {host.AskingDigits} here {host.AnyHere} [{string.Join(", ", host.Lines.Select(l => $"{l.Name} {(l.Up ? "up" : l.Trouble)}"))}]"; if (now != was) Log(was = now); host.Tell(); /* as the app does */ };
        if (old is not null) { host.Use([old], true, relays); Log($"knows {old.Name}"); } else Console.WriteLine($"CODE {host.StartPairing(relays)}");
        while (true)
        {
            Thread.Sleep(500);
            host.Look();
            if (host.Pairing == PhoneHost.Pair.Asking) { Thread.Sleep(4000); last = host.Allow(true); Log($"allowed {last?.Name}"); }
        }
    }

    /// The way out: networks that block a port, and ones that come and go.
    static void Ways(Action<string, bool, object?> check)
    {
        var all = RelayAddress.All("", true);
        check("four relays without a setting, two of them on the port of web pages", all.Count == 4 && all.Count(a => a.Doors.Any(d => d is { Port: 443, Web: "/mqtt" })) == 2 && all[2] is { Tls: true, User: "public", Password: "public" } && all[3] is { User: "demo", Password: null }, string.Join(" ", all));
        check("beside a relay of one's own there is no other", RelayAddress.All("me@home.example.com:8883", true) is [{ Host: "home.example.com", User: "me", Web: null }], null);
        check("the usual two have a second door", all.Take(2).All(a => a.Doors is [(8883, null), (8084 or 8884, "/mqtt")]), null);
        check("addresses of a web socket", RelayAddress.Read("wss://a:b%40c@x.example.com:9443/way/in") is { Host: "x.example.com", Port: 9443, Tls: true, User: "a", Password: "b@c", Web: "/way/in" } && RelayAddress.Read("ws://127.0.0.1:81") is { Port: 81, Tls: false, Web: "/mqtt" } && RelayAddress.Read("wss://x.example.com/") is { Port: 443, Web: "/mqtt" } && RelayAddress.Read("tcp://192.168.1.5") is { Port: 1883, Tls: false, Web: null }, RelayAddress.Read("wss://a:b%40c@x.example.com:9443/way/in"));

        // Through a web socket, both ways, also something large
        using (var relay = new FakeRelay())
        {
            var web = RelayAddress.Read(relay.Address.Replace("tcp://", "ws://") + "/mqtt")!;
            var came = new List<byte[]>();
            using var a = new Relay(web);
            using var b = new Relay(RelayAddress.Read(relay.Address)!);
            a.Got += (_, x) => { lock (came) came.Add(x); };
            a.Listen(["t/1"]);
            var up = CodePhone.Until(() => a.Up && b.Up);
            Thread.Sleep(100);
            var large = RandomNumberGenerator.GetBytes(200_000);
            b.Send("t/1", [1, 2, 3]); b.Send("t/1", large);
            check("through a web socket", up && CodePhone.Until(() => { lock (came) return came.Count == 2; }) && came[0].Length == 3 && came[1].SequenceEqual(large), $"{up}, {came.Count}, {a.Trouble}");
            a.Send("t/2", large);
            check("and out of it", CodePhone.Until(() => relay.Seen.Any(s => s.Topic == "t/2" && s.Body.SequenceEqual(large))), null);
        }

        // A break, and a network that comes back after the pauses have grown
        using (var relay = new FakeRelay())
        {
            var blocked = true;
            var port = int.Parse(relay.Address.Split(':')[^1]);
            Relay.Swallowed = (_, p) => p == port && blocked;
            try
            {
                using var r = new Relay(RelayAddress.Read(relay.Address)!);
                Thread.Sleep(300);
                check("a blocked port brings nothing", !r.Up, null);
                blocked = false;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                r.Again(true);
                check("the network is there again: at once", CodePhone.Until(() => r.Up, 3) && clock.ElapsedMilliseconds < 2500, clock.ElapsedMilliseconds);
                r.Again();
                Thread.Sleep(600);
                check("a line that works is not cut when some network changes", r.Up && relay.Joined == 1, $"{r.Up}, {relay.Joined}");
                relay.Deaf = true;
                r.Again();
                check("one that gives no sign of life is", CodePhone.Until(() => !r.Up, 11), r.Up);
            }
            finally { Relay.Swallowed = null; }
        }
        {
            // Nobody there for a while: the pause has grown to several seconds
            var port = 0;
            using (var gone = new FakeRelay()) port = int.Parse(gone.Address.Split(':')[^1]);
            using var r = new Relay(new("127.0.0.1", port, false, null, null));
            Thread.Sleep(8500);
            using var back = new FakeRelay(port);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            r.Again();
            check("not after the pause that grew meanwhile", CodePhone.Until(() => r.Up, 3) && clock.ElapsedMilliseconds < 2500, $"{clock.ElapsedMilliseconds} ms, {r.Trouble}");
        }

        // Yesterday over one relay, today, in another network, only over another
        using (var one = new FakeRelay())
        using (var two = new FakeRelay())
        {
            var secret = RandomNumberGenerator.GetBytes(32);
            var dev = new PhoneDevice { Id = "ways", Name = "Far" };
            KeyVault.Save("phone-ways", Convert.ToBase64String(secret));
            var there = two.Address.Replace("127.0.0.1", "localhost");
            using var host = new PhoneHost("PC", () => "{\"t\":\"state\"}");
            host.Use([dev], true, $"{one.Address} {there}");
            CodePhone.Until(() => host.Lines.All(l => l.Up));
            static bool Answers(CodePhone p) { p.Ping(); return CodePhone.Until(() => p.Last("state") is not null); }
            using (var p = new CodePhone(one.Address, secret, "Far"))
            {
                check("linked over the first", p.Join(), p.Line);
                p.Say(new() { ["t"] = "ping", ["over"] = "127.0.0.1" });
                check("and the PC answers", Answers(p), p.Line);
                Thread.Sleep(100);
                var before = two.Seen.Count;
                p.Ping(); Thread.Sleep(300);
                check("nothing goes where the phone is not", two.Seen.Count == before, two.Seen.Count - before);
            }
            using (var p = new CodePhone(there, secret, "Far")) check("in another network over the other", p.Join() && Answers(p), $"{p.Line}, session {p.Session is not null}");
            KeyVault.Delete("phone-ways");
        }

        System.Net.IPAddress Ip(string s) => System.Net.IPAddress.Parse(s);
        byte[] made = [0x26, 1, 2, 3, 4, 5], real = [0x24, 1, 2, 3, 4, 5];
        foreach (var (gate, mac, phone) in new[] { ("172.20.10.1", null, true), ("192.168.43.1", real, true), ("10.20.30.77", made, true), ("192.168.1.1", made, false), ("10.0.0.254", made, false), ("10.20.30.77", real, false), ("10.20.30.77", (byte[]?)null, false) })
            check($"a phone's hotspot: {gate} {(mac == made ? "with an address it made up" : mac == real ? "with one from a maker" : "")}", Hotspot.Looks(Ip(gate), mac) == phone, !phone);
    }

    public static void Run(Action<string, bool, object?> check)
    {
        // An order spoken into the phone
        {
            var tone = Enumerable.Range(0, 16000).Select(i => (short)(7000 * Math.Sin(i / 5.0) + 900 * Math.Sin(i / 1.7))).ToArray();
            var back = Mulaw.Unpack(Mulaw.Pack(tone));
            check("eight bits: the noise is far below the voice", 10 * Math.Log10(tone.Sum(x => (double)x * x) / tone.Zip(back, (x, y) => (double)(x - y) * (x - y)).Sum()) > 34, null);
            check("eight bits: the ends", Mulaw.Unpack(Mulaw.Pack([0, -1, short.MaxValue, short.MinValue])) is [0, 0, > 32000, < -32000], string.Join(",", Mulaw.Unpack(Mulaw.Pack([0, -1, short.MaxValue, short.MinValue]))));
            var o = new InOrder();
            var got = ((uint[])[1, 2, 4, 5, 7]).SelectMany(n => o.Take(new(1, SoundKind.Fine, n, []), 0)).Select(p => p.N).ToList();
            got.AddRange(o.Rest().Select(p => p.N));
            check("a lost piece does not keep the rest", string.Join(",", got) == "1,2,4,5,7" && o is { Lost: 2, Came: 5 } && o.Rest().Count == 0, $"{string.Join(",", got)}, {o.Lost} lost, {o.Came} came");
            foreach (var (heard1, heard2, fits) in new[] { ("what time is it", "what time is it", true), ("open notepad", "Open note pad.", true), ("volume forty", "volume 40", true), ("do it now", "do it now", true), ("next tab", "next tap", true),
                ("brightness fifty", "write a poem about the sea", false), ("what is the date", "what is fifteen times seven", false), ("do it now", "do not do that now please", false), ("close window", "", false), ("mute", "minute", true), ("delete", "the lead", false), ("shut down", "what is the shop down there called", false) })
                check($"both ears: “{heard1}” and “{heard2}”", Agree.Fits(heard1, heard2) == fits, !fits);
        }
        // A relay with addresses nobody listens at: the one that answers, soon
        {
            var home = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            home.Start();
            var port = ((System.Net.IPEndPoint)home.LocalEndpoint).Port;
            var nowhere = System.Net.IPAddress.Parse("192.0.2.1");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            using (var got = Relay.Reach([System.Net.IPAddress.IPv6Loopback, nowhere, System.Net.IPAddress.Loopback], port, CancellationToken.None).GetAwaiter().GetResult())
                check("a relay: the address that answers", got.Connected && Equals(((System.Net.IPEndPoint)got.RemoteEndPoint!).Address, System.Net.IPAddress.Loopback) && clock.ElapsedMilliseconds < 1500, clock.ElapsedMilliseconds);
            home.Stop();
            string Why(System.Net.IPAddress[] at, int ms) { using var end = new CancellationTokenSource(ms); try { Relay.Reach(at, port, end.Token).GetAwaiter().GetResult().Dispose(); return "connected"; } catch (Exception e) { return e.GetType().Name; } }
            check("a relay: nobody listens", Why([System.Net.IPAddress.Loopback], 6000) == "SocketException", Why([System.Net.IPAddress.Loopback], 6000));
            check("a relay: no answer in time", Why([nowhere], 500) is "TaskCanceledException" or "OperationCanceledException", Why([nowhere], 500));
        }

        void Check(string name, bool ok, object? got = null) => check("phone: " + name, ok, got);
        Ways(Check);
        Found.Run(check);
        byte[] secret = RandomNumberGenerator.GetBytes(32), other = RandomNumberGenerator.GetBytes(32);

        // Encryption
        var (hello, key) = PhoneCrypto.SayHello(secret, "me"u8.ToArray());
        var a = PhoneCrypto.Answer(secret, hello, "pc"u8.ToArray())!.Value;
        var w = PhoneCrypto.Welcomed(secret, key, a.Packet);
        Check("both get the same session", w is { } x && x.Session.Id.SequenceEqual(a.Session.Id) && Encoding.UTF8.GetString(a.About) == "me" && Encoding.UTF8.GetString(x.About) == "pc");
        Check("both show the same digits", PhoneHost.Digits(a.Session) == PhoneHost.Digits(w!.Value.Session) && PhoneHost.Digits(a.Session).Length == 4);
        var (phone, pc) = (w!.Value.Session, a.Session);
        var one = phone.Pack("click the button"u8);
        Check("what one says the other reads", pc.Unpack(one) is { } p1 && Encoding.UTF8.GetString(p1) == "click the button");
        Check("nothing can be read on the way", !Encoding.UTF8.GetString(one).Contains("click"));
        Check("a copy does not open", pc.Unpack(one) is null);
        Check("nor when it is sent back", phone.Unpack(phone.Pack("x"u8)) is null);
        var two = phone.Pack("two"u8);
        foreach (var i in (int[])[0, 3, 12, 18, two.Length - 1]) { var bad = (byte[])two.Clone(); bad[i] ^= 1; Check($"one changed bit at {i} and it does not open", pc.Unpack(bad) is null); }
        Check("and the real one still does", pc.Unpack(two) is not null);
        var many = Enumerable.Range(0, 70).Select(i => phone.Pack([(byte)i])).ToList();
        Check("out of order is fine", pc.Unpack(many[5]) is not null && pc.Unpack(many[2]) is not null && pc.Unpack(many[2]) is null && pc.Unpack(many[69]) is not null && pc.Unpack(many[60]) is not null);
        Check("also far behind, as a piece of a file is", pc.Unpack(many[3]) is not null && pc.Unpack(many[3]) is null && pc.Unpack(many[5]) is null);
        for (var i = 0; i < 1020; i++) phone.Pack("x"u8);
        Check("a jump forgets nobody who may still come", pc.Unpack(phone.Pack("y"u8)) is not null && pc.Unpack(many[69]) is null && pc.Unpack(many[68]) is not null && pc.Unpack(many[68]) is null);
        for (var i = 0; i < 100; i++) phone.Pack("x"u8);
        Check("too old is not", pc.Unpack(phone.Pack("z"u8)) is not null && pc.Unpack(many[67]) is null && pc.Unpack(many[4]) is null);
        var fresh = new List<byte[]>(); for (var i = 0; i < 3000; i++) fresh.Add(phone.Pack("x"u8));
        Check("a long row, every other one twice", fresh.Where((_, i) => i % 2 == 0).All(p => pc.Unpack(p) is not null) && fresh.Where((_, i) => i % 2 == 0).All(p => pc.Unpack(p) is null) && fresh.Skip(2100).Where((_, i) => i % 2 == 1).All(p => pc.Unpack(p) is not null));
        Check("another secret gets no answer", PhoneCrypto.Answer(other, hello, []) is null && PhoneCrypto.Welcomed(other, key, a.Packet) is null);
        var again = PhoneCrypto.Answer(secret, hello, "pc"u8.ToArray())!.Value;
        Check("a recorded hello leads nowhere: another key every time", again.Session.Unpack(phone.Pack("x"u8)) is null && !again.Session.Id.SequenceEqual(pc.Id));
        var broken = (byte[])hello.Clone();
        broken[10] ^= 1;
        Check("a broken hello is no hello", PhoneCrypto.Answer(secret, broken, []) is null && PhoneCrypto.Answer(secret, hello[..40], []) is null && PhoneCrypto.Answer(secret, new byte[300], []) is null);
        Check("two topics that say nothing", PhoneCrypto.Topic(secret, "pc") != PhoneCrypto.Topic(secret, "phone") && PhoneCrypto.Topic(secret, "pc").Length == 32);

        byte[] known = [.. Enumerable.Range(0, 32).Select(i => (byte)i)];
        Check("the Android app listens in the same places", PhoneCrypto.Topic(known, "pc") == "6bf05ac20326c3192aeae4bc47eb1365" && PhoneCrypto.Topic(known, "phone") == "6be281be44885f9a7603a69ece173c7b"); // the same two are in LinkTest.kt

        // The code and the addresses
        var code = new PairCode(secret, "Büro PC", "").ToString();
        Check("the code", code.StartsWith("raptra://pair?s=") && PairCode.Bytes(code.Split("s=")[1].Split('&')[0])!.SequenceEqual(secret) && code.EndsWith("&n=B%C3%BCro%20PC"), code);
        Check("the code for an iPhone: the same, as a web address", PairCode.ForWeb(code) is var web && web.StartsWith("https://") && web.Split('#')[1] == code.Split('?')[1] && Qr.Make(web).GetLength(0) <= 57, web.Length);
        var q = Qr.Make("raptra://pair?s=AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8&n=TEST-PC");
        var bits = Convert.ToHexStringLower(SHA256.HashData([.. q.Cast<bool>().Select(b => (byte)(b ? 1 : 0))]))[..16];
        Check("the QR code is the one that another program could read", q.GetLength(0) == 37 && bits == KnownCode, $"{q.GetLength(0)} {bits}");
        Check("the usual relays", RelayAddress.All("") is [{ Tls: true, Port: 8883 }, { Tls: true }]);
        Check("an own relay", RelayAddress.Read("me:p%40ss@relay.example.com") is { User: "me", Password: "p@ss", Port: 8883, Tls: true } own && !own.ToString().Contains("ss"));
        Check("at home", RelayAddress.Read("tcp://192.168.1.5") is { Tls: false, Port: 1883 } && RelayAddress.Read("a b") is null && RelayAddress.Read("host:99999") is null && RelayAddress.Read("") is null);

        // A phone is connected, and used
        using var r1 = new FakeRelay();
        using var r2 = new FakeRelay();
        var relays = $"{r1.Address}, {r2.Address}";
        var kept = new Dictionary<string, byte[]>();
        var wants = new List<(string Id, JsonElement What)>();
        using var host = new PhoneHost("TEST-PC", () => "{\"t\":\"state\",\"pc\":\"TEST-PC\"}") { Keep = (d, s) => { kept[d.Id] = s; return KeyVault.Save($"phone-{d.Id}", Convert.ToBase64String(s)); } };
        host.Wants += (d, m) => { lock (wants) wants.Add((d.Id, m.Clone())); };
        Check("without a phone there is no line", host.Lines.Count == 0);
        var shown = host.StartPairing(relays);
        var first = PairCode.Bytes(shown.Split("s=")[1].Split('&')[0])!;
        Check("the code names the relays", Uri.UnescapeDataString(shown).Contains(r1.Address), shown);
        Check("both relays are used", CodePhone.Until(() => host.Lines.All(l => l.Up)));
        using var ph = new CodePhone(r1.Address, first, "Pixel\n 8");
        Check("the phone gets through", ph.Join() && CodePhone.Until(() => host.Pairing == PhoneHost.Pair.Asking), host.Pairing);
        Check("its name, cleaned, and the digits", host.AskingName == "Pixel 8" && CodePhone.Until(() => ph.Last("wait")?.Text("digits") == host.AskingDigits) && PhoneHost.Digits(ph.Session!) == host.AskingDigits, $"{host.AskingName} {host.AskingDigits}");
        ph.Do("open Notepad");
        using var thief = new CodePhone(r1.Address, first, "Another");
        thief.Join(1);
        Thread.Sleep(150);
        Check("nothing is done before the user allows it", wants.Count == 0);
        Check("a second phone with the same code gets nothing", thief.Last("wait") is null && host.AskingName == "Pixel 8");
        var dev = host.Allow(true);
        Check("and from now on it finds the PC's last word", CodePhone.Until(() => r1.Kept.Count == 1 && r2.Kept.Count == 1), $"{r1.Kept.Count} {r2.Kept.Count}");
        Check("allowed: the phone gets a secret of its own", dev is not null && CodePhone.Until(() => ph.Last("paired") is not null) && !PairCode.Bytes(ph.Last("paired")!.Value.Text("secret"))!.SequenceEqual(first));
        using var ph2 = new CodePhone(r2.Address, PairCode.Bytes(ph.Last("paired")!.Value.Text("secret"))!, "Pixel 8");
        Check("connected, through the other relay", ph2.Join() && CodePhone.Until(() => host.Connected(dev!)));
        Check("then the code is worth nothing", host.Code is null && host.Pairing == PhoneHost.Pair.Joined);
        host.Tell();
        Check("it hears the state", CodePhone.Until(() => ph2.Last("state")?.Text("pc") == "TEST-PC"));
        var ask = ph2.Do("open Notepad");
        Check("what it wants arrives", CodePhone.Until(() => { lock (wants) return wants is [var o] && o.Id == dev!.Id && o.What.Text("text") == "open Notepad"; }) && CodePhone.Until(() => ph2.Last("got")?.Text("id") == ask), wants.Count);
        ph2.Say(new() { ["t"] = "do", ["id"] = ask, ["text"] = "open Notepad" });
        var (topic, body) = r2.Seen.Last(s => s.Topic == ph2.Out);
        r1.Post(topic, body);
        r2.Post(topic, body);
        Thread.Sleep(200);
        Check("said twice, or recorded and sent again: done once", wants.Count == 1, wants.Count);
        r1.Post(topic, new byte[200]);
        r1.Post(topic, [3]);
        r1.Post(topic, RandomNumberGenerator.GetBytes(5000));
        host.Picture(dev!, new byte[90_000]);
        Check("rubbish does no harm, and a picture arrives", CodePhone.Until(() => ph2.Pictures is [{ Length: 90_000 }]));
        // The live picture goes over one relay; the one that loses it is left alone for a while
        byte[] whole = [2, 0, 0, 0, 1, 0, 9, 0, 9, 0, 0, 0, 0, 1, 0, 0, .. new byte[3000]];
        int Went(FakeRelay r) => r.Seen.Count(s => s.Topic != ph2.Out && s.Body.Length is > 3000 and < 3200);
        host.Film(dev!, whole);
        Check("a live picture takes the relay of the phone", CodePhone.Until(() => Went(r2) == 1) && Went(r1) == 0, $"{Went(r1)}, {Went(r2)}");
        host.FilmLost(dev!); host.Film(dev!, whole);
        Check("and the other one when it got lost there", CodePhone.Until(() => Went(r1) == 1) && Went(r2) == 1, $"{Went(r1)}, {Went(r2)}");
        Check("the relay saw no word of it", !r2.Seen.Concat(r1.Seen).Any(s => Encoding.Latin1.GetString(s.Body).Contains("Notepad") || Encoding.Latin1.GetString(s.Body).Contains("TEST-PC") || s.Topic.Contains("TEST")));
        r1.Dispose();
        ph2.Do("one relay is down");
        Check("one relay down: it goes on", CodePhone.Until(() => { lock (wants) return wants.Count == 2; }));
        var joined = r2.Joined;
        r2.Break();
        Check("a broken line comes back by itself", CodePhone.Until(() => r2.Joined >= joined + 2 && host.Lines.Any(l => l.Up), 8));
        Thread.Sleep(100);
        ph2.Do("back again");
        Check("and the conversation goes on", CodePhone.Until(() => { lock (wants) return wants.Count == 3; }));
        host.Use([dev!], false, relays);
        Check("switched off: no line at all, only the phone's own", CodePhone.Until(() => host.Lines.Count == 0 && r2.Clients == 1, 8), $"{r2.Clients}, {ph2.Line}");
        host.Use([dev!], true, r2.Address);
        using var ph3 = new CodePhone(r2.Address, kept[dev!.Id], "Pixel 8");
        Check("on again: the phone needs no new code", CodePhone.Until(() => host.Lines is [{ Up: true }]) && ph3.Join() && CodePhone.Until(() => host.Connected(dev)));
        host.Remove(dev);
        host.Use([], true, r2.Address); // at once, as the app does it: the line closes, but not before that is said
        Check("removed: the phone is told, the secret is gone", CodePhone.Until(() => ph3.Last("gone") is not null) && KeyVault.Read($"phone-{dev.Id}") is null);
        ph3.Do("still there?");
        Thread.Sleep(150);
        Check("and it is not listened to", wants.Count == 3 && host.Lines.Count == 0);
        var c2 = host.StartPairing(r2.Address);
        using var ph4 = new CodePhone(r2.Address, PairCode.Bytes(c2.Split("s=")[1].Split('&')[0])!, "Unknown");
        Check("a phone the user does not know", CodePhone.Until(() => host.Lines is [{ Up: true }]) && ph4.Join() && CodePhone.Until(() => host.Pairing == PhoneHost.Pair.Asking));
        host.Allow(false);
        Check("refused: it is told, and the code ends", CodePhone.Until(() => ph4.Last("refused") is not null) && host.Pairing == PhoneHost.Pair.Refused && host.Code is null && kept.Count == 1);
        Narrow((what, ok, more) => Check(what, ok, more));
    }
    const string KnownCode = "3322ad6621ef54f9";

    /// The Live model talks for six seconds, over the one relay that is left, and that one takes only ten messages a second.
    /// At the same time the state of the PC changes all the time.
    public static void Narrow(Action<string, bool, object?> check)
    {
        (int Heard, int Lost, int States, string Came) Talk(int perSecond)
        {
            using var relay = new FakeRelay { PerSecond = 10 };
            var secret = RandomNumberGenerator.GetBytes(PhoneCrypto.SecretBytes);
            var dev = new PhoneDevice { Id = $"narrow{perSecond}-{Environment.ProcessId}", Name = "Pixel 8" };
            KeyVault.Save($"phone-{dev.Id}", Convert.ToBase64String(secret));
            var n = 0;
            using var host = new PhoneHost("TEST-PC", () => $"{{\"t\":\"state\",\"n\":{++n}}}") { PerSecond = perSecond };
            host.Use([dev], true, relay.Address);
            using var phone = new CodePhone(relay.Address, secret, "Pixel 8");
            if (!phone.Join() || !CodePhone.Until(() => host.Connected(dev))) return (-1, -1, -1, "");
            var last = 0u;
            using var voice = new VoiceLine(1, b => { last = SoundPiece.Read(b)!.Value.N; host.Sound(dev, b); });
            host.CountAnew(dev);
            voice.Play(new byte[6 * 48_000]);
            for (var end = Environment.TickCount64 + 6300; Environment.TickCount64 < end; Thread.Sleep(90)) host.Tell();
            phone.Ping();
            CodePhone.Until(() => host.Came(dev) == "127.0.0.1 1", 1.5);
            lock (phone.Got) return (phone.Voice.Count, (int)last - phone.Voice.Count, phone.Got.Count(g => g.Text("t") == "state"), host.Came(dev));
        }
        var both = new[] { 60, 8 }.AsParallel().AsOrdered().WithDegreeOfParallelism(2).Select(Talk).ToArray();
        check("sent without a break the relay throws much of the voice away", both[0].Lost > 2, both[0]); // on a slow computer less is sent, and less gets lost
        check("sent as fast as it takes them the whole voice arrives", both[1] is { Heard: 30, Lost: 0 }, both[1]);
        check("and the state, too", both[1].States >= 8, both[1]);
        check("it is known which relay brought something", both[1].Came == "127.0.0.1 1", both[1].Came);
    }
}
