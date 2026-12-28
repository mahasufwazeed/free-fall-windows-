using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Raptra.Core;

namespace Raptra.Native;

/// The microphone: 24 kHz mono, 40 ms at a time, open only while asked for.
public sealed unsafe class Microphone : IDisposable
{
    const int ChunkBytes = Media.SampleRate / 25 * 2;
    static Microphone? _one;
    volatile bool _run;
    Thread? _thread;
    readonly List<byte> _rest = [];
    public event Action<byte[], double>? Chunk;
    public bool IsOpen => _run;

    public static List<string> Devices() => [.. Lib.Mics()?.EnumerateArray().Select(m => m.GetString() ?? "") ?? []];

    /// `RAPTRA_MICROPHONE=silent`, or a file: what a test says in place of the real microphone.
    static readonly string Stand = Environment.GetEnvironmentVariable("RAPTRA_MICROPHONE") ?? "";
    static readonly string? Clip = Stand is "" or "silent" ? null : Stand;

    public void Open(string device)
    {
        if (_run) return;
        if (Stand.Length > 0)
        {
            _run = true;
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
            }) { IsBackground = true, Name = "raptra-mic" };
            _thread.Start();
            return;
        }
        // The first time macOS asks the user. Until then nothing can be heard.
        if (Lib.Allowed(Lib.Right.Microphone, 1) == 0) throw new InvalidOperationException("macOS does not let Raptra hear you. Allow it in System Settings > Privacy & Security > Microphone.");
        lock (_rest) _rest.Clear();
        _one = this;
        _run = true;
        if (Lib.Mic(device, &Heard) != 1) { Close(); throw new InvalidOperationException("No microphone was found, or macOS did not open it. Pick another in Settings > Voice."); }
    }

    [UnmanagedCallersOnly]
    static void Heard(short* pcm, int n)
    {
        if (_one is not { _run: true } me) return;
        List<byte[]> full = [];
        lock (me._rest)
        {
            me._rest.AddRange(new ReadOnlySpan<byte>(pcm, n * 2));
            for (; me._rest.Count >= ChunkBytes; me._rest.RemoveRange(0, ChunkBytes)) full.Add([.. me._rest[..ChunkBytes]]);
        }
        try { foreach (var b in full) me.Chunk?.Invoke(b, Loudness(b)); } catch (Exception e) { Log.Write($"microphone: {e.Message}"); }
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
        if (!_run) return;
        _run = false;
        if (Stand.Length > 0) return;
        Lib.MicStop();
        if (_one == this) _one = null;
    }
    public void Dispose() => Close();
}

/// Plays the Live model's voice as it streams in.
public sealed unsafe class VoicePlayer : IDisposable
{
    readonly Lock _gate = new();
    DateTime _until = DateTime.MinValue;
    public bool Speaking => DateTime.UtcNow < _until;
    internal static readonly bool Mute = Environment.GetEnvironmentVariable("RAPTRA_SILENT") == "1";

    public void Play(ReadOnlySpan<byte> pcm)
    {
        if (pcm.Length < 2) return;
        lock (_gate)
        {
            if (!Mute) fixed (byte* p = pcm) if (Lib.Play(p, pcm.Length & ~1) != 1) return;
            _until = (Speaking ? _until : DateTime.UtcNow).AddSeconds(pcm.Length / 2.0 / Media.SampleRate);
        }
    }
    public void Flush() { lock (_gate) { if (!Mute) Lib.PlayStop(); _until = DateTime.MinValue; } }
    public void Dispose() => Flush();
}

/// The voices and the dictation built into macOS. Words are written down on this Mac where macOS can do that for the language.
public sealed partial class SpeechHelper : IDisposable
{
    public event Action? Finished;
    public event Action<string>? NoVoice;
    public event Action<string>? Called;
    public event Action<string, double, byte[]>? Asked;
    public event Action? Woke, Waiting;
#pragma warning disable CS0067 // words are not shown while they are spoken, only at the end
    public event Action<string>? Words, Paused;
#pragma warning restore CS0067
    public static bool Available => true;

    // Speaking

    static SpeechHelper? _speaks;
    long _quiet;
    public string LastSaid { get; private set; } = "";
    public bool Speaking => Environment.TickCount64 < Volatile.Read(ref _quiet);

    public void Say(string text, string voice, double rate, string tongue = "en-GB")
    {
        if (text.Trim().Length == 0) return;
        (LastSaid, _speaks) = (text, this);
        _quiet = Environment.TickCount64 + 120_000;
        if (VoicePlayer.Mute) { _quiet = Environment.TickCount64 + 300; ThreadPool.QueueUserWorkItem(_ => { Thread.Sleep(200); Finished?.Invoke(); }); return; }
        bool on;
        unsafe { on = Lib.Say(text.Length > 1500 ? text[..1500] : text, voice, rate, tongue, &Said) == 1; }
        if (on) return;
        _quiet = 0;
        NoVoice?.Invoke(tongue);
        Finished?.Invoke();
    }
    [UnmanagedCallersOnly]
    static void Said() { if (_speaks is not { } me) return; me._quiet = Environment.TickCount64 + 300; ThreadPool.QueueUserWorkItem(_ => me.Finished?.Invoke()); }
    public void Stop() { _quiet = Math.Min(_quiet, Environment.TickCount64 + 300); if (!VoicePlayer.Mute) Lib.SayStop(); }

    public async Task<(string[] Voices, string[] Languages)> Info()
    {
        var e = await Task.Run(Lib.Voices);
        return e is { } v ? ([.. v.Items("voices").Select(x => x.GetString()!)], [.. v.Items("languages").Select(x => x.GetString()!)]) : ([], []);
    }

    // Writing down

    static int _number;
    static readonly System.Collections.Concurrent.ConcurrentDictionary<int, TaskCompletionSource<(string, double)>> Asks = new();

    public async Task<(string Text, double Sure)> Listen(byte[] pcm, string language)
    {
        if (await Task.Run(() => Lib.Allowed(Lib.Right.Speech, 1)) == 0) throw new InvalidOperationException("macOS does not let Raptra write down what you say. Allow it in System Settings > Privacy & Security > Speech Recognition, or choose Google or OpenAI in Settings > Voice.");
        var (n, o) = (Interlocked.Increment(ref _number), new TaskCompletionSource<(string, double)>(TaskCreationOptions.RunContinuationsAsynchronously));
        Asks[n] = o;
        Begin(pcm, language.Length == 0 ? "en-US" : language, n);
        try { return await o.Task.WaitAsync(TimeSpan.FromSeconds(30)); } finally { Asks.TryRemove(n, out _); }

        static unsafe void Begin(byte[] pcm, string tongue, int n) { fixed (byte* p = pcm) Lib.Listen(p, pcm.Length & ~1, tongue, n, &Wrote); }
    }
    [UnmanagedCallersOnly]
    static void Wrote(int number, nint text, double sure, nint wrong)
    {
        if (!Asks.TryGetValue(number, out var o)) return;
        if (wrong != 0) o.TrySetException(new InvalidOperationException(Marshal.PtrToStringUTF8(wrong) is "no_language" ? "macOS has no dictation for that language. Choose Google or OpenAI in Settings > Voice." : Marshal.PtrToStringUTF8(wrong) ?? "macOS could not write that down"));
        else o.TrySetResult(((Marshal.PtrToStringUTF8(text) ?? "").Trim(), sure));
    }

    // Commands. There is no recogniser that knows only them, so what was written down has to be one.

    public Func<IEnumerable<string>> Own = () => [];
    public Task Relearn() => Task.CompletedTask;
    public Task Ready() => Task.CompletedTask;
    public bool CanCommand => true;
    readonly List<byte[]> _said = [];
    public void Begin(bool answer) { lock (_said) _said.Clear(); }
    public void OnScreen(IEnumerable<string> names) => _names = [.. names];
    List<string> _names = [];
    public void Pcm(byte[] pcm) { lock (_said) _said.Add(pcm); }
    public void Drop() { lock (_said) _said.Clear(); }
    public void Load() { }
    public async Task<string> End()
    {
        byte[] all;
        lock (_said) { all = [.. _said.SelectMany(b => b)]; _said.Clear(); }
        if (all.Length < Media.SampleRate / 2) return "";
        try { return Command((await Listen(all, "en-US").WaitAsync(TimeSpan.FromSeconds(4))).Text); }
        catch (Exception e) when (e is TimeoutException or InvalidOperationException) { return ""; }
    }
    string Command(string text)
    {
        var s = text.Trim().TrimEnd('.', '!', '?').ToLowerInvariant();
        if (s.Length == 0) return "";
        return Quick.Answers(s) || Own().Any(o => o.Equals(s, StringComparison.OrdinalIgnoreCase)) || Quick.Parse(s, new(true, true, false, Opener.Known, SystemControl.RunningApp)) is { Count: > 0 } ? s : "";
    }

    // Without a key: "Hey Raptra". What is said between two silences is written down on this Mac, and only what begins with
    // the name, or follows it, goes any further.

    bool _hands, _answers;
    long _follow, _loud;
    readonly List<byte[]> _part = [];
    int _writing;
    [GeneratedRegex(@"^\W*(?:(?:hey|hi|hello|ok|okay|a)[\s,]+)?(?:raptra|raptor|rap tra|raptrah|raptora|raptura|rapture|captra)\b[\s,.!?:]*", RegexOptions.IgnoreCase)] private static partial Regex Name();

    public void HandsFree(bool on) { _hands = on; if (!on) { _follow = 0; if (!_answers) lock (_part) _part.Clear(); } }
    public void Answers(bool on) { _answers = on; if (!on && !_hands) lock (_part) _part.Clear(); }
    public void Answer(byte[] pcm) => Collect(pcm);
    public void Hands(byte[] pcm, bool own = false) { if (!own) Collect(pcm); }
    public void Follow(int seconds) { if (_hands) _follow = Environment.TickCount64 + seconds * 1000; }
    public void Enough() => _follow = 0;

    void Collect(byte[] pcm)
    {
        if (!_hands && !_answers) return;
        byte[]? whole = null;
        lock (_part)
        {
            var now = Environment.TickCount64;
            if (Microphone.Loudness(pcm) > 0.05) _loud = now;
            _part.Add(pcm);
            var quiet = now - _loud;
            if (_loud == 0 || quiet > 4000) { while (_part.Count > 12) _part.RemoveAt(0); return; } // half a second before the first word
            if (quiet < 700 && _part.Count < 15 * 25) return;
            whole = [.. _part.SelectMany(b => b)];
            _part.Clear();
            _loud = 0;
        }
        if (whole.Length < Media.SampleRate * 2 * 7 / 10 || Interlocked.CompareExchange(ref _writing, 1, 0) != 0) return;
        _ = Task.Run(async () => { try { await Understand(whole); } catch (Exception e) { Log.Write($"hands free: {e.Message}"); } finally { _writing = 0; } });
    }

    async Task Understand(byte[] pcm)
    {
        var (text, sure) = await Listen(pcm, "en-US");
        if (text.Length == 0) return;
        if (_answers && Quick.Answers(text)) { Called?.Invoke(text.TrimEnd('.', '!', '?').ToLowerInvariant()); return; }
        if (!_hands) return;
        var named = Name().Match(text);
        if (!named.Success && Environment.TickCount64 > _follow) return; // not for Raptra, and forgotten
        var rest = named.Success ? text[named.Length..].Trim() : text;
        if (named.Success) Woke?.Invoke();
        if (rest.Length == 0) { _follow = Environment.TickCount64 + 8000; Waiting?.Invoke(); return; }
        if (Command(rest) is { Length: > 0 } c) Called?.Invoke(c); else Asked?.Invoke(rest, sure, pcm);
    }

    public void Dispose() => Stop();
}
