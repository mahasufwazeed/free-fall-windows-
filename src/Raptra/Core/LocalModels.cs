using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;

namespace Raptra.Core;

/// What Ollama on this PC offers. `Models` holds only those that can see pictures, which Raptra needs.
public sealed record LocalModels(bool Installed, bool Running, IReadOnlyList<string> Models)
{
    static readonly HttpClient Http = new() { BaseAddress = new("http://localhost:11434/"), Timeout = TimeSpan.FromSeconds(3) };
    public static string Page => Host.Mac ? "https://ollama.com/download/mac" : "https://ollama.com/download/windows";
#if MAC
    static string Folder => "/";
    static string? App => ((string[])["/Applications/Ollama.app/Contents/Resources/ollama", "/opt/homebrew/bin/ollama", "/usr/local/bin/ollama"]).FirstOrDefault(File.Exists);
    static bool Serves(string app) => true;
#else
    static bool Serves(string app) => app.EndsWith("ollama.exe", StringComparison.OrdinalIgnoreCase);
    static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Ollama");
    static string? App => ((string[])["ollama app.exe", "ollama.exe"]).Select(f => Path.Combine(Folder, f)).FirstOrDefault(File.Exists);
#endif

    public static async Task<LocalModels> Look()
    {
        var installed = App is not null;
        try
        {
            using var tags = JsonDocument.Parse(await Http.GetStringAsync("api/tags").ConfigureAwait(false));
            var names = tags.RootElement.GetProperty("models").EnumerateArray().Select(m => m.GetProperty("name").GetString() ?? "").Where(n => n.Length > 0).Take(40).ToList();
            var seeing = await Task.WhenAll(names.Select(async n =>
            {
                try
                {
                    using var r = await Http.PostAsJsonAsync("api/show", new { model = n }).ConfigureAwait(false);
                    using var d = JsonDocument.Parse(await r.Content.ReadAsStringAsync().ConfigureAwait(false));
                    return d.RootElement.TryGetProperty("capabilities", out var c) && c.EnumerateArray().Any(x => x.GetString() == "vision");
                }
                catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException) { return false; }
            })).ConfigureAwait(false);
            return new(true, true, [.. names.Where((_, i) => seeing[i])]);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException or KeyNotFoundException) { return new(installed, false, []); }
    }

    /// Starts the user's own Ollama and waits until it answers.
    public static async Task<LocalModels> Start()
    {
        if (App is { } app)
            try
            {
                var i = new ProcessStartInfo(app) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Folder };
                if (Serves(app)) i.ArgumentList.Add("serve");
                Process.Start(i)?.Dispose();
            }
            catch (System.ComponentModel.Win32Exception e) { Log.Write($"ollama: {e.Message}"); }
        for (var n = 0; ; n++)
        {
            await Task.Delay(700).ConfigureAwait(false);
            if (await Look().ConfigureAwait(false) is { } l && (l.Running || n >= 20)) return l;
        }
    }

    static readonly HttpClient Patient = new() { BaseAddress = Http.BaseAddress, Timeout = TimeSpan.FromMinutes(3) };
    static long _loadedAt = -100_000;

    /// Loads the model while the user is still typing or talking: from a cold start that takes many seconds.
    public static async void Preload(string model)
    {
        if (Environment.TickCount64 - _loadedAt < 60_000) return;
        _loadedAt = Environment.TickCount64;
        try { using var r = await Patient.PostAsJsonAsync("api/generate", new { model }).ConfigureAwait(false); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { /* the request itself will say what is wrong */ }
    }

    /// The model to use when the chosen one is not on this PC.
    public string? Better(string chosen)
    {
        if (Models.Count == 0 || Models.Any(m => m == chosen || m == chosen + ":latest")) return null;
        return ((string[])["qwen3-vl", "qwen3.5", "qwen", "gemma"]).Select(f => Models.FirstOrDefault(m => m.StartsWith(f))).FirstOrDefault(m => m is not null) ?? Models[0];
    }
}
