using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Raptra.Core;

/// Looks for a newer version, and only when the user asks for it: Raptra never does that by itself. GitHub says what the
/// newest version is and what the file must look like; a file that is anything else is not started.
public sealed class Updates
{
    public const string Project = "https://github.com/mahasufwazeed/raptra", Latest = "https://api.github.com/repos/mahasufwazeed/raptra/releases/latest";
    /// The address from before Raptra had its name. GitHub sends on whoever asks there, and may still answer with it.
    const string Before = "https://github.com/mahasufwazeed/free-fall-windows-";
    /// The file for this computer.
    public static string Program => !Host.Mac ? "RaptraSetup.exe" : System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64 ? "Raptra-Mac-Apple.zip" : "Raptra-Mac-Intel.zip";

    /// `Sha` is empty when GitHub does not say it. Then it can only be downloaded by hand.
    public sealed record Release(string Version, string Page, string File, long Size, string Sha);
    public enum Step { Idle, Looking, Newest, Found, Loading, Ready, Failed }

    readonly string _from, _mine;
    readonly string[] _files;
    readonly HttpClient _http = new(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(15), AutomaticDecompression = DecompressionMethods.All }) { Timeout = Timeout.InfiniteTimeSpan };
    CancellationTokenSource? _stop;

    public Step Now { get; private set; }
    public Release? Newer { get; private set; }
    /// 0 to 1
    public double Share { get; private set; }
    public string Problem { get; private set; } = "";
    /// The checked setup program.
    public string? Setup { get; private set; }
    public event Action? Changed;

    /// The arguments are for tests.
    public Updates(string? mine = null, string? from = null, string? files = null)
    {
        (_mine, _from, _files) = (mine ?? Log.AppVersion, from ?? Latest, files is not null ? [files] : from is null ? [$"{Project}/releases/download/", $"{Before}/releases/download/"] : [from]);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Raptra"); // GitHub wants a name. It gets nothing else.
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json, application/octet-stream;q=0.9, */*;q=0.1");
    }
    void Be(Step s) { Now = s; Changed?.Invoke(); }

    public static bool After(string a, string b) => Version.TryParse(a, out var x) && Version.TryParse(b, out var y) && x > y;

    /// What GitHub says about the newest release. Null: nothing in it that could be installed.
    public Release? Read(string json)
    {
        using var d = JsonDocument.Parse(json);
        var r = d.RootElement;
        var version = r.Str("tag_name").TrimStart('v', 'V');
        if (!Regex.IsMatch(version, @"^\d+\.\d+\.\d+$") || !r.TryGetProperty("assets", out var all) || all.ValueKind != JsonValueKind.Array) return null;
        foreach (var a in all.EnumerateArray())
        {
            if (a.Str("name") != Program || a.Str("browser_download_url") is not { } url || !_files.Any(f => url.StartsWith(f, StringComparison.Ordinal))) continue;
            var sha = Regex.Match(a.Str("digest"), "^sha256:([0-9a-f]{64})$");
            return new(version, $"{Project}/releases/tag/v{version}", url, a.TryGetProperty("size", out var n) && n.TryGetInt64(out var size) ? size : 0, sha.Success ? sha.Groups[1].Value : "");
        }
        return null;
    }

    public async Task Look()
    {
        if (Now is Step.Looking or Step.Loading) return;
        (Newer, Setup, Problem) = (null, null, "");
        Be(Step.Looking);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        try
        {
            using var a = await _http.GetAsync(_from, HttpCompletionOption.ResponseHeadersRead, stop.Token);
            if (a.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests) { Fail("GitHub answers only a few questions an hour from one place. Please try again later."); return; }
            if (!a.IsSuccessStatusCode) { Fail($"GitHub did not answer as expected ({(int)a.StatusCode})."); return; }
            if (a.Content.Headers.ContentLength > 4_000_000) { Fail("GitHub did not answer as expected."); return; }
            Newer = Read(await a.Content.ReadAsStringAsync(stop.Token)) is { } r && After(r.Version, _mine) ? r : null;
            Log.Write(Newer is null ? "updates: this is the newest version" : $"updates: there is a version {Newer.Version}");
            Be(Newer is null ? Step.Newest : Step.Found);
        }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException) { Log.Write($"updates: {e.GetType().Name}"); Fail("GitHub cannot be reached. Is this PC online?"); }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { Fail("GitHub did not answer as expected."); }
    }
    void Fail(string why) { Problem = why; Be(Step.Failed); }

    static string Folder => Path.Combine(Path.GetTempPath(), "Raptra-update");
    static void Forget(string? but) { try { foreach (var f in Directory.EnumerateFiles(Folder, "RaptraSetup-*")) if (f != but) File.Delete(f); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }

    /// Downloads the setup program and compares it with what GitHub says it is.
    public async Task Load()
    {
        if (Newer is not { Sha.Length: > 0 } r || Now is Step.Loading or Step.Looking) return;
        _stop = new();
        var stop = _stop.Token;
        (Share, Problem) = (0, "");
        Be(Step.Loading);
        var to = Path.Combine(Folder, $"RaptraSetup-{r.Version}.exe");
        var part = to + ".part";
        try
        {
            Directory.CreateDirectory(Folder);
            Forget(to);
            // It was downloaded before, and the user said “later”.
            if (File.Exists(to) && await Sum(to, stop) == r.Sha) { Done(to); return; }
            using var sum = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using (var a = await _http.GetAsync(r.File, HttpCompletionOption.ResponseHeadersRead, stop))
            {
                if (!a.IsSuccessStatusCode) { Fail($"The download did not start ({(int)a.StatusCode})."); return; }
                await using var from = await a.Content.ReadAsStreamAsync(stop);
                await using var f = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, true);
                var b = new byte[1 << 17];
                long had = 0;
                for (var told = 0; ;)
                {
                    using var still = CancellationTokenSource.CreateLinkedTokenSource(stop);
                    still.CancelAfter(TimeSpan.FromSeconds(60)); // a line that is dead
                    var n = await from.ReadAsync(b, still.Token);
                    if (n == 0) break;
                    had += n;
                    if (had > r.Size) break;
                    sum.AppendData(b, 0, n);
                    await f.WriteAsync(b.AsMemory(0, n), stop);
                    if ((int)(had * 100 / r.Size) is var now && now != told) { told = now; Share = had / (double)r.Size; Changed?.Invoke(); }
                }
                if (had != r.Size) { Broken(); return; }
            }
            if (Convert.ToHexStringLower(sum.GetHashAndReset()) != r.Sha) { Broken(); return; }
            File.Move(part, to, true);
            Done(to);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { Be(Step.Found); }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException or UnauthorizedAccessException) { Log.Write($"updates: {e.GetType().Name}"); Fail("The download stopped. Please try again."); }
        finally { try { File.Delete(part); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }

        // Asked anew the next time: perhaps the version was replaced on GitHub since.
        void Broken() { Newer = null; Log.Write("updates: the file is not the one GitHub describes"); Fail("What arrived is not the file GitHub describes, so it was thrown away. Please try again."); }
        void Done(string file) { (Setup, Share) = (file, 1); Log.Write($"updates: {r.Version} is downloaded and checked"); Be(Step.Ready); }
    }
    static async Task<string> Sum(string file, CancellationToken stop) { await using var f = File.OpenRead(file); return Convert.ToHexStringLower(await SHA256.HashDataAsync(f, stop)); }
    public void Cancel() => _stop?.Cancel();

    /// Only what the setup program put here can be replaced by it.
    public static bool Installed => File.Exists(Path.Combine(AppContext.BaseDirectory, "raptra-files.txt"));
    /// The setup waits until Raptra has ended, replaces it and starts it again.
    public static string Arguments(string folder) => $"/UPDATE /D={folder.TrimEnd('\\')}";
    /// After an update the setup program is of no more use.
    public static void Tidy() { if (Directory.Exists(Folder)) Forget(null); }
}
