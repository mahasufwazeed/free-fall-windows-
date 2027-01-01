using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Raptra.Core;

/// Finds the relays also in a network where names are not answered. That happens more often than it seems, above all with
/// hotspots of phones: the internet is there, and only the question "where is broker.emqx.io?" gets no answer, or a wrong
/// one. A line that was open goes on, but after a break nobody finds the relay any more.
///
/// So the addresses that worked are kept. When the network does not answer in time, or what it says leads nowhere, they
/// are used, and the free relays are also asked for at two public name services, by their number and over HTTPS. A relay of
/// the user's own is never asked for there: its name is nobody's business. Wrong addresses do no harm: whoever is there
/// has to show the certificate of the relay.
public static class Names
{
    sealed record Kept(string[] At, DateTime Seen);
    static readonly ConcurrentDictionary<string, Kept> _kept = new(StringComparer.OrdinalIgnoreCase);
    static readonly Lock _gate = new();
    static bool _read;
    static string File => Paths.File("relays.json");
    static readonly HashSet<string> Free = [.. RelayAddress.All(null, true).Select(a => a.Host)];
    /// The name services, by number: whoever cannot resolve names cannot resolve theirs either.
    static readonly string[] Services = ["https://1.1.1.1/dns-query", "https://8.8.8.8/resolve", "https://[2606:4700:4700::1111]/dns-query"];
    static readonly Lazy<HttpClient> Http = new(() => new(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(4), PooledConnectionIdleTimeout = TimeSpan.FromSeconds(20), UseCookies = false }) { Timeout = TimeSpan.FromSeconds(6) });

    /// For tests: the name service of the network, and the public ones.
    public static Func<string, CancellationToken, Task<IPAddress[]>> Network = (h, t) => Dns.GetHostAddressesAsync(h, t);
    public static Func<string, CancellationToken, Task<IPAddress[]>> Public = Ask;
    /// How long the network may take while there are other ways, in milliseconds.
    public static int Patience = 2000;

    static void Load()
    {
        lock (_gate)
        {
            if (_read) return;
            _read = true;
            try { if (System.IO.File.Exists(File)) foreach (var (k, v) in JsonSerializer.Deserialize<Dictionary<string, Kept>>(System.IO.File.ReadAllText(File)) ?? []) _kept.TryAdd(k, v); }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or NotSupportedException) { }
        }
    }
    /// For tests.
    public static void Forget() { lock (_gate) { _kept.Clear(); _read = true; } }

    /// Somebody besides the network may know where it is.
    public static bool Others(string host) { Load(); return Free.Contains(host) || _kept.ContainsKey(host); }

    /// Somebody was there, and it was the relay. Written down when it is new, or after a day.
    public static void Worked(string host, IPAddress at)
    {
        if (IPAddress.TryParse(host, out _)) return;
        Load();
        if (at.IsIPv4MappedToIPv6) at = at.MapToIPv4();
        var (one, was) = (at.ToString(), _kept.GetValueOrDefault(host));
        if (was?.At.FirstOrDefault() == one && DateTime.UtcNow - was.Seen < TimeSpan.FromDays(1)) return;
        _kept[host] = new([one, .. (was?.At ?? []).Where(a => a != one).Take(3)], DateTime.UtcNow);
        lock (_gate)
            try { Paths.WriteAtomic(File, JsonSerializer.Serialize(_kept.ToDictionary())); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// Where this relay can be. `doubt`: what the network said last time led nowhere.
    public static async Task<IPAddress[]> Of(string host, bool doubt, CancellationToken stop)
    {
        if (IPAddress.TryParse(host.Trim('[', ']'), out var number)) return [number];
        Load();
        var kept = _kept.GetValueOrDefault(host)?.At.Select(a => IPAddress.TryParse(a, out var x) ? x : null).OfType<IPAddress>().ToArray() ?? [];
        using var end = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var net = Try(Network(host, end.Token));
        if (kept.Length == 0 && !Free.Contains(host)) return await net is { Length: > 0 } only ? only : throw new SocketException((int)SocketError.HostNotFound);
        if (!doubt && await Within(net, Patience, stop) is { Length: > 0 } said) return [.. said.Union(kept)];
        // Kept ones at once. Without any, or when they led nowhere too, somebody else is asked.
        if (!doubt && kept.Length > 0) return kept;
        var others = Free.Contains(host) ? Try(Public(host, end.Token)) : Task.FromResult<IPAddress[]>([]);
        var found = await Within(others, 7000, stop) ?? [];
        var late = net.IsCompleted || found.Length + kept.Length == 0 ? await Within(net, 7000, stop) ?? [] : [];
        end.Cancel();
        IPAddress[] all = [.. found.Union(kept).Union(late)];
        return all.Length > 0 ? all : throw new SocketException((int)SocketError.HostNotFound);
    }

    static async Task<IPAddress[]> Try(Task<IPAddress[]> t)
    {
        try { return await t; }
        catch (Exception e) when (e is SocketException or HttpRequestException or OperationCanceledException or JsonException or IOException or ArgumentException) { return []; }
    }
    static async Task<IPAddress[]?> Within(Task<IPAddress[]> t, int ms, CancellationToken stop)
    {
        using var end = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var first = await Task.WhenAny(t, Task.Delay(ms, end.Token));
        end.Cancel();
        stop.ThrowIfCancellationRequested();
        return first == t ? await t : null;
    }

    /// All services at once: the first one that knows it.
    static async Task<IPAddress[]> Ask(string host, CancellationToken stop)
    {
        using var enough = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var all = Services.Select(s => Try(One(s, host, enough.Token))).ToList();
        try
        {
            while (all.Count > 0)
            {
                var done = await Task.WhenAny(all);
                all.Remove(done);
                if (await done is { Length: > 0 } at) return at;
            }
            return [];
        }
        finally { enough.Cancel(); }
    }
    static async Task<IPAddress[]> One(string service, string host, CancellationToken stop)
    {
        using var q = new HttpRequestMessage(HttpMethod.Get, $"{service}?name={Uri.EscapeDataString(host)}&type={(service.Contains('[') ? "AAAA" : "A")}");
        q.Headers.Accept.Add(new("application/dns-json"));
        using var r = await Http.Value.SendAsync(q, stop);
        r.EnsureSuccessStatusCode();
        return Read(await r.Content.ReadAsStringAsync(stop));
    }
    /// The addresses in an answer. 1 and 28 are addresses; the rest says under which other name it can be found.
    public static IPAddress[] Read(string json) => JsonNode.Parse(json) is JsonObject o && o["Answer"] is JsonArray a
        ? [.. a.OfType<JsonObject>().Where(x => x["type"]?.ToString() is "1" or "28").Select(x => IPAddress.TryParse(x["data"]?.ToString(), out var at) ? at : null).OfType<IPAddress>().Distinct().Take(8)] : [];
}
