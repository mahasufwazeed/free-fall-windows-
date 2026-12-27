using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Freefall.Core;
using Freefall.Native;

namespace Freefall.Tests;

/// Sound on its way between the phone and the PC.
static class Sounds
{
    static short[] Tone(int n, double rate, double hertz, double loud = 8000) => [.. Enumerable.Range(0, n).Select(i => (short)Math.Round(loud * Math.Sin(2 * Math.PI * hertz * i / rate)))];
    static string Print(byte[] b) => Convert.ToHexStringLower(SHA256.HashData(b).AsSpan(0, 8));
    static double Decibels(ReadOnlySpan<short> want, ReadOnlySpan<short> got) { double s = 0, e = 0; for (var i = 0; i < want.Length; i++) { s += (double)want[i] * want[i]; e += Math.Pow(want[i] - got[i], 2); } return 10 * Math.Log10(s / Math.Max(e, 1)); }

    public static void Run(Action<string, bool, object?> check)
    {
        void Check(string name, bool ok, object? got = null) => check("sound: " + name, ok, got);

        // The phone has the same test with the same numbers: SoundTest.kt
        var pcm = Enumerable.Range(0, 1280).Select(i => (short)((i * i * 7L + i * 131L) % 24001 - 12000)).ToArray();
        var p = new Adpcm.Packer();
        byte[] a = p.Pack(pcm), b = p.Pack(pcm);
        Check("the phone reads the same", a.Length == 643 && Print([.. a, .. b]) == "297526b9b826d1d1" && Print(MemoryMarshal.AsBytes<short>(Adpcm.Unpack(b)).ToArray()) == "354645cee892d6f8", $"{Print([.. a, .. b])} {Print(MemoryMarshal.AsBytes<short>(Adpcm.Unpack(b)).ToArray())}");
        Check("a piece as the phone writes it", Convert.ToHexStringLower(new SoundPiece(0xFE, SoundKind.Hush, 300, [1, 2]).ToBytes()) == "03fe020000012c0102" && SoundPiece.Read([3, 1, 9, 0, 0, 0, 1]) is null && SoundPiece.Read([3, 1]) is null);
        Check("nothing in, nothing out", Adpcm.Unpack([]).Length == 0 && Adpcm.Unpack([1, 2, 255]).Length == 0 && Adpcm.Unpack([1, 2, 255, 7]).Length == 2 && new Wider().Up([]).Length == 0);

        // From 16 000 to 24 000 a second, in pieces, without a click between them
        foreach (var hertz in (double[])[200, 1000, 3400, 6000])
        {
            var w = new Wider();
            var tone = Tone(16000, 16000, hertz);
            var wide = MemoryMarshal.Cast<byte, short>(tone.Chunk(1279).SelectMany(c => w.Up(c)).ToArray()).ToArray();
            // The filter is 23.5 places of 1/48000 s late.
            var want = Enumerable.Range(0, wide.Length).Select(i => (short)Math.Round(8000 * Math.Sin(2 * Math.PI * hertz * (i / 24000.0 - 23.5 / 48000)))).ToArray();
            var good = Decibels(want.AsSpan(200, 20000), wide.AsSpan(200, 20000));
            Check($"{hertz} Hz stays {hertz} Hz", wide.Length == 24000 && good > 35, $"{wide.Length} samples, {good:0} dB");
        }

        // Two relays, one of them behind
        var o = new InOrder();
        List<uint> got = [];
        long t = 0;
        foreach (var n in (uint[])[1, 2, 1, 4, 3, 2, 3, 4, 5, 5]) got.AddRange(o.Take(new(1, SoundKind.Sound, n, []), t += 40).Select(x => x.N));
        Check("each piece once and in order", got.SequenceEqual((uint[])[1, 2, 3, 4, 5]) && o.Lost == 0, string.Join(",", got));
        Check("a lost one is waited for, but not for ever", o.Take(new(1, 0, 7, []), 1000).Count == 0 && o.Take(new(1, 0, 8, []), 1200).Count == 0 && o.Take(new(1, 0, 9, []), 1360).Select(x => x.N).SequenceEqual((uint[])[7, 8, 9]) && o.Lost == 1 && o.Take(new(1, 0, 6, []), 1400).Count == 0, o.Lost);
        var gone = new InOrder();
        Check("after a long gap it goes on at once", Enumerable.Range(0, 12).Sum(i => gone.Take(new(1, 0, (uint)(5000 + i), []), 10 + i).Count) == 12, null);

        // A relay that takes only a few messages a second: nothing is lost, sound goes first, and of the states only the newest
        {
            var box = new Outbox(8);
            long at = 0, wait = 0;
            List<(long At, byte What)> went = [];
            for (; at < 20_000; at += 5)
            {
                if (at % 200 == 0) box.Add([1], at, true);
                if (at % 130 == 0) box.Add([2, (byte)(at / 130)], at, key: "state");
                if (at == 3000) box.Add([3], at); // an answer
                while (box.Next(at) is { Packet: { } out1 }) { went.Add((at, out1[0])); if (out1[0] == 1) wait = Math.Max(wait, at % 200); }
            }
            var most = went.Max(a => went.Count(b => b.At >= a.At && b.At < a.At + 1000));
            Check("never more in a second than the relay takes", most <= 8, most);
            Check("all of the sound goes, at once", went.Count(x => x.What == 1) == 100 && wait <= 5, $"{went.Count(x => x.What == 1)} of 100, waited {wait} ms");
            Check("the rest goes in between", went.Count(x => x.What == 2) is > 30 and < 60 && went.Any(x => x is { What: 3, At: < 4500 }), went.Count(x => x.What == 2));
            var few = new Outbox(1);
            few.Add([1], 0); few.Add([5, 1], 0, key: "a"); few.Add([5, 2], 0, key: "a"); few.Add([6], 0, key: "b");
            List<byte[]> all = [];
            for (var i = 0L; i < 4000; i += 10) if (few.Next(i).Packet is { } out2) all.Add(out2);
            Check("only the newest state", all.Count == 3 && all[1].SequenceEqual((byte[])[5, 2]), all.Count);
            few.Add([1], 5000);
            Check("what is old is dropped", few.Next(25_000) is (null, -1));
            Check("it knows the relay with the limit", Outbox.Takes("broker.emqx.io") == 8 && Outbox.Takes("broker.hivemq.com") > 25 && Outbox.Takes("127.0.0.1") > 25);
        }

        // The model's voice: ten seconds of it in one go
        long now = 100_000;
        List<(long At, SoundPiece Piece)> sent = [];
        var line = new VoiceLine(7, x => sent.Add((now, SoundPiece.Read(x)!.Value)), () => now);
        var ten = MemoryMarshal.AsBytes<short>(Tone(240_000, 24000, 300)).ToArray();
        line.Play(ten);
        Check("only a little ahead of what is heard", sent.Count is >= 6 and <= 8, sent.Count);
        for (var i = 0; i < 100; i++) { now += 30; line.Go(); }
        Check("in time with the voice", sent.Count is >= 20 and <= 23, sent.Count);
        var before = sent.Count;
        line.Hush();
        for (var i = 0; i < 40; i++) { now += 30; line.Go(); }
        Check("interrupted: nothing more, and the phone is told", sent.Count == before + 1 && sent[^1].Piece.Kind == SoundKind.Hush && !line.Speaking, sent.Count - before);
        line.Hush();
        Check("told once", sent.Count == before + 1);
        sent.Clear();
        line.Play(ten.AsSpan(0, 7002));
        for (var i = 0; i < 10; i++) { now += 30; line.Go(); }
        Check("the end of a sentence goes, too", sent.Sum(x => Adpcm.Unpack(x.Piece.Body).Length) == 3500 && !new VoiceLine(1, _ => { }, () => now).Speaking, sent.Sum(x => Adpcm.Unpack(x.Piece.Body).Length));
        Check("numbered without a gap", sent.Select(x => x.Piece.N).SequenceEqual(Enumerable.Range(0, sent.Count).Select(i => (uint)(before + 2 + i))) && sent.All(x => x.Piece.Round == 7), null);
        sent.Clear();
        line.Play(ten);
        now += 200;
        line.Skip();
        for (var i = 0; i < 10; i++) { now += 100; line.Play(ten.AsSpan(0, 9600)); line.Go(); }
        Check("tapped: the rest of the answer stays away", sent[^1].Piece.Kind == SoundKind.Hush && sent.Count(x => x.Piece.Kind == SoundKind.Hush) == 1 && !line.Speaking, sent.Count);
        now += 900;
        line.Play(ten.AsSpan(0, 9600));
        Check("and the next answer comes", sent[^1].Piece.Kind == SoundKind.Sound, null);
        now += 5000;
        line.Go();
        line.Skip();
        line.Play(ten.AsSpan(0, 9600));
        Check("a tap in the silence takes nothing away", sent[^1].Piece.Kind == SoundKind.Sound && sent[^1].At == now, null);
        sent.Clear();
        line.Dispose();
        line.Play(ten);
        Check("over is over", sent.Count == 0, sent.Count);

        // What a model that only adds to its text heard since its last answer
        Check("only the new sentence", SaidNow.After("open Chrome", "open Chrome and search") == "and search" && SaidNow.After("", "hello") == "hello" && SaidNow.After("open Chrome", "close it") == "close it", null);
        var lot = string.Concat(Enumerable.Range(0, 60).Select(i => $"word{i} "));
        Check("also when the beginning was cut off", SaidNow.After(lot, lot[30..] + "stop now") == "stop now", SaidNow.After(lot, lot[30..] + "stop now"));
    }
}
