namespace Raptra.Core;

/// The small sounds of a conversation, made here: 24 kHz, 16 bit, mono, like everything else that is played.
public static class Tones
{
    /// A short call that rises, and its echo: go ahead.
    public static readonly byte[] Listening = Make(0.24, 0.15, (740, 1108.73, 0, 0.11), (1108.73, 1108.73, 0.105, 0.13));
    /// One that falls: nothing more to hear.
    public static readonly byte[] Over = Make(0.2, 0.11, (1108.73, 554.37, 0, 0.19));
    /// A timer, an alarm: two quick calls and a long one, twice.
    public static readonly byte[] Bell = Make(1.7, 0.24, (1108.73, 1108.73, 0, 0.16), (1108.73, 1108.73, 0.17, 0.16), (1479.98, 1479.98, 0.34, 0.5), (1108.73, 1108.73, 0.88, 0.16), (1108.73, 1108.73, 1.05, 0.16), (1661.22, 1661.22, 1.22, 0.48));

    /// Every note glides from its first pitch to its second. Only odd overtones: it sounds like wood, not like metal.
    static byte[] Make(double seconds, double loud, params (double Hz, double To, double From, double Long)[] notes)
    {
        var n = (int)(seconds * Media.SampleRate);
        var b = new byte[n * 2];
        for (var i = 0; i < n; i++)
        {
            double t = i / (double)Media.SampleRate, v = 0;
            foreach (var (hz, to, from, len) in notes)
            {
                var x = t - from;
                if (x < 0 || x > len) continue;
                // In within 6 ms, then it fades.
                var shape = Math.Min(1, x / 0.006) * Math.Exp(-3.6 * x / len) * Math.Min(1, (len - x) / 0.02);
                var turn = 2 * Math.PI * (hz * x + (to - hz) * x * x / (2 * len));
                v += shape * (Math.Sin(turn) + 0.2 * Math.Sin(3 * turn) + 0.06 * Math.Sin(5 * turn)) / 1.26;
            }
            BitConverter.TryWriteBytes(b.AsSpan(i * 2), (short)(Math.Clamp(v * loud, -1, 1) * 32767));
        }
        return b;
    }
}
