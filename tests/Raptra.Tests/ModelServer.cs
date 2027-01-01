using System.IO;
using System.Text.Json;

namespace Raptra.Tests;

/// Stands in for Ollama: answers each request with the next part of the script and keeps what it was sent.
sealed class ModelServer : IDisposable
{
    /// Not Ollama's own port: that one may be busy with the real thing.
    public const int Port = 11999;
    readonly System.Net.HttpListener _http = new();
    readonly Lock _gate = new();
    string[] _replies = ["done \"ok\"\n"];
    int _next;
    public readonly List<string> Requests = [];
    /// The brain also asks for plans and for a last look. Those have a script of their own.
    readonly Queue<string> _plans = [];
    public readonly List<string> Planning = [];
    /// And it asks for an answer in the user's language when the model used another one.
    public readonly List<string> Translating = [];
    public Func<string, string>? Translates;

    /// The helpers of a pack ask many times at once: what they are told, and how many were there together.
    public Func<string, string, string>? Pack;
    public int PackMost, PackAsked, PackWait = 250;
    int _packNow;

    public ModelServer()
    {
        // Each answer waits in a thread of its own. With too few of them a question is only counted long after it came.
        ThreadPool.GetMinThreads(out var workers, out var ports);
        ThreadPool.SetMinThreads(Math.Max(64, workers), ports);
        _http.Prefixes.Add($"http://localhost:{Port}/");
        _http.Start();
        _ = Task.Run(async () => { while (_http.IsListening) { try { var c = await _http.GetContextAsync(); _ = Task.Run(() => Answer(c)); } catch (Exception e) when (e is System.Net.HttpListenerException or ObjectDisposedException) { return; } } });
    }
    public readonly List<string> Notes = [];
    /// This is said once, in the request right after it happened.
    static bool Refused(string body) => body.Contains("The screen changed unexpectedly") || body.Contains("failed: stale_target");
    public void Play(string script, params string[] plans)
    {
        lock (_gate)
        {
            _replies = script.Replace("\r", "").Split("\n---\n"); _next = 0; Requests.Clear(); Notes.Clear();
            _plans.Clear(); Planning.Clear(); Translating.Clear();
            foreach (var p in plans) _plans.Enqueue(p);
        }
    }
    static void Write(System.Net.HttpListenerContext c, string text)
    {
        c.Response.ContentType = "text/event-stream";
        using var w = new StreamWriter(c.Response.OutputStream) { AutoFlush = true };
        foreach (var part in text.Chunk(9)) w.Write($"data: {JsonSerializer.Serialize(new { choices = new[] { new { index = 0, delta = new { content = new string(part) } } } })}\n\n");
        w.Write("data: {\"choices\":[{\"index\":0,\"delta\":{},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n\n");
    }
    void Answer(System.Net.HttpListenerContext c)
    {
        try
        {
            var body = new StreamReader(c.Request.InputStream).ReadToEnd();
            if (!c.Request.Url!.AbsolutePath.EndsWith("/chat/completions")) { c.Response.StatusCode = 404; c.Response.Close(); return; }
            if (Pack is { } helper && (body.Contains("You plan the work of a pack") ? "plan" : body.Contains("You are one helper of a pack") ? "read" : body.Contains("A pack of helpers has read") ? "sum" : null) is { } job)
            {
                lock (_gate) { PackAsked++; if (job == "read") PackMost = Math.Max(PackMost, ++_packNow); }
                Thread.Sleep(PackWait);
                var said = helper(job, body);
                lock (_gate) if (job == "read") _packNow--;
                if (said.StartsWith("HTTP ")) { c.Response.StatusCode = int.Parse(said[5..8]); c.Response.Close(); return; }
                Write(c, said);
                return;
            }
            string text;
            var turn = 0;
            lock (_gate)
            if (body.Contains("You plan the work of an agent"))
            {
                Planning.Add(body);
                text = _plans.TryDequeue(out var p) ? p : "done \"checked\"\n";
                Notes.Add($"{DateTime.Now:HH:mm:ss.fff} plan {Planning.Count}");
            }
            else if (Translates is { } put && body.Contains("You are a translator"))
            {
                Translating.Add(body);
                text = put(body);
                Notes.Add($"{DateTime.Now:HH:mm:ss.fff} translation {Translating.Count}");
            }
            else
            {
                Requests.Add(body);
                // The brain does not make a click when the picture around it changed since the model looked (common on a
                // busy PC). It asks again with a new picture: a real model answers again, so this one does too.
                var again = _next > 0 && Refused(body);
                turn = again ? _next - 1 : _next++;
                text = _replies[Math.Min(turn, _replies.Length - 1)];
                Notes.Add($"{DateTime.Now:HH:mm:ss.fff} part {turn + 1}{(again ? $" again: {(body.Contains("failed: stale_target") ? "stale_target" : "the screen changed")}" : "")}");
            }
            if (turn > 0) Thread.Sleep(2000); // a model needs time to think about what the last step changed
            Write(c, text);
        }
        catch (Exception e) when (e is IOException or System.Net.HttpListenerException) { }
    }
    /// The pictures of the last request, as JPEG bytes.
    public List<byte[]> Pictures()
    {
        lock (_gate)
        {
            var o = new List<byte[]>();
            foreach (var r in Requests)
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(r, "data:image/[a-z]+;base64,([A-Za-z0-9+/=]+)")) o.Add(Convert.FromBase64String(m.Groups[1].Value));
            return o;
        }
    }
    public void Dispose() => _http.Close();
}
