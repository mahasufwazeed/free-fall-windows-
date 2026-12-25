using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;

namespace Freefall.Tests;

/// A small web page in the real Edge, with a profile of its own, that reports what happens to it.
sealed class WebPage : IDisposable
{
    const int Port = 11997;
    const string Title = "Freefall web test";
    readonly HttpListener _http = new();
    readonly List<string> _log = [];
    readonly string _profile;
    int _mark;
    public nint Window { get; private set; }

    const string Html = """
        <!doctype html><html lang="en"><head><meta charset="utf-8"><title>Freefall web test</title>
        <style>body{font:16px sans-serif;margin:24px;background:#fff;color:#111} button,input,textarea{font:inherit;padding:8px;margin:6px} .far{height:2400px}</style></head><body>
        <h1>Orders</h1>
        <p><button onclick="say('click save draft')">Save draft</button><button onclick="say('click send')">Send</button>
        <span role="button" tabindex="0" onclick="say('click archive')">Archive</span></p>
        <p><a href="#more" onclick="say('click read more')">Read more</a></p>
        <p><label>Search <input id="q" oninput="say('search='+this.value)" onkeydown="if(event.key=='Enter')say('enter search')"></label></p>
        <p><label>Message <textarea id="m" oninput="say('message='+this.value)" onkeydown="if(event.key=='Enter'){event.preventDefault();say('sent')}"></textarea></label></p>
        <p><label>Password <input type="password" oninput="say('password changed')"></label></p>
        <p><label><input type="checkbox" onchange="say('remember='+this.checked)">Remember this view</label></p>
        <div class="far"></div><h2 id="more">More</h2><div class="far"></div>
        <script>
          function say(e){fetch('/log',{method:'POST',body:e})}
          addEventListener('scrollend',()=>say('at '+Math.round(scrollY)));
          addEventListener('hashchange',()=>say('page '+location.hash));
          say('open');
        </script></body></html>
        """;

    public static string? Edge => new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles }
        .Select(f => Path.Combine(Environment.GetFolderPath(f), @"Microsoft\Edge\Application\msedge.exe")).FirstOrDefault(File.Exists);

    public WebPage(string work)
    {
        _profile = Path.Combine(work, "edge-profile");
        _http.Prefixes.Add($"http://localhost:{Port}/");
        _http.Start();
        _ = Task.Run(async () =>
        {
            while (_http.IsListening)
                try
                {
                    var c = await _http.GetContextAsync();
                    if (c.Request.HttpMethod == "POST") { var said = await new StreamReader(c.Request.InputStream, Encoding.UTF8).ReadToEndAsync(); lock (_log) _log.Add(said); }
                    else if (c.Request.Url!.AbsolutePath == "/") { c.Response.ContentType = "text/html; charset=utf-8"; await c.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(Html)); }
                    else c.Response.StatusCode = 404;
                    c.Response.Close();
                }
                catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or IOException) { }
        });
        Process.Start(new ProcessStartInfo(Edge!) { UseShellExecute = false }.With([$"--user-data-dir={_profile}", "--no-first-run", "--no-default-browser-check", "--disable-sync", "--window-size=1100,820", "--window-position=60,60", $"http://localhost:{Port}/"]))?.Dispose();
        var t = Stopwatch.StartNew();
        while (t.Elapsed.TotalSeconds < 25 && !(Window != 0 && New.Contains("open"))) { Thread.Sleep(150); Window = Native.WindowList.All().FirstOrDefault(w => w.Title.StartsWith(Title))?.Hwnd ?? 0; }
        if (Window == 0) throw new InvalidOperationException("the test page did not open in Edge");
    }

    public void Mark() { lock (_log) _mark = _log.Count; }
    public List<string> New { get { lock (_log) return _log[_mark..]; } }
    public bool Saw(string what) => New.Contains(what);

    /// Ends the Edge that uses the test profile, and nothing else.
    public void Dispose()
    {
        if (Window != 0 && Native.Win32.IsWindow(Window))
            try { using var p = Process.GetProcessById((int)Native.WindowList.OwnerOf(Window).Pid); p.Kill(true); p.WaitForExit(4000); } catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        _http.Close();
        for (var i = 0; i < 10; i++) try { Directory.Delete(_profile, true); break; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(300); }
    }
}
