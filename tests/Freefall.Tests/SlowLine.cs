// The live view over a line like a phone really has: slow, uneven, and now and then something gets lost.
using System.Buffers.Binary;
using System.IO;
using Freefall.Native;

namespace Freefall.Tests;

static class SlowLine
{
    /// What lies between the PC and the phone: one packet after the other, so many bytes a second, and the way there and back.
    sealed class Line : IDisposable
    {
        readonly System.Collections.Concurrent.BlockingCollection<(byte[] P, long At)> _way = [];
        readonly long _began = Environment.TickCount64;
        public required Func<double, double> Speed; // second -> bytes per second
        public Func<int, double, bool> Lost = (_, _) => false; // number of the packet, second
        public int Trip = 90;
        public readonly List<(double At, int Size, bool Whole, bool Shown)> Log = [];
        public LiveView? To;
        long _bytes;
        int _count;
        uint _last;
        bool _has;
        public Line() => new Thread(Run) { IsBackground = true }.Start();
        public double Now => (Environment.TickCount64 - _began) / 1000.0;
        public long Bytes => Volatile.Read(ref _bytes);
        public void Send(byte[] p) { Interlocked.Add(ref _bytes, p.Length); try { _way.Add((p, Environment.TickCount64)); } catch (InvalidOperationException) { } }
        void Run()
        {
            foreach (var (p, at) in _way.GetConsumingEnumerable())
            {
                // Like the relays: what waited for 15 seconds is thrown away
                if (Environment.TickCount64 - at > 15_000) continue;
                var was = System.Diagnostics.Stopwatch.GetTimestamp();
                for (var left = (double)p.Length; left > 0;) { Thread.Sleep(5); var now = System.Diagnostics.Stopwatch.GetTimestamp(); left -= Speed(Now) * System.Diagnostics.Stopwatch.GetElapsedTime(was, now).TotalSeconds; was = now; }
                if (Lost(++_count, Now)) { lock (Log) Log.Add((Now, p.Length, p[13] == 1, false)); continue; }
                Thread.Sleep(Trip);
                var n = BinaryPrimitives.ReadUInt32BigEndian(p.AsSpan(1));
                var whole = p[13] == 1;
                var shown = whole || _has && n == _last + 1;
                (_has, _last) = (shown, n);
                lock (Log) Log.Add((Now, p.Length, whole, shown));
                var to = To;
                _ = Task.Delay(Trip).ContinueWith(_ => to?.Seen(n, !shown));
            }
        }
        /// The phone shows something from this second on.
        public double First { get { lock (Log) return Log.Where(x => x.Shown).Select(x => x.At).DefaultIfEmpty(99).First(); } }
        public int Wholes { get { lock (Log) return Log.Count(x => x.Whole); } }
        public void Dispose() => _way.CompleteAdding();
        public override string ToString() { lock (Log) return $"first after {First:0.0} s, {Log.Count} packets, {Wholes} whole, {Bytes / 1024} KB, largest {Log.Select(x => x.Size).DefaultIfEmpty().Max() / 1024} KB, last {Log.Select(x => x.At).DefaultIfEmpty().Last():0.0} s, measured {(To?.Speed ?? 0) / 1000} KB/s"; }
    }

    /// A page of code in a large window: what the phone in the recording looked at. It stands still.
    static (PixelCanvas?, int, int) Still(int edge, bool must, ref int looks)
    {
        if (++looks > 1 && !must) return (null, 5, 5);
        var c = new PixelCanvas(1600, 900);
        Live.Page(c, 7);
        return (c, 5, 5);
    }
    static Line Look(Func<double, double> speed, double seconds, Func<int, double, bool>? lost = null, int rate = 200_000, bool soft = true, int before = 0)
    {
        var line = new Line { Speed = speed, Lost = lost ?? ((_, _) => false) };
        var looks = 0;
        using (var v = new LiveView((e, m) => Still(e, m, ref looks), line.Send, _ => { }, 1600, rate, soft, before)) { line.To = v; Thread.Sleep((int)(seconds * 1000)); }
        line.Dispose();
        return line;
    }

    public static void Run(Action<string, bool, object?> check)
    {
        void Check(string name, bool ok, object? got = null) => check("slow line: " + name, ok, got);
        Line crawl = null!, fast = null!, lost = null!, broken = null!, wrong = null!;
        var late = new List<byte[]>(); var elsewhere = 0;
        var small = new Live.Viewer { Soft = true }; var sharp = new Live.Viewer(); double off = 99, roughly = 0; var stretched = 0;
        Parallel.Invoke(new ParallelOptions { MaxDegreeOfParallelism = 7 },
            () => crawl = Look(_ => 15_000, 12),
            () => fast = Look(_ => 2_000_000, 5),
            () => lost = Look(_ => 58_000, 9, (n, _) => n == 1),
            () => broken = Look(t => t is > 0.5 and < 4 ? 50 : 58_000, 12),
            () => wrong = Look(_ => 15_000, 12, before: 900_000),
            () =>
            {
                // The answers to an earlier look come late, and the first picture of this one is lost
                var looks = 0;
                using var v = new LiveView((e, m) => Still(e, m, ref looks), p => { lock (late) late.Add(p); }, _ => { }, 1600, 200_000, true) { Lost = () => elsewhere++ };
                for (var i = 0; i < 12; i++) { Thread.Sleep(500); foreach (var n in (uint[])[1, 40, 900_000, uint.MaxValue]) v.Seen(n, false); }
            },
            () =>
            {
                // What the phone puts together, on a line that takes its time
                using var c = new PixelCanvas(1600, 900); Live.Page(c, 7);
                var film = new ScreenFilm(77) { Soft = true };
                small.Show(film.Next(c, (1, 1), true, 14_000)!); (roughly, stretched) = (small.Off(c), small.Stretched);
                for (var i = 0; i < 400 && film.Unfinished; i++) if (film.Next(c, (1, 1), false, 14_000) is { } p) small.Show(p);
                off = small.Off(c);
                var plain = new ScreenFilm(); // for the app that cannot stretch
                sharp.Show(plain.Next(c, (1, 1), true, 14_000)!); for (var i = 0; i < 400 && plain.Unfinished; i++) if (plain.Next(c, (1, 1), false, 14_000) is { } p) sharp.Show(p);
            });
        Check("15 KB/s: something to see within 4 seconds", crawl.First < 4, crawl);
        Check("and it is not sent twice, which would make it slower still", crawl.Wholes == 1 && crawl.Log.All(x => x.Shown), crawl);
        Check("no piece blocks the line for long", crawl.Log.Skip(1).All(x => x.Size < 40_000), crawl);
        Check("it measures the line", crawl.To!.Speed is > 9_000 and < 19_000, crawl);
        Check("a line that used to be fast", wrong.First < 4 && wrong.Wholes == 1, wrong);
        Check("a fast line shows it at once", fast.First < 2.5 && fast.To!.Speed > 150_000, fast);
        Check("the first picture gets lost: the next one comes soon", lost.First < 6, lost);
        Check("a break of some seconds: it goes on by itself", broken.First < 6.5 && broken.Log[^1].At > 6, broken);
        Check("late answers to an earlier look change nothing", late.Count >= 2 && late[1][13] == 1 && elsewhere >= 1, $"{late.Count}, {elsewhere}");
        Check("first small and stretched, in the end as sharp as ever", stretched > 0 && off < 12 && off < roughly * 0.7, $"{roughly:0.0}, then {off:0.0}, {stretched} stretched");
        Check("numbered on from where the last film ended", small.N > 78, small.N);
    }

    /// `slowline`: how long the phone waits, line by line. They run at the same time and do not touch each other.
    public static int Measure()
    {
        var all = new (string Name, Func<Line> Run)[]
        {
            ("58 KB/s, as at the first start", () => Look(_ => 58_000, 14)),
            ("15 KB/s, as at the second start", () => Look(_ => 15_000, 25)),
            ("15 KB/s, thought to be fast", () => Look(_ => 15_000, 25, before: 900_000)),
            ("15 KB/s, app 1.1.0", () => Look(_ => 15_000, 25, soft: false)),
            ("6 KB/s", () => Look(_ => 6_000, 25)),
            ("fast", () => Look(_ => 2_000_000, 8)),
            ("58 KB/s, the first one gets lost", () => Look(_ => 58_000, 14, (n, _) => n == 1)),
            ("58 KB/s, 4 s of nothing at 1 s", () => Look(t => t is > 1 and < 5 ? 50 : 58_000, 16)),
        };
        var got = new string[all.Length];
        Parallel.For(0, all.Length, new() { MaxDegreeOfParallelism = all.Length }, i => got[i] = all[i].Run().ToString());
        for (var i = 0; i < all.Length; i++) Console.WriteLine($"{all[i].Name,-36} {got[i]}");
        return 0;
    }
}
