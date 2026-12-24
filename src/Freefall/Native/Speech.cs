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
    TaskCompletionSource<JsonElement>? _heard, _info;
    public event Action? Finished;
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
        p.Exited += (_, _) => { _heard?.TrySetException(new IOException("The speech helper stopped")); _info?.TrySetException(new IOException("The speech helper stopped")); };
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
                case "info": _info?.TrySetResult(e); break;
                case "said": Finished?.Invoke(); break;
                default: Log.Write($"speech: {e.Str("error")}"); break;
            }
        }
        catch (JsonException) { }
    }

    void Send(string line) { lock (_gate) { var p = Start(); p.StandardInput.WriteLine(line); p.StandardInput.Flush(); } }

    bool _named;
    /// What was said, recognised on this PC, and how sure that is (0 to 1). Empty when nothing was understood.
    public async Task<(string Text, double Sure)> Listen(byte[] pcm, string language)
    {
        if (!_named || _p is not { HasExited: false })
        {
            // The names of this PC's apps, so "open Notepad" is heard as that.
            var names = await Task.Run(() => Opener.Apps().Select(a => string.Concat(a.Name.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '.' or '+')).Trim())
                .Where(n => n.Length is > 1 and < 40 && !n.StartsWith("Uninstall")).Distinct().Take(300));
            Send($"names {B64(string.Join('\n', names))}");
            _named = true;
        }
        _heard = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Send($"listen {(language.Length == 0 ? "-" : language)} {Convert.ToBase64String(pcm)}");
        var e = await _heard.Task.WaitAsync(TimeSpan.FromSeconds(30));
        return e.StrOrNull("error") switch
        {
            null => (e.Str("text").Trim(), e.Num("confidence") ?? 0),
            "no_language" => throw new InvalidOperationException("Windows has no offline speech for that language. Add it in Windows Settings > Time & language > Speech, or choose Cloud in Settings > Voice."),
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
    public void Say(string text, string voice, double rate)
    {
        if (text.Trim().Length == 0) return;
        Send($"say {(int)Math.Round((rate - 0.5) * 12)} {(voice.Length == 0 ? "-" : B64(voice))} {B64(text.Length > 1500 ? text[..1500] : text)}");
    }
    public void Stop() { if (_p is { HasExited: false }) try { Send("stop"); } catch (IOException) { } }
    public void Dispose() { try { if (_p is { HasExited: false }) { _p.StandardInput.Close(); if (!_p.WaitForExit(500)) _p.Kill(); } } catch (Exception e) when (e is InvalidOperationException or IOException) { } }
}
