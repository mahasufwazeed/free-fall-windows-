namespace Freefall.Core;

/// Makes a small picture so soft that nothing in it can be read. Three plain averages, one after the other, come close to
/// a lens that is out of focus.
public static class Blur
{
    /// One point of the small picture stands for this many of the screen, in each direction.
    public const int Smaller = 16;
    /// In points of the small picture. With `Smaller` that is a blur over some 50 points of the screen: no text survives it.
    public const int Radius = 3;

    /// `bgrx`: four bytes a point, row after row.
    public static void Soften(Span<byte> bgrx, int w, int h, int radius = Radius, int passes = 3)
    {
        if (w < 1 || h < 1 || bgrx.Length < w * h * 4) throw new ArgumentException("no picture of that size");
        var line = new byte[Math.Max(w, h)];
        for (var pass = 0; pass < passes; pass++)
            for (var c = 0; c < 3; c++)
            {
                for (var y = 0; y < h; y++) Average(bgrx, (y * w) * 4 + c, 4, w, radius, line);
                for (var x = 0; x < w; x++) Average(bgrx, x * 4 + c, w * 4, h, radius, line);
            }
    }

    /// Whether two of them look different. What blinks somewhere, such as a cursor, is not worth a new picture.
    public static bool Differs(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        if (a.Length != b.Length) return true;
        for (var i = 0; i < a.Length; i++) if (Math.Abs(a[i] - b[i]) > 3) return true;
        return false;
    }

    /// The mean of each value and its neighbours. At the edge the last value goes on.
    static void Average(Span<byte> all, int from, int step, int n, int r, byte[] was)
    {
        for (var i = 0; i < n; i++) was[i] = all[from + i * step];
        var sum = 0;
        for (var i = -r; i <= r; i++) sum += was[Math.Clamp(i, 0, n - 1)];
        var wide = 2 * r + 1;
        for (var i = 0; i < n; i++)
        {
            all[from + i * step] = (byte)((sum + r) / wide);
            sum += was[Math.Min(i + r + 1, n - 1)] - was[Math.Max(i - r, 0)];
        }
    }
}
