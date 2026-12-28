using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Threading.Channels;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.Agent;

/// The planner process. Raptra ships its own copy and runs it on this PC only, on a
/// loopback port, with just the keys the chosen setup needs.
public sealed class BrainProcess : IDisposable
{
    Process? _p;
    public string? Token { get; private set; }
    public int Port { get; private set; }
    public bool Running => _p is { HasExited: false };
    public string LastLine { get; private set; } = "";
    public event Action<string>? Exited;
    /// Something Live did (see LiveLog).
    public event Action<LiveLog.Entry>? Happened;

    public static string? Python()
    {
        foreach (var p in (string?[])[
            Environment.GetEnvironmentVariable("RAPTRA_BRAIN_PYTHON"),
#if MAC
            Path.Combine(Host.Files, "brain", "python", "bin", "python3")])
#else
            Path.Combine(AppContext.BaseDirectory, "brain", "python", "python.exe"),
            Path.Combine(AppContext.BaseDirectory, "..", "brain", "python", "python.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Freefall", "brain", "python", "python.exe")])
#endif
            if (!string.IsNullOrEmpty(p) && File.Exists(p)) return Path.GetFullPath(p);
        return null;
    }

    /// The brain through our start file, which tells the model what this app can do.
    static string[] Entry => Path.Combine(Host.Files, "raptra_windows.py") is var f && File.Exists(f) ? [f] : ["-m", "freefall.cli"];

    static bool Free(int port)
    {
        try { using var l = new TcpListener(IPAddress.Loopback, port) { ExclusiveAddressUse = true }; l.Start(); return true; }
        catch (SocketException) { return false; }
    }

    public static void Warm()
    {
        if (Python() is not { } python) return;
        using var p = Process.Start(new ProcessStartInfo(python, ["-I", "-B", "-X", "utf8", .. Entry, "serve", "--help"]) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, WorkingDirectory = Host.Files });
        p?.StandardOutput.ReadToEnd();
        p?.WaitForExit(20_000);
    }

    static ProcessStartInfo Command(IEnumerable<string> args)
    {
        var python = Python() ?? throw new FileNotFoundException("The brain is missing from this copy of Raptra. Install Raptra again.");
        var i = new ProcessStartInfo(python)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = Paths.Data,
        };
        foreach (var a in (string[])["-I", "-B", "-u", "-X", "utf8", .. Entry, .. args]) i.ArgumentList.Add(a);
        // A key set for some other program never reaches the brain by accident.
        foreach (var k in i.Environment.Keys.Where(k => k.EndsWith("_API_KEY", StringComparison.OrdinalIgnoreCase)).ToList()) i.Environment.Remove(k);
        i.Environment.Remove(Owner.TokenEnv);
        return i;
    }

    public async Task Start(Settings s, int wanted, CancellationToken ct)
    {
        Stop();
        Port = Enumerable.Range(wanted, 11).FirstOrDefault(Free);
        if (Port == 0) throw new InvalidOperationException($"Port {wanted} and the next 10 are used by other programs, so the brain could not start. Set another port in Settings > Models.");
        Token = Owner.NewToken();
        var args = new List<string> { "serve", "--host", "127.0.0.1", "--port", $"{Port}", "--only-named-hosted", "--provider", Providers.Spec(s.Provider, s.Model) };
        args.AddRange(["--stt", s.SpeechSpec ?? "off"]);
        if (s.Language.Length > 0) args.AddRange(["--stt-language", s.Language.Split('-')[0]]);
        var info = Command(args);
        var given = new List<string>();
        foreach (var name in Providers.BrainKeys(s.Provider, Providers.LiveFor(s.LiveSpec, KeyVault.Has).Spec, s.SpeechKey))
            if (KeyVault.Read(name) is { Length: > 0 } key) { info.Environment[name] = key; given.Add(name); lock (Log.Secrets) Log.Secrets.Add(key); }
        info.Environment["FREEFALL_APP_KEYS"] = string.Join(',', given.Order());
        info.Environment["FREEFALL_EXIT_WITH_APP"] = "1";
        // When Windows does not list a control, Live looks for it in the picture. The brain's own choice for that is a
        // Gemini model. Without a Gemini key the model picked for tasks does it; it gets the pictures anyway.
        if (!given.Contains("GEMINI_API_KEY") && given.Count > 0 && Providers.Named(s.Provider) is { Scripted: false, KeyName: not null }) info.Environment["FREEFALL_GROUNDER"] = Providers.Spec(s.Provider, s.Model);
        if (!s.AskBeforeEnter) info.Environment["RAPTRA_ENTER"] = "free";
        info.Environment["RAPTRA_TASK_MINUTES"] = Environment.GetEnvironmentVariable("RAPTRA_TASK_MINUTES") ?? s.TaskMinutes.ToString(System.Globalization.CultureInfo.InvariantCulture);
        info.Environment[Owner.TokenEnv] = Token;
        var p = _p = Process.Start(info) ?? throw new InvalidOperationException("The brain did not start.");
        ChildJob.Add(p);
        void Line(string? l) { if (string.IsNullOrWhiteSpace(l)) return; if (LiveLog.Read(l) is { } entry) { Log.Write(entry.Log); Happened?.Invoke(entry); return; } LastLine = Notice.Ours(Log.Redact(l)); Log.Write($"brain: {Notice.Ours(l).Replace(", not bundled)", ")")}"); }
        p.OutputDataReceived += (_, e) => Line(e.Data);
        p.ErrorDataReceived += (_, e) => Line(e.Data);
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        p.EnableRaisingEvents = true;
        p.Exited += (_, _) => { if (ReferenceEquals(p, _p)) Exited?.Invoke(LastLine); };
        var end = DateTime.UtcNow.AddSeconds(60);
        while (DateTime.UtcNow < end)
        {
            ct.ThrowIfCancellationRequested();
            if (p.HasExited) throw new InvalidOperationException($"The brain stopped while starting. {LastLine}");
            try { using var c = new TcpClient(); await c.ConnectAsync(IPAddress.Loopback, Port, ct); return; }
            catch (SocketException) { await Task.Delay(120, ct); }
        }
        Stop();
        throw new TimeoutException("The brain took more than a minute to start.");
    }

    /// One command of the brain's own tool, such as the notes for one app.
    public static async Task<(int Code, string Out)> Run(params string[] args)
    {
        var i = Command(args);
        using var p = Process.Start(i)!;
        ChildJob.Add(p);
        p.StandardInput.Close();
        var err = p.StandardError.ReadToEndAsync();
        var o = await p.StandardOutput.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(30));
        await p.WaitForExitAsync();
        return (p.ExitCode, o.Length > 0 ? o : await err);
    }

    public void Stop()
    {
        var p = _p;
        _p = null;
        Token = null;
        if (p is null) return;
        try
        {
            if (!p.HasExited) { p.StandardInput.Close(); if (!p.WaitForExit(800)) p.Kill(true); }
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or System.ComponentModel.Win32Exception) { }
        p.Dispose();
    }
    public void Dispose() => Stop();
}

/// The WebSocket to the brain. Everything goes out in order through one queue.
public sealed class Connection : IDisposable
{
    readonly ClientWebSocket _ws = new();
    readonly CancellationTokenSource _stop = new();
    readonly Channel<(byte[] Data, bool Text)> _out = Channel.CreateUnbounded<(byte[], bool)>(new() { SingleReader = true });
    public event Action<string>? Text;
    public event Action<byte[]>? Binary;
    public event Action<string>? Closed;
    int _closed;

    public async Task Open(Uri url, CancellationToken ct)
    {
        if (url.IsLoopback) _ws.Options.Proxy = null; // a local brain is never reached through a proxy
        await _ws.ConnectAsync(url, ct);
        _ = Task.Run(Sender);
        _ = Task.Run(Receiver);
    }

    public void Send(string text) => _out.Writer.TryWrite((Encoding.UTF8.GetBytes(text), true));
    public void Send(byte[] data) => _out.Writer.TryWrite((data, false));

    async Task Sender()
    {
        try
        {
            await foreach (var (data, text) in _out.Reader.ReadAllAsync(_stop.Token))
                await _ws.SendAsync(data, text ? WebSocketMessageType.Text : WebSocketMessageType.Binary, true, _stop.Token);
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException or IOException) { Done(e.Message); }
    }

    async Task Receiver()
    {
        var buf = new byte[64 * 1024];
        using var ms = new MemoryStream();
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var r = await _ws.ReceiveAsync(buf, _stop.Token);
                if (r.MessageType == WebSocketMessageType.Close) { Done(_ws.CloseStatusDescription ?? ""); return; }
                ms.Write(buf, 0, r.Count);
                if (ms.Length > 32 * 1024 * 1024) { Done("a message was too large"); return; }
                if (!r.EndOfMessage) continue;
                var data = ms.ToArray();
                ms.SetLength(0);
                if (r.MessageType == WebSocketMessageType.Text) Text?.Invoke(Encoding.UTF8.GetString(data)); else Binary?.Invoke(data);
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException or IOException) { Done(_ws.CloseStatusDescription ?? e.Message); }
    }

    void Done(string why) { if (Interlocked.Exchange(ref _closed, 1) == 0) Closed?.Invoke(why); }

    public void Dispose()
    {
        Interlocked.Exchange(ref _closed, 1);
        _stop.Cancel();
        _out.Writer.TryComplete();
        try { _ws.Abort(); } catch (ObjectDisposedException) { }
        _ws.Dispose();
    }
}
