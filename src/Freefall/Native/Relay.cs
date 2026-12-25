using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;
using Freefall.Core;

namespace Freefall.Native;

/// One line to a relay: the few packets of MQTT 3.1.1 that are needed. It goes out from here, so no router and no firewall
/// has to be opened, and it comes back by itself after a break.
public sealed class Relay : IDisposable
{
    const int MaxPacket = 512 * 1024, Alive = 40;
    readonly CancellationTokenSource _end = new();
    readonly Channel<(byte[] Packet, long At)> _out = Channel.CreateBounded<(byte[], long)>(new BoundedChannelOptions(64) { FullMode = BoundedChannelFullMode.DropOldest });
    readonly Lock _gate = new();
    readonly HashSet<string> _topics = [];
    CancellationTokenSource? _line;
    public RelayAddress Address { get; }
    public volatile bool Up;
    /// Why it is not connected, in a few words.
    public volatile string? Trouble;
    public event Action<string, byte[]>? Got;
    public event Action? Changed;

    public Relay(RelayAddress a) { Address = a; _ = Task.Run(Run); }

    public void Listen(IEnumerable<string> topics)
    {
        lock (_gate)
        {
            var now = topics.ToHashSet();
            var (more, less) = (now.Except(_topics).ToList(), _topics.Except(now).ToList());
            _topics.Clear();
            _topics.UnionWith(now);
            if (!Up) return;
            foreach (var t in more) _out.Writer.TryWrite((Subscribe(t), Environment.TickCount64));
            foreach (var t in less) _out.Writer.TryWrite((Packet(0xA2, [0, 2, .. Text(t)]), Environment.TickCount64));
        }
    }
    public void Send(string topic, byte[] body) { if (Up) _out.Writer.TryWrite((Packet(0x30, [.. Text(topic), .. body]), Environment.TickCount64)); }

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
            if (_end.IsCancellationRequested) return;
            var wait = asked && tries < 2 ? 0.3 : Math.Min(60, Math.Pow(2, Math.Min(tries, 6))) * (0.75 + Random.Shared.NextDouble() / 2);
            try { await Task.Delay(TimeSpan.FromSeconds(wait), _end.Token); } catch (OperationCanceledException) { return; }
        }
    }

    async Task Line(CancellationTokenSource line)
    {
        using var tcp = new TcpClient { NoDelay = true };
        using var slow = CancellationTokenSource.CreateLinkedTokenSource(line.Token);
        slow.CancelAfter(TimeSpan.FromSeconds(30));
        await tcp.ConnectAsync(Address.Host, Address.Port, slow.Token);
        Stream s = tcp.GetStream();
        if (Address.Tls) { var ssl = new SslStream(s); await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = Address.Host }, slow.Token); s = ssl; }
        await using var _ = s;
        var flags = (byte)(2 | (Address.User is null ? 0 : 0x80) | (Address.Password is null ? 0 : 0x40));
        await s.WriteAsync(Packet(0x10, [.. Text("MQTT"), 4, flags, 0, Alive, .. Text("f" + RandomNumberGenerator.GetHexString(20, true)), .. Address.User is { } u ? Text(u) : [], .. Address.Password is { } p ? Text(p) : []]), slow.Token);
        await s.FlushAsync(slow.Token);
        var (kind, body) = await Read(s, slow.Token);
        if (kind != 0x20 || body.Length < 2) throw new InvalidDataException("it is not an MQTT relay");
        if (body[1] != 0) throw new InvalidDataException(body[1] is 4 or 5 ? "it refused the user name or password" : "it refused the connection");
        while (_out.Reader.TryRead(out var old)) { }
        lock (_gate) { Up = true; Trouble = null; foreach (var t in _topics) _out.Writer.TryWrite((Subscribe(t), Environment.TickCount64)); }
        Changed?.Invoke();
        var heard = Environment.TickCount64;
        var write = Task.Run(async () =>
        {
            try
            {
                while (true)
                {
                    using var idle = CancellationTokenSource.CreateLinkedTokenSource(line.Token);
                    idle.CancelAfter(TimeSpan.FromSeconds(Alive * 0.4));
                    byte[] next;
                    try { var (packet, at) = await _out.Reader.ReadAsync(idle.Token); if (Environment.TickCount64 - at > 15_000) continue; next = packet; }
                    catch (OperationCanceledException) when (!line.IsCancellationRequested) { if (Environment.TickCount64 - Volatile.Read(ref heard) > Alive * 1000) throw new IOException("silent"); next = [0xC0, 0]; }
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
                if (body.Length >= 2 + n + skip) Got?.Invoke(Encoding.UTF8.GetString(body, 2, n), body[(2 + n + skip)..]);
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

    public void Dispose() { _end.Cancel(); Up = false; }
}
