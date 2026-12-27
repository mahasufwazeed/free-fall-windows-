using System.Runtime.InteropServices;
using Freefall.Core;

namespace Freefall.Native;

/// Makes a whole display one plain grey, by a flat brightness curve in its output. Everything on the display goes through that
/// curve, also what Windows draws above all programs. A picture of the screen is taken before it, so the phone sees everything.
/// (Windows refuses curves that are nearly black, so grey it is.)
public static class Gamma
{
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern nint CreateDCW(string? driver, string device, string? port, nint mode);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] static extern bool SetDeviceGammaRamp(nint dc, ushort[] ramp);
    [DllImport("gdi32.dll")] static extern bool GetDeviceGammaRamp(nint dc, [Out] ushort[] ramp);
    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out int paths, out int modes);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref int paths, byte[] path, ref int modes, byte[] mode, nint topology);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(byte[] packet);

    public const ushort Grey = 0x8000;
    static readonly ushort[] Flat = [.. Enumerable.Repeat(Grey, 768)];
    static readonly Dictionary<string, ushort[]> Before = [];

    static T With<T>(string device, Func<nint, T> f, T otherwise)
    {
        var dc = CreateDCW(null, device, null, 0);
        if (dc == 0) return otherwise;
        try { return f(dc); } finally { DeleteDC(dc); }
    }
    static ushort[]? Read(nint dc) { var r = new ushort[768]; return GetDeviceGammaRamp(dc, r) ? r : null; }
    public static bool IsFlat(string device) => With(device, dc => Read(dc) is { } r && r.AsSpan().SequenceEqual(Flat), false);

    /// Grey, and still grey when another program has changed the curve in the meantime. False: this display does not do it.
    public static bool Flatten(string device)
    {
        lock (Before) return With(device, dc =>
        {
            if (Read(dc) is not { } now) return false;
            if (now.AsSpan().SequenceEqual(Flat)) return true;
            Before[device] = now;
            if (SetDeviceGammaRamp(dc, Flat) && Read(dc) is { } then && then.AsSpan().SequenceEqual(Flat)) return true;
            Before.Remove(device);
            return false;
        }, false);
    }

    /// The curve from before, on one display or on all.
    public static void Restore(string? device = null)
    {
        lock (Before)
            foreach (var (d, ramp) in Before.Where(x => device is null || x.Key == device).ToList())
                if (With(d, dc => SetDeviceGammaRamp(dc, ramp) || SetDeviceGammaRamp(dc, Even()), true)) Before.Remove(d);
    }
    static ushort[] Even() => [.. Enumerable.Range(0, 768).Select(i => (ushort)(i % 256 * 257))];

    /// Windows keeps the curve when a program that set it is killed. The next start of Freefall puts a grey display right.
    public static void Repair()
    {
        foreach (var d in Displays.All()) if (IsFlat(d.Device)) { With(d.Device, dc => SetDeviceGammaRamp(dc, Even()), false); Log.Write("display lock: a display had stayed grey, it is right again"); }
    }

    /// On a display that shows HDR the curve does nothing.
    public static bool Works => Displays.All().All(d => With(d.Device, dc => Read(dc) is not null, false)) && !AnyHdr();
    static bool AnyHdr()
    {
        const uint active = 2;
        if (GetDisplayConfigBufferSizes(active, out var n, out var m) != 0) return false;
        var (paths, modes) = (new byte[n * 72], new byte[m * 64]);
        if (QueryDisplayConfig(active, ref n, paths, ref m, modes, 0) != 0) return false;
        for (var i = 0; i < n; i++)
        {
            var q = new byte[32]; // what kind of question, its size, and the display: adapter and number
            BitConverter.TryWriteBytes(q.AsSpan(0), 9);
            BitConverter.TryWriteBytes(q.AsSpan(4), 32);
            paths.AsSpan(i * 72 + 20, 12).CopyTo(q.AsSpan(8));
            if (DisplayConfigGetDeviceInfo(q) == 0 && (q[20] & 2) != 0) return true;
        }
        return false;
    }
}
