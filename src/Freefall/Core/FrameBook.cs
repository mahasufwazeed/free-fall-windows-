namespace Freefall.Core;

/// Where each screenshot was taken, so an answer about it lands in the right place. A model may answer minutes
/// after its picture was sent, and up to eight pictures go out each second: this keeps more than five minutes.
public sealed class FrameBook
{
    public const int Kept = 4096;
    readonly Dictionary<uint, Mapping> _maps = [];
    readonly Queue<uint> _order = new();
    readonly Lock _gate = new();
    Mapping? _latest;

    public void Add(uint seq, Mapping m)
    {
        lock (_gate)
        {
            if (_maps.TryAdd(seq, m)) _order.Enqueue(seq); else _maps[seq] = m;
            _latest = m;
            while (_order.Count > Kept) _maps.Remove(_order.Dequeue());
        }
    }
    public Mapping? Find(uint? seq) { lock (_gate) return seq is { } s && _maps.TryGetValue(s, out var m) ? m : null; }
    public Mapping? Latest { get { lock (_gate) return _latest; } }
}
