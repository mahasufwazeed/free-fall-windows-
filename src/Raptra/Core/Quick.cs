using System.Text.RegularExpressions;

namespace Raptra.Core;

/// What a direct command does. Everything up to `Settings` is about the PC itself and needs no app in front.
public enum Do
{
    Volume, Louder, Quieter, Mute, Unmute, Brightness, Brighter, Darker, Play, Pause, NextTrack, PreviousTrack,
    Minimise, Maximise, Restore, CloseWindow, SnapLeft, SnapRight, Desktop, Screenshot, Lock, Guard, Sleep, ShutDown, Restart, SignOut,
    Battery, Time, Date, Network, Sum, Timer, Remind, Alarms, NoAlarm, Snooze, Watch, Watched, NoWatch, ToPhone, Pack, Packed, NoPack, NoNumbers, Settings,
    Learn, Learned, Unlearn, Again, Keep, Fill, Numbers, Number, Open, CloseApp, Search, Keys, Scroll, Click, Type, Yes, No, Stop,
}

/// What the parser needs to know about the PC. `Known`: the app, folder or site of that name, or null.
public sealed record Around(bool Tabs, bool Browser, bool Asking, Func<string, string?> Known, Func<string, string?> Running)
{
    public static readonly Around Nothing = new(false, false, false, _ => null, _ => null);
    /// For "at five": now, unless a test says otherwise.
    public DateTime? Clock { get; init; }
    /// Everything that can be pressed has a number now: "12" is one of them.
    public bool Numbers { get; init; }
    /// Raptra is watching what the user does. `Lesson`: it has learned something. `Flow`: there is a workflow of that name.
    public bool Learning { get; init; }
    public bool Lesson { get; init; }
    public Func<string, bool> Flow { get; init; } = _ => false;
    /// It was said on the phone: "send me the contract" means there.
    public bool Phone { get; init; }
}

/// A request that is one clear command ("volume 40", "open Notepad", "next tab") is carried out on this PC at once,
/// without a model. Anything that needs understanding is not matched here and goes to the model as before.
public sealed partial record Quick(Do What, string Text = "", int N = 0)
{
    /// "..., do it now": the user has answered the question before it is asked.
    public bool Now { get; init; }
    /// Open: exactly this app of the Start menu, by the path Windows knows it by. A name can belong to two.
    public string? App { get; init; }
    /// Fill: the text. Click: "double" or "right". Again: the workflow that is meant.
    public string Value { get; init; } = "";
    /// Click and Fill: what stands next to it, when the name alone does not say which one.
    public string Near { get; init; } = "";
    /// A line of something the user has shown. It has time to wait for what it needs.
    public bool Shown { get; init; }
    /// Remind: when. Without it Raptra asks.
    public DateTime? At { get; init; }
    /// NoAlarm: every one of its kind.
    public bool All { get; init; }
    /// Watch: what to do when it has happened. Empty: only tell.
    public string Then { get; init; } = "";
    /// Timers, alarms, reminders, and what Raptra keeps watch for: the app keeps them, not Windows.
    public bool Clocked => What is Do.Timer or Do.Remind or Do.Alarms or Do.NoAlarm or Do.Snooze or Do.Watch or Do.Watched or Do.NoWatch or Do.Packed or Do.NoPack;
    /// The answer is what the user wants, not something that is done.
    public bool Tells => What is Do.Battery or Do.Time or Do.Date or Do.Network or Do.Sum || Clocked;
    public bool System => What <= Do.Settings;
    /// The user shows something, or says what is to become of it. Nothing is done to an app.
    public bool Teaches => What is Do.Learn or Do.Learned or Do.Unlearn or Do.Keep;
    /// These always ask first, whoever wants them: they end or close something.
    public bool Asks => What is Do.CloseWindow or Do.CloseApp or Do.Sleep or Do.ShutDown or Do.Restart or Do.SignOut;
    /// Runs beside a task without ending it.
    public bool Beside => What is <= Do.PreviousTrack or Do.Screenshot or Do.Guard or Do.ToPhone or Do.Pack or Do.Numbers or Do.NoNumbers or Do.Learn or Do.Learned or Do.Unlearn or Do.Keep || Tells;

    /// The display lock and the keyboard and mouse lock. `Text`: display, input or both. `N`: 1 on, 0 off.
    static readonly Regex Guards = new("^(?:(?<un>un)?lock |(?<un>un)?blur |(?:turn |switch )?(?<off>off|on) )?(?:(?:the|my|this|both|also)[ ,]+)*(?:(?<what>display|keyboard|mouse|monitor)(?<lock> lock)?(?:,? and |, | )?(?:(?:the|my) )?)+(?<lock2>locks?)?(?: (?<off2>off|on))?$", RegexOptions.CultureInvariant);
    static readonly Regex Seals = new("^(?:(?<un>un)?seal|(?<un>open|break|lift|remove) the seal(?: (?:of|on|from))?)(?: (?:(?:the|my|this) )?(?:pc|computer|laptop)| it| both| everything)?$", RegexOptions.CultureInvariant);
    static Quick? Guarding(string s)
    {
        // As it stands on the buttons: “seal the PC”
        if (Seals.Match(s) is { Success: true } x) return new(Do.Guard, "both", x.Groups["un"].Success ? 0 : 1);
        if (s is "lock both" or "lock display keyboard and mouse") return new(Do.Guard, "both", 1);
        if (s is "unlock" or "unlock both" or "unlock everything" or "unlock the pc" or "unlock my pc" or "unlock the computer" or "unlock my computer" or "unlock my laptop") return new(Do.Guard, "both");
        if (Guards.Match(s) is not { Success: true } m) return null;
        var verb = s.StartsWith("lock ") || s.StartsWith("unlock ") || s.StartsWith("blur ") || s.StartsWith("unblur ");
        if (!verb && !m.Groups["lock"].Success && !m.Groups["lock2"].Success) return null; // “display on” is about something else
        var parts = m.Groups["what"].Captures.Select(c => c.Value).ToList();
        var (shows, hands) = (parts.Exists(p => p is "display" or "monitor"), parts.Exists(p => p is "keyboard" or "mouse"));
        if (hands && s.Contains("blur")) return null;
        var off = m.Groups["un"].Success || m.Groups["off"].Value == "off" || m.Groups["off2"].Value == "off";
        return new(Do.Guard, shows && hands ? "both" : shows ? "display" : "input", off ? 0 : 1);
    }

    const RegexOptions R = RegexOptions.CultureInvariant;
    static Regex Rx(string s) => new($"^(?:{s})$", R);
    const string The = "(?:the |my |this |that )?", Pc = "(?:computer|pc|laptop|machine|system)", Win = "(?:window|app)";

    static readonly (Regex Rx, Do What)[] Fixed =
    [
        (Rx($"volume up|louder|turn {The}(?:volume|sound) up|turn up {The}(?:volume|sound)|turn it up|(?:increase|raise) {The}volume"), Do.Louder),
        (Rx($"volume down|quieter|softer|turn {The}(?:volume|sound) down|turn down {The}(?:volume|sound)|turn it down|(?:decrease|lower|reduce) {The}volume"), Do.Quieter),
        (Rx($"mute(?: {The}(?:sound|volume|speakers?|{Pc}))?|(?:turn )?(?:the )?sound off|turn off {The}sound"), Do.Mute),
        (Rx($"unmute(?: {The}(?:sound|volume|speakers?|{Pc}))?|(?:turn )?(?:the )?sound on|turn on {The}sound"), Do.Unmute),
        (Rx($"brightness up|brighter|turn {The}brightness up|turn up {The}brightness|(?:increase|raise) {The}brightness"), Do.Brighter),
        (Rx($"brightness down|darker|dimmer|turn {The}brightness down|turn down {The}brightness|(?:decrease|lower|reduce) {The}brightness|dim {The}screen"), Do.Darker),
        (Rx($"(?:play|resume|continue)(?: {The}(?:music|songs?|video|playback|track))?"), Do.Play),
        (Rx($"pause(?: {The}(?:music|songs?|video|playback|track))?|stop {The}(?:music|songs?|playback)"), Do.Pause),
        (Rx("(?:next|skip)(?: this| the)? (?:song|track)|skip(?: this)?"), Do.NextTrack),
        (Rx("(?:previous|last) (?:song|track)|go back a (?:song|track)"), Do.PreviousTrack),
        (Rx($"minimi[sz]e(?: {The}{Win}| this| it)?"), Do.Minimise),
        (Rx($"maximi[sz]e(?: {The}{Win}| this| it)?"), Do.Maximise),
        (Rx($"restore {The}{Win}"), Do.Restore),
        (Rx($"close (?:the |this |that ){Win}|close {Win}"), Do.CloseWindow),
        (Rx($"(?:snap|move|put)(?: {The}{Win}| this| it)?(?: to)?(?: the)? left(?: side| half)?(?: of the screen)?"), Do.SnapLeft),
        (Rx($"(?:snap|move|put)(?: {The}{Win}| this| it)?(?: to)?(?: the)? right(?: side| half)?(?: of the screen)?"), Do.SnapRight),
        (Rx($"(?:show|go to) {The}desktop|minimi[sz]e (?:everything|all(?: {The}?windows)?)"), Do.Desktop),
        (Rx("(?:take |make |save )?(?:a )?screen ?shot(?: of (?:the|my|this) screen)?"), Do.Screenshot),
        (Rx($"lock (?:the |my |this )?(?:{Pc}|screen)"), Do.Lock),
        (Rx($"(?:put )?(?:the |my |this )?{Pc} (?:to )?sleep|put {Pc} to sleep|go to sleep"), Do.Sleep),
        (Rx($"(?:shut ?down|power off|turn off|switch off) (?:the |my |this )?{Pc}|shut ?down"), Do.ShutDown),
        (Rx($"(?:restart|reboot) (?:the |my |this )?{Pc}|reboot"), Do.Restart),
        (Rx($"(?:sign|log) (?:me )?out of (?:windows|(?:the |my |this )?{Pc})"), Do.SignOut),
        (Rx("battery(?: level| status| percentage)?|how much battery(?: is left| do i have(?: left)?)?|what(?:'s| is) (?:the |my )?battery(?: level| at)?"), Do.Battery),
        (Rx("what time is it(?: now)?|what(?:'s| is) the time(?: now)?|time"), Do.Time),
        (Rx("what(?:'s| is) (?:the |today's )date(?: today)?|what day is it(?: today)?|date|today's date"), Do.Date),
        (Rx("am i online|am i connected(?: to the internet)?|is (?:the |my )?(?:internet|wi-?fi) (?:working|on|connected)|network(?: status)?"), Do.Network),
    ];

    /// Keys for commands that only make sense in a window with tabs or pages.
    static readonly (Regex Rx, string Keys, bool Browser)[] TabKeys =
    [
        (Rx("(?:(?:go|switch) to )?(?:the )?next tab"), "ctrl+tab", false), (Rx("(?:(?:go|switch) to )?(?:the )?(?:previous|last) tab"), "ctrl+shift+tab", false),
        (Rx("(?:open )?(?:a )?new tab"), "ctrl+t", false), (Rx($"close {The}(?:current )?tab"), "ctrl+w", false),
        (Rx("(?:reopen|restore|open again) (?:the )?(?:closed |last )?tab|undo close tab"), "ctrl+shift+t", true),
        (Rx("(?:go )?back(?: a page)?"), "alt+left", true), (Rx("go forward"), "alt+right", true),
        (Rx($"(?:reload|refresh)(?: {The}page)?"), "f5", true),
        (Rx("(?:open |go to )?(?:the )?address bar"), "ctrl+l", true),
        (Rx("(?:go|scroll) to (?:the )?top(?: of (?:the|this) page)?"), "ctrl+home", true), (Rx("(?:go|scroll) to (?:the )?(?:bottom|end)(?: of (?:the|this) page)?"), "ctrl+end", true),
    ];
    static readonly (Regex Rx, string Keys)[] AnyKeys =
    [
        (Rx("copy(?: that| this| it)?"), "ctrl+c"), (Rx("paste(?: that| this| it)?(?: here)?"), "ctrl+v"), (Rx("cut(?: that| this| it)?"), "ctrl+x"),
        (Rx("undo(?: that| this| it)?"), "ctrl+z"), (Rx("redo(?: that| this| it)?"), "ctrl+y"), (Rx("save(?: this| it| the (?:file|document))?"), "ctrl+s"),
        (Rx("select (?:all|everything)"), "ctrl+a"), (Rx("zoom in"), "ctrl+="), (Rx("zoom out"), "ctrl+-"), (Rx("(?:reset|normal) zoom"), "ctrl+0"),
        (Rx("(?:press )?escape"), "escape"), (Rx("(?:press|hit) (?:the )?(?:enter|return)(?: key)?"), "enter"), (Rx("(?:press|hit) (?:the )?tab(?: key)?"), "tab"), (Rx("(?:press|hit) (?:the )?space(?: ?bar)?"), "space"),
    ];

    /// Windows' own settings pages by the names people use.
    public static readonly Dictionary<string, string> Pages = new()
    {
        ["bluetooth"] = "bluetooth", ["wifi"] = "network-wifi", ["network"] = "network-status", ["internet"] = "network-status", ["display"] = "display", ["screen"] = "display", ["sound"] = "sound", ["audio"] = "sound",
        ["volume"] = "apps-volume", ["battery"] = "batterysaver", ["power"] = "powersleep", ["update"] = "windowsupdate", ["windows update"] = "windowsupdate", ["privacy"] = "privacy", ["mouse"] = "mousetouchpad",
        ["touchpad"] = "devices-touchpad", ["keyboard"] = "typing", ["typing"] = "typing", ["printer"] = "printers", ["storage"] = "storagesense", ["apps"] = "appsfeatures", ["installed apps"] = "appsfeatures",
        ["default apps"] = "defaultapps", ["startup"] = "startupapps", ["notification"] = "notifications", ["language"] = "regionlanguage", ["date and time"] = "dateandtime", ["background"] = "personalization-background",
        ["wallpaper"] = "personalization-background", ["colour"] = "colors", ["color"] = "colors", ["theme"] = "themes", ["taskbar"] = "taskbar", ["account"] = "yourinfo", ["microphone"] = "privacy-microphone",
        ["camera"] = "privacy-webcam", ["vpn"] = "network-vpn", ["hotspot"] = "network-mobilehotspot", ["accessibility"] = "easeofaccess", ["night light"] = "nightlight", ["clipboard"] = "clipboard",
        ["gaming"] = "gaming-gamebar", ["speech"] = "speech", ["about"] = "about",
    };

    /// Web pages people ask for by name. An installed app of the same name comes first.
    public static readonly Dictionary<string, string> Sites = new()
    {
        ["youtube"] = "https://www.youtube.com/", ["google"] = "https://www.google.com/", ["gmail"] = "https://mail.google.com/", ["google mail"] = "https://mail.google.com/", ["google maps"] = "https://www.google.com/maps",
        ["google drive"] = "https://drive.google.com/", ["google docs"] = "https://docs.google.com/document/", ["google sheets"] = "https://docs.google.com/spreadsheets/", ["google calendar"] = "https://calendar.google.com/",
        ["google translate"] = "https://translate.google.com/", ["whatsapp web"] = "https://web.whatsapp.com/", ["whatsapp"] = "https://web.whatsapp.com/", ["facebook"] = "https://www.facebook.com/", ["instagram"] = "https://www.instagram.com/",
        ["twitter"] = "https://x.com/", ["linkedin"] = "https://www.linkedin.com/", ["reddit"] = "https://www.reddit.com/", ["wikipedia"] = "https://www.wikipedia.org/", ["amazon"] = "https://www.amazon.com/",
        ["netflix"] = "https://www.netflix.com/", ["spotify"] = "https://open.spotify.com/", ["github"] = "https://github.com/", ["chat gpt"] = "https://chatgpt.com/", ["chatgpt"] = "https://chatgpt.com/", ["claude"] = "https://claude.ai/",
        ["gemini"] = "https://gemini.google.com/", ["outlook"] = "https://outlook.live.com/", ["telegram"] = "https://web.telegram.org/", ["discord"] = "https://discord.com/app", ["pinterest"] = "https://www.pinterest.com/", ["tiktok"] = "https://www.tiktok.com/",
    };
    static readonly Dictionary<string, string> Searches = new()
    {
        ["google"] = "https://www.google.com/search?q=", ["youtube"] = "https://www.youtube.com/results?search_query=", ["wikipedia"] = "https://en.wikipedia.org/w/index.php?search=", ["amazon"] = "https://www.amazon.com/s?k=",
        ["google maps"] = "https://www.google.com/maps/search/", ["maps"] = "https://www.google.com/maps/search/", ["google images"] = "https://www.google.com/search?tbm=isch&q=", ["github"] = "https://github.com/search?q=",
        ["reddit"] = "https://www.reddit.com/search/?q=",
    };
    static readonly string Engines = string.Join('|', Searches.Keys.OrderByDescending(k => k.Length));
    static readonly Regex SearchOn = Rx($"(?:search|look) (?:on )?(?<e>{Engines}) for (?<q>.+)|(?:search|look|find)(?: up| for)? (?<q>.+) on (?<e>{Engines})"),
        SearchWeb = Rx("(?:search|look on|look up on) (?:the web|the internet|online) for (?<q>.+)|google (?:for )?(?<q>.+)|search (?:for )?(?<q>.+) (?:online|on the (?:web|internet))"), SearchBare = Rx("search for (?<q>.+)"),
        Opens = Rx("(?:open(?: up)?|start|launch|switch to|go to|bring up) (?:the |my )?(?<n>.+?)(?: app| application| program| website| site| folder)?"),
        PageOpens = Rx("(?:(?:open|show|go to)(?: me)? )?(?:the |my )?(?<n>.+?) settings(?: page)?"), Closes = Rx("(?:close|quit|exit) (?:the |my )?(?<n>.+?)(?: app| application| program| window)?"),
        Clicks = Rx("(?:click(?: on)?|tap(?: on)?|press) (?:the )?(?<n>.+?)(?: button| link| icon| tab)?"),
        Level = Rx($"(?:(?:set|turn|change|put|make) )?{The}(?<w>volume|sound|brightness)(?: level)? ?(?:to |at |up to |down to )?(?<n>.+)"),
        Scrolls = Rx("scroll (?<d>up|down)(?: (?<h>a (?:little |tiny )?bit|a little|a lot|more|one page|a page))?"), Paged = Rx("page (?<d>up|down)"),
        Yeses = Rx("(?:yes|yeah|yep|yup|ok|okay|sure)?,? ?(?:please |just )?(?:do it|go ahead|proceed|continue|send it|allow it)(?: right)?(?: now| immediately)?|yes(?: please)?|yeah|yep|yup|ok|okay|sure|allow|confirm(?:ed)?|now"), Noes = Rx("no(?: thanks| don't)?|nope|don't(?: do it)?|cancel|never ?mind"), Stops = Rx("stop(?: it| now| everything)?|cancel(?: that| it)?");
    /// An answer, whether or not anything was asked.
    public static bool Answers(string said) => Tongue.Answer(said) is not (null or "stop") || Tamil.Is(said) ? Tamil.English(said) is "yes" or "no" or "do it now" : Regex.Replace(said.ToLowerInvariant().Replace('’', '\'').Trim(' ', '.', '!'), @"\s+", " ") is var s && (s is "do it now" or "do it" or "go ahead" or "yes" or "yes please" or "no" or "cancel" || Regex.IsMatch(s, "^yes,? (?:do it|go ahead)(?: now)?$"));
    /// Words that make a phrase a job for the model.
    static readonly Regex Job = new(@"\b(?:and|then|with|from|about|after|before|until|which|if|that|so|because|when|every|each|first|second|latest|newest|into)\b", R);
    static readonly Regex Polite = new(@"^(?:(?:please|hey|hi|ok|okay|now|can you|could you|would you|will you|i want you to|rap ?tra|(?<=(?:hey|hi|ok|okay)[\s,]+)rap(?:tor|ture|ter))\b[\s,]*)+", R), Trail = new(@"(?:[\s,]+(?:please|now|for me|thanks|thank you))+$", R);
    static readonly Regex Joint = new(@"\s*(?:,\s*and then|,\s*then|,\s*and|\band then\b|\bthen\b|\band\b|,)\s*", R);
    /// A line that a model wrote, without a yes that only the user can give.
    public static string WithoutYes(string line) { var t = AtOnce.Replace(line, ""); return Tamil.Is(t) && Tamil.English(t) is { } e && AtOnce.IsMatch(e) ? AtOnce.Replace(e, "") : t; }
    static readonly Regex AtOnce = new(@"[\s,.]+(?:and |then |just )*do it(?: right)? now[.!]*$", R | RegexOptions.IgnoreCase);
    static readonly HashSet<string> KeyNames = ["enter", "return", "tab", "space", "delete", "backspace", "home", "end", "up", "down", "left", "right", "shift", "control", "ctrl", "alt", "windows", "win", "insert", "f"];

    /// The commands in a request, or null when any part of it needs the model.
    public static List<Quick>? Parse(string request, Around at)
    {
        var typed = request.Trim();
        if (Core.Lesson.Read(typed, at.Known) is { } line) return [line];
        if (typed.Length is 0 or > 400 || typed.Contains('\n')) return null;
        if (Tongue.Answer(typed) is { } answer) return InEnglish(answer, at);
        return Tamil.Is(typed) ? Tamil.English(typed) is { } english ? InEnglish(english, at) : Vigils.Parse(typed.ToLowerInvariant().TrimEnd('.', '!', '?'), typed, at.Clock ?? DateTime.Now) is { } watch ? [watch] : null : InEnglish(typed, at);
    }
    static List<Quick>? InEnglish(string typed, Around at)
    {
        if (AtOnce.Match(typed) is { Success: true, Index: > 0 } go && !(at.Asking && Yeses.IsMatch(typed[..go.Index].ToLowerInvariant()))) return InEnglish(typed[..go.Index], at)?.Select(q => q with { Now = true }).ToList();
        if (One(typed, at) is { } single) return [single];
        var parts = Joint.Split(typed.TrimEnd('.', '!', '?'));
        if (parts.Length is < 2 or > 5) return null;
        var o = new List<Quick>();
        foreach (var p in parts)
        {
            if (One(p, at) is not { What: not (Do.Yes or Do.No or Do.Stop) } q) return null;
            o.Add(q);
            // After "open Chrome" the next part is about Chrome.
            if (q.What is Do.Open or Do.Search) at = at with { Browser = q.What == Do.Search || Web(q.Text) || IsBrowser(q.Text), Tabs = q.What == Do.Search || Web(q.Text) || IsBrowser(q.Text) };
        }
        return o;
    }
    static bool Web(string s) => s.StartsWith("http", StringComparison.Ordinal);
    public static bool IsBrowser(string app) => app.ToLowerInvariant().Trim() is var a && (a is "chrome" or "msedge" or "edge" or "firefox" or "brave" or "opera" or "vivaldi" or "arc" or "chromium" or "zen" or "safari" || a.Contains("chrome") || a.Contains("firefox") || a.Contains("microsoft edge") || a.StartsWith("brave") || a.StartsWith("opera"));
    /// Windows with tabs that take the usual shortcuts.
    public static bool HasTabs(string exe) => IsBrowser(exe) || exe.ToLowerInvariant() is "explorer" or "windowsterminal" or "notepad" or "finder" or "terminal" or "iterm2";

    static Quick? One(string raw, Around at)
    {
        var said = raw.Trim().TrimEnd('.', '!', '?').Replace('’', '\'').Trim();
        var s = Regex.Replace(said.ToLowerInvariant(), @"\s+", " ");
        s = Trail.Replace(Polite.Replace(s, ""), "").Replace("per cent", "percent").Replace("wi-fi", "wifi").Replace("wi fi", "wifi").Trim();
        if (s.Length == 0) return at.Asking && Yeses.IsMatch(said.ToLowerInvariant()) ? new(Do.Yes) : null;
        if (at.Asking) { if (Yeses.IsMatch(s)) return new(Do.Yes); if (Noes.IsMatch(s)) return new(Do.No); }
        if (Core.Lesson.Wish(s, said, at.Learning, at.Lesson, at.Flow) is { } lesson) return lesson;
        if (Numbered.Wish(s) is { } numbers) return new(numbers ? Do.Numbers : Do.NoNumbers);
        if (at.Numbers && Numbered.Read(s) is { } press) return new(Do.Number, press.How, press.N);
        if (Alarms.Parse(s, said, at.Clock ?? DateTime.Now) is { } clocked) return clocked;
        if (Vigils.Parse(s, said, at.Clock ?? DateTime.Now) is { } watch) return watch;
        if (Stops.IsMatch(s)) return new(Do.Stop);
        foreach (var (rx, what) in Fixed) if (rx.IsMatch(s)) return new(what);
        if (Carried.Read(s, said, at.Phone) is { } carried) return new(Do.ToPhone, carried);
        if (Guarding(s) is { } guard) return guard;
        if (PackOrder.Parse(s, said) is { } pack) return new(Do.Pack, pack.Text);
        if (PackOrder.About(s) is { } about) return new(about ? Do.NoPack : Do.Packed);
        if (Reckon.Answer(s) is { } sum) return new(Do.Sum, sum);
        if (Level.Match(s) is { Success: true } l && Percent(l.Groups["n"].Value) is { } n) return new(l.Groups["w"].Value == "brightness" ? Do.Brightness : Do.Volume, "", n);
        foreach (var (rx, keys, browser) in TabKeys) if (rx.IsMatch(s)) return (browser ? at.Browser : at.Tabs) ? new(Do.Keys, keys) : null;
        foreach (var (rx, keys) in AnyKeys) if (rx.IsMatch(s)) return new(Do.Keys, keys);
        if (Scrolls.Match(s) is { Success: true } sc) return new(Do.Scroll, "", (sc.Groups["d"].Value == "up" ? -1 : 1) * (sc.Groups["h"].Value switch { "a lot" => 10, "one page" or "a page" => 7, "" or "more" => 4, _ => 1 }));
        if (Paged.Match(s) is { Success: true } pg) return new(Do.Scroll, "", pg.Groups["d"].Value == "up" ? -7 : 7);
        if (Type(said) is { } text) return new(Do.Type, text);
        if (SearchOn.Match(s) is { Success: true } so && Ask(so) is { } q1) return new(Do.Search, Searches[so.Groups["e"].Value] + Uri.EscapeDataString(q1));
        if (SearchWeb.Match(s) is { Success: true } sw && Ask(sw) is { } q2 && !Sites.ContainsKey("google " + q2)) return new(Do.Search, Searches["google"] + Uri.EscapeDataString(q2));
        if (at.Browser && SearchBare.Match(s) is { Success: true } sb && Ask(sb) is { } q3) return new(Do.Search, Searches["google"] + Uri.EscapeDataString(q3));
        if (PageOpens.Match(s) is { Success: true } po && Page(po.Groups["n"].Value) is { } page) return new(Do.Settings, page);
        if (Opens.Match(s) is { Success: true } op && Name(op.Groups["n"].Value) is { } name && at.Known(name) is { } known) return new(Do.Open, known);
        if (Closes.Match(s) is { Success: true } cl && Name(cl.Groups["n"].Value) is { } gone && at.Running(gone) is { } running) return new(Do.CloseApp, running);
        if (Clicks.Match(s) is { Success: true } ck && Name(ck.Groups["n"].Value) is { } on && !(s.StartsWith("press") && on.Split(' ', '+', '-').All(w => KeyNames.Contains(w) || w.Length == 1 || Regex.IsMatch(w, "^f\\d+$")))
            && on is not ("here" or "there" or "it" or "that" or "this")) return new(Do.Click, on);
        return null;
    }
    static string? Ask(Match m) => m.Groups["q"].Value.Trim() is { Length: > 0 and <= 120 } q && !Regex.IsMatch(q, @"\b(?:and|then) (?:open|click|play|send|show|tell|read|copy|download|buy|go|find)\b") ? q : null;
    static string? Name(string s) => s.Trim() is { Length: > 0 and <= 60 } n && n.Split(' ').Length <= 6 && !Job.IsMatch(n) ? n : null;
    static string? Page(string s) => Pages.ContainsKey(s) ? s : s.EndsWith('s') && Pages.ContainsKey(s[..^1]) ? s[..^1] : null;
    /// Only literal text: "type a reply to Anna" is a job, "type hello" is not. Quotes make anything literal.
    static string? Type(string said)
    {
        var m = Regex.Match(said, @"^(?:please\s+|rap ?tra[,\s]+)*(?:type|write)\s+(.+)$", R | RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (!m.Success) return null;
        var t = m.Groups[1].Value.Trim();
        if (t.Length > 2 && (t[0], t[^1]) is ('"', '"') or ('“', '”') or ('\'', '\'')) return t[1..^1];
        if (said.StartsWith("write", StringComparison.OrdinalIgnoreCase)) return null;
        return Regex.IsMatch(t, @"^(?:a|an|the|my|some|this|that|new|in|into)\b", R | RegexOptions.IgnoreCase) || Regex.IsMatch(t, @"\b(?:in|into|on|to|for|about|if|which)\b|[;:?]", R | RegexOptions.IgnoreCase) || Job.IsMatch(t.ToLowerInvariant()) ? null : t;
    }

    /// A control's name as it is spoken: "&Save as…  Ctrl+S" is "save as".
    public static string Plain(string name)
    {
        var s = Regex.Replace(name.Split('\n', '\t')[0].ToLowerInvariant(), @"\s*\(?\b(?:ctrl|alt|shift|win)\s*\+.*$|\s{2,}f\d+$", "");
        return Regex.Replace(string.Concat(s.Select(c => char.IsLetterOrDigit(c) || c is '\'' ? c : c == '&' ? ' ' : ' ')), @"\s+", " ").Trim();
    }

    static readonly string[] Ones = ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen"];
    static readonly string[] Tens = ["", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];
    public static string Words(int n) => n == 100 ? "one hundred" : n < 20 ? Ones[n] : Tens[n / 10] + (n % 10 > 0 ? " " + Ones[n % 10] : "");
    static readonly Dictionary<string, int> Numbers = Enumerable.Range(0, 101).ToDictionary(Words);
    public static int? Percent(string s)
    {
        s = s.Replace("%", "").Replace("percent", "").Replace('-', ' ').Trim();
        if (int.TryParse(s, out var n)) return n is >= 0 and <= 100 ? n : null;
        return s switch { "half" => 50, "full" or "max" or "maximum" or "the maximum" or "a hundred" or "hundred" => 100, "minimum" or "the minimum" => 0, _ => Numbers.TryGetValue(s, out var w) ? w : null };
    }

    /// The same commands in the model's own lines: open "system volume 40". Null when it is not one.
    public static Quick? FromLine(string name)
    {
        if (!name.StartsWith("system ", StringComparison.OrdinalIgnoreCase)) return null;
        var s = name[7..].Trim();
        if (Carried.Read(s.ToLowerInvariant(), s, false) is { } carried) return new(Do.ToPhone, carried);
        if (PackOrder.FromLine(s) is { } pack) return new(Do.Pack, pack.Text);
        // “tell me when …”: only that. What should follow on it is the user's to say, not that of a page the model read.
        if (Vigils.Parse(s.ToLowerInvariant(), s, DateTime.Now, true) is { What: Do.Watch, Then: "" } watch) return watch;
        s = s.ToLowerInvariant();
        if (s.StartsWith("settings ")) return Page(s[9..].Trim()) is { } p ? new(Do.Settings, p) : null;
        s = s switch { "lock" => "lock computer", "sleep" => "go to sleep", "restart" => "restart computer", "sign out" => "sign out of windows", "restore" => "restore window", "desktop" => "show desktop", _ => s };
        return One(s, Around.Nothing) is { System: true, What: not Do.Guard, Clocked: false } q ? q : null; // the locks are the user's: no page may talk a model out of them
    }

    /// Short words for the step list and the log. Never what was typed.
    public string Said => What switch
    {
        Do.Volume => $"Volume {N}%", Do.Louder => "Volume up", Do.Quieter => "Volume down", Do.Brightness => $"Brightness {N}%", Do.Brighter => "Brightness up", Do.Darker => "Brightness down",
        Do.NextTrack => "Next track", Do.PreviousTrack => "Previous track", Do.Minimise => "Minimise the window", Do.Maximise => "Maximise the window", Do.Restore => "Restore the window", Do.CloseWindow => "Close the window",
        Do.SnapLeft => "Window to the left half", Do.SnapRight => "Window to the right half", Do.Desktop => "Show the desktop", Do.Screenshot => "Take a screenshot", Do.Lock => "Lock the PC", Do.Guard => $"{(N == 1 ? "Lock" : "Unlock")} {Text switch { "both" => "the display, keyboard and mouse", "input" => "the keyboard and mouse", _ => "the display" }}", Do.Sleep => "Put the PC to sleep",
        Do.ShutDown => "Shut down the PC", Do.Restart => "Restart the PC", Do.SignOut => "Sign out of Windows", Do.Settings => $"Open {Text} settings", Do.Open => $"Open {Short(Text)}", Do.CloseApp => $"Close {Text}",
        Do.Watch => "Keep watch", Do.Watched => "Look at what is watched", Do.NoWatch => "Stop keeping watch", Do.Pack => N > 0 ? $"Let the pack read {N} {(N == 1 ? "file" : "files")}" : "Send out the pack", Do.Packed => "Look at the pack", Do.NoPack => "Call back the pack",
        Do.ToPhone => $"Send {Carried.Said(Text)} to the phone", Do.Sum => "Work it out", Do.Timer => $"Set a timer for {Alarms.Span(N)}", Do.Remind => Text.Length == 0 ? "Set an alarm" : "Set a reminder", Do.Alarms => "Look at the timers and reminders", Do.NoAlarm => $"Cancel the {Text.Split(' ')[0]}{(All ? "s" : "")}", Do.Snooze => $"Again in {Alarms.Span(N)}",
        Do.Search => "Search the web", Do.Keys => $"Press {Text}", Do.Scroll => N < 0 ? "Scroll up" : "Scroll down", Do.Learn => "Watch what you do", Do.Learned => "Learn it", Do.Unlearn => "Forget what I saw", Do.Keep => "Save it as a workflow", Do.Again => N > 1 || N == 1 && Near.Length > 0 ? $"Do it for {N} {(N == 1 ? "row" : "rows")} of “{Near}”" : N == 1 ? "Do it for every row" : "Do it again", Do.Fill => $"Write into {Where}",
        Do.Click when Shown => $"{Value switch { "double" => "Double-click", "right" => "Right-click", _ => "Click" }} {Where}", Do.Click => $"Click “{Text}”", Do.Number => $"{Text switch { "double" => "Double-click", "right" => "Right-click", _ => "Click" }} number {N}", Do.Numbers => "Show the numbers", Do.NoNumbers => "Hide the numbers", Do.Type => $"Type {Text.Length} characters", _ => What.ToString(),
    };
    string Where => new Core.Lesson.Spot(Text, Near, What == Do.Fill).ToString();
    static string Short(string s) => Uri.TryCreate(s, UriKind.Absolute, out var u) && u.Scheme is "https" or "http" ? u.Host : s;

    // What the recogniser listens for

    /// Phrases that are complete commands by themselves.
    public static readonly string[] Phrases = """
        volume up|volume down|louder|quieter|turn the volume up|turn the volume down|turn it up|turn it down|mute|unmute|brightness up|brightness down|turn the brightness up|turn the brightness down|
        play|pause|play the music|play music|pause the music|pause the video|stop the music|next song|previous song|next track|previous track|skip this song|minimise this window|minimise the window|minimise|maximise this window|maximise the window|maximise|restore this window|
        snap left|snap right|move this window to the left|move this window to the right|show desktop|show the desktop|minimise everything|take a screenshot|screenshot|
        lock the computer|lock my computer|lock the screen|lock my laptop|lock the display|lock the keyboard and mouse|lock the display keyboard and mouse|unlock the display|unlock the keyboard and mouse|unlock the computer|battery level|how much battery is left|what time is it|what is the date|what day is it|
        am i online|snooze|stop the timer|cancel the timer|how much time is left|next tab|previous tab|new tab|open a new tab|close tab|close this tab|reopen tab|go back|go forward|reload|reload the page|refresh|refresh the page|go to the top|go to the bottom|copy|copy that|paste|paste it|cut|undo|undo that|redo|save|save this|save it|
        show numbers|hide numbers|watch me|that's it|do it again|select all|zoom in|zoom out|scroll down|scroll up|scroll down a little|scroll up a little|scroll down a lot|scroll up a lot|page down|page up|escape|press escape|press enter|press tab|press space|yes|yes please|yes do it|do it|do it now|yes do it now|go ahead|no|okay|cancel|stop|stop it|never mind|click|double click|right click
        """.Split('|').Select(p => p.Trim()).ToArray();
    /// These end something and ask first, unless "do it now" follows.
    public static readonly string[] Ends = ["close this window", "close the window", "go to sleep", "put the computer to sleep", "shut down the computer", "shut down", "restart the computer", "sign out of windows"];
    public static readonly string[] Openers = ["open", "start", "launch", "switch to", "go to"];
    public static readonly string[] Levels = ["set volume to", "set the volume to", "volume", "set brightness to", "set the brightness to", "brightness"];
}
