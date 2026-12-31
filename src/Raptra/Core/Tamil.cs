using System.Text;
using System.Text.RegularExpressions;

namespace Raptra.Core;

/// Commands in Tamil, as people say them, often mixed with English words, and typed in Tamil or in Latin letters. Each is
/// put into the English command it means; anything that does not fit completely goes to the model, which knows Tamil.
public static class Tamil
{
    const RegexOptions R = RegexOptions.CultureInvariant;
    static Regex Rx(string s) => new($"^(?:{s})$", R);

    /// Written with Tamil letters, or with the Latin spelling of a Tamil verb.
    public static bool Is(string s) => s.Any(c => c is >= '\u0B80' and <= '\u0BFF') || s.ToLowerInvariant().Split(' ', ',', '.').Any(w => Verbs.Contains(w));
    static readonly HashSet<string> Verbs = [.. "pannu panu pannunga panunga pannidu moodu mudu thira thirakkavum vai vei vechidu podu thedu niruthu nirutthu azhuthu amukku anuppu anupu anuppunga seiyyu seyyu venam vendam vendaam paaru mudinjidhu mudinjuthu mudinjichu marupadiyum thirumba ovvoru ippove ippave ippovey aama aamaa aamam aduthu adutha keezha keela thodaru".Split(' ')];

    static readonly Dictionary<string, string> Latin = new()
    {
        ["pannu"] = "பண்ணு", ["panu"] = "பண்ணு", ["pannunga"] = "பண்ணு", ["panunga"] = "பண்ணு", ["pannidu"] = "பண்ணு", ["moodu"] = "மூடு", ["mudu"] = "மூடு", ["thira"] = "திற", ["vai"] = "வை", ["vei"] = "வை", ["vechidu"] = "வை", ["podu"] = "போடு",
        ["thedu"] = "தேடு", ["niruthu"] = "நிறுத்து", ["nirutthu"] = "நிறுத்து", ["azhuthu"] = "அழுத்து", ["amukku"] = "அழுத்து", ["seiyyu"] = "பண்ணு", ["seyyu"] = "பண்ணு", ["venam"] = "வேண்டாம்", ["vendam"] = "வேண்டாம்", ["vendaam"] = "வேண்டாம்",
        ["anuppu"] = "அனுப்பு", ["anupu"] = "அனுப்பு", ["anuppunga"] = "அனுப்பு", ["idha"] = "இதை", ["itha"] = "இதை", ["ithai"] = "இதை", ["idhai"] = "இதை", ["ippove"] = "இப்பவே", ["ippave"] = "இப்பவே", ["ippovey"] = "இப்பவே", ["aama"] = "ஆமா", ["aamaa"] = "ஆமா", ["aamam"] = "ஆமா", ["aduthu"] = "அடுத்த", ["adutha"] = "அடுத்த", ["keezha"] = "கீழே", ["keela"] = "கீழே", ["mela"] = "மேலே", ["po"] = "போ",
        ["thodaru"] = "தொடர்", ["paattu"] = "பாட்டு", ["pattu"] = "பாட்டு", ["pudhu"] = "புது", ["puthu"] = "புது", ["kurai"] = "குறை", ["yethu"] = "ஏத்து", ["ethu"] = "ஏத்து", ["yaethu"] = "ஏத்து", ["kaattu"] = "காட்டு", ["paaru"] = "பாரு", ["mudinjidhu"] = "முடிஞ்சுது", ["mudinjuthu"] = "முடிஞ்சுது", ["mudinjichu"] = "முடிஞ்சுது", ["marupadiyum"] = "மறுபடியும்", ["thirumba"] = "திரும்ப", ["ovvoru"] = "ஒவ்வொரு", ["varisaikkum"] = "வரிசைக்கும்", ["naan"] = "நான்", ["panradha"] = "பண்றதை", ["pandradha"] = "பண்றதை", ["seiradha"] = "செய்றதை", ["kattu"] = "காட்டு", ["kammi"] = "கம்மி", ["jaasthi"] = "ஜாஸ்தி", ["jasthi"] = "ஜாஸ்தி", ["adhigam"] = "அதிகம்", ["eduthu"] = "எடு", ["edu"] = "எடு",
    };

    /// English words the way they are written in Tamil.
    static readonly (string English, string Tamil)[] Loans =
    [
        ("notepad", "நோட்பேட்|நோட்பேடு|நோட் பேட்"), ("chrome", "குரோம்|க்ரோம்"), ("youtube", "யூடியூப்|யூட்யூப்|யூ டியூப்"), ("whatsapp", "வாட்ஸ்அப்|வாட்ஸப்|வாட்சப்|வாட்ஸ் அப்|வாட்ஸ்ஆப்"), ("gmail", "ஜிமெயில்|ஜீமெயில்|ஜி மெயில்"),
        ("google maps", "கூகுள் மேப்ஸ்|கூகுள் மேப்|கூகிள் மேப்ஸ்|கூகிள் மேப்"), ("google", "கூகுள்|கூகிள்"), ("calculator", "கால்குலேட்டர்"), ("paint", "பெயிண்ட்|பெய்ன்ட்"), ("settings", "செட்டிங்ஸ்|செட்டிங்"), ("excel", "எக்ஸெல்|எக்செல்"), ("word", "வேர்ட்|வேர்டு"),
        ("edge", "எட்ஜ்"), ("spotify", "ஸ்பாட்டிஃபை|ஸ்பாட்டிபை|ஸ்பாடிஃபை"), ("facebook", "பேஸ்புக்|ஃபேஸ்புக்"), ("instagram", "இன்ஸ்டாகிராம்|இன்ஸ்டா"), ("file explorer", "ஃபைல் எக்ஸ்ப்ளோரர்|பைல் எக்ஸ்ப்ளோரர்|பைல் எக்ஸ்புளோரர்"), ("downloads", "டவுன்லோட்ஸ்|டவுன்லோட்"),
        ("documents", "டாக்குமெண்ட்ஸ்|டாக்குமென்ட்ஸ்"), ("camera", "கேமரா"), ("telegram", "டெலிகிராம்"), ("netflix", "நெட்ஃபிளிக்ஸ்|நெட்பிளிக்ஸ்"), ("amazon", "அமேசான்"), ("outlook", "அவுட்லுக்"), ("bluetooth", "ப்ளூடூத்|புளூடூத்"), ("wifi", "வைஃபை|வைபை|வை ஃபை"),
        ("send", "சென்ட்"), ("ok", "ஓகே|ஓக்கே"), ("cancel", "கேன்சல்"), ("next", "நெக்ஸ்ட்"), ("submit", "சப்மிட்"), ("login", "லாகின்"), ("tab", "டேப்|டாப்"), ("volume", "வால்யூம்|வால்யும்|வாலியூம்"), ("sound", "சவுண்ட்|சவுண்டு"), ("brightness", "பிரைட்னஸ்|பிரைட்னெஸ்|ப்ரைட்னஸ்"),
        ("open", "ஓபன்|ஓப்பன்"), ("close", "க்ளோஸ்|குளோஸ்|கிளோஸ்"), ("search", "சர்ச்|செர்ச்"), ("click", "கிளிக்|க்ளிக்"), ("type", "டைப்"), ("scroll", "ஸ்க்ரோல்|ஸ்குரோல்"), ("start", "ஸ்டார்ட்"), ("play", "ப்ளே|பிளே"), ("pause", "பாஸ்"), ("stop", "ஸ்டாப்"),
        ("mute", "மியூட்|ம்யூட்"), ("unmute", "அன்மியூட்|அன்ம்யூட்"), ("copy", "காப்பி|காபி"), ("paste", "பேஸ்ட்"), ("save", "சேவ்"), ("undo", "அன்டூ|அண்டூ"), ("select", "செலக்ட்"), ("enter", "என்டர்|எண்டர்"), ("lock", "லாக்"), ("shut down", "ஷட்டவுன்|ஷட் டவுன்|ஷட்டௌன்"),
        ("restart", "ரீஸ்டார்ட்|ரீ ஸ்டார்ட்"), ("sleep", "ஸ்லீப்"), ("off", "ஆஃப்|ஆப்"), ("on", "ஆன்"), ("display", "டிஸ்ப்ளே|டிஸ்பிளே|டிஸ்ப்ளை"), ("keyboard", "கீபோர்ட்|கீபோர்டு|கீ போர்ட்|கீ போர்டு"), ("mouse", "மவுஸ்|மௌஸ்"), ("unlock", "அன்லாக்|அன் லாக்"), ("window", "விண்டோ"), ("minimise", "மினிமைஸ்"), ("maximise", "மேக்ஸிமைஸ்|மேக்சிமைஸ்"), ("desktop", "டெஸ்க்டாப்"), ("screenshot", "ஸ்கிரீன்ஷாட்|ஸ்க்ரீன்ஷாட்|ஸ்கிரீன் ஷாட்"),
        ("battery", "பேட்டரி|பாட்டரி"), ("seal", "சீல்"), ("unseal", "அன்சீல்"), ("time", "டைம்"), ("timer", "டைமர்|டைம்மர்"), ("alarm", "அலாரம்|அலாரத்தை|அலாரத்த"), ("minutes", "மினிட்ஸ்|மினிட்"), ("seconds", "செகண்ட்ஸ்|செகண்ட்|செகன்ட்"), ("reminder", "ரிமைண்டர்|ரிமைண்டர்ஸ்"), ("remind", "ரிமைண்ட்"), ("date", "டேட்"), ("computer", "கம்ப்யூட்டர்|கணினி|லேப்டாப்|சிஸ்டம்|பிசி"), ("video", "வீடியோ"), ("song", "பாட்டு|பாடல்|சாங்"), ("refresh", "ரிஃப்ரெஷ்|ரெப்ரெஷ்|ரிப்ரெஷ்"), ("increase", "இன்க்ரீஸ்"), ("decrease", "டிக்ரீஸ்"),
        ("page", "பேஜ்"), ("workflow", "ஒர்க்ஃப்ளோ|வொர்க்ஃப்ளோ|ஒர்க்ப்ளோ|ஒர்க் ஃப்ளோ"), ("run", "ரன்"),
    ];
    static readonly (Regex Rx, string English)[] Loan = [.. Loans.SelectMany(l => l.Tamil.Split('|').Select(t => (T: t, l.English))).OrderByDescending(x => x.T.Length)
        .Select(x => (new Regex($@"(?<![\u0B80-\u0BFF]){Stem(x.T)}(?<e>[\u0BBE-\u0BCD]?[\u0B80-\u0BFF]*)(?![\u0B80-\u0BFF])", R), x.English))];
    /// A word that ends in a consonant takes the vowel of its ending: நோட்பேட் + ஐ = நோட்பேடை / நோட்பேட்டை.
    static string Stem(string t) => t[^1] is '\u0BCD' or '\u0BC1' ? Regex.Escape(t[..^1]) : Regex.Escape(t);

    /// The endings that say "it" and "to it" change nothing here. In the place where something is: kept as "@".
    static readonly Regex In = new(@"^\u0BCD?(?:ட்)?(?:\u0BCD?ல|\u0BBF?ல்|\u0BBFல|லே?|யில்|யில|\u0BCDல|ுல|ல|இல்)$", R), Of = new(@"^(?:\u0BCD|\u0BC1)?(?:[\u0B95-\u0BB9]?\u0BC8|ஐ|[\u0B95-\u0BB9]\u0BCD[\u0B95-\u0BB9]\u0BC8|க்கு)?$", R);

    /// The words with their polite endings gone and English words in English letters. "@" stands for "in" or "on".
    internal static string Plain(string said)
    {
        var s = said.Normalize(NormalizationForm.FormC).ToLowerInvariant().Trim(' ', '.', '!', '?', ',');
        s = Regex.Replace(s, @"[\s\u200b-\u200d]+", " ");
        s = Regex.Replace(s, "[a-z]+", m => Latin.GetValueOrDefault(m.Value, m.Value));
        foreach (var (rx, english) in Loan)
            s = rx.Replace(s, m => m.Groups["e"].Value is var e && Of.IsMatch(e) ? english : In.IsMatch(e) ? english + " @" : m.Value);
        s = Regex.Replace(s, @"(?<=^|\s)([a-z]+)(?:-?ல|-?ல்| ல| la)(?=\s|$)", "$1 @"); // youtubeல
        s = Regex.Replace(s, @"(?<=^|\s)([a-z0-9%]+)-?(?:ஐ|யை|க்கு|ஆ)(?=\s|$)", "$1");
        s = Regex.Replace(s, @"(?<=^|\s)(?:பண்ணுங்க(?:ள்)?|பண்ணவும்|பண்ணிடு(?:ங்க)?|பண்ணுடா|பண்ணும்மா|செய்(?:யவும்|யுங்க(?:ள்)?)?|பண்ண)(?=\s|$)", "பண்ணு");
        s = Regex.Replace(s, @"(?<=^|\s)(?:வைக்கவும்|வைங்க|வச்சிடு|வெய்|செட் பண்ணு|மாத்து|மாற்று|ஆக்கு)(?=\s|$)", "வை");
        s = Regex.Replace(s, @"^(?:(?:ப்ளீஸ்|பிளீஸ்|தயவு ?செய்து|கொஞ்சம்|டேய்|ஹேய்|ஹே|raptra|இந்த|என்|என்னோட)[\s,]+)+|(?:[\s,]+(?:ப்ளீஸ்|பிளீஸ்|please))+$", "");
        return Regex.Replace(s, @"\s+", " ").Trim();
    }

    const string Up = "ஏத்து|ஏற்று|கூட்டு|அதிகமா|அதிகமாக்கு|அதிகப்படுத்து|அதிகம் பண்ணு|அதிகமா பண்ணு|அதிகமாக பண்ணு|ஜாஸ்தி பண்ணு|increase பண்ணு|அதிகமா வை", Down = "குறை|குறைக்கவும்|குறைச்சிடு|கம்மி பண்ணு|இறக்கு|decrease பண்ணு|கம்மியா பண்ணு|குறைவா வை", Sound = "volume|சத்தம்|சத்தத்தை|ஒலி|ஒலியை|sound",
        Open = "open பண்ணு|திற|திறக்கவும்|திறந்துடு|தொற|start பண்ணு|போ", Shut = "close பண்ணு|மூடு|மூடவும்|மூடிடு", Hit = "click பண்ணு|அழுத்து|அமுக்கு|தட்டு|கிளிக்", Look = "தேடு|தேடவும்|search பண்ணு|தேடி காட்டு";
    const string Two = "ரெண்டையும்|இரண்டையும்|ரெண்டும்|both", Hands = "(?:keyboard(?:யும்|ும்|,)?(?: and| மற்றும்)? mouse(?:யும்|ும்)?|keyboard|mouse)", Bolt = "lock(?: on)? பண்ணு|lock போடு|lock on|lock|பூட்டு|பூட்டவும்", Unbolt = "unlock(?: பண்ணு)?|lock off(?: பண்ணு)?|lock எடு|lock எடுத்துடு|lock திற|திற";
    static readonly (Regex Rx, string English)[] Table =
    [
        (Rx("ஆமா|ஆமாம்|ஆம்|சரி|சரி பண்ணு|ok|ok பண்ணு|பண்ணு"), "yes"), (Rx("(?:சரி |ஆமா |ஆமாம் )?(?:இப்பவே|இப்போவே|இப்போதே|உடனே|இப்ப|இப்போ) பண்ணு"), "do it now"), (Rx("வேண்டாம்|வேணாம்|இல்லை|இல்ல|cancel பண்ணு|விடு|பண்ணாதே|பண்ணாத"), "no"),
        (Rx("நிறுத்து|stop|stop பண்ணு|போதும்|நில்லு"), "stop"),
        (Rx($"(?:{Sound}) (?:{Up})"), "volume up"), (Rx($"(?:{Sound}) (?:{Down})"), "volume down"), (Rx($"brightness (?:{Up})|வெளிச்சத்தை (?:{Up})"), "brightness up"), (Rx($"brightness (?:{Down})|வெளிச்சத்தை (?:{Down})"), "brightness down"),
        (Rx("mute(?: பண்ணு)?|சத்தத்தை நிறுத்து"), "mute"), (Rx("unmute(?: பண்ணு)?"), "unmute"),
        (Rx("(?:song|video|மியூசிக்) ?(?:போடு|play பண்ணு)|play பண்ணு"), "play"), (Rx("(?:song|video|மியூசிக்) ?(?:நிறுத்து|pause பண்ணு)|pause பண்ணு"), "pause"), (Rx("(?:அடுத்த|next) song(?: போடு| play பண்ணு)?"), "next song"), (Rx("(?:முந்தைய|முன்னாடி|பழைய) song(?: போடு)?"), "previous song"),
        (Rx("(?:அடுத்த|next) tab(?: போ| காட்டு)?"), "next tab"), (Rx("(?:முந்தைய|முன்னாடி) tab(?: போ| காட்டு)?"), "previous tab"), (Rx("(?:புது|புதிய|new) tab(?: (?:open பண்ணு|திற))?"), "new tab"), (Rx($"tab (?:{Shut})"), "close tab"),
        (Rx("(?:பின்னாடி|பின்னால்|பின்னாலே|back) (?:போ|போகவும்)"), "go back"), (Rx("(?:முன்னாடி|forward) போ"), "go forward"), (Rx("(?:page )?refresh பண்ணு"), "refresh"),
        (Rx("(?:கீழே?|கீழ) (?:போ|scroll பண்ணு|இறக்கு|இறங்கு|வா)|scroll down பண்ணு"), "scroll down"), (Rx("(?:மேலே?|மேல) (?:போ|scroll பண்ணு|ஏத்து|ஏறு|வா)|scroll up பண்ணு"), "scroll up"),
        (Rx("window (?:minimise பண்ணு|சின்னதாக்கு|சிறிதாக்கு)|minimise பண்ணு"), "minimise this window"), (Rx("window (?:maximise பண்ணு|பெருசாக்கு|பெரிதாக்கு|பெருசு பண்ணு)|maximise பண்ணு"), "maximise this window"),
        (Rx($"window (?:{Shut})"), "close this window"), (Rx("desktop (?:காட்டு|போ)"), "show the desktop"), (Rx("(?:நான் )?(?:செய்யறதை|செய்றதை|செய்வதை|பண்றதை|பண்ணுறதை|செய்யுறதை)(?:ப்|க்)?(?: நல்லா)? (?:பாரு|பார்|கவனி|கத்துக்கோ|கற்றுக்கொள்)|என்னைப்? (?:பாரு|பார்|கவனி)"), "watch me"), (Rx("முடிஞ்சுது|முடிஞ்சது|முடிஞ்சிருச்சு|முடிந்தது|அவ்வளவுதான்"), "that's it"), (Rx("(?:அதை |இதை )?(?:மறுபடியும்|திரும்ப|திரும்பவும்|மீண்டும்)(?: (?:செய்|பண்ணு))?"), "do it again"), (Rx("(?:numbers?|நம்பர்|நம்பர்கள்|நம்பரை|நம்பர்களை|எண்கள்|எண்களை|எண்களைக்) (?:காட்டு|காட்டவும்|காமி|போடு)"), "show numbers"), (Rx("(?:numbers?|நம்பர்|நம்பர்கள்|நம்பரை|நம்பர்களை|எண்கள்|எண்களை) (?:மறை|எடு|எடுத்துடு|வேண்டாம்|நிறுத்து)"), "hide numbers"), (Rx("screenshot(?: (?:எடு|எடுக்கவும்|எடுத்துடு|பண்ணு))?"), "take a screenshot"),
        // The locks before "lock the computer": that one is Windows' own, and shuts the phone out, too.
        (Rx($"(?:{Two}|display,? (?:and |மற்றும் )?{Hands}|{Hands},? (?:and |மற்றும் )?display) (?:{Bolt})"), "lock both"), (Rx($"display (?:{Bolt})|display blur பண்ணு"), "lock the display"), (Rx($"{Hands} (?:{Bolt})"), "lock the keyboard and mouse"),
        (Rx($"(?:{Two}|display,? (?:and |மற்றும் )?{Hands}|{Hands},? (?:and |மற்றும் )?display|computer) (?:{Unbolt})|unlock(?: பண்ணு)?"), "unlock both"), (Rx($"display (?:{Unbolt})"), "unlock the display"), (Rx($"{Hands} (?:{Unbolt})"), "unlock the keyboard and mouse"),
        (Rx("(?:computer |pc )?seal (?:பண்ணு|வை|போடு)"), "seal the pc"), (Rx("(?:computer |pc )?(?:unseal பண்ணு|seal (?:எடு|திற|open பண்ணு))"), "unseal the pc"),
        (Rx("computer (?:lock பண்ணு|பூட்டு)|screen lock பண்ணு"), "lock the computer"), (Rx("computer (?:shut down பண்ணு|off பண்ணு|அணை|அணைச்சிடு)|shut down பண்ணு"), "shut down the computer"), (Rx("(?:computer )?restart பண்ணு"), "restart the computer"), (Rx("computer sleep(?: பண்ணு|ல போடு| @ போடு)?"), "go to sleep"),
        (Rx("battery (?:எவ்வளவு|எவ்ளோ|எத்தனை)(?: இருக்கு| இருக்கிறது| percent இருக்கு)?"), "battery level"), (Rx("(?:இப்போ |இப்ப )?(?:மணி|time) (?:என்ன|எத்தனை|என்னாச்சு)(?: ஆச்சு)?"), "what time is it"), (Rx("(?:இன்னைக்கு |இன்று )?(?:என்ன )?(?:தேதி|date)(?: என்ன)?"), "what is the date"),
        (Rx("copy பண்ணு"), "copy"), (Rx("paste பண்ணு"), "paste"), (Rx("save பண்ணு|சேமி|சேமிக்கவும்"), "save"), (Rx("undo பண்ணு"), "undo"), (Rx("(?:எல்லாத்தையும்|எல்லாவற்றையும்|எல்லாம்) select பண்ணு"), "select all"), (Rx($"enter(?: key)? (?:{Hit}|பண்ணு)"), "press enter"),
    ];
    static readonly Regex Rowed = Rx("(?:(?<t>.+?)(?: @|-?ல|-?ல்|-?இல்|வுல|வில்)? (?:இருக்கிற |இருக்க |உள்ள )?)?(?:ஒவ்வொரு|எல்லா) (?:வரிசைக்கும்|வரிசைகளுக்கும்|வரிக்கும்|row(?:s|க்கும்)?|ஆளுக்கும்|பேருக்கும்)(?: (?:இதை|அதை|இதையே|அதையே|இதே|அதே|இதே மாதிரி|அதே மாதிரி|இது மாதிரி))? பண்ணு"),
        Called = Rx("(?:இதுக்கு |இதற்கு |அதுக்கு |அதற்கு )(?<n>[^@]{2,40}?)(?:ன்னு|னு| என்று| என)? (?:பேர்|பேரு|பெயர்) (?:வை|கொடு)");
    static readonly Regex AtOnce = new(@"[\s,.]+(?:இப்பவே|இப்போவே|இப்போதே|உடனே) பண்ணு$", R),
        Level = Rx($"(?<w>{Sound}|brightness) (?<n>\\d{{1,3}}) ?(?:%|சதவீதம்|percent|பர்சென்ட்)?(?: @)?(?: (?:வை|பண்ணு|போடு))?"),
        On = Rx($"(?<e>youtube|google maps|google|amazon|நெட்|இன்டர்நெட்|ஆன்லைன்)(?:ல| @) (?<q>.+?) (?:{Look})"),
        Opens = Rx($"(?<n>.+?) (?:{Open})"), Closes = Rx($"(?<n>.+?) (?:{Shut})"), Clicks = Rx($"(?<n>.+?)(?: button| பட்டனை| பட்டன்)? (?:{Hit})"), Types = Rx(@"(?<t>.+?)(?:\s?-?(?:ன்னு|னு|என்று|என))? type பண்ணு");

    // “இந்த ஃபைலை என் போனுக்கு அனுப்பு”
    const string Goes = "(?:அனுப்பு|அனுப்புங்க|அனுப்பவும்|அனுப்பிடு|அனுப்பி விடு|அனுப்பி வை|அனுப்பி வைங்க|send பண்ணு|share பண்ணு|ஷேர் பண்ணு)";
    static readonly Regex Sends = Rx($"(?:(?<x>.+?) )?(?:என் |என்னோட |என்னுடைய |my |en |ennoda )?(?:போனுக்கு|ஃபோனுக்கு|போன்ல|ஃபோன்ல|போனில்|மொபைலுக்கு|மொபைல்ல|மொபைலில்|(?:phone|mobile)(?:-?க்கு|-?k?ku| k?ku| @| to)?)(?: (?<y>.+?))? {Goes}"),
        SendsMe = Rx($"(?:எனக்கு |enaku |enakku )(?<x>.+?) {Goes}|(?<x>.+?) (?:எனக்கு|enaku|enakku) {Goes}"),
        SentThis = Rx("|(?:இதை?|இத|அதை?|அத|இதெல்லாம்|(?:இந்த |அந்த )?(?:file|photo|video|pdf|document|படம்|படத்தை?|ஃபைல்|பைல்|ஃபைலை?|பைலை?|போட்டோ|போட்டோவை?|ஃபோட்டோ|ஃபோட்டோவை?|வீடியோ|வீடியோவை?|டாக்குமெண்ட்|டாக்குமெண்ட்டை?|டாக்குமெண்டை?))"),
        SentScreen = Rx("(?:ஒரு )?screenshot(?: எடுத்து| எடுத்து வச்சு)?|screen|திரையை?|ஸ்கிரீனை?"), SentCopy = Rx("(?:நான் )?copy (?:பண்ணதை?|பண்ணினதை|பண்ணத|செய்ததை)|clipboard"),
        SentNew = Rx("(?:கடைசி|கடைசியா|புது|புதிய|லேட்டஸ்ட்|latest|last)(?: எடுத்த| வந்த| பண்ண)? (?<k>download|photo|video|pdf|file|போட்டோ|போட்டோவை?|ஃபோட்டோவை?|படத்தை?|வீடியோவை?|டவுன்லோடை?|ஃபைலை?|பைலை?)"),
        SentName = Rx("(?<n>[a-z0-9][a-z0-9 ._-]*?)(?: (?:file|ஃபைலை?|பைலை?|ஃபைல்|பைல்|என்ற ஃபைலை?|னு இருக்க ஃபைலை?))?");
    /// What goes to the phone, in English. Null: a name in Tamil letters, or a job. The model knows those.
    static string? Sent(string what)
    {
        what = Regex.Replace(what.Trim(), "^(?:இந்த|அந்த|என்) ", "");
        if (SentThis.IsMatch(what)) return "this";
        if (SentScreen.IsMatch(what)) return "a screenshot";
        if (SentCopy.IsMatch(what)) return "the clipboard";
        if (SentNew.Match(what) is { Success: true } n) return "the newest " + (n.Groups["k"].Value is var k && k[0] < 128 ? k : k.StartsWith('ப') && k[1] == 'ை' || k.StartsWith('ஃ') && k[1] == 'ப' && k[2] == 'ை' ? "file" : k.StartsWith('வ') ? "video" : k.StartsWith('ட') ? "download" : "photo");
        return SentName.Match(what) is { Success: true } m && m.Groups["n"].Value.Trim() is { Length: > 1 } name ? (m.Length > m.Groups["n"].Length ? $"the file {name}" : name) : null;
    }

    static readonly Regex GoesOn = Rx("(?:மீதி|மீதியை|மீதிய|விட்ட இடத்துல இருந்து|விட்ட இடத்திலிருந்து|அந்த வேலையை|வேலையை|அதை)? ?(?:தொடர்|தொடரு|தொடரவும்|தொடருங்க|continue பண்ணு|கன்டின்யூ பண்ணு|முடி|முடிச்சிடு)");
    /// "Go on with it."
    public static bool Continues(string said) => GoesOn.IsMatch(Plain(said));

    /// The English command these words mean, or null.
    public static string? English(string said)
    {
        var s = Plain(said);
        if (s.Length == 0) return null;
        if (AtOnce.Match(s) is { Success: true, Index: > 0 } go && s[..go.Index] is not ("சரி" or "ஆமா" or "ஆமாம்")) return English(s[..go.Index]) is { } first ? first + ", do it now" : null;
        foreach (var (rx, e) in Table) if (rx.IsMatch(s)) return e;
        // “Contacts-ல ஒவ்வொரு வரிசைக்கும் இதை பண்ணு”
        if (Rowed.Match(s) is { Success: true } rw) return rw.Groups["t"].Value.Trim() is var t && Regex.IsMatch(t, "^(?:|இந்த |அந்த )(?:|table|டேபிள்|டேபிளி|sheet|excel|file|லிஸ்ட்|பட்டியல்)$") ? "do it for every row" : $"do it for every row in {(said.IndexOf(t, StringComparison.OrdinalIgnoreCase) is >= 0 and var i ? said.Substring(i, t.Length) : t)}";
        if (Called.Match(s) is { Success: true } ca) return $"call it {ca.Groups["n"].Value.Trim()}";
        // A number alone means something only while there are numbers to see.
        if (Counts.GetValueOrDefault(s) is { } count) return $"number {count}";
        if (Clocks(s) is { } clock) return clock;
        if (Sends.Match(s) is { Success: true } se && Sent(se.Groups["x"].Value + " " + se.Groups["y"].Value) is { } sent) return $"send {sent} to my phone";
        if (SendsMe.Match(s) is { Success: true } sm && Sent(sm.Groups["x"].Value) is { } mine) return $"send me {mine}";
        if (Level.Match(s) is { Success: true } l) return $"{(l.Groups["w"].Value == "brightness" ? "brightness" : "volume")} {l.Groups["n"].Value}";
        if (On.Match(s) is { Success: true } o && Words(o.Groups["q"].Value)) return $"search {(o.Groups["e"].Value is var e2 && e2[0] < 128 ? e2 : "google")} for {Asked(said, o.Groups["q"].Value)}";
        // The names of apps and buttons are English here. A name in Tamil letters is one the model has to look for.
        if (Opens.Match(s) is { Success: true } op && Latinised(op.Groups["n"].Value) is { } n1) return "open " + n1;
        if (Closes.Match(s) is { Success: true } cl && Latinised(cl.Groups["n"].Value) is { } n2) return "close " + n2;
        if (Types.Match(s) is { Success: true } ty && Literal(said) is { } text) return $"type \"{text}\"";
        if (Clicks.Match(s) is { Success: true } ck && ck.Groups["n"].Value is { Length: <= 40 } n3 && !n3.Contains('@') && n3.Split(' ').Length <= 3) return "click " + n3;
        return null;
    }
    // Timers and reminders: "10 நிமிடத்துக்கு டைமர் வை", "5 மணிக்கு அம்மாவுக்கு போன் பண்ண ஞாபகப்படுத்து"

    static readonly Dictionary<string, string> Counts = new()
    {
        ["ஒரு"] = "1", ["ஒன்னு"] = "1", ["ஒன்று"] = "1", ["ரெண்டு"] = "2", ["இரண்டு"] = "2", ["மூணு"] = "3", ["மூன்று"] = "3", ["நாலு"] = "4", ["நான்கு"] = "4", ["அஞ்சு"] = "5", ["ஐந்து"] = "5", ["ஆறு"] = "6", ["ஏழு"] = "7", ["எட்டு"] = "8", ["ஒன்பது"] = "9",
        ["பத்து"] = "10", ["பதினொன்று"] = "11", ["பன்னிரண்டு"] = "12", ["பதினைந்து"] = "15", ["பதினஞ்சு"] = "15", ["இருபது"] = "20", ["இருபத்தைந்து"] = "25", ["இருபத்தஞ்சு"] = "25", ["முப்பது"] = "30", ["நாற்பது"] = "40", ["நாப்பது"] = "40", ["நாற்பத்தைந்து"] = "45", ["நாப்பத்தஞ்சு"] = "45", ["ஐம்பது"] = "50", ["அம்பது"] = "50", ["அறுபது"] = "60",
    };
    const string Mins = "(?:நிமிடங்கள்|நிமிடங்களுக்கு|நிமிடத்துக்கு|நிமிடத்திற்கு|நிமிடத்தில்|நிமிடத்துல|நிமிடம்|நிமிஷத்துக்கு|நிமிஷத்துல|நிமிஷத்தில்|நிமிஷம்|minutes?(?: @|க்கு|ல)?)", Secs = "(?:விநாடிகள்|விநாடிக்கு|விநாடியில்|விநாடி|வினாடி|வினாடிக்கு|நொடிகள்|நொடிக்கு|நொடியில்|நொடி|seconds?(?: @|க்கு|ல)?)", Hrs = "(?:மணி ?நேரத்துக்கு|மணி ?நேரத்திற்கு|மணி ?நேரத்தில்|மணி ?நேரத்துல|மணி ?நேரம்)",
        Put = "(?:வை|போடு|போட்டுடு|set பண்ணு|start பண்ணு|on பண்ணு|ஆரம்பி|தொடங்கு)", Mind = "(?:ஞாபகப்படுத்து|ஞாபகபடுத்து|ஞாபகப்படுத்தவும்|நினைவுபடுத்து|நினைவூட்டு|ஞாபகம் பண்ணு|remind பண்ணு|சொல்லு)", Lasts = $"(?<n>\\d+|அரை) (?<u>{Mins}|{Secs}|{Hrs})";
    static readonly Regex Timer = Rx($"{Lasts} (?:ஒரு )?timer(?: {Put})?|timer {Lasts}(?: {Put})?"), TimeLeft = Rx("(?:timer(?: @)? )?(?:இன்னும் )?(?:எவ்வளவு|எவ்ளோ|எத்தனை) (?:நேரம்|நிமிடம்|நிமிஷம்|minutes) (?:இருக்கு|மீதி|மீதி இருக்கு|பாக்கி|பாக்கி இருக்கு)"),
        NoTimer = Rx("(?<k>timer|alarm|reminder) (?:நிறுத்து|cancel பண்ணு|stop பண்ணு|off பண்ணு|வேண்டாம்|எடுத்துடு|ரத்து செய்)"), MindIn = Rx($"{Lasts} (?:கழிச்சு |கழித்து )?(?<q>.+?) {Mind}"),
        MindAt = Rx($"(?<day>நாளைக்கு |நாளை |இன்னைக்கு |இன்று )?(?<part>காலையில |காலையில் |காலை |மதியம் |சாயங்காலம் |மாலை |மாலையில் |ராத்திரி |இரவு )?(?<h>\\d{{1,2}})(?:[:.](?<m>\\d{{2}}))? மணிக்கு (?:(?<q>.+?) {Mind}|(?<a>alarm)(?: {Put})?|(?<a>எழுப்பு|எழுப்பி விடு|எழுப்பிவிடு))");
    static string? Clocks(string s)
    {
        s = string.Join(' ', s.Split(' ').Select(w => Counts.GetValueOrDefault(w, w)));
        s = Regex.Replace(s, @"(\d)(?=[\u0B80-\u0BFF])", "$1 ");
        static string Span(Match m) => m.Groups["n"].Value is var n && n == "அரை" ? "30 minutes" : $"{n} {(Regex.IsMatch(m.Groups["u"].Value, $"^{Mins}$") ? "minutes" : Regex.IsMatch(m.Groups["u"].Value, $"^{Secs}$") ? "seconds" : "hours")}";
        if (Timer.Match(s) is { Success: true } t) return $"set a timer for {Span(t)}";
        if (TimeLeft.IsMatch(s)) return "how much time is left";
        if (NoTimer.Match(s) is { Success: true } o) return $"cancel the {o.Groups["k"].Value}";
        if (MindAt.Match(s) is { Success: true } a)
        {
            var part = a.Groups["part"].Value.Trim() switch { "" => "", "மதியம்" => " in the afternoon", "சாயங்காலம்" or "மாலை" or "மாலையில்" => " in the evening", "ராத்திரி" or "இரவு" => " at night", _ => " in the morning" };
            var at = $"{(a.Groups["day"].Value.StartsWith("நாள") ? "tomorrow " : "")}at {a.Groups["h"].Value}{(a.Groups["m"].Success ? ":" + a.Groups["m"].Value : "")}{part}";
            return a.Groups["a"].Success ? $"set an alarm for {at.Replace("at ", "")}" : $"remind me {at} to {a.Groups["q"].Value}";
        }
        if (MindIn.Match(s) is { Success: true } i) return $"remind me in {Span(i)} to {i.Groups["q"].Value}";
        return null;
    }

    static bool Words(string q) => q.Length is > 0 and <= 100;
    static string? Latinised(string n) => n.Length <= 40 && n.All(c => c < 128) && !n.Contains('@') ? n.Trim() : null;
    /// What to look for in the user's own letters: "யூடியூப்ல இளையராஜா பாட்டு தேடு" looks for "இளையராஜா பாட்டு".
    static string Asked(string said, string fallback)
    {
        var w = said.Trim(' ', '.', '!', '?').Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var from = Array.FindIndex(w, x => Regex.IsMatch(x, @"(?:ல|ல்|la)$")) + 1;
        var to = w.Length - (Regex.IsMatch(w[^1], "^(?:தேடு|தேடவும்|thedu)$") ? 1 : 2);
        return from > 0 && to > from ? string.Join(' ', w[from..to]) : fallback;
    }
    static string? Literal(string said)
    {
        var m = Regex.Match(said.Trim(' ', '.', '!'), @"^(?<t>.+?)(?:\s?-?(?:ன்னு|னு|என்று|என))?\s+(?:டைப்|type|Type)\s+\S+$", R);
        var t = m.Success ? m.Groups["t"].Value.Trim(' ', '"', '“', '”') : "";
        return t.Length is > 0 and <= 200 && !t.Contains('"') && t.Split(' ').Length <= 12 && !Regex.IsMatch(t, "ஒரு |பத்தி|பற்றி|ல$") ? t : null;
    }
}
