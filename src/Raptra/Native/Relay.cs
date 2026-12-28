using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Raptra.Core;

namespace Raptra.Native;

/// One line to a relay: the few packets of MQTT 3.1.1 that are needed. It goes out from here, so no router and no firewall
/// has to be opened, and it comes back by itself after a break.
public sealed class Relay : IDisposable
{
    const int MaxPacket = 512 * 1024, Alive = 40;
    readonly CancellationTokenSource _end = new();
    readonly Outbox _out;
    readonly Lock _outGate = new();
    /// One permit: there is something new to look at.
    readonly SemaphoreSlim _news = new(0, 1);
    readonly Lock _gate = new();
    readonly HashSet<string> _topics = [];
    CancellationTokenSource? _line;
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

    void Put(byte[] packet, bool first = false, string? key = null)
    {
        lock (_outGate)
        {
            _out.Add(packet, Environment.TickCount64, first, key);
            if (_news.CurrentCount == 0) _news.Release();
        }
    }
    (byte[]? Packet, int Wait) Take() { lock (_outGate) return _out.Next(Environment.TickCount64); }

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
    /// `first`: sound, which cannot wait. `key`: only the newest of this kind counts.
    public void Send(string topic, byte[] body, bool first = false, string? key = null) { if (Up) Put(Packet(0x30, [.. Text(topic), .. body]), first, key is null ? null : $"{topic} {key}"); }

    /// After sleep or on another network the old line is dead, and waiting would only take longer.
    public void Again() { try { _line?.Cancel(); } catch (ObjectDisposedException) { } }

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
            catch (Exception e) when (e is IOException or SocketException or System.Security.Authentication.AuthenticationException or OperationCanceledException or InvalidDataException or ObjectDisposedException)
            {
                asked = e is OperationCanceledException;
                Trouble = e switch { System.Security.Authentication.AuthenticationException => "its certificate is not valid", InvalidDataException => e.Message, OperationCanceledException => "no answer in time", _ => "not reachable" };
            }
            if (Up) { tries = 0; Up = false; }
            Changed?.Invoke();
            if (_end.IsCancellationRequested || _closing) return;
            var wait = asked && tries < 2 ? 0.3 : Math.Min(60, Math.Pow(2, Math.Min(tries, 6))) * (0.75 + Random.Shared.NextDouble() / 2);
            try { await Task.Delay(TimeSpan.FromSeconds(wait), _end.Token); } catch (OperationCanceledException) { return; }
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

    async Task Line(CancellationTokenSource line)
    {
        using var slow = CancellationTokenSource.CreateLinkedTokenSource(line.Token);
        slow.CancelAfter(TimeSpan.FromSeconds(30));
        var tcp = await Reach([.. await Dns.GetHostAddressesAsync(Address.Host, slow.Token)], Address.Port, slow.Token);
        Stream s = new NetworkStream(tcp, true);
        if (Address.Tls) { var ssl = new SslStream(s); await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = Address.Host }, slow.Token); s = ssl; }
        await using var _ = s;
        var flags = (byte)(2 | (Address.User is null ? 0 : 0x80) | (Address.Password is null ? 0 : 0x40));
        await s.WriteAsync(Packet(0x10, [.. Text("MQTT"), 4, flags, 0, Alive, .. Text("f" + RandomNumberGenerator.GetHexString(20, true)), .. Address.User is { } u ? Text(u) : [], .. Address.Password is { } p ? Text(p) : []]), slow.Token);
        await s.FlushAsync(slow.Token);
        var (kind, body) = await Read(s, slow.Token);
        if (kind != 0x20 || body.Length < 2) throw new InvalidDataException("it is not an MQTT relay");
        if (body[1] != 0) throw new InvalidDataException(body[1] is 4 or 5 ? "it refused the user name or password" : "it refused the connection");
        lock (_outGate) _out.Clear();
        lock (_gate) { Up = true; Trouble = null; foreach (var t in _topics) Put(Subscribe(t), true); }
        Changed?.Invoke();
        var heard = Environment.TickCount64;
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
                        if (Environment.TickCount64 - Volatile.Read(ref heard) > Alive * 1000) throw new IOException("silent");
                        next = [0xC0, 0];
                    }
                    await s.WriteAsync(next, line.Token);
                    await s.FlushAsync(line.Token);
                }
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { try { line.Cancel(); } catch (ObjectDisposedException) { } }
        });
        try
        {
            while (true)
            {
                (kind, body) = await Read(s, line.Token);
                Volatile.Write(ref heard, Environment.TickCount64);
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
