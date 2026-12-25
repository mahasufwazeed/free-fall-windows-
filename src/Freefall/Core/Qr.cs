namespace Freefall.Core;

/// A QR code for a short text (ISO 18004): bytes, error correction M, up to version 15.
public static class Qr
{
    static readonly int[] EccPerBlock = [0, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24], Blocks = [0, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10];

    static int RawBits(int v)
    {
        var n = (16 * v + 128) * v + 64;
        if (v >= 2) { var a = v / 7 + 2; n -= (25 * a - 10) * a - 55; if (v >= 7) n -= 36; }
        return n;
    }
    static int DataBytes(int v) => RawBits(v) / 8 - EccPerBlock[v] * Blocks[v];

    /// [y, x], true is dark. Without the quiet zone, which is 4 wide.
    public static bool[,] Make(string text)
    {
        var data = System.Text.Encoding.UTF8.GetBytes(text);
        var v = 1;
        while (4 + (v < 10 ? 8 : 16) + data.Length * 8 > DataBytes(v) * 8) if (++v > 15) throw new ArgumentException("too long for a QR code");
        var bits = new List<bool>();
        void Put(int value, int n) { for (var i = n - 1; i >= 0; i--) bits.Add((value >> i & 1) == 1); }
        Put(4, 4);
        Put(data.Length, v < 10 ? 8 : 16);
        foreach (var b in data) Put(b, 8);
        var room = DataBytes(v) * 8;
        Put(0, Math.Min(4, room - bits.Count));
        while (bits.Count % 8 != 0) bits.Add(false);
        for (var pad = 0xEC; bits.Count < room; pad ^= 0xEC ^ 0x11) Put(pad, 8);
        var bytes = new byte[room / 8];
        for (var i = 0; i < bits.Count; i++) if (bits[i]) bytes[i / 8] |= (byte)(128 >> i % 8);

        var q = new Canvas(v);
        q.Codewords(Interleave(bytes, v));
        var (best, least) = (0, int.MaxValue);
        for (var m = 0; m < 8; m++) { q.Mask(m); q.Format(m); if (q.Penalty() is var p && p < least) (best, least) = (m, p); q.Mask(m); }
        q.Mask(best);
        q.Format(best);
        return q.Dark;
    }

    static byte[] Interleave(byte[] data, int v)
    {
        int blocks = Blocks[v], ecc = EccPerBlock[v], raw = RawBits(v) / 8, shorter = blocks - raw % blocks, size = raw / blocks;
        var divisor = Divisor(ecc);
        var all = new List<byte[]>();
        for (int i = 0, k = 0; i < blocks; i++)
        {
            var part = data[k..(k += size - ecc + (i < shorter ? 0 : 1))];
            all.Add([.. part, .. i < shorter ? (byte[])[0] : [], .. Remainder(part, divisor)]);
        }
        var o = new List<byte>();
        for (var i = 0; i <= size; i++) for (var j = 0; j < blocks; j++) if (i != size - ecc || j >= shorter) o.Add(all[j][i]);
        return [.. o];
    }
    static byte[] Divisor(int degree)
    {
        var o = new byte[degree];
        o[^1] = 1;
        byte root = 1;
        for (var i = 0; i < degree; i++, root = Times(root, 2))
            for (var j = 0; j < degree; j++) { o[j] = Times(o[j], root); if (j + 1 < degree) o[j] ^= o[j + 1]; }
        return o;
    }
    static byte[] Remainder(byte[] data, byte[] divisor)
    {
        var o = new byte[divisor.Length];
        foreach (var b in data) { var f = (byte)(b ^ o[0]); Array.Copy(o, 1, o, 0, o.Length - 1); o[^1] = 0; for (var i = 0; i < o.Length; i++) o[i] ^= Times(divisor[i], f); }
        return o;
    }
    static byte Times(byte x, byte y) { var z = 0; for (var i = 7; i >= 0; i--) { z = z << 1 ^ (z >> 7) * 0x11D; z ^= (y >> i & 1) * x; } return (byte)z; }

    sealed class Canvas
    {
        readonly int _v, _n;
        public readonly bool[,] Dark;
        readonly bool[,] _fixed;
        public Canvas(int v)
        {
            (_v, _n) = (v, v * 4 + 17);
            (Dark, _fixed) = (new bool[_n, _n], new bool[_n, _n]);
            for (var i = 0; i < _n; i++) { Set(6, i, i % 2 == 0); Set(i, 6, i % 2 == 0); }
            foreach (var (cx, cy) in ((int, int)[])[(3, 3), (_n - 4, 3), (3, _n - 4)])
                for (var dy = -4; dy <= 4; dy++) for (var dx = -4; dx <= 4; dx++)
                    if (cx + dx >= 0 && cx + dx < _n && cy + dy >= 0 && cy + dy < _n) Set(cx + dx, cy + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) is not 2 and not 4);
            var at = Places();
            for (var i = 0; i < at.Length; i++) for (var j = 0; j < at.Length; j++)
                if (!((i == 0 && j == 0) || (i == 0 && j == at.Length - 1) || (i == at.Length - 1 && j == 0)))
                    for (var dy = -2; dy <= 2; dy++) for (var dx = -2; dx <= 2; dx++) Set(at[i] + dx, at[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
            Format(0);
            if (v < 7) return;
            var rem = v;
            for (var i = 0; i < 12; i++) rem = rem << 1 ^ (rem >> 11) * 0x1F25;
            var bits = v << 12 | rem;
            for (var i = 0; i < 18; i++) { var on = (bits >> i & 1) == 1; int a = _n - 11 + i % 3, b = i / 3; Set(a, b, on); Set(b, a, on); }
        }
        int[] Places()
        {
            if (_v == 1) return [];
            var count = _v / 7 + 2;
            var step = (_v * 8 + count * 3 + 5) / (count * 4 - 4) * 2;
            var o = new int[count];
            o[0] = 6;
            for (int i = count - 1, p = _n - 7; i >= 1; i--, p -= step) o[i] = p;
            return o;
        }
        void Set(int x, int y, bool on) { Dark[y, x] = on; _fixed[y, x] = true; }
        public void Format(int mask)
        {
            var rem = mask; // level M is 00
            for (var i = 0; i < 10; i++) rem = rem << 1 ^ (rem >> 9) * 0x537;
            var bits = (mask << 10 | rem) ^ 0x5412;
            bool B(int i) => (bits >> i & 1) == 1;
            for (var i = 0; i <= 5; i++) Set(8, i, B(i));
            Set(8, 7, B(6)); Set(8, 8, B(7)); Set(7, 8, B(8));
            for (var i = 9; i < 15; i++) Set(14 - i, 8, B(i));
            for (var i = 0; i < 8; i++) Set(_n - 1 - i, 8, B(i));
            for (var i = 8; i < 15; i++) Set(8, _n - 15 + i, B(i));
            Set(8, _n - 8, true);
        }
        public void Codewords(byte[] data)
        {
            var i = 0;
            for (var right = _n - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (var vert = 0; vert < _n; vert++) for (var j = 0; j < 2; j++)
                {
                    int x = right - j, y = (right + 1 & 2) == 0 ? _n - 1 - vert : vert;
                    if (!_fixed[y, x] && i < data.Length * 8) { Dark[y, x] = (data[i >> 3] >> 7 - (i & 7) & 1) == 1; i++; }
                }
            }
        }
        public void Mask(int m)
        {
            for (var y = 0; y < _n; y++) for (var x = 0; x < _n; x++)
                if (!_fixed[y, x]) Dark[y, x] ^= m switch { 0 => (x + y) % 2, 1 => y % 2, 2 => x % 3, 3 => (x + y) % 3, 4 => (x / 3 + y / 2) % 2, 5 => x * y % 2 + x * y % 3, 6 => (x * y % 2 + x * y % 3) % 2, _ => ((x + y) % 2 + x * y % 3) % 2 } == 0;
        }
        public int Penalty()
        {
            int o = 0, dark = 0;
            for (var turn = 0; turn < 2; turn++)
                for (var a = 0; a < _n; a++)
                {
                    bool At(int b) => turn == 0 ? Dark[a, b] : Dark[b, a];
                    for (int b = 0, run = 0; b < _n; b++)
                    {
                        run = b > 0 && At(b) == At(b - 1) ? run + 1 : 1;
                        if (run == 5) o += 3; else if (run > 5) o++;
                        if (turn == 0 && At(b)) dark++;
                        if (b + 11 <= _n) { var w = 0; for (var k = 0; k < 11; k++) w = w << 1 | (At(b + k) ? 1 : 0); if (w is 0b10111010000 or 0b00001011101) o += 40; }
                    }
                }
            for (var y = 1; y < _n; y++) for (var x = 1; x < _n; x++) if (Dark[y, x] == Dark[y, x - 1] && Dark[y, x] == Dark[y - 1, x] && Dark[y, x] == Dark[y - 1, x - 1]) o += 3;
            return o + (int)(Math.Abs(dark * 20.0 / (_n * _n) - 10)) * 10;
        }
    }
}
