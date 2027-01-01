namespace Raptra.Core;

public sealed record Provider(string Name, string Vendor, string? KeyName, string DefaultModel, string KeyHint, string KeyUrl, string Blurb)
{
    public bool Scripted => Vendor == "fake";
    public bool Local => Vendor is "ollama" or "fake";
}

public static class Providers
{
    public static readonly Provider[] All =
    [
        new("OpenRouter", "openrouter", "OPENROUTER_API_KEY", "anthropic/claude-haiku-5.5", "One key for many models", "https://openrouter.ai/keys", "Claude, GPT, Gemini and more with one key"),
        new("OpenAI", "openai", "OPENAI_API_KEY", "gpt-6-luna", "From the OpenAI platform", "https://platform.openai.com/api-keys", "Also powers Live mode, and can turn your voice into text"),
        new("Anthropic", "anthropic", "ANTHROPIC_API_KEY", "claude-haiku-5-5", "From the Claude Console", "https://console.anthropic.com/settings/keys", "Claude, directly from Anthropic"),
        new("Gemini", "gemini", "GEMINI_API_KEY", "gemini-3.1-flash-lite", "From Google AI Studio", "https://aistudio.google.com/apikey", "Also powers Live mode"),
        new("DeepSeek", "deepseek", "DEEPSEEK_API_KEY", "deepseek-flash", "From the DeepSeek platform", "https://platform.deepseek.com/api_keys", "Low-cost hosted models"),
        new("Local", "ollama", null, "qwen3-vl:4b-instruct", "Runs on this PC with Ollama, no key needed", "https://ollama.com/download/windows", "Private and free: nothing leaves this PC"),
        new("ChatGPT plan", "chatgpt", null, "default", "Uses your own Codex CLI (codex login), no API key", "https://developers.openai.com/codex/cli", "Uses the ChatGPT plan you already pay for"),
        new("Demo", "fake", null, "demo", "A scripted model for a first look: no key, no network", "", "A first look: plans, never clicks"),
    ];
    public static Provider Named(string? name) => All.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? All[0];
    public static readonly string[] KeyNames = [.. All.Where(p => p.KeyName is not null).Select(p => p.KeyName!)];
    public static string Spec(string provider, string? model)
    {
        var p = Named(provider);
        return $"{p.Vendor}:{(string.IsNullOrWhiteSpace(model) ? p.DefaultModel : model.Trim())}";
    }

    public static readonly (string Label, string Spec, string Key)[] Live =
    [
        ("Gemini Live", "gemini-live:gemini-live-1", "GEMINI_API_KEY"),
        ("OpenAI Realtime", "openai-realtime:gpt-realtime-2.1", "OPENAI_API_KEY"),
    ];

    /// The Live model that will really be used: the chosen one, or one with a saved key when the chosen one has none.
    public static (string Label, string Spec, string Key) LiveFor(string spec, Func<string, bool> saved)
    {
        var chosen = Live.FirstOrDefault(l => l.Spec == spec);
        if (chosen.Spec is null) chosen = Live[0];
        return saved(chosen.Key) ? chosen : Live.FirstOrDefault(l => saved(l.Key)) is { Spec: not null } other ? other : chosen;
    }
    /// The Live model of the same company as a provider, or null when it has none.
    public static string? LiveOf(string provider) => Named(provider).KeyName is { } key ? Live.FirstOrDefault(l => l.Key == key).Spec : null;

    /// Only the keys this setup needs are handed to the brain.
    public static List<string> BrainKeys(string provider, string liveSpec, string? speechKey)
    {
        var o = new List<string>();
        void Add(string? k) { if (k is not null && !o.Contains(k)) o.Add(k); }
        Add(Named(provider).KeyName);
        Add(Live.FirstOrDefault(l => l.Spec == liveSpec).Key);
        Add(speechKey);
        if (Named(provider).Vendor == "openai") Add("OPENAI_API_KEY");
        return o;
    }

    /// The scripted model never acts, and Drive needs the user's own switch.
    public static Mode Effective(Mode wanted, string provider, bool driveAllowed)
    {
        if (Named(provider).Scripted) return wanted == Mode.Guide ? Mode.Guide : Mode.DryRun;
        return wanted == Mode.Drive && !driveAllowed ? Mode.Background : wanted;
    }
}

/// Who receives what, in plain words. Consent is stored per recipient and asked again for a new one.
public static class Disclosure
{
    public static string? Company(string vendor) => vendor.ToLowerInvariant() switch
    {
        "openrouter" => "OpenRouter",
        "openai" or "openai-responses" or "openai-realtime" or "realtime" or "openai-decisions" or "chatgpt" or "codex" => "OpenAI",
        "anthropic" or "claude" => "Anthropic",
        "gemini" or "google" or "gemini-live" or "gemini-duplex" or "gemini-decision" => "Google",
        "deepseek" => "DeepSeek",
        "dashscope" or "qwen" or "qwen-omni" => "Alibaba Cloud",
        "vercel" => "Vercel", "groq" => "Groq", "jev" or "typesafe" => "TypeSafe",
        _ => null,
    };

    static string? ModelCompany(string model) => !model.Contains('/') ? null : model.Split('/')[0].ToLowerInvariant() switch
    {
        "google" => "Google", "openai" => "OpenAI", "anthropic" => "Anthropic", "meta-llama" or "meta" => "Meta", "mistralai" => "Mistral",
        "qwen" => "Alibaba Cloud", "x-ai" => "xAI", "deepseek" => "DeepSeek", "moonshotai" => "Moonshot AI", "z-ai" => "Zhipu AI",
        "amazon" => "Amazon", "microsoft" => "Microsoft", "cohere" => "Cohere", _ => null,
    };

    static readonly HashSet<string> Offline = ["local", "heuristic", "none", "fake", "off", "whisper-local", "parakeet", "canary", "whisper", "ollama", "lmstudio", "vllm"];

    /// The company behind a `vendor:model` spec, or null when it runs on this PC.
    public static string? Recipient(string? spec)
    {
        if (string.IsNullOrWhiteSpace(spec)) return null;
        var i = spec.IndexOf(':');
        var vendor = (i < 0 ? spec : spec[..i]).Trim().ToLowerInvariant();
        var rest = i < 0 ? "" : spec[(i + 1)..];
        if (Offline.Contains(vendor)) return null;
        if (vendor == "structured") return Recipient(rest);
        var company = Company(vendor) ?? vendor;
        return ModelCompany(rest) is { } routed && routed != company ? $"{company} ({routed} model)" : company;
    }

    public static List<string> Recipients(string provider, string model, string? live, params string?[] brainSpecs)
    {
        var o = new List<string>();
        foreach (var s in (string?[])[Providers.Spec(provider, model), live, .. brainSpecs ?? []])
            if (Recipient(s) is { } r && !o.Contains(r)) o.Add(r);
        return o;
    }

    public static string List(IReadOnlyList<string> n) => n.Count switch { 0 => "", 1 => n[0], _ => string.Join(", ", n.Take(n.Count - 1)) + " and " + n[^1] };

    public static string FirstRun(IReadOnlyList<string> to, bool voiceLocal, bool memory) => Host.Here(First(to, voiceLocal, memory));
    static string First(IReadOnlyList<string> to, bool voiceLocal, bool memory)
    {
        var m = !memory ? "" : to.Count == 0
            ? " Memory is on: what you ask for, how it went and what you tell Raptra stay on this PC."
            : " Memory is on: Raptra keeps what you ask for, how it went and what you tell it on this PC. The part that fits a request goes along with it.";
        if (to.Count == 0) return "Raptra reads your screen, your voice and the text of the app you are using on this PC only, while it is running." + m;
        return (voiceLocal
            ? $"Raptra sends your screen and the text of the app you are using to {List(to)}, while it is running. Your voice stays on this PC."
            : $"Raptra sends your screen, your voice and the text of the app you are using to {List(to)}, while it is running.") + m;
    }

    public static string Indicator(bool privateMode, string? app, IReadOnlyList<string> to, bool active, bool voiceLocal) => Host.Here(Shared(privateMode, app, to, active, voiceLocal));
    static string Shared(bool privateMode, string? app, IReadOnlyList<string> to, bool active, bool voiceLocal)
    {
        var tail = voiceLocal ? "; your voice stays on this PC" : "";
        var what = voiceLocal ? "your screen and app text" : "your screen, voice and app text";
        if (!privateMode)
            return to.Count == 0 ? "Your screen, voice and app text stay on this PC"
                : active ? $"Sending {what} to {List(to)}{tail}" : $"Shared with {List(to)} when you ask: {what}{tail}";
        if (string.IsNullOrEmpty(app)) return "Private mode: pick an app to share in Settings";
        return to.Count == 0 ? $"Private: only {app}, and it stays on this PC"
            : active ? $"Private: sending only {app} to {List(to)}{tail}" : $"Private: {app} only, shared with {List(to)} when you ask{tail}";
    }

    public static string TrayTitle(bool privateMode, string? app, IReadOnlyList<string> to, bool active)
    {
        if (privateMode && string.IsNullOrEmpty(app)) return "Private: no app picked";
        if (to.Count == 0) return Host.Here("Stays on this PC");
        return active ? $"{(privateMode ? app : "Screen")} → {string.Join(", ", to)}" : $"Shared with {List(to)} when you ask";
    }
}

/// A short line for the pill and a full one for the deck.
public sealed record Notice(string Short, string Full)
{
    public const int Limit = 40;

    public static string Fit(string text, int limit = Limit)
    {
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var one = string.Join(' ', words);
        if (one.Length <= limit) return one;
        var o = "";
        foreach (var w in words)
        {
            var next = o.Length == 0 ? w : $"{o} {w}";
            if (next.Length > limit - 1) break;
            o = next;
        }
        if (o.Length == 0) o = one[..(limit - 1)];
        return o.TrimEnd(',', ';', ':', '-') + "…";
    }

    /// With a model on this PC the usual causes are Ollama itself, not the internet or a key.
    static (string Short, string Step)? LocalModel(string s) =>
        s.Contains("404") || s.Contains("not found") || s.Contains("try pulling") ? ("That model is not in Ollama", "Pick one you have in Settings > Models.")
        : s.Contains("connect") || s.Contains("refused") || s.Contains("network") ? ("Ollama is not running", "Start it in Settings > Models.")
        : s.Contains("memory") ? ("This PC ran out of memory for the model", "Close some apps or pick a smaller model.")
        : null;

    /// Paid up front and used up. Waiting does not help, so it is not the same as "busy".
    static bool NoCredit(string s) => s.Contains("insufficient_quota") || s.Contains("credit_balance") || s.Contains("credit balance") || s.Contains("out of credit");

    static (string Short, string Step)? Model(string s) =>
        NoCredit(s) ? ("That account is out of credit", "Add credit on the company's website, or pick another model in Settings > Models.")
        : s.Contains("401") || s.Contains("403") || s.Contains("api key") || s.Contains("unauthorized") ? ("The model refused the key", "Re-enter the key in Settings > Models.")
        : s.Contains("429") || s.Contains("quota") || s.Contains("rate limit") ? ("The model is busy or out of quota", "Wait a minute or pick another model.")
        : s.Contains("timed out") || s.Contains("took longer") || s.Contains("timeout") ? ("The model took too long", "Try again, or pick a faster model.")
        : s.Contains("connect") || s.Contains("network") || s.Contains("offline") ? ("Could not reach the model", "Check your connection, then try again.")
        : null;

    /// What the brain says, in the words of this app and this computer.
    public static string Ours(string s) => Host.Mac ? s.Replace("Freefall.app", "Raptra").Replace("Freefall", "Raptra") : s
        .Replace("on this Mac", "on this PC").Replace("your Mac", "your PC").Replace("this Mac", "this PC")
        .Replace("Freefall.app", "Raptra").Replace("Freefall", "Raptra").Replace("menu-bar", "tray").Replace("menu bar", "tray")
        .Replace("your login Keychain", "Windows Credential Manager").Replace("Keychain", "Credential Manager");

    /// Why Live is not on. Its model is chosen apart from the one for tasks, so say which one it was.
    public static Notice Live(string name, string error, bool starting)
    {
        var (what, s) = (starting ? "did not start" : "stopped", $"Live {(starting ? "did not start" : "stopped")}");
        var lower = error.ToLowerInvariant();
        if (NoCredit(lower)) return new("Live: that account is out of credit", $"{name} {what}: that account is out of credit. Add credit on the company's website, or pick the other Live model in Settings > Voice.");
        return new(s, Model(lower) is { } k ? $"{name} {what}. {k.Short}. {k.Step}" : $"{name} {what}: {Ours(error.Trim())}");
    }

    /// Why a conversation ended, in one line for the history. What Raptra itself says about it is said as it is.
    public static string Ended(string name, string error) => Live(name, error, false) is var n && n.Short != "Live stopped" ? n.Short : Ours(error.Trim()) is { Length: > 0 } e ? char.ToUpperInvariant(e[0]) + e[1..] : n.Short;

    public static Notice Error(string code, string message, bool local = false)
    {
        var msg = Ours(message.Trim());
        var lower = msg.ToLowerInvariant();
        if (local && LocalModel(lower) is { } own) return new(own.Short, $"{own.Short}. {own.Step}");
        var known = Model(lower);
        if (NoCredit(lower)) return new(known!.Value.Short, $"The account behind this model is out of credit. {known.Value.Step}");
        var full = known is { } k && !msg.Contains(k.Step) && !lower.Contains("settings >") ? $"{msg}{(msg.EndsWith('.') ? " " : ". ")}{k.Step}" : msg;
        if (msg.Length is > 0 and <= Limit) return new(msg, full);
        var s = code switch
        {
            "timeout" => "Took too long, so I stopped",
            "stuck" => lower.Contains("same text was typed") ? "Typed the same text again, so I stopped" : "Stuck on the same step, so I stopped",
            "max_turns" => "Ran out of steps before finishing",
            "unverified" => "Done, but I could not confirm it",
            "instant" => "That command did not run",
            "insert" => "Insert did not run",
            "agent_acting" => "Another agent is acting",
            "audio" or "audio_busy" or "audio_empty" => "I could not hear that",
            "capture_start" => "Screen capture stopped",
            _ => known?.Short ?? "That did not work",
        };
        return new(s, full.Length == 0 ? s : full);
    }
}
