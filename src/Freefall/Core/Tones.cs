namespace Freefall.Core;

/// The small sounds of a conversation, made here: 24 kHz, 16 bit, mono, like everything else that is played.
public static class Tones
{
    /// Two soft notes upwards: go ahead.
    public static readonly byte[] Listening = Make(0.24, 0.13, (587.33, 0, 0.16), (880, 0.075, 0.165));
    /// The same way down: nothing more to hear.
    public static readonly byte[] Over = Make(0.24, 0.09, (880, 0, 0.15), (587.33, 0.075, 0.165));
    /// A timer, an alarm: four notes like small bells.
    public static readonly byte[] Bell = Make(1.5, 0.22, (783.99, 0, 0.9), (987.77, 0.16, 0.9), (1174.66, 0.32, 0.9), (1567.98, 0.48, 1.0));

    static byte[] Make(double seconds, double loud, params (double Hz, double From, double Long)[] notes)
    {
        var n = (int)(seconds * Media.SampleRate);
        var b = new byte[n * 2];
        for (var i = 0; i < n; i++)
        {
            double t = i / (double)Media.SampleRate, v = 0;
            foreach (var (hz, from, len) in notes)
            {
                var x = t - from;
                if (x < 0 || x > len) continue;
                // In within 8 ms, then it fades. The second and third tone make it round instead of shrill.
                var shape = Math.Min(1, x / 0.008) * Math.Exp(-4.2 * x / len) * Math.Min(1, (len - x) / 0.02);
                v += shape * (Math.Sin(2 * Math.PI * hz * x) + 0.28 * Math.Sin(4 * Math.PI * hz * x) + 0.08 * Math.Sin(6 * Math.PI * hz * x)) / 1.36;
            }
            BitConverter.TryWriteBytes(b.AsSpan(i * 2), (short)(Math.Clamp(v * loud, -1, 1) * 32767));
        }
        return b;
    }
}
