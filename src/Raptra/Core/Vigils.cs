using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Raptra.Core;

/// Something the user waits for: "tell me when the download is finished". Raptra keeps watch, and the user goes away.
public sealed class Vigil
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    /// What has to happen, in the user's words.
    public string What { get; set; } = "";
    /// What to do then. Empty: only tell.
    public string Then { get; set; } = "";
    /// download, battery and closes are seen by the PC itself. Everything else is a look at the screen, for the model.
    public string Kind { get; set; } = "look";
    /// Battery: how full, and whether it has to be more or less.
    public int Level { get; set; }
    public bool Up { get; set; }
    /// The app that has to close, or the one that was in front when the user asked.
    public string App { get; set; } = "";
    public DateTime Since { get; set; }
    public DateTime Until { get; set; }
    /// The phone it was asked on.
    public string? From { get; set; }
    /// What was seen last: "43 percent".
    public string Seen { get; set; } = "";
    public DateTime? At { get; set; }
    public int Looks { get; set; }

    public string Line => Then.Length == 0 ? What : $"{What}, then: {Then}";
}

/// All of them, kept in a file: a restart of the PC does not end them.
public sealed class Vigils
{
    /// More at once would be hard to keep apart, and each one costs questions to the model.
    public const int Most = 5;
    /// Nobody waits longer for something on a screen, and a forgotten one must not ask the model for ever.
    public static readonly TimeSpan Usual = TimeSpan.FromHours(6), Longest = TimeSpan.FromHours(24);

    public List<Vigil> All { get; private set; } = [];
    static string FilePath => Paths.File("vigils.json");
    /// Set by the app: begins one, and says so. For what the model writes in a task.
    public static Func<Quick, nint, string>? Begin { get; set; }

    public static Vigils Load(DateTime now)
    {
        var v = new Vigils();
        try { if (File.Exists(FilePath)) v.All = [.. (JsonSerializer.Deserialize<List<Vigil>>(File.ReadAllText(FilePath)) ?? []).Where(x => x.Until > now)]; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { Log.Write($"watch: {e.GetType().Name}"); }
        return v;
    }
    public void Save() { try { Paths.WriteAtomic(FilePath, JsonSerializer.Serialize(All)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write($"watch not saved: {e.GetType().Name}"); } }
    public void Add(Vigil v) { All.RemoveAll(x => x.What.Equals(v.What, StringComparison.OrdinalIgnoreCase)); All.Add(v); Save(); }
    public bool Remove(string id) { var n = All.RemoveAll(x => x.Id == id); if (n > 0) Save(); return n > 0; }

    /// How long until the next look. What happens soon is seen soon, and a long wait costs little.
    public static TimeSpan Pause(TimeSpan since) => TimeSpan.FromSeconds(since.TotalMinutes < 10 ? 15 : since.TotalMinutes < 60 ? 40 : 120);

    // Requests

    const RegexOptions R = RegexOptions.CultureInvariant;
    static Regex Rx(string s) => new($"^(?:{s})$", R);
    /// "Tell me" alone can be a question ("tell me when the shop opens"). These cannot.
    const string Sure = "(?:let me know|(?:notify|alert|warn|inform|ping|message|text|call) me|give me a (?:shout|sign|ring|call)|send me a message)", Tell = $"(?:tell me|say so|say it|{Sure})",
        When = "(?:when|once|as soon as|the moment)", Here = "(?: (?:here|on my phone|on the phone|by phone))?";
    /// It has come to an end, or it is there: nobody asks for the time of that.
    const string Ended = @"(?:\b(?:done|finished|complete|completed|ready|over|through|loaded|installed|downloaded|uploaded|exported|rendered|printed|copied|converted|saved|built|updated|processed|sent|delivered|closed|gone|empty|full|charged|back|online|offline|failed|stopped|accepted|approved|rejected|there|available|free|appears?|arrives?|arrived|changes?|changed|finishes|completes?|ends|ended|fails?|stops?|succeeds?|disappears?|answers?|answered|replies|replied|writes?|wrote|calls|reaches|reached|drops?|dropped|falls?|rises?|goes (?:up|down|below|above|over|under|away|offline|online)|says|shows|(?:is|gets) (?:at|to|below|under|above|over) \d+)\b)";
    static readonly Regex Told = Rx($"(?:{Tell}){Here} {When} (?<c>.+)"),
        Surely = Rx($"(?:{Sure}){Here} {When} (?<c>.+)"),
        Kept = Rx($"(?:keep (?:a )?watch(?: on| over)?|watch|keep an eye(?: on)?|keep looking at|keep checking|monitor|observe)(?: (?<o>(?!(?:until|and|then)\\b).+?))?,? (?:and |then |and then )?{Tell}{Here} (?:{When}|if) (?<c>.+)"),
        Eyed = Rx("(?:keep (?:a )?watch (?:on|over)|keep an eye on) (?<o>.+)"),
        Later = Rx($"{When} (?<c>.+?)(?:, (?:then )?| then )(?<t>.+)"),
        LaterToo = Rx($"(?:{Tell}){Here} {When} (?<c>.+?)(?:,? and then |, then )(?<t>.+)"),
        Limit = new(@",? (?:for|within|during) (?:the next |up to )?(?<d>[^,]+)$", R),
        Screen = Rx("(?:the |my |this )?(?:screen|pc|computer|window|page|it|this|that)"),
        List = Rx("(?:what are you (?:watching|waiting for|keeping watch (?:on|over)|keeping an eye on)|are you (?:still )?(?:watching|keeping watch)|what do you keep watch (?:on|over))(?: now| right now)?"),
        End = Rx("(?:stop|end|cancel|quit) (?:watching|keeping (?:watch|an eye)|the watch|monitoring)(?: (?:on |over )?(?<o>.+))?|(?:you )?(?:do not|don't|need not|needn't) (?:have to |need to )?(?:keep )?watch(?:ing)?(?: (?:it|this|that))?(?: any ?more| any longer)?");
    static readonly Regex Battery = new(@"\bbattery\b", R), Loads = new(@"\bdownloads?\b|\bdownloading\b", R), Finishes = new(@"\b(?:done|finished|finishes|complete|completed|completes|over|ready|there|ends|ended|through|loaded|downloaded|downloading)\b", R),
        Closes = Rx("(?:the |my )?(?<a>[a-z0-9 .+-]{2,40}?)(?: app| program| window)? (?:closes|is closed|has closed|quits|has quit|exits|has exited|is not running any ?more)"),
        People = new(@"\b(?:you|i|we)\b", R);
    /// In Tamil the waiting stands at the end: “download முடிஞ்சதும் சொல்லு”.
    static readonly Regex Tamil = new(@"^(?<c>.+?(?:தும்|உடனே|வுடன்|யுடன்|போது|\b\w*(?:dhum|thum|tum|udane|odane)))[, ]+(?:(?:எனக்கு|என்கிட்ட|enakku|enaku|enkitta|en kitta)[ ,]+)?(?:(?:போன்ல|ஃபோன்ல|phone la|phonela)[ ,]+)?(?:சொல்லு(?:ங்க)?|சொல்லிடு|சொல்|தெரிவி|தெரியப்படுத்து|அலர்ட் (?:பண்ணு|கொடு)|மெசேஜ் பண்ணு|நோட்டிஃபை பண்ணு|sollu(?:nga)?|sollidu|theriyapaduthu|alert pannu|message pannu|notify pannu)$", R | RegexOptions.IgnoreCase),
        TamilLoads = new("டவுன்லோட்|டவுண்லோட்|பதிவிறக்க|download", R | RegexOptions.IgnoreCase), TamilBattery = new("பேட்டரி|பாட்டரி|battery|charge|சார்ஜ்", R | RegexOptions.IgnoreCase),
        TamilList = new("^(?:நீ )?(?:எதை|என்ன) (?:பார்த்துகிட்டு|பாத்துட்டு|பார்த்துக்கொண்டு) இருக்(?:க|கே|கிறாய்)$", R), TamilEnd = new("^(?:பார்க்கிறதை|பாக்குறத|பார்ப்பதை|கண்காணிப்பதை) நிறுத்து$", R);

    /// `text` in small letters, `said` as it was said. `sure`: the model wrote it, so "tell me when" is no question.
    public static Quick? Parse(string text, string said, DateTime now, bool sure = false)
    {
        if (List.IsMatch(text) || TamilList.IsMatch(text)) return new(Do.Watched);
        if (End.Match(text) is { Success: true } e) return new(Do.NoWatch, Screen.IsMatch(e.Groups["o"].Value) ? "" : e.Groups["o"].Value);
        if (TamilEnd.IsMatch(text)) return new(Do.NoWatch);
        var own = Regex.Replace(said.Trim().TrimEnd('.', '!', '?'), @"\s+", " ");
        // The words of the user, not the small letters: a name stays a name.
        string Own(Group g) => own.IndexOf(g.Value, StringComparison.OrdinalIgnoreCase) is >= 0 and var at && own.Length >= at + g.Length ? own.Substring(at, g.Length) : g.Value;
        Quick? Made(string c, string then = "")
        {
            var span = Usual;
            if (Limit.Match(c) is { Success: true } l && Alarms.Seconds(l.Groups["d"].Value.ToLowerInvariant()) is { } s) (c, span) = (c[..l.Index], TimeSpan.FromSeconds(Math.Min(s, Longest.TotalSeconds)));
            c = c.Trim(' ', ',', '.');
            return c.Length is < 3 or > 300 ? null : new(Do.Watch, c, (int)span.TotalSeconds) { Then = then.Trim() };
        }
        if (Tamil.Match(own) is { Success: true } t) return Made(t.Groups["c"].Value);
        if (!sure && LaterToo.Match(text) is { Success: true } lt && Regex.IsMatch(lt.Groups["c"].Value, Ended, R)) return Made(Own(lt.Groups["c"]), Own(lt.Groups["t"]));
        if (Kept.Match(text) is { Success: true } k) return k.Groups["o"] is { Success: true } o && !Screen.IsMatch(o.Value) ? Made($"{Own(k.Groups["c"])} ({Own(o)})") : Made(Own(k.Groups["c"]));
        if (Surely.Match(text) is { Success: true } a) return Clock(a.Groups["c"].Value, now) ? null : Made(Own(a.Groups["c"]));
        if (Told.Match(text) is { Success: true } b) return (sure || Regex.IsMatch(b.Groups["c"].Value, Ended, R)) && !Clock(b.Groups["c"].Value, now) ? Made(Own(b.Groups["c"])) : null;
        if (!sure && Later.Match(text) is { Success: true } x && Regex.IsMatch(x.Groups["c"].Value, Ended, R) && !People.IsMatch(x.Groups["c"].Value) && !Clock(x.Groups["c"].Value, now))
            return Regex.IsMatch(x.Groups["t"].Value, $"^(?:please )?{Tell}(?: here| on my phone| please)?$", R) ? Made(Own(x.Groups["c"])) : Made(Own(x.Groups["c"]), Own(x.Groups["t"]));
        if (Eyed.Match(text) is { Success: true } y && !Screen.IsMatch(y.Groups["o"].Value)) return Made($"{Own(y.Groups["o"])}: finished, failed, or it needs me");
        return null;
    }
    /// "When it is five o'clock" is for a clock.
    static bool Clock(string c, DateTime now) => Regex.Match(c, "^(?:it is|it's|the time is) (?<w>.+)$", R) is { Success: true } m && Alarms.When(m.Groups["w"].Value, now) is not null;

    /// What the PC can see by itself needs no model. `battery`: how full it is now, null without one. `loads`: something is being downloaded.
    /// `running`: the app of that name that runs, or null.
    public static Vigil Make(Quick q, DateTime now, int? battery, bool loads, Func<string, string?> running)
    {
        var v = new Vigil { What = q.Text, Then = q.Then, Since = now, Until = now.AddSeconds(q.N > 0 ? q.N : Usual.TotalSeconds) };
        var s = q.Text.ToLowerInvariant();
        if ((Battery.IsMatch(s) || TamilBattery.IsMatch(s)) && battery is { } full)
        {
            var n = Regex.Match(s, @"\d{1,3}") is { Success: true } m && int.Parse(m.Value) is > 0 and <= 100 and var p ? p : (int?)null;
            var down = Regex.IsMatch(s, @"\b(?:below|under|less|down|drops?|falls?|low|empty)\b|கீழ|குறை", R);
            var up = Regex.IsMatch(s, @"\b(?:above|over|more|full|charged|up)\b|மேல|ஃபுல்|முழு", R);
            if (n is null && (down || up)) n = down ? 15 : 100;
            if (n is { } level) return With(v, "battery", x => (x.Level, x.Up) = (level, down ? false : up || level > full));
        }
        if (loads && (Loads.IsMatch(s) && Finishes.IsMatch(s) || TamilLoads.IsMatch(s) && !Loads.IsMatch(s) || TamilLoads.IsMatch(s) && Tamil.IsMatch(s + " sollu"))) return With(v, "download", _ => { });
        if (Closes.Match(s) is { Success: true } c && running(c.Groups["a"].Value) is { } app) return With(v, "closes", x => x.App = app);
        return v;
    }
    static Vigil With(Vigil v, string kind, Action<Vigil> more) { v.Kind = kind; more(v); return v; }

    /// Files that a browser or a store still writes.
    public static bool Unfinished(string name) => Path.GetExtension(name).ToLowerInvariant() is ".crdownload" or ".part" or ".partial" or ".download" or ".opdownload" or ".!ut" or ".aria2";

    /// The model's reply to a look: "YES", "NO" or "NEVER", and what it saw.
    public static (string Word, string Text)? Reply(string reply)
    {
        var m = Regex.Match(reply, @"^[\s*#`""]*(YES|NO|NEVER)\b[\s*:.,`""–—-]*(.*)", RegexOptions.Singleline | R);
        if (!m.Success) return null;
        var t = Regex.Replace(m.Groups[2].Value, @"\s+", " ").Trim(' ', '*', '`', '"');
        return (m.Groups[1].Value.ToLowerInvariant(), t.Length > 200 ? t[..199] + "…" : t);
    }
}
