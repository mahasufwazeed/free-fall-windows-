using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using Raptra.Core;

namespace Raptra.Native;

/// One line to a relay: the few packets of MQTT 3.1.1 that are needed. It goes out from here, so no router and no firewall
/// has to be opened, and it comes back by itself after a break.
public sealed class Relay : IDisposable
{
    /// A network often comes back without telling: the Wi-Fi was there all the time, and only now the phone behind it has
    /// internet again. So nobody waits longer than this for the next try, in seconds.
    const int Longest = 12;
    const int MaxPacket = 512 * 1024, Alive = 40;
    readonly CancellationTokenSource _end = new();
    readonly Outbox _out;
    readonly Lock _outGate = new();
    /// One permit: there is something new to look at.
    readonly SemaphoreSlim _news = new(0, 1);
    readonly Lock _gate = new();
    readonly HashSet<string> _topics = [];
    CancellationTokenSource? _line, _rest, _slow;
    /// Somebody said that it is worth trying at once.
    volatile bool _soon;
    /// The door that opened last time, and the address of this computer that the line goes out from.
    (int Port, string? Web)? _door;
    volatile IPAddress? _own;
    /// Addresses where somebody took the call and then said nothing, and when: the others first. One of the free relays has
    /// several computers, and on 1 January 2027 one of them was like that for hours.
    readonly System.Collections.Concurrent.ConcurrentDictionary<IPAddress, long> _mute = new();
    const int MuteFor = 15 * 60_000;
    /// Where the network said this relay is, nobody was: the next time others are asked, too.
    bool _doubt;
    volatile bool _writes;
    long _heard;
    /// For tests: a network that swallows what goes to a port.
    public static Func<string, int, bool>? Swallowed;
    /// Being closed: what still waits goes out first, such as "this phone was removed".
    volatile bool _closing;
    public RelayAddress Address { get; }
    public volatile bool Up;
    /// Why it is not connected, in a few words.
    public volatile string? Trouble;
    public event Action<string, byte[]>? Got;
    public event Action? Changed;

    /// `perSecond`: for tests.
    public Relay(RelayAddress a, int perSecond = 0) { (Address, _out) = (a, new(perSecond > 0 ? perSecond : Outbox.Takes(a.Host))); _ = Task.Run(Run); }

    void Put(byte[] packet, bool first = false, string? key = null, bool last = false)
    {
        lock (_outGate)
        {
            _out.Add(packet, Environment.TickCount64, first, key, last);
            if (_news.CurrentCount == 0) _news.Release();
        }
    }
    (byte[]? Packet, int Wait) Take() { lock (_outGate) { var n = _out.Next(Environment.TickCount64); _writes = n.Packet is not null; return n; } }

    public void Listen(IEnumerable<string> topics)
    {
        lock (_gate)
        {
            var now = topics.ToHashSet();
            var (more, less) = (now.Except(_topics).ToList(), _topics.Except(now).ToList());
            _topics.Clear();
            _topics.UnionWith(now);
            if (!Up) return;
            foreach (var t in more) Put(Subscribe(t), true);
            foreach (var t in less) Put(Packet(0xA2, [0, 2, .. Text(t)]), true);
        }
    }
    /// `first`: sound, which cannot wait. `key`: only the newest of this kind counts. `keep`: the relay keeps it for whoever
    /// comes later. Nothing at all in it: what it kept is thrown away.
    public void Send(string topic, byte[] body, bool first = false, string? key = null, bool last = false, bool keep = false) { if (Up) Put(Packet((byte)(keep ? 0x31 : 0x30), [.. Text(topic), .. body]), first, key is null ? null : $"{topic} {key}", last); }

    /// Everything that waited is on its way.
    public bool Idle { get { lock (_outGate) return !Up || _out.Count == 0 && !_writes; } }

    /// After sleep or on another network the old line is dead, and waiting would only take longer. But not every change of the
    /// network concerns this line: one that may still work is asked for a sign of life, and only cut when it gives none.
    /// `dead`: it certainly is, such as after sleep.
    public void Again(bool dead = false)
    {
        _soon = true;
        try
        {
            _rest?.Cancel();
            if (Up && !dead && _own is { } own && Has(own)) { if (_line is { } line) _ = Ask(line); }
            else if (Up || dead) _line?.Cancel();
            else _slow?.CancelAfter(6000); // it is just being tried: perhaps on the new network already
        }
        catch (ObjectDisposedException) { }
    }
    async Task Ask(CancellationTokenSource line)
    {
        var at = Environment.TickCount64;
        Put([0xC0, 0], true);
        await Task.Delay(8000);
        if (Volatile.Read(ref _heard) < at) try { line.Cancel(); } catch (ObjectDisposedException) { }
    }
    static bool Has(IPAddress own)
    {
        try { return NetworkInterface.GetAllNetworkInterfaces().Any(n => n.OperationalStatus == OperationalStatus.Up && n.GetIPProperties().UnicastAddresses.Any(a => a.Address.Equals(own))); }
        catch (NetworkInformationException) { return false; }
    }

    static byte[] Subscribe(string t) => Packet(0x82, [0, 1, .. Text(t), 0]);
    static byte[] Text(string s) { var b = Encoding.UTF8.GetBytes(s); return [(byte)(b.Length >> 8), (byte)b.Length, .. b]; }
    static byte[] Packet(byte kind, byte[] body)
    {
        var head = new List<byte> { kind };
        for (var n = body.Length; ;) { var d = (byte)(n % 128); n /= 128; head.Add(n > 0 ? (byte)(d | 128) : d); if (n == 0) break; }
        return [.. head, .. body];
    }

    async Task Run()
    {
        for (var tries = 0; !_end.IsCancellationRequested; tries++)
        {
            using var line = CancellationTokenSource.CreateLinkedTokenSource(_end.Token);
            _line = line;
            var asked = false;
            try { await Line(line); }
            catch (Exception e) when (e is IOException or SocketException or System.Security.Authentication.AuthenticationException or OperationCanceledException or InvalidDataException or InvalidOperationException or WebSocketException or HttpRequestException)
            {
                asked = e is OperationCanceledException;
                if (!Up) _doubt = !_doubt;
                Trouble = e switch { System.Security.Authentication.AuthenticationException => "its certificate is not valid", InvalidDataException => e.Message, OperationCanceledException => "no answer in time", SocketException { SocketErrorCode: SocketError.HostNotFound or SocketError.TryAgain or SocketError.NoData } => "this network does not find its name", _ => "not reachable" };
            }
            if (Up) { tries = 0; Up = false; }
            Changed?.Invoke();
            if (_end.IsCancellationRequested || _closing) return;
            var wait = asked && tries < 2 ? 0.3 : Math.Min(Longest, Math.Pow(2, Math.Min(tries, 5))) * (0.75 + Random.Shared.NextDouble() / 2);
            using var rest = CancellationTokenSource.CreateLinkedTokenSource(_end.Token);
            _rest = rest;
            try { if (!_soon) await Task.Delay(TimeSpan.FromSeconds(wait), rest.Token); } catch (OperationCanceledException) { }
            _rest = null;
            if (!_soon) continue;
            // The network is there again: not after the pause that grew while it was gone.
            (_soon, _doubt, tries) = (false, false, -1);
            try { await Task.Delay(300, _end.Token); } catch (OperationCanceledException) { return; }
        }
    }

    /// The first address that answers. A name can have addresses nobody listens at: one of the free relays has two of that
    /// kind, and one after the other they cost seven seconds, every time.
    public static async Task<Socket> Reach(IPAddress[] at, int port, CancellationToken end)
    {
        // The two kinds take turns, so that a network without one of them loses nothing.
        var by = at.GroupBy(a => a.AddressFamily).SelectMany(g => g.Select((a, i) => (a, i))).OrderBy(x => x.i).Select(x => x.a).Take(8).ToList();
        if (by.Count == 0) throw new SocketException((int)SocketError.HostNotFound);
        using var enough = CancellationTokenSource.CreateLinkedTokenSource(end);
        async Task<Socket> One(IPAddress a)
        {
            var s = new Socket(a.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try { await s.ConnectAsync(a, port, enough.Token); return s; } catch { s.Dispose(); throw; }
        }
        var (tries, next, why) = (new List<Task<Socket>>(), 0, default(Exception));
        try
        {
            while (true)
            {
                if (next < by.Count) tries.Add(One(by[next++]));
                else if (tries.Count == 0) throw why!;
                var soon = next < by.Count ? Task.Delay(250, end) : Task.Delay(Timeout.Infinite, end);
                while (tries.Count > 0)
                {
                    var done = await Task.WhenAny([.. tries, soon]);
                    if (done == soon) { await soon; break; }
                    tries.Remove((Task<Socket>)done);
                    if (done.IsCompletedSuccessfully) return ((Task<Socket>)done).Result;
                    why = done.Exception?.InnerException ?? new OperationCanceledException(end);
                    if (next < by.Count) break; // this one said no: the next at once
                }
            }
        }
        finally
        {
            enough.Cancel();
            foreach (var t in tries) _ = t.ContinueWith(x => { if (x.IsCompletedSuccessfully) x.Result.Dispose(); else _ = x.Exception; }, TaskScheduler.Default);
        }
    }

    /// Where the network says it is. When nobody is there after a moment, also where others say it is: some networks answer
    /// every name with an address of their own. `turn`: begins with another one of its addresses each time.
    async Task<Socket> Arrive(string host, int port, bool doubt, int turn, CancellationToken end)
    {
        using var enough = CancellationTokenSource.CreateLinkedTokenSource(end);
        async Task<Socket> By(bool other)
        {
            var at = (await Names.Of(host, other, enough.Token)).ToList();
            if (at.Count > 1) at = [.. at.Skip(turn % at.Count), .. at.Take(turn % at.Count)];
            return await Reach([.. at.OrderBy(a => _mute.TryGetValue(a, out var when) && Environment.TickCount64 - when < MuteFor ? 1 : 0)], port, enough.Token);
        }
        var ways = new List<Task<Socket>> { By(doubt) };
        try
        {
            if (!doubt && await Task.WhenAny(ways[0], Task.Delay(2500, enough.Token)) != ways[0] && Names.Others(host)) ways.Add(By(true));
            while (true)
            {
                var done = await Task.WhenAny(ways);
                ways.Remove(done);
                if (done.IsCompletedSuccessfully || ways.Count == 0) return await done;
                _ = done.Exception;
            }
        }
        finally
        {
            enough.Cancel();
            foreach (var w in ways) _ = w.ContinueWith(x => { if (x.IsCompletedSuccessfully) x.Result.Dispose(); else _ = x.Exception; }, TaskScheduler.Default);
        }
    }

    /// One try to get in: through which door, where it got to, and whether it let us in.
    sealed class Way { public (int Port, string? Web) Door; public IPAddress? Own, There; public Task<Stream> In = null!; }

    /// The door that opened last time first. A network that blocks a port mostly swallows it without a word, and a relay that
    /// is not well takes the call and then says nothing. So after a moment the next door is tried beside it, at another of
    /// its addresses. Only who answers as a relay counts.
    async Task<Stream> Enter(CancellationToken end)
    {
        var doors = Address.Doors.OrderBy(d => d == _door ? 0 : 1).ToList();
        // First every door once, then again from another address.
        var turns = Enumerable.Range(0, doors.Count * 2).Select(i => (Door: doors[i % doors.Count], Turn: i % doors.Count + i / doors.Count)).ToList();
        using var enough = CancellationTokenSource.CreateLinkedTokenSource(end);
        var (tries, next, why) = (new List<Way>(), 0, default(Exception));
        try
        {
            while (true)
            {
                if (next < turns.Count) { var w = new Way { Door = turns[next].Door }; w.In = Through(w, turns[next].Turn, enough.Token); tries.Add(w); next++; }
                else if (tries.Count == 0) throw why!;
                var soon = Task.Delay(next < turns.Count ? 2500 : Timeout.Infinite, enough.Token);
                while (tries.Count > 0)
                {
                    var done = await Task.WhenAny([.. tries.Select(t => (Task)t.In), soon]);
                    if (done == soon) { await soon; break; }
                    var one = tries.First(t => t.In == done);
                    tries.Remove(one);
                    if (one.In.IsCompletedSuccessfully)
                    {
                        (_door, _own) = (one.Door, one.Own);
                        // It showed its certificate, so this is where it is.
                        if (one.There is { } at) { _mute.TryRemove(at, out _); if (Address.Tls) Names.Worked(Address.Host, at); }
                        foreach (var t in tries) if (t.There is { } mute && !mute.Equals(one.There)) _mute[mute] = Environment.TickCount64;
                        return one.In.Result;
                    }
                    why = one.In.Exception?.InnerException ?? new OperationCanceledException(end);
                    if (why is InvalidDataException) throw why; // it answered, and does not want us
                    if (one.There is { } no) _mute[no] = Environment.TickCount64;
                    if (why is SocketException { SocketErrorCode: SocketError.HostNotFound }) next = turns.Count; // through no door, then
                    if (next < turns.Count) break; // this one said no: the next at once
                }
            }
        }
        finally
        {
            enough.Cancel();
            foreach (var t in tries) _ = t.In.ContinueWith(x => { if (x.IsCompletedSuccessfully) x.Result.Dispose(); else _ = x.Exception; }, TaskScheduler.Default);
        }
    }

    async Task<Stream> Through(Way way, int turn, CancellationToken end)
    {
        var door = way.Door;
        if (Swallowed?.Invoke(Address.Host, door.Port) == true) await Task.Delay(Timeout.Infinite, end);
        async Task<Stream> Wire(string host, int port, CancellationToken t)
        {
            var s = await Arrive(host, port, _doubt, turn, t);
            way.Own = (s.LocalEndPoint as IPEndPoint)?.Address is { IsIPv4MappedToIPv6: true } a ? a.MapToIPv4() : (s.LocalEndPoint as IPEndPoint)?.Address;
            if (host == Address.Host) way.There = (s.RemoteEndPoint as IPEndPoint)?.Address; // and not a proxy on the way
            return new NetworkStream(s, true);
        }
        if (door.Web is null)
        {
            var s = await Wire(Address.Host, door.Port, end);
            if (!Address.Tls) return await Login(s, end);
            var ssl = new SslStream(s);
            try { await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = Address.Host }, end); } catch { ssl.Dispose(); throw; }
            return await Login(ssl, end);
        }
        // As a web page does it. Through the proxy that is set in Windows, if a company has one.
        var web = new ClientWebSocket();
        try
        {
            web.Options.AddSubProtocol("mqtt");
            web.Options.KeepAliveInterval = Timeout.InfiniteTimeSpan;
            var ways = new SocketsHttpHandler { ConnectCallback = async (c, t) => await Wire(c.DnsEndPoint.Host, c.DnsEndPoint.Port, t) };
            await web.ConnectAsync(new UriBuilder(Address.Tls ? "wss" : "ws", Address.Host, door.Port, door.Web).Uri, new HttpMessageInvoker(ways), end);
        }
        catch { web.Dispose(); throw; }
        return await Login(WebSocketStream.Create(web, WebSocketMessageType.Binary, TimeSpan.FromSeconds(1)), end);
    }

    /// Who we are, and its yes.
    async Task<Stream> Login(Stream s, CancellationToken end)
    {
        try
        {
            var flags = (byte)(2 | (Address.User is null ? 0 : 0x80) | (Address.Password is null ? 0 : 0x40));
            await s.WriteAsync(Packet(0x10, [.. Text("MQTT"), 4, flags, 0, Alive, .. Text("f" + RandomNumberGenerator.GetHexString(20, true)), .. Address.User is { } u ? Text(u) : [], .. Address.Password is { } p ? Text(p) : []]), end);
            await s.FlushAsync(end);
            var (kind, body) = await Read(s, end);
            if (kind != 0x20 || body.Length < 2) throw new InvalidDataException("it is not an MQTT relay");
            if (body[1] != 0) throw new InvalidDataException(body[1] is 4 or 5 ? "it refused the user name or password" : "it refused the connection");
            return s;
        }
        catch { await s.DisposeAsync(); throw; }
    }

    async Task Line(CancellationTokenSource line)
    {
        using var slow = CancellationTokenSource.CreateLinkedTokenSource(line.Token);
        slow.CancelAfter(TimeSpan.FromSeconds(30));
        _slow = slow;
        var s = await Enter(slow.Token);
        await using var _ = s;
        _doubt = false;
        lock (_outGate) _out.Clear();
        lock (_gate) { Up = true; Trouble = null; foreach (var t in _topics) Put(Subscribe(t), true); }
        Changed?.Invoke();
        Volatile.Write(ref _heard, Environment.TickCount64);
        var write = Task.Run(async () =>
        {
            try
            {
                while (true)
                {
                    var (next, wait) = Take();
                    if (next is null)
                    {
                        if (_closing && wait < 0) { line.Cancel(); return; }
                        // Something new, or the moment at which the relay takes the next one.
                        if (await _news.WaitAsync(wait < 0 ? TimeSpan.FromSeconds(Alive * 0.4) : TimeSpan.FromMilliseconds(wait), line.Token) || wait >= 0) continue;
                        // Nothing for a while: the relay hears that this end is there.
                        if (Environment.TickCount64 - Volatile.Read(ref _heard) > Alive * 1000) throw new IOException("silent");
                        next = [0xC0, 0];
                    }
                    await s.WriteAsync(next, line.Token);
                    await s.FlushAsync(line.Token);
                }
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or InvalidOperationException or WebSocketException) { try { line.Cancel(); } catch (ObjectDisposedException) { } }
        });
        try
        {
            while (true)
            {
                var (kind, body) = await Read(s, line.Token);
                Volatile.Write(ref _heard, Environment.TickCount64);
                if (kind >> 4 != 3 || body.Length < 2) continue;
                var n = body[0] << 8 | body[1];
                if (body.Length < 2 + n) throw new InvalidDataException("it sent something unreadable");
                var skip = (kind & 6) == 0 ? 0 : 2;
                if (body.Length >= 2 + n + skip && !_closing) Got?.Invoke(Encoding.UTF8.GetString(body, 2, n), body[(2 + n + skip)..]);
            }
        }
        finally { try { line.Cancel(); } catch (ObjectDisposedException) { } await write; }
    }

    static async Task<(byte Kind, byte[] Body)> Read(Stream s, CancellationToken end)
    {
        var one = new byte[1];
        await s.ReadExactlyAsync(one, end);
        var (kind, n) = (one[0], 0);
        for (var shift = 0; ; shift += 7)
        {
            if (shift > 21) throw new InvalidDataException("it sent something unreadable");
            await s.ReadExactlyAsync(one, end);
            n |= (one[0] & 127) << shift;
            if (one[0] < 128) break;
        }
        if (n > MaxPacket) throw new InvalidDataException("it sent something too large");
        var body = new byte[n];
        await s.ReadExactlyAsync(body, end);
        return (kind, body);
    }

    public void Dispose()
    {
        lock (_outGate)
        {
            _closing = true;
            if (!Up) { _end.Cancel(); return; }
            Up = false;
            if (_news.CurrentCount == 0) _news.Release();
        }
        _end.CancelAfter(2000);
    }
}
