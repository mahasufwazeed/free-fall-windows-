using System.IO;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Freefall.Core;

namespace Freefall.Native;

static class WinMm
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct WAVEFORMATEX { public ushort wFormatTag, nChannels; public uint nSamplesPerSec, nAvgBytesPerSec; public ushort nBlockAlign, wBitsPerSample, cbSize; }
    [StructLayout(LayoutKind.Sequential)] public struct WAVEHDR { public nint lpData; public uint dwBufferLength, dwBytesRecorded; public nint dwUser; public uint dwFlags, dwLoops; public nint lpNext, reserved; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
    public struct WAVEINCAPS { public ushort wMid, wPid; public uint vDriverVersion; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szPname; public uint dwFormats; public ushort wChannels, wReserved1; }
    const string M = "winmm.dll";
    [DllImport(M)] public static extern uint waveInGetNumDevs();
    [DllImport(M, CharSet = CharSet.Unicode)] public static extern uint waveInGetDevCapsW(nint id, out WAVEINCAPS c, int n);
    [DllImport(M)] public static extern uint waveInOpen(out nint h, uint id, ref WAVEFORMATEX f, nint cb, nint inst, uint flags);
    [DllImport(M)] public static extern uint waveInPrepareHeader(nint h, nint hdr, int n);
    [DllImport(M)] public static extern uint waveInUnprepareHeader(nint h, nint hdr, int n);
    [DllImport(M)] public static extern uint waveInAddBuffer(nint h, nint hdr, int n);
    [DllImport(M)] public static extern uint waveInStart(nint h);
    [DllImport(M)] public static extern uint waveInReset(nint h);
    [DllImport(M)] public static extern uint waveInClose(nint h);
    [DllImport(M)] public static extern uint waveOutOpen(out nint h, uint id, ref WAVEFORMATEX f, nint cb, nint inst, uint flags);
    [DllImport(M)] public static extern uint waveOutPrepareHeader(nint h, nint hdr, int n);
    [DllImport(M)] public static extern uint waveOutUnprepareHeader(nint h, nint hdr, int n);
    [DllImport(M)] public static extern uint waveOutWrite(nint h, nint hdr, int n);
    [DllImport(M)] public static extern uint waveOutReset(nint h);
    [DllImport(M)] public static extern uint waveOutClose(nint h);
    public static WAVEFORMATEX Pcm(int rate) => new() { wFormatTag = 1, nChannels = 1, nSamplesPerSec = (uint)rate, nAvgBytesPerSec = (uint)rate * 2, nBlockAlign = 2, wBitsPerSample = 16 };
    public static readonly int HdrSize = Marshal.SizeOf<WAVEHDR>();

    public static nint NewHeader(int bytes)
    {
        var p = Marshal.AllocHGlobal(HdrSize + bytes);
        Marshal.StructureToPtr(new WAVEHDR { lpData = p + HdrSize, dwBufferLength = (uint)bytes }, p, false);
        return p;
    }
}

/// The microphone: 24 kHz mono, 40 ms at a time, open only while asked for.
public sealed class Microphone : IDisposable
{
    const int Buffers = 6, ChunkBytes = Media.SampleRate / 25 * 2;
    nint _h;
    readonly List<nint> _hdrs = [];
    readonly AutoResetEvent _signal = new(false);
    volatile bool _run;
    Thread? _thread;
    /// A chunk and its loudness, 0 to 1.
    public event Action<byte[], double>? Chunk;
    public bool IsOpen => _run;

    public static List<string> Devices()
    {
        var o = new List<string>();
        for (nint i = 0; i < WinMm.waveInGetNumDevs(); i++)
            if (WinMm.waveInGetDevCapsW(i, out var c, Marshal.SizeOf<WinMm.WAVEINCAPS>()) == 0) o.Add(c.szPname);
        return o;
    }

    /// `FREEFALL_MICROPHONE=silent`: silence in place of the real microphone, so that tests never record anyone.
    static readonly string Stand = Environment.GetEnvironmentVariable("FREEFALL_MICROPHONE") ?? "";
    static readonly bool Silent = Stand.Length > 0;
    static readonly string? Clip = Stand is "" or "silent" ? null : Stand;

    public void Open(string device)
    {
        if (_run) return;
        if (Silent)
        {
            _run = true;
            // A test can put a recording in its place: whatever file is there when the microphone opens or while it is open.
            _thread = new(() =>
            {
                byte[] say = [];
                var at = 0;
                while (_run)
                {
                    Thread.Sleep(40);
                    var b = new byte[ChunkBytes];
                    if (at >= say.Length && Clip is { } c && File.Exists(c)) try { (say, at) = (File.ReadAllBytes(c), 0); File.Delete(c); } catch (IOException) { say = []; }
                    if (at < say.Length) { var n = Math.Min(b.Length, say.Length - at); Array.Copy(say, at, b, 0, n); at += n; }
                    Chunk?.Invoke(b, Loudness(b));
                }
            }) { IsBackground = true, Name = "freefall-mic" };
            _thread.Start();
            return;
        }
        var i = device.Length == 0 ? -1 : Devices().IndexOf(device);
        var f = WinMm.Pcm(Media.SampleRate);
        var err = WinMm.waveInOpen(out _h, i < 0 ? uint.MaxValue : (uint)i, ref f, _signal.SafeWaitHandle.DangerousGetHandle(), 0, 0x50000);
        if (err != 0)
            throw new InvalidOperationException(err is 2 or 6 or 0x20
                ? "No microphone was found. Plug one in or pick another in Settings > Voice."
                : "Windows did not open the microphone. Allow it in Windows Settings > Privacy & security > Microphone.");
        for (var b = 0; b < Buffers; b++)
        {
            var p = WinMm.NewHeader(ChunkBytes);
            _hdrs.Add(p);
            WinMm.waveInPrepareHeader(_h, p, WinMm.HdrSize);
            WinMm.waveInAddBuffer(_h, p, WinMm.HdrSize);
        }
        _run = true;
        if (WinMm.waveInStart(_h) != 0) { Close(); throw new InvalidOperationException("Windows did not start the microphone. Check Windows Settings > Privacy & security > Microphone."); }
        _thread = new(Loop) { IsBackground = true, Name = "freefall-mic", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    void Loop()
    {
        var next = 0;
        while (_run)
        {
            _signal.WaitOne(200);
            while (_run)
            {
                var h = Marshal.PtrToStructure<WinMm.WAVEHDR>(_hdrs[next]);
                if ((h.dwFlags & 1) == 0) break; // not filled yet
                var data = new byte[h.dwBytesRecorded];
                Marshal.Copy(h.lpData, data, 0, data.Length);
                WinMm.waveInAddBuffer(_h, _hdrs[next], WinMm.HdrSize);
                next = (next + 1) % Buffers;
                if (data.Length > 0) Chunk?.Invoke(data, Loudness(data));
            }
        }
    }

    public static double Loudness(byte[] pcm)
    {
        double sum = 0;
        var n = pcm.Length / 2;
        for (var i = 0; i < n; i++) { var s = BitConverter.ToInt16(pcm, i * 2) / 32768.0; sum += s * s; }
        return n == 0 ? 0 : Math.Min(1, Math.Sqrt(sum / n) * 6);
    }

    public void Close()
    {
        if (_h == 0) { _run = false; return; }
        _run = false;
        _signal.Set();
        if (Thread.CurrentThread != _thread) _thread?.Join(500);
        WinMm.waveInReset(_h);
        foreach (var p in _hdrs) { WinMm.waveInUnprepareHeader(_h, p, WinMm.HdrSize); Marshal.FreeHGlobal(p); }
        _hdrs.Clear();
        WinMm.waveInClose(_h);
        _h = 0;
    }
    public void Dispose() => Close();
}

/// Plays the Live model's voice as it streams in.
public sealed class VoicePlayer : IDisposable
{
    readonly Lock _gate = new();
    readonly Queue<nint> _playing = new();
    nint _h;
    DateTime _until = DateTime.MinValue;
    public bool Speaking => DateTime.UtcNow < _until;

    /// `FREEFALL_SILENT=1`: tests make no sound.
    static readonly bool Mute = Environment.GetEnvironmentVariable("FREEFALL_SILENT") == "1";
    public void Play(ReadOnlySpan<byte> pcm)
    {
        if (pcm.Length < 2) return;
        lock (_gate)
        {
            if (Mute) { _until = (Speaking ? _until : DateTime.UtcNow).AddSeconds(pcm.Length / 2.0 / Media.SampleRate); return; }
            if (_h == 0)
            {
                var f = WinMm.Pcm(Media.SampleRate);
                if (WinMm.waveOutOpen(out _h, uint.MaxValue, ref f, 0, 0, 0) != 0) { _h = 0; return; }
            }
            Reap();
            var p = WinMm.NewHeader(pcm.Length);
            Marshal.Copy(pcm.ToArray(), 0, p + WinMm.HdrSize, pcm.Length);
            WinMm.waveOutPrepareHeader(_h, p, WinMm.HdrSize);
            WinMm.waveOutWrite(_h, p, WinMm.HdrSize);
            _playing.Enqueue(p);
            var from = Speaking ? _until : DateTime.UtcNow;
            _until = from.AddSeconds(pcm.Length / 2.0 / Media.SampleRate);
        }
    }

    void Reap()
    {
        while (_playing.TryPeek(out var p) && (Marshal.PtrToStructure<WinMm.WAVEHDR>(p).dwFlags & 1) != 0)
        {
            _playing.Dequeue();
            WinMm.waveOutUnprepareHeader(_h, p, WinMm.HdrSize);
            Marshal.FreeHGlobal(p);
        }
    }

    public void Flush() { lock (_gate) { if (_h != 0) { WinMm.waveOutReset(_h); Reap(); } _until = DateTime.MinValue; } }
    public void Dispose() { Flush(); lock (_gate) if (_h != 0) { WinMm.waveOutClose(_h); _h = 0; } }
}
