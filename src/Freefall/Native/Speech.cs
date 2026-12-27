using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using Freefall.Core;

namespace Freefall.Native;

/// Talks to the small helper that uses the speech engines built into Windows.
public sealed class SpeechHelper : IDisposable
{
    Process? _p;
    readonly Lock _gate = new();
    TaskCompletionSource<JsonElement>? _heard, _info, _command;
    public event Action? Finished;
    /// Windows has no voice for this language.
    public event Action<string>? NoVoice;
    /// Hands free: a command after "Freefall", or the sound of a request in the user's own words.
    public event Action<string>? Called;
    /// The words, how sure they are (0 to 1), and the sound. No sound: nobody said anything. No words: only the sound is known.
    public event Action<string, double, byte[]>? Asked;
    /// It heard its name and listens to what follows. Waiting: the name was said alone, and now there is silence.
    public event Action? Woke, Waiting;
    /// What was understood so far, while the user talks, and the same at the first pause.
    public event Action<string>? Words, Paused;
    static string Exe => Path.Combine(AppContext.BaseDirectory, "FreefallSpeech.exe");
    public static bool Available => File.Exists(Exe);

    Process Start()
    {
        if (_p is { HasExited: false }) return _p;
        var p = Process.Start(new ProcessStartInfo(Exe)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true,
            StandardInputEncoding = new ASCIIEncoding(), StandardOutputEncoding = Encoding.ASCII,
        }) ?? throw new InvalidOperationException("The speech helper did not start");
        ChildJob.Add(p);
        p.OutputDataReceived += (_, e) => { if (e.Data is not null) Got(e.Data); };
        p.BeginOutputReadLine();
        p.EnableRaisingEvents = true;
        p.Exited += (_, _) => { _heard?.TrySetException(new IOException("The speech helper stopped")); _info?.TrySetException(new IOException("The speech helper stopped")); _command?.TrySetResult(default); };
        _worded = _hands = false;
        return _p = p;
    }

    void Got(string line)
    {
        try
        {
            using var d = JsonDocument.Parse(line);
            var e = d.RootElement.Clone();
            switch (e.Str("kind"))
            {
                case "heard": _heard?.TrySetResult(e); break;
                case "novoice": NoVoice?.Invoke(e.Str("tongue")); break;
                case "info": _info?.TrySetResult(e); break;
                case "said": _quiet = Environment.TickCount64 + 300; Finished?.Invoke(); break;
                case "command": _command?.TrySetResult(e); break;
                case "called": Called?.Invoke(e.Str("text")); break;
                case "asked": Asked?.Invoke(e.Str("text").Trim(), e.Num("confidence") ?? 0, Convert.FromBase64String(e.Str("pcm"))); break;
                case "wake": Woke?.Invoke(); break;
                case "waiting": Waiting?.Invoke(); break;
                case "words": Words?.Invoke(e.Str("text")); break;
                case "pause": Paused?.Invoke(e.Str("text")); break;
                case "names": Log.Write(e.TryGetProperty("own", out var own) && own.ValueKind == JsonValueKind.True ? "hands free: “Hey Freefall” is heard by its own model" : "hands free: only the recogniser of Windows is there"); break;
                case "ready": _learnt?.TrySetResult(); break;
                default: Log.Write($"speech: {e.Str("error")}"); break;
            }
        }
        catch (JsonException) { }
    }

    void Send(string line) { lock (_gate) { var p = Start(); p.StandardInput.WriteLine(line); p.StandardInput.Flush(); } }

    // Commands, recognised while the user is still talking

    bool _worded, _hands;
    TaskCompletionSource? _learnt;
    readonly SemaphoreSlim _wording = new(1, 1);
    /// Commands with names the user gave, such as "run good morning".
    public Func<IEnumerable<string>> Own = () => [];
    public async Task Relearn() { if (!_worded) return; _worded = false; try { await Task.Run(Ready); } catch (Exception e) when (e is InvalidOperationException or IOException or System.ComponentModel.Win32Exception) { Log.Write($"voice commands: {e.Message}"); } }
    /// Tells the recogniser what this PC's commands are: the fixed ones and the names of its apps. Once per start.
    public async Task Ready()
    {
        await _wording.WaitAsync();
        try
        {
            if (_worded && _p is { HasExited: false }) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var apps = await Task.Run(() => Opener.Apps().Select(a => string.Concat(a.Name.ToLowerInvariant().Where(c => char.IsLetterOrDigit(c) || c is ' ' or '.' or '+')).Trim())
                .Where(n => n.Length is > 1 and < 40 && n.Split(' ').Length <= 5 && !n.StartsWith("uninstall")).Distinct().Take(250));
            var words = Quick.Phrases.Concat(Own()).Select(p => "phrase\t" + p).Concat(Quick.Ends.Select(e => "ends\t" + e)).Concat(Quick.Openers.Select(o => "opener\t" + o)).Concat(Quick.Levels.Select(l => "level\t" + l)).Concat(Quick.Pages.Keys.Select(p => "page\t" + p))
                .Concat(apps.Concat(Opener.Short).Concat(Quick.Sites.Keys).Distinct().Select(n => "name\t" + n));
            _learnt = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Send($"words {B64(string.Join('\n', words))}");
            try { await _learnt.Task.WaitAsync(TimeSpan.FromSeconds(30)); } catch (TimeoutException) { Log.Write("voice commands: the recogniser did not get ready"); return; }
            _worded = true;
            Log.Write($"voice commands: ready after {clock.Elapsed.TotalSeconds:0.0} s");
        }
        finally { _wording.Release(); }
    }
    public bool CanCommand => _worded && _p is { HasExited: false };
    public void Begin(bool answer) => Quietly(answer ? "begin answer" : "begin");
    /// The names of what can be pressed right now, so that "click Save" is heard as that.
    public void OnScreen(IEnumerable<string> names) => Quietly($"screen {B64(string.Join('\n', names))}");
    public void Pcm(byte[] pcm) => Quietly($"pcm {Convert.ToBase64String(pcm)}");
    public void Drop() => Quietly("drop");
    /// The command that was said, or "" when it was something else.
    public async Task<string> End()
    {
        var c = _command = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Quietly("end");
        try { var e = await c.Task.WaitAsync(TimeSpan.FromSeconds(2)); return e.ValueKind == JsonValueKind.Object ? e.Str("text") : ""; }
        catch (TimeoutException) { return ""; }
    }
    public void HandsFree(bool on) { if (_hands == on && _p is { HasExited: false }) return; if (!on && _p is not { HasExited: false }) return; Quietly($"hands {(on ? "on" : "off")}"); _hands = on; }
    /// While a question waits: "do it now" or "no", without a key held down.
    public void Answers(bool on) { if (on || _p is { HasExited: false }) Quietly($"answer {(on ? "on" : "off")}"); }
    public void Answer(byte[] pcm) => Quietly($"apcm {Convert.ToBase64String(pcm)}");
    /// `own`: Freefall's own voice or tone is in it, so only "Hey Freefall" counts.
    public void Hands(byte[] pcm, bool own = false) => Quietly($"{(own ? "npcm" : "hpcm")} {Convert.ToBase64String(pcm)}");
    /// Listens on without the name, for this long, and no longer.
    public void Follow(int seconds) { if (_hands) Quietly($"follow {seconds}"); }
    public void Enough() { if (_hands && _p is { HasExited: false }) Quietly("enough"); }
    /// The model for whole sentences takes a second to load, so it begins when the user begins to talk.
    public void Load() => Quietly("load");
    void Quietly(string line) { try { Send(line); } catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception) { Log.Write($"speech: {e.Message}"); } }

    /// What was said, recognised on this PC, and how sure that is (0 to 1). Empty when nothing was understood.
    public async Task<(string Text, double Sure)> Listen(byte[] pcm, string language)
    {
        _heard = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Send($"listen {(language.Length == 0 ? "-" : language)} {Convert.ToBase64String(pcm)}");
        var e = await _heard.Task.WaitAsync(TimeSpan.FromSeconds(30));
        return e.StrOrNull("error") switch
        {
            null => (e.Str("text").Trim(), e.Num("confidence") ?? 0),
            "no_language" => throw new InvalidOperationException("Windows has no offline speech for that language. Add it in Windows Settings > Time & language > Speech, or choose Google or OpenAI in Settings > Voice."),
            var why => throw new InvalidOperationException(why),
        };
    }

    public async Task<(string[] Voices, string[] Languages)> Info()
    {
        _info = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Send("info");
        var e = await _info.Task.WaitAsync(TimeSpan.FromSeconds(10));
        return ([.. e.Items("voices").Select(v => v.GetString()!)], [.. e.Items("languages").Select(v => v.GetString()!)]);
    }

    static string B64(string s) => Convert.ToBase64String(Encoding.UTF8.GetBytes(s));
    /// `tongue`: the language of the text, "ta-IN". Without a voice for it nothing is read, and `NoVoice` says so: an English
    /// voice makes noise of Tamil.
    public void Say(string text, string voice, double rate, string tongue = "en-GB")
    {
        if (text.Trim().Length == 0) return;
        _quiet = Environment.TickCount64 + 120_000;
        LastSaid = text;
        Send($"say {(int)Math.Round((rate - 0.5) * 12)} {(voice.Length == 0 ? "-" : B64(voice))} {B64(text.Length > 1500 ? text[..1500] : text)} {tongue}");
    }
    long _quiet;
    public string LastSaid { get; private set; } = "";
    /// Its own voice is in the room: what the microphone hears now is not the user.
    public bool Speaking => Environment.TickCount64 < Volatile.Read(ref _quiet);
    public void Stop() { _quiet = Math.Min(_quiet, Environment.TickCount64 + 300); if (_p is { HasExited: false }) try { Send("stop"); } catch (IOException) { } }
    public void Dispose() { try { if (_p is { HasExited: false }) { _p.StandardInput.Close(); if (!_p.WaitForExit(500)) _p.Kill(); } } catch (Exception e) when (e is InvalidOperationException or IOException) { } }
}
