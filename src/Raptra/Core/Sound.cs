using System.Buffers.Binary;

namespace Raptra.Core;

/// Sound between the phone and the PC, in four bits a sample (IMA ADPCM): a quarter of the size, nothing to wait for, and
/// each piece can be read without the one before it. The same as Sound.kt on the phone.
public static class Adpcm
{
    static readonly int[] Steps =
    [
        7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97, 107, 118, 130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371, 408, 449,
        494, 544, 598, 658, 724, 796, 876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358, 5894, 6484, 7132, 7845, 8630, 9493,
        10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767,
    ];
    static readonly int[] Moves = [-1, -1, -1, -1, 2, 4, 6, 8];
    /// Where the sound stood before the piece, and how large the steps were.
    const int Head = 3;

    static (int At, int Step) Go(int at, int step, int code)
    {
        var s = Steps[step];
        var d = (s >> 3) + ((code & 4) != 0 ? s : 0) + ((code & 2) != 0 ? s >> 1 : 0) + ((code & 1) != 0 ? s >> 2 : 0);
        return (Math.Clamp((code & 8) != 0 ? at - d : at + d, short.MinValue, short.MaxValue), Math.Clamp(step + Moves[code & 7], 0, Steps.Length - 1));
    }

    /// Goes on from piece to piece, so that there is no click between them.
    public sealed class Packer
    {
        int _at, _step;
        /// An even number of samples.
        public byte[] Pack(ReadOnlySpan<short> pcm)
        {
            var o = new byte[Head + pcm.Length / 2];
            BinaryPrimitives.WriteInt16BigEndian(o, (short)_at);
            o[2] = (byte)_step;
            for (var i = 0; i < pcm.Length / 2 * 2; i++)
            {
                int d = pcm[i] - _at, s = Steps[_step], code = 0;
                if (d < 0) (code, d) = (8, -d);
                if (d >= s) { code |= 4; d -= s; }
                if (d >= s >> 1) { code |= 2; d -= s >> 1; }
                if (d >= s >> 2) code |= 1;
                (_at, _step) = Go(_at, _step, code);
                o[Head + i / 2] |= (byte)(i % 2 == 0 ? code : code << 4);
            }
            return o;
        }
    }

    public static short[] Unpack(ReadOnlySpan<byte> b)
    {
        if (b.Length <= Head) return [];
        var (at, step) = ((int)BinaryPrimitives.ReadInt16BigEndian(b), Math.Min((int)b[2], Steps.Length - 1));
        var o = new short[(b.Length - Head) * 2];
        for (var i = 0; i < o.Length; i++)
        {
            (at, step) = Go(at, step, i % 2 == 0 ? b[Head + i / 2] & 15 : b[Head + i / 2] >> 4);
            o[i] = (short)at;
        }
        return o;
    }
}

/// Eight bits a sample (G.711): the noise is always far below the voice.
public static class Mulaw
{
    public static short[] Unpack(ReadOnlySpan<byte> b)
    {
        var o = new short[b.Length];
        for (var i = 0; i < b.Length; i++)
        {
            var u = ~b[i];
            var t = (((u & 15) << 3) + 132) << ((u & 112) >> 4);
            o[i] = (short)((u & 128) != 0 ? 132 - t : t - 132);
        }
        return o;
    }
    public static byte[] Pack(ReadOnlySpan<short> pcm)
    {
        var o = new byte[pcm.Length];
        for (var i = 0; i < pcm.Length; i++)
        {
            var (sign, x) = (pcm[i] < 0 ? 128 : 0, Math.Min(Math.Abs((int)pcm[i]), 32635) + 132);
            var e = System.Numerics.BitOperations.Log2((uint)x) - 7;
            o[i] = (byte)~(sign | e << 4 | x >> (e + 3) & 15);
        }
        return o;
    }
}

/// `Quiet`: nobody talks. Said again once a second, so that the PC knows the phone is there. `Hush`: what was sent before is not to be heard any more.
/// `Fine`: like sound, in eight bits a sample. For an order that has to be written down: with four, the recogniser of Windows hears commands nobody gave.
public enum SoundKind : byte { Sound, Quiet, Hush, Fine }

/// One piece on its way: `round` says which conversation it belongs to, `n` counts from 1 in each direction.
public readonly record struct SoundPiece(byte Round, SoundKind Kind, uint N, byte[] Body)
{
    public const byte Mark = 3;
    public byte[] ToBytes()
    {
        var b = new byte[7 + Body.Length];
        (b[0], b[1], b[2]) = (Mark, Round, (byte)Kind);
        BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(3), N);
        Body.CopyTo(b, 7);
        return b;
    }
    public static SoundPiece? Read(byte[] b) =>
        b.Length < 7 || b[0] != Mark || b[2] > (byte)SoundKind.Fine ? null : new(b[1], (SoundKind)b[2], BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(3)), b[7..]);
}

/// Each piece goes over both relays, because the free ones lose some. Here they come out once and in their order; one that
/// neither relay brought is waited for a moment and then left out.
public sealed class InOrder
{
    public const int Wait = 350;
    readonly SortedDictionary<uint, SoundPiece> _early = [];
    uint _next = 1;
    long _since = -1;
    public int Lost { get; private set; }
    public int Came { get; private set; }

    public List<SoundPiece> Take(SoundPiece p, long now)
    {
        List<SoundPiece> o = [];
        if (p.N < _next || !_early.TryAdd(p.N, p)) return o;
        while (true)
        {
            while (_early.Remove(_next, out var q)) { o.Add(q); Came++; _next++; _since = -1; }
            if (_early.Count == 0) return o;
            if (_since < 0) _since = now;
            if (now - _since < Wait && _early.Count < 12) return o;
            var first = _early.First().Key;
            (Lost, _next) = (Lost + (int)Math.Min(first - _next, 10_000), first);
        }
    }
    /// Nothing more comes: what still waits for a piece that is lost goes on without it.
    public List<SoundPiece> Rest()
    {
        List<SoundPiece> o = [.. _early.Values];
        if (o.Count > 0) (Lost, Came, _next) = (Lost + (int)(o[^1].N - _next + 1) - o.Count, Came + o.Count, o[^1].N + 1);
        _early.Clear();
        return o;
    }
}

/// 16 000 samples a second, as the phone sends them, to the 24 000 the brain wants. Goes on from piece to piece.
public sealed class Wider
{
    const int Taps = 16; // for each of the three places between two samples
    static readonly double[] Filter = Make();
    readonly short[] _before = new short[Taps - 1];
    int _place; // in 48 000ths of a second after the first new sample

    static double[] Make()
    {
        var h = new double[3 * Taps];
        var sum = 0.0;
        for (var i = 0; i < h.Length; i++)
        {
            var t = i - (h.Length - 1) / 2.0;
            const double Cut = 2 * 7600 / 48000.0;
            h[i] = (t == 0 ? Cut : Math.Sin(Math.PI * Cut * t) / (Math.PI * t)) * (0.54 - 0.46 * Math.Cos(2 * Math.PI * i / (h.Length - 1)));
            sum += h[i];
        }
        for (var i = 0; i < h.Length; i++) h[i] *= 3 / sum;
        return h;
    }

    public byte[] Up(ReadOnlySpan<short> x)
    {
        if (x.Length == 0) return [];
        var all = new short[_before.Length + x.Length];
        _before.CopyTo(all, 0);
        x.CopyTo(all.AsSpan(_before.Length));
        var o = new List<byte>(x.Length * 3 + 4);
        for (; _place < x.Length * 3; _place += 2)
        {
            var (at, phase) = (_before.Length + _place / 3, _place % 3);
            var y = 0.0;
            for (var k = 0; k < Taps; k++) y += Filter[phase + 3 * k] * all[at - k];
            var s = (short)Math.Clamp(Math.Round(y), short.MinValue, short.MaxValue);
            o.Add((byte)s);
            o.Add((byte)(s >> 8));
        }
        _place -= x.Length * 3;
        all.AsSpan(all.Length - _before.Length).CopyTo(_before);
        return [.. o];
    }
}

/// What a Live model wrote down of the user, without what was said before its last answer: some models only ever add to it.
public static class SaidNow
{
    public static string After(string before, string now)
    {
        if (before.Length == 0 || now.Length == 0) return now;
        // The brain keeps the last 400 letters, so the beginning may be gone.
        for (var from = 0; from < before.Length; from++)
            if (before.Length - from <= now.Length && now.AsSpan().StartsWith(before.AsSpan(from), StringComparison.Ordinal) && (from == 0 || before.Length - from >= 20)) return now[(before.Length - from)..].TrimStart();
        return now;
    }
}
