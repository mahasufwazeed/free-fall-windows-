namespace Freefall.Core;

/// What waits to go out over one relay. The free relay of EMQX takes ten messages a second from one client and throws the
/// rest away without a word, so a voice in small pieces arrived with holes. Here nothing goes out faster than the relay
/// takes it: sound first, and of what only says how things are now, such as the state of the PC, only the newest.
/// The same as Outbox.kt on the phone.
public sealed class Outbox(int perSecond)
{
    /// Measured with numbered packets on 2026-12-27: of 12.5 a second 23 % got lost, of 10 6 %, of 8 next to none, because on
    /// the way they do not stay as even as they left. The other free relay lost none of 25.
    public const int Free = 8, Usual = 60;
    /// How many messages a second this relay takes.
    public static int Takes(string host) => host.EndsWith("emqx.io", StringComparison.OrdinalIgnoreCase) ? Free : Usual;

    const int Most = 64, Old = 15_000;
    sealed record Item(byte[] Packet, long At, string? Key);
    readonly List<Item> _first = [], _rest = [];
    readonly Queue<long> _went = [];

    public int Count => _first.Count + _rest.Count;

    /// `key`: takes the place of what still waits under the same name.
    public void Add(byte[] packet, long now, bool first = false, string? key = null)
    {
        var to = first ? _first : _rest;
        var item = new Item(packet, now, key);
        if (key is not null && to.FindIndex(x => x.Key == key) is >= 0 and var i) { to[i] = item; return; }
        to.Add(item);
        if (to.Count > Most) to.RemoveAt(0);
    }

    /// The next one, or how long to wait until there can be one. -1: nothing waits.
    public (byte[]? Packet, int Wait) Next(long now)
    {
        _first.RemoveAll(x => now - x.At > Old);
        _rest.RemoveAll(x => now - x.At > Old);
        if (Count == 0) return (null, -1);
        while (_went.Count > 0 && now - _went.Peek() >= 1000) _went.Dequeue();
        // The last place is for sound, so that a piece of it never has to wait for the others.
        var from = _first.Count > 0 ? _first : _rest;
        if (_went.Count >= (from == _first ? perSecond : Math.Max(1, perSecond - 1))) return (null, (int)Math.Max(1, 1000 - (now - _went.Peek())));
        var next = from[0];
        from.RemoveAt(0);
        _went.Enqueue(now);
        return (next.Packet, 0);
    }

    public void Clear() { _first.Clear(); _rest.Clear(); }
}
