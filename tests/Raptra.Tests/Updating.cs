// The check for a newer version, against a stand-in for GitHub on this PC.
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Raptra.Core;

namespace Raptra.Tests;

static class Updating
{
    /// Answers every request with what the test wants. One request for each connection.
    internal sealed class Server : IDisposable
    {
        readonly TcpListener _l = new(IPAddress.Loopback, 0);
        public string At { get; }
        public Dictionary<string, (int Code, byte[] Body, int Slow)> Has = [];
        public readonly List<string> Asked = [];
        public Server()
        {
            _l.Start();
            At = $"http://127.0.0.1:{((IPEndPoint)_l.LocalEndpoint).Port}/";
            _ = Task.Run(async () => { try { while (true) { var c = await _l.AcceptTcpClientAsync(); _ = Task.Run(() => Answer(c)); } } catch (Exception e) when (e is SocketException or ObjectDisposedException or InvalidOperationException) { } });
        }
        async Task Answer(TcpClient c)
        {
            try
            {
                using (c)
                {
                    var s = c.GetStream();
                    using var r = new StreamReader(s, Encoding.ASCII, false, 1024, true);
                    var head = await r.ReadLineAsync() ?? "";
                    var agent = "";
                    while (await r.ReadLineAsync() is { Length: > 0 } h) if (h.StartsWith("User-Agent")) agent = h;
                    var path = head.Split(' ')[1].TrimStart('/');
                    lock (Asked) Asked.Add($"{path} {agent}");
                    var (code, body, slow) = Has.TryGetValue(path, out var x) ? x : (404, [], 0);
                    await s.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {code} X\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n"));
                    for (var i = 0; i < body.Length; i += 40_000) { await s.WriteAsync(body.AsMemory(i, Math.Min(40_000, body.Length - i))); if (slow > 0) await Task.Delay(slow); }
                }
            }
            catch (IOException) { }
        }
        public void Dispose() => _l.Stop();
    }

    /// The stand-in with a version 9.9.9 whose download takes some seconds.
    internal static (Server Web, Updates Update) Pretend()
    {
        var web = new Server();
        var file = new byte[8_000_000];
        web.Has["latest"] = (200, Encoding.UTF8.GetBytes($$"""{"tag_name":"v9.9.9","assets":[{"name":"RaptraSetup.exe","size":{{file.Length}},"digest":"sha256:{{Convert.ToHexStringLower(SHA256.HashData(file))}}","browser_download_url":"{{web.At}}setup"}]}"""), 0);
        web.Has["setup"] = (200, file, 5);
        return (web, new("0.13.0", web.At + "latest", web.At));
    }

    public static void Run(Action<string, bool, object?> check)
    {
        using var web = new Server();
        var file = RandomNumberGenerator.GetBytes(900_000);
        var sum = Convert.ToHexStringLower(SHA256.HashData(file));
        void Offer(string version, string? sha = null, string? at = null, int size = 900_000, int slow = 0, byte[]? body = null)
        {
            web.Has["latest"] = (200, Encoding.UTF8.GetBytes($$"""{"tag_name":"v{{version}}","name":"Raptra","assets":[{"name":"Raptra-Android.apk","size":1,"browser_download_url":"{{web.At}}a.apk"},{"name":"RaptraSetup.exe","size":{{size}},"digest":{{(sha ?? sum) switch { "" => "null", var x => $"\"sha256:{x}\"" }}},"browser_download_url":"{{at ?? web.At + "setup"}}"}]}"""), 0);
            web.Has["setup"] = (200, body ?? file, slow);
        }
        Updates New() => new("0.13.0", web.At + "latest", web.At);
        Updates Looked() { var u = New(); u.Look().Wait(8000); return u; }

        check("updates: which is newer", Updates.After("0.13.1", "0.13.0") && Updates.After("0.14.0", "0.13.9") && Updates.After("1.0.0", "0.99.0") && !Updates.After("0.13.0", "0.13.0") && !Updates.After("0.12.0", "0.13.0") && !Updates.After("next", "0.13.0"), null);
        Offer("0.13.0");
        check("updates: the same version is the newest", Looked() is { Now: Updates.Step.Newest, Newer: null }, null);
        Offer("0.12.0");
        check("updates: never back to an older one", Looked().Now == Updates.Step.Newest, null);
        check("updates: GitHub hears the name of the program and nothing else", web.Asked.TrueForAll(a => a == "latest User-Agent: Raptra"), string.Join("; ", web.Asked));

        Offer("0.14.0");
        var u = Looked();
        check("updates: a newer one is found", u is { Now: Updates.Step.Found, Newer: { Version: "0.14.0", Size: 900_000 } r } && r.Page.EndsWith("/releases/tag/v0.14.0") && u.Setup is null && !web.Asked.Exists(a => a.StartsWith("setup")), u.Now);
        var shares = new List<double>();
        u.Changed += () => shares.Add(u.Share);
        u.Load().Wait(8000);
        check("updates: downloaded, checked and ready", u.Now == Updates.Step.Ready && File.ReadAllBytes(u.Setup!).AsSpan().SequenceEqual(file) && shares.Count > 5 && shares[^1] == 1, $"{u.Now} {u.Problem} {shares.Count}");
        var n = web.Asked.Count(a => a.StartsWith("setup"));
        var again = Looked();
        again.Load().Wait(8000);
        check("updates: not downloaded twice", again.Now == Updates.Step.Ready && web.Asked.Count(a => a.StartsWith("setup")) == n, null);
        // Somebody changed the file on the disk since.
        File.WriteAllBytes(again.Setup!, new byte[900_000]);
        again = Looked();
        again.Load().Wait(8000);
        check("updates: a changed file is downloaded again", again.Now == Updates.Step.Ready && File.ReadAllBytes(again.Setup!).AsSpan().SequenceEqual(file), again.Now);
        Updates.Tidy();
        check("updates: tidied up", !File.Exists(again.Setup), null);

        foreach (var (what, offer) in new (string, Action)[]
        {
            ("another file than GitHub describes", () => Offer("0.14.0", sha: new string('a', 64))),
            ("a file that is too short", () => Offer("0.14.0", body: file[..500_000])),
            ("a file that is too long", () => Offer("0.14.0", size: 500_000)),
        })
        {
            offer();
            u = Looked();
            u.Load().Wait(8000);
            check($"updates: {what} is thrown away", u is { Now: Updates.Step.Failed, Setup: null, Newer: null } && u.Problem.Contains("thrown away") && !Directory.EnumerateFiles(Path.Combine(Path.GetTempPath(), "Raptra-update")).Any(), $"{u.Now} {u.Problem}");
        }
        Offer("0.14.0");
        u.Look().Wait(8000);
        u.Load().Wait(8000);
        check("updates: and a second try works", u.Now == Updates.Step.Ready, u.Now);
        Updates.Tidy();

        Offer("0.14.0", at: "https://example.com/RaptraSetup.exe");
        check("updates: a file from elsewhere is not offered", Looked().Now == Updates.Step.Newest, null);
        Offer("0.14.0", sha: "");
        u = Looked();
        u.Load().Wait(2000);
        check("updates: without a checksum nothing is downloaded", u is { Now: Updates.Step.Found, Newer.Sha: "" }, u.Now);

        Offer("0.14.0", slow: 120);
        u = Looked();
        var load = u.Load();
        SpinWait.SpinUntil(() => u.Share > 0.1, 4000);
        u.Cancel();
        load.Wait(4000);
        check("updates: cancelled, and nothing is left of it", u is { Now: Updates.Step.Found, Setup: null } && !Directory.EnumerateFiles(Path.Combine(Path.GetTempPath(), "Raptra-update")).Any(), u.Now);

        foreach (var (code, body, words) in new[] { (403, "{}", "later"), (404, "", "404"), (200, "<html>", "as expected") })
        {
            web.Has["latest"] = (code, Encoding.UTF8.GetBytes(body), 0);
            u = Looked();
            check($"updates: GitHub answers {code} {body}", u.Now == Updates.Step.Failed && u.Problem.Contains(words), u.Problem);
        }
        u = new Updates("0.13.0", "http://127.0.0.1:1/latest");
        u.Look().Wait(8000);
        check("updates: no internet", u.Now == Updates.Step.Failed && u.Problem.Contains("online"), u.Problem);
        check("updates: the real address asks only this project", new Updates("0.13.0").Read("""{"tag_name":"v9.0.0","assets":[{"name":"RaptraSetup.exe","size":1,"browser_download_url":"https://github.com/someone/else/releases/download/v9/RaptraSetup.exe"}]}""") is null, null);
        check("updates: the setup hears where", Updates.Arguments(@"C:\Users\A B\Programs\Raptra\") == @"/UPDATE /D=C:\Users\A B\Programs\Raptra", null);
        check("updates: also from the address the project may move to", new Updates("0.13.0").Read("""{"tag_name":"v9.0.0","assets":[{"name":"RaptraSetup.exe","size":1,"browser_download_url":"https://github.com/mahasufwazeed/raptra/releases/download/v9.0.0/RaptraSetup.exe"}]}""") is { Version: "9.0.0" }, null);
#if !MAC
        MovingIn(check);
#endif
    }

#if !MAC
    /// Settings, history, memory and keys from before the new name.
    static void MovingIn(Action<string, bool, object?> check)
    {
        var root = Path.Combine(Path.GetTempPath(), $"raptra-moving-{Environment.ProcessId}");
        string from = Path.Combine(root, "old"), to = Path.Combine(root, "new"), vault = $"RaptraTest-old-{Environment.ProcessId}", key = "moving-" + Environment.ProcessId;
        Directory.CreateDirectory(from);
        Directory.CreateDirectory(to);
        const string settings = """{"Version":1,"Onboarded":true,"Mode":"Drive","ShowBuddy":false,"BuddySpeed":"Fast","ModelSeesFreefall":true,"OpenKeys":"Ctrl+Alt+F","Provider":"Gemini","Phones":[{"Id":"ab12","Name":"Phone"}]}""";
        void Fill() { File.WriteAllText(Path.Combine(from, "settings.json"), settings); File.WriteAllText(Path.Combine(from, "memory.jsonl"), "{\"Text\":\"my dentist is Dr. Rao\"}\n"); File.WriteAllText(Path.Combine(from, "history.json"), "[]"); File.WriteAllText(Path.Combine(from, "freefall.log"), "x"); }
        bool There(string where, string name) => File.Exists(Path.Combine(where, name));
        try
        {
            check("moving in: nothing there", Heritage.Move(from, to, vault) == 0 && !Directory.EnumerateFileSystemEntries(to).Any(), null);
            Fill();
            Raptra.Native.KeyVault.Save(key, "old-secret-1234", vault);
            var n = Heritage.Move(from, to, vault);
            var s = System.Text.Json.JsonSerializer.Deserialize<Settings>(File.ReadAllText(Path.Combine(to, "settings.json")), new System.Text.Json.JsonSerializerOptions { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } })!;
            check("moving in: files and keys", n == 4 && File.ReadAllText(Path.Combine(to, "memory.jsonl")).Contains("Rao") && There(to, "history.json") && Raptra.Native.KeyVault.Read(key) == "old-secret-1234", n);
            check("moving in: settings with new names keep their values", s is { Onboarded: true, Mode: Mode.Drive, ShowCompanion: false, CompanionSpeed: CompanionSpeed.Fast, ModelSeesRaptra: true, OpenKeys: "Ctrl+Alt+F", Provider: "Gemini", Phones: [{ Id: "ab12" }] }, File.ReadAllText(Path.Combine(to, "settings.json")));
            check("moving in: the old ones are still there", There(from, "settings.json") && There(from, "memory.jsonl") && Raptra.Native.KeyVault.Read(key, vault) is not null, null);
            File.WriteAllText(Path.Combine(to, "memory.jsonl"), "");
            check("moving in: only once", Heritage.Move(from, to, vault) == 0 && File.ReadAllText(Path.Combine(to, "memory.jsonl")) == "", null);
            File.WriteAllText(Path.Combine(from, "history.json"), "[1]");
            n = Heritage.Clear(from, to, vault);
            check("moving in: old copies go, a file changed since then stays", n == 3 && !There(from, "settings.json") && !There(from, "memory.jsonl") && There(from, "history.json") && !There(from, "freefall.log") && Raptra.Native.KeyVault.Read(key, vault) is null && Raptra.Native.KeyVault.Read(key) == "old-secret-1234", n);
            check("moving in: and nothing after that", Heritage.Clear(from, to, vault) == 0 && Heritage.Move(from, to, vault) == 0 && There(from, "history.json"), null);
            // A start that was cut short: everything but the settings had arrived.
            File.Delete(Path.Combine(to, "settings.json"));
            Fill();
            check("moving in: a start that was cut short begins again", Heritage.Move(from, to, null) == 3 && There(to, "settings.json") && File.ReadAllText(Path.Combine(to, "memory.jsonl")).Contains("Rao"), null);
        }
        finally { Raptra.Native.KeyVault.Delete(key); Raptra.Native.KeyVault.Delete(key, vault); foreach (var f in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)) File.Delete(f); Directory.Delete(from); Directory.Delete(to); Directory.Delete(root); }
    }
#endif
}
