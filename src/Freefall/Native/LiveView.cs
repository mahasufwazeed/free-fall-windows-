using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.IO;
using Freefall.Core;

namespace Freefall.Native;

/// The screen for a phone that looks on: the whole picture once, and then only the places that change.
/// What moves a lot goes out rough, and is sent again in full quality when it stands still.
sealed unsafe class ScreenFilm
{
    /// Changes are looked for in squares of this size. JPEG works in 16s, so two pieces never meet inside one.
    public const int Tile = 32;
    const int Rough = 38, Fine = 72, MaxPacket = 300 * 1024;

    byte[] _last = [];
    bool[] _rough = [];
    int _w, _h, _still;
    (int X, int Y) _pointer = (-1, -1);
    uint _n;
    public uint Number => _n;

    /// Something is still to be sent in better quality.
    public bool Unfinished => _rough.Contains(true);

    /// The next packet, or nothing if the phone already shows this. No canvas: the screen is the same as last time.
    public byte[]? Next(PixelCanvas? c, (int X, int Y) pointer, bool whole)
    {
        if (c is null)
        {
            if (pointer == _pointer || _w == 0) return null;
            _pointer = pointer;
            var only = Pack(null, [], pointer, false, Fine);
            _n++;
            return only;
        }
        Win32.GdiFlush();
        var bytes = c.W * c.H * 4;
        var now = new ReadOnlySpan<byte>(c.Bits, bytes);
        int cols = (c.W + Tile - 1) / Tile, rows = (c.H + Tile - 1) / Tile;
        if (whole |= c.W != _w || c.H != _h || _last.Length != bytes) { (_w, _h, _last, _rough, _still) = (c.W, c.H, new byte[bytes], new bool[cols * rows], 0); }

        var changed = new bool[cols * rows];
        var count = 0;
        if (whole) { Array.Fill(changed, true); count = changed.Length; }
        else if (!now.SequenceEqual(_last))
            for (var r = 0; r < rows; r++)
                for (var y = r * Tile; y < Math.Min(c.H, (r + 1) * Tile); y++)
                {
                    var line = y * c.W * 4;
                    if (now.Slice(line, c.W * 4).SequenceEqual(_last.AsSpan(line, c.W * 4))) continue;
                    for (var x = 0; x < cols; x++)
                    {
                        if (changed[r * cols + x]) continue;
                        int from = line + x * Tile * 4, n = Math.Min(Tile, c.W - x * Tile) * 4;
                        if (!now.Slice(from, n).SequenceEqual(_last.AsSpan(from, n))) { changed[r * cols + x] = true; count++; }
                    }
                }
        // A small change is sent well at once. A film, or a page that scrolls, first of all has to be fast.
        var rough = !whole && count > changed.Length / 6;
        var sharpen = false;
        if (count == 0)
        {
            // Nothing moves any more: what was sent rough gets sharp.
            if (++_still < 3 || !_rough.Contains(true)) { if (pointer == _pointer) return null; }
            else
            {
                // A part of the screen at a time, from the top, so that a new change never has to wait for it.
                sharpen = true;
                for (int i = 0, n = 0; i < changed.Length && n < Math.Max(cols, changed.Length / 5); i++) if (_rough[i]) { (changed[i], _rough[i]) = (true, false); n++; }
            }
        }
        else
        {
            _still = 0;
            now.CopyTo(_last);
            for (var i = 0; i < changed.Length; i++) if (changed[i]) _rough[i] = rough;
        }

        var parts = Parts(changed, cols, rows).Select(p => (X: p.X * Tile, Y: p.Y * Tile, W: Math.Min(p.W * Tile, c.W - p.X * Tile), H: Math.Min(p.H * Tile, c.H - p.Y * Tile))).ToList();
        var packet = Pack(c, parts, pointer, whole, rough ? Rough : Fine);
        if (packet.Length > MaxPacket)
        {
            if (!sharpen) for (var i = 0; i < changed.Length; i++) if (changed[i]) _rough[i] = true;
            packet = Pack(c, parts, pointer, whole, Rough);
            if (packet.Length > MaxPacket) packet = Pack(c, parts, pointer, whole, 20);
        }
        _pointer = pointer;
        _n++;
        return packet;
    }

    /// 2, the number, the size, where the pointer is, 1 for a whole picture, and the pieces.
    byte[] Pack(PixelCanvas? c, List<(int X, int Y, int W, int H)> parts, (int X, int Y) pointer, bool whole, int quality)
    {
        var o = new MemoryStream();
        Span<byte> four = stackalloc byte[4];
        void Two(int v, Span<byte> b) { BinaryPrimitives.WriteUInt16BigEndian(b, (ushort)Math.Clamp(v, 0, 65535)); o.Write(b[..2]); }
        void Four(uint v, Span<byte> b) { BinaryPrimitives.WriteUInt32BigEndian(b, v); o.Write(b); }
        o.WriteByte(2);
        Four(_n + 1, four);
        Two(_w, four); Two(_h, four);
        Two(pointer.X < 0 ? 65535 : pointer.X, four); Two(pointer.Y < 0 ? 65535 : pointer.Y, four);
        o.WriteByte((byte)(whole ? 1 : 0));
        Two(parts.Count, four);
        foreach (var (x, y, w, h) in parts)
        {
            var jpeg = c!.Jpeg(quality, x, y, w, h);
            Two(x, four); Two(y, four); Two(w, four); Two(h, four);
            Four((uint)jpeg.Length, four);
            o.Write(jpeg);
        }
        return o.ToArray();
    }

    /// As few rectangles as easily possible around the changed squares: runs in a line, and equal runs below each other.
    internal static List<(int X, int Y, int W, int H)> Parts(bool[] on, int cols, int rows)
    {
        var done = new List<(int X, int Y, int W, int H)>();
        var open = new List<(int X, int Y, int W, int H)>();
        for (var r = 0; r < rows; r++)
        {
            var next = new List<(int X, int Y, int W, int H)>();
            for (var x = 0; x < cols; x++)
            {
                if (!on[r * cols + x]) continue;
                var from = x;
                // One quiet square between two busy ones is cheaper to send than a picture of its own.
                while (x + 1 < cols && (on[r * cols + x + 1] || x + 2 < cols && on[r * cols + x + 2])) x++;
                var w = x - from + 1;
                var above = open.FindIndex(p => p.X == from && p.W == w);
                if (above >= 0) { var p = open[above]; open.RemoveAt(above); next.Add((p.X, p.Y, p.W, p.H + 1)); }
                else next.Add((from, r, w, 1));
            }
            done.AddRange(open);
            open = next;
        }
        done.AddRange(open);
        if (done.Count <= 24) return done;
        int x1 = done.Min(p => p.X), y1 = done.Min(p => p.Y);
        return [(x1, y1, done.Max(p => p.X + p.W) - x1, done.Max(p => p.Y + p.H) - y1)];
    }
}

/// Sends the film as fast as the phone can show it, and never more than it may cost.
sealed class LiveView : IDisposable
{
    /// The least time between two pictures, and how many may be on their way.
    const int Gap = 140, Ahead = 2;
    /// When nothing has moved for a while, looking less often is enough. That spares the PC.
    const int CalmAfter = 3000, CalmGap = 300;
    readonly Func<int, bool, (PixelCanvas? Canvas, int X, int Y)> _grab;
    readonly Action<byte[]> _send;
    readonly Action<string> _cannot;
    readonly AutoResetEvent _wake = new(false);
    volatile bool _over, _whole = true, _anew;
    volatile int _edge, _rate;
    long _seen, _kept = Environment.TickCount64, _moved = Environment.TickCount64;

    /// `grab` makes a picture with the given longest side, or none if it is the same as the last one and there does not have
    /// to be one. `rate`: bytes per second, on average.
    public LiveView(Func<int, bool, (PixelCanvas?, int, int)> grab, Action<byte[]> send, Action<string> cannot, int edge, int rate)
    {
        (_grab, _send, _cannot) = (grab, send, cannot);
        Keep(edge, rate);
        new Thread(Run) { IsBackground = true, Name = "live view" }.Start();
    }

    /// The phone still looks. It says so every 20 seconds.
    public void Keep(int edge, int rate) { _edge = Math.Clamp(edge, 480, 1920); _rate = Math.Clamp(rate, 15_000, 400_000); Volatile.Write(ref _kept, Environment.TickCount64); }
    public bool Alive => !_over && Environment.TickCount64 - Volatile.Read(ref _kept) < 65_000;
    /// The phone shows picture `n`. `whole`: one was missing in between.
    public void Seen(uint n, bool whole) { if (whole) _whole = true; if (n > Volatile.Read(ref _seen)) Volatile.Write(ref _seen, n); _wake.Set(); }
    /// The phone is back, or starts anew: what was on its way is of no use any more.
    public void Again() { _whole = _anew = true; _wake.Set(); }
    /// Something is about to happen.
    public void Awake() { Volatile.Write(ref _moved, Environment.TickCount64); _wake.Set(); }
    public static bool Whole(byte[] packet) => packet.Length > 13 && packet[13] == 1;
    public long Bytes { get; private set; }
    public int Pictures { get; private set; }

    void Run()
    {
        var film = new ScreenFilm();
        double may = 400_000; // the first picture is a big one
        long last = Stopwatch.GetTimestamp(), sentAt = 0, size = 0, failing = 0;
        var patience = 5000;
        string? said = null;
        while (Alive)
        {
            var began = Stopwatch.GetTimestamp();
            may = Math.Min(400_000, may + Stopwatch.GetElapsedTime(last, began).TotalSeconds * _rate);
            last = began;
            if (_anew) { _anew = false; Volatile.Write(ref _seen, film.Number); patience = 5000; }
            var under = film.Number - Volatile.Read(ref _seen);
            if (under > 0 && Environment.TickCount64 - sentAt > patience + size * 1000 / _rate)
            {
                // Lost on the way, or the phone is out of reach for a moment. A single one counts, too: on a screen that
                // stands still no other one would follow, and the phone would wait for ever.
                patience = Math.Min(30_000, patience * 2);
                Volatile.Write(ref _seen, film.Number);
                _whole = true;
            }
            else if (under >= Ahead) { _wake.WaitOne(100); continue; }
            else if (under == 0) patience = 5000;
            if (may < 0) { _wake.WaitOne(100); continue; }
            try
            {
                var whole = _whole;
                var (canvas, x, y) = _grab(_edge, whole || film.Unfinished);
                using (canvas)
                {
                    if (whole) _whole = false;
                    if (film.Next(canvas, (x, y), whole) is { } packet)
                    {
                        may -= size = packet.Length;
                        Volatile.Write(ref _moved, Environment.TickCount64);
                        (Bytes, Pictures) = (Bytes + packet.Length, Pictures + 1);
                        sentAt = Environment.TickCount64;
                        _send(packet);
                    }
                }
                (failing, said) = (0, null);
            }
            catch (Exception e) when (e is CaptureException or COMException or System.ComponentModel.Win32Exception or UiaException or InvalidOperationException)
            {
                // While a window opens or Windows asks for permission this happens for a moment.
                if (failing == 0) failing = Environment.TickCount64;
                var why = e is CaptureException ? e.Message : "Windows does not allow a picture right now.";
                if (Environment.TickCount64 - failing > 700 && why != said) { _cannot(said = why); _whole = true; }
                _wake.WaitOne(300);
            }
            var calm = Environment.TickCount64 - Volatile.Read(ref _moved) > CalmAfter;
            var rest = (calm ? CalmGap : Gap) - (int)Stopwatch.GetElapsedTime(began).TotalMilliseconds;
            if (_over) break;
            if (calm) _wake.WaitOne(Math.Max(15, rest)); else Thread.Sleep(Math.Max(15, rest));
        }
        _over = true;
    }

    public void Dispose() { _over = true; _wake.Set(); }
}
