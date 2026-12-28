// The live view: what the phone puts together from the pieces must look like the screen.
using System.Buffers.Binary;
using System.IO;
#if MAC
using SkiaSharp;
#else
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
#endif
using Raptra.Native;

namespace Raptra.Tests;

static unsafe class Live
{
    /// A phone: puts the pieces together, and says what it is shown.
    public sealed class Viewer
    {
        public byte[] Bits = [];
        public int W, H, X, Y, Parts; public uint N; public bool Whole, Soft; public long Area; public int Stretched;
        public void Show(byte[] p)
        {
            int Two(int at) => BinaryPrimitives.ReadUInt16BigEndian(p.AsSpan(at));
            if (p[0] != 2) throw new InvalidDataException("not a film");
            N = BinaryPrimitives.ReadUInt32BigEndian(p.AsSpan(1));
            (W, H, X, Y, Whole, Parts, Area) = (Two(5), Two(7), Two(9), Two(11), p[13] == 1, Two(14), 0);
            if (Whole) Bits = new byte[W * H * 4];
            var at = 16;
            for (var i = 0; i < Parts; i++)
            {
                int x = Two(at), y = Two(at + 2), w = Two(at + 4), h = Two(at + 6), n = (int)BinaryPrimitives.ReadUInt32BigEndian(p.AsSpan(at + 8));
#if MAC
                using var small = SKBitmap.Decode(p.AsSpan(at + 12, n));
                var jpeg = small;
                if (small.Width != w || small.Height != h)
                {
                    if (!Soft || small.Width > w || Math.Abs(small.Width / (double)w - small.Height / (double)h) > 0.05) throw new InvalidDataException($"a piece of {w}x{h} is {small.Width}x{small.Height}");
                    jpeg = small.Resize(new SKImageInfo(w, h, SKColorType.Bgra8888), new SKSamplingOptions(SKFilterMode.Linear));
                    Stretched++;
                }
                for (var r = 0; r < h; r++) for (var c = 0; c < w; c++) { var q = jpeg.GetPixel(c, r); var to = ((y + r) * W + x + c) * 4; (Bits[to], Bits[to + 1], Bits[to + 2]) = (q.Blue, q.Green, q.Red); }
                if (!ReferenceEquals(jpeg, small)) jpeg.Dispose();
#else
                var jpeg = new FormatConvertedBitmap(new JpegBitmapDecoder(new MemoryStream(p, at + 12, n), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0], PixelFormats.Bgr32, null, 0);
                if (jpeg.PixelWidth != w || jpeg.PixelHeight != h)
                {
                    // Smaller, to be stretched by the phone
                    if (!Soft || jpeg.PixelWidth > w || Math.Abs(jpeg.PixelWidth / (double)w - jpeg.PixelHeight / (double)h) > 0.05) throw new InvalidDataException($"a piece of {w}x{h} is {jpeg.PixelWidth}x{jpeg.PixelHeight}");
                    jpeg = new FormatConvertedBitmap(new TransformedBitmap(jpeg, new ScaleTransform(w / (double)jpeg.PixelWidth, h / (double)jpeg.PixelHeight)), PixelFormats.Bgr32, null, 0);
                    Stretched++;
                    w = Math.Min(w, jpeg.PixelWidth); h = Math.Min(h, jpeg.PixelHeight);
                }
                jpeg.CopyPixels(new Int32Rect(0, 0, w, h), Bits, W * 4, (y * W + x) * 4);
#endif
                Area += w * h;
                at += 12 + n;
            }
            if (at != p.Length) throw new InvalidDataException("something is left over");
        }
        /// The mean difference per colour, 0 to 255.
        public double Off(PixelCanvas c) { double sum = 0; for (var i = 0; i < Bits.Length; i++) if (i % 4 != 3) sum += Math.Abs(Bits[i] - c.Bits[i]); return sum / (Bits.Length * 0.75); }
    }

    public static void Fill(PixelCanvas c, int x, int y, int w, int h, uint bgr)
    {
        for (var r = Math.Max(0, y); r < Math.Min(c.H, y + h); r++) for (var k = Math.Max(0, x); k < Math.Min(c.W, x + w); k++) ((uint*)c.Bits)[r * c.W + k] = bgr;
    }
    /// Something like a page of text.
    public static void Page(PixelCanvas c, int seed)
    {
        var rnd = new Random(seed);
        Fill(c, 0, 0, c.W, c.H, 0xFFFFFF);
        for (var y = 20; y < c.H - 12; y += 18) for (var x = 30; x < c.W - 40;) { var w = rnd.Next(2, 9); if (rnd.Next(6) > 0) Fill(c, x, y, w, rnd.Next(5, 11), 0x303030); x += w + rnd.Next(2, 5); }
    }

    /// `livespeed`: what each part of a picture costs on this PC.
    public static int Speed()
    {
        var d = Raptra.Native.Displays.UnderPointer();
        void Time(string what, Action f) { f(); var w = System.Diagnostics.Stopwatch.StartNew(); for (var i = 0; i < 20; i++) f(); Console.WriteLine($"{what,-34} {w.Elapsed.TotalMilliseconds / 20:0.0} ms"); }
        var secrets = new SecretFields(new Uia());
        var plain = new Capturer(() => 0) { MaxEdge = 4000, HidePasswordManagers = false };
        var small = new Capturer(() => 0) { MaxEdge = 1600, HidePasswordManagers = false };
        Console.WriteLine($"{d.Bounds.W} x {d.Bounds.H}");
        Time("grab", () => plain.Live(d, null, true).Canvas!.Dispose());
        Time("grab and make smaller", () => small.Live(d, null, true).Canvas!.Dispose());
        Time("password fields", () => secrets.Look(null));
        Time("password managers", () => PasswordManagers.Rects());
        using var c = small.Live(d, null, true).Canvas!;
        Time("grab, nothing new", () => small.Live(d, null, false).Canvas?.Dispose());
        Time("hash", () => c.Hash());
        var film = new ScreenFilm();
        film.Next(c, (0, 0), true);
        Time("compare, nothing new", () => film.Next(c, (0, 0), false));
        Time("the whole picture packed", () => film.Next(c, (0, 0), true));
        return 0;
    }

    public static void Run(Action<string, bool, object?> check)
    {
        void Check(string name, bool ok, object? got = null) => check("live: " + name, ok, got);

        // Which squares
        static string Text(bool[] on, int cols) => string.Join(" ", ScreenFilm.Parts(on, cols, on.Length / cols).Select(p => $"{p.X},{p.Y},{p.W},{p.H}"));
        static bool[] On(string s) => [.. s.Where(c => c is '.' or '#').Select(c => c == '#')];
        Check("one square", Text(On(".... .#.. ...."), 4) == "1,1,1,1", Text(On(".... .#.. ...."), 4));
        Check("a block is one piece", Text(On(".##. .##. .##."), 4) == "1,0,2,3");
        Check("a small gap does not matter", Text(On("#.#. .... ...."), 4) == "0,0,3,1", Text(On("#.#. .... ...."), 4));
        Check("two places are two pieces", Text(On("#... .... ...#"), 4) == "0,0,1,1 3,2,1,1");
        Check("everything is one piece", Text(On("#### #### ####"), 4) == "0,0,4,3");
        var noise = new bool[60 * 40]; var rnd = new Random(4); for (var i = 0; i < noise.Length; i++) noise[i] = rnd.Next(5) == 0;
        var parts = ScreenFilm.Parts(noise, 60, 40);
        Check("never too many pieces, and nothing is forgotten", parts.Count <= 24 && Enumerable.Range(0, noise.Length).All(i => !noise[i] || parts.Any(p => i % 60 >= p.X && i % 60 < p.X + p.W && i / 60 >= p.Y && i / 60 < p.Y + p.H)), parts.Count);

        // The film
        var film = new ScreenFilm();
        var phone = new Viewer();
        using var c = new PixelCanvas(1000, 610); // no multiple of 32
        Page(c, 1);
        var first = film.Next(c, (10, 20), false)!;
        phone.Show(first);
        Check("it begins with the whole picture", phone is { Whole: true, W: 1000, H: 610, N: 1, X: 10, Y: 20 } && film.Number == 1);
        Check("which looks like the screen", phone.Off(c) < 12, phone.Off(c));
        Check("nothing moves, nothing is sent", film.Next(c, (10, 20), false) is null && film.Number == 1);
        var moved = film.Next(c, (11, 20), false)!;
        phone.Show(moved);
        Check("the pointer alone costs next to nothing", phone is { Parts: 0, X: 11, N: 2 } && moved.Length < 20, moved.Length);
        phone.Show(film.Next(c, (-1, -1), false)!);
        Check("the pointer on the other screen", phone.X == 65535);
        Check("without a new picture only the pointer counts", film.Next(null, (-1, -1), false) is null && film.Next(null, (5, 6), false) is { Length: 16 } p5 && p5[5] * 256 + p5[6] == 1000 && film.Next(null, (-1, -1), false) is not null);
        Fill(c, 400, 300, 12, 14, 0x2040F0);
        var small = film.Next(c, (-1, -1), false)!;
        phone.Show(small);
        Check("a letter costs little", small.Length < 3000 && phone is { Whole: false, Area: <= 64 * 64 } && first.Length > 20 * small.Length, $"{small.Length} of {first.Length} bytes");
        Check("and is there", phone.Off(c) < 12, phone.Off(c));
        Fill(c, 996, 606, 4, 4, 0x0000FF);
        phone.Show(film.Next(c, (-1, -1), false)!);
        Check("the last corner", phone.Area > 0 && phone.Bits[^4] > 150, phone.Bits[^4]);

        // A page that scrolls is rough first, and then gets sharp
        Page(c, 2);
        var fast = film.Next(c, (-1, -1), false)!;
        phone.Show(fast);
        var rough = phone.Off(c);
        var later = 0;
        for (var i = 0; i < 20; i++) if (film.Next(c, (-1, -1), false) is { } more) { phone.Show(more); later++; }
        Check("much at once goes rough", fast.Length < first.Length * 0.8, $"{fast.Length}, whole {first.Length}");
        Check("and gets sharp when it stands still", phone.Off(c) < rough * 0.75, $"{rough:0.0} to {phone.Off(c):0.0}");
        Check("in a few steps, and then it is finished", later is >= 2 and <= 6 && !film.Unfinished, later);
        Check("once", Enumerable.Range(0, 8).All(_ => film.Next(c, (-1, -1), false) is null));
        phone.Show(film.Next(c, (-1, -1), true)!);
        Check("the whole picture whenever it is wanted", phone.Whole);
        using (var other = new PixelCanvas(640, 480)) { Page(other, 3); phone.Show(film.Next(other, (0, 0), false)!); Check("another screen begins anew", phone is { Whole: true, W: 640, H: 480 } && phone.Off(other) < 12); }
        using (var big = new PixelCanvas(1920, 1200))
        {
            var any = new Random(5); for (var i = 0; i < big.W * big.H; i++) ((uint*)big.Bits)[i] = (uint)any.Next();
            var p = film.Next(big, (0, 0), false)!;
            Check("even the worst picture gets through the relay", p.Length < 1_000_000, p.Length);
            // A photo that fills the screen: getting it sharp has an end
            int more = 0, largest = 0;
            for (var i = 0; i < 40; i++) if (film.Next(big, (0, 0), false) is { } next) { more++; largest = Math.Max(largest, next.Length); }
            Check("a picture full of detail gets sharp once, not again and again", film.Next(big, (0, 0), false) is null && !film.Unfinished && more is >= 3 and <= 12 && largest < 900_000, $"{more}, {largest}");
        }

        // The pace
        long now = 0; var step = 0;
        (PixelCanvas?, int, int) Grab(int edge, bool must) { var g = new PixelCanvas(640, 400); Page(g, 9); Fill(g, 10 + Interlocked.Increment(ref step) % 500, 200, 20, 20, 0x00FF00); return (g, 1, 1); }
        var sent = new List<byte[]>();
        var viewer = new Viewer();
        var worst = 0; var answers = true;
        LiveView? view = null;
        void Got(byte[] p) { lock (sent) { sent.Add(p); } if (answers) Task.Delay(120).ContinueWith(_ => view!.Seen(BinaryPrimitives.ReadUInt32BigEndian(p.AsSpan(1)), false)); Interlocked.Increment(ref now); }
        using (view = new LiveView(Grab, Got, _ => { }, 1280, 400))
        {
            Thread.Sleep(2500);
            int n; lock (sent) n = sent.Count;
            Check("several pictures a second", n is >= 8 and <= 19, $"{n} in 2.5 s");
            answers = false; Thread.Sleep(400); lock (sent) worst = sent.Count;
            Thread.Sleep(2000); lock (sent) n = sent.Count;
            Check("it waits for a phone that does not keep up", n - worst <= 1, n - worst);
            lock (sent) view.Seen(BinaryPrimitives.ReadUInt32BigEndian(sent[^1].AsSpan(1)), true);
            answers = true; Thread.Sleep(500);
            lock (sent) { Check("a phone that missed one gets everything", sent[n][13] == 1, sent[n][13]); foreach (var p in sent.Skip(n)) viewer.Show(p); }
            Check("and shows it", viewer.W == 640);
        }
        Thread.Sleep(300);
        lock (sent) step = sent.Count; Thread.Sleep(400);
        lock (sent) Check("then it is over", sent.Count == step && !view.Alive);

        // A screen that stands still is looked at less often, until something is asked for
        var looks = 0;
        LiveView? resting = null;
        using (var v = resting = new LiveView((_, must) => { Interlocked.Increment(ref looks); if (!must && looks > 1) return (null, 1, 1); var g = new PixelCanvas(640, 400); Page(g, 9); return (g, 1, 1); }, p => Task.Delay(50).ContinueWith(_ => resting!.Seen(BinaryPrimitives.ReadUInt32BigEndian(p.AsSpan(1)), false)), _ => { }, 1280, 400_000))
        {
            Thread.Sleep(4600);
            var a0 = looks; Thread.Sleep(1500); var calm = looks - a0;
            v.Awake(); a0 = looks; Thread.Sleep(1500);
            Check("it rests while nothing moves", calm is >= 3 and <= 6 && looks - a0 >= 8, $"{calm}, then {looks - a0}");
        }

        // The phone loses its connection while the screen stands still. Runs beside the next one, because it has to wait.
        var still = new List<(byte[] P, long At)>();
        var quiet = 0;
        using var lost = new LiveView((_, must) => { if (!must && Interlocked.Exchange(ref quiet, 1) == 1) return (null, 1, 1); var g = new PixelCanvas(640, 400); Page(g, 5); return (g, 1, 1); },
            p => { lock (still) still.Add((p, Environment.TickCount64)); }, _ => { }, 1280, 200_000);
        // The first one is on its way and never arrives; then the phone asks anew
        var page = 0;
        var away = new List<byte[]>();
        using (var v = new LiveView((_, _) => { var g = new PixelCanvas(640, 400); Page(g, Interlocked.Increment(ref page)); return (g, 1, 1); }, p => { lock (away) away.Add(p); }, _ => { }, 1280, 400_000))
        {
            Thread.Sleep(1500);
            int two; lock (away) two = away.Count;
            v.Again(); Thread.Sleep(600);
            lock (away) Check("a phone that is back gets a whole picture at once", two == 1 && away.Count > 1 && away[1][13] == 1, $"{two}, {away.Count}");
        }

        // What it may cost: big changes all the time
        long all = 0; var seed = 0;
        LiveView? costly = null;
        using (costly = new LiveView((_, _) => { var g = new PixelCanvas(1280, 800); Page(g, Interlocked.Increment(ref seed)); return (g, 1, 1); }, p => { Interlocked.Add(ref all, p.Length); SpinWait.SpinUntil(() => costly is not null, 2000); costly!.Seen(BinaryPrimitives.ReadUInt32BigEndian(p.AsSpan(1)), false); }, _ => { }, 1280, 60_000))
        {
            Thread.Sleep(4000); var before = Interlocked.Read(ref all); Thread.Sleep(4000);
            var per = (Interlocked.Read(ref all) - before) / 4000.0;
            Check("no more than it may cost", per < 130, $"{per:0} KB/s for 60");
        }

        lock (still)
        {
            Check("a lost picture of a still screen comes again", still.Count >= 2 && still[1].P[13] == 1 && still[1].At - still[0].At is > 2000 and < 5000, string.Join(", ", still.Select(x => x.At - still[0].At)));
            if (still.Count > 1) lost.Seen(BinaryPrimitives.ReadUInt32BigEndian(still[^1].P.AsSpan(1)), false);
        }

        // No picture for a while
        string? said = null; var dark = true; var was = 0;
        using (var v = new LiveView((e, m) => dark ? throw new CaptureException("The PC is locked.") : Grab(e, m), p => { lock (sent) sent.Add(p); }, s => said = s, 1280, 100_000))
        {
            Thread.Sleep(1500);
            Check("the phone hears why there is no picture", said == "The PC is locked.", said);
            lock (sent) was = sent.Count;
            dark = false; Thread.Sleep(900);
            lock (sent) Check("and the picture comes back whole", sent.Count > was && sent[was][13] == 1);
        }
    }
}
