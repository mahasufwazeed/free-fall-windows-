using Raptra.Core;

namespace Raptra.Tests;

/// Answers in the language somebody asks in.
static class Tongues
{
    static readonly (string Code, string[] Said)[] Spoken =
    [
        ("en", ["open notepad", "What is the weather in Chennai today", "Search for இளையராஜா songs", "send a WhatsApp message to Ravi that I will come tomorrow", "volume 40", "do the same for the other file", "type “வணக்கம்”", "who are you", "Next song", "play the song Naan Yaar", "open the el mundo website", "Write a poem in Tamil", "scroll down", "turn on dark mode", "please open the document la la land"]),
        ("ta", ["நோட்பேட் திற", "இன்னைக்கு சென்னை வெதர் எப்படி இருக்கு", "next song play பண்ணு", "ஓபன் நோட்பேட் பண்ணு", "notepad open pannu", "volume konjam kurai", "innaiku chennai weather epdi iruku", "youtube la ilayaraja song podu", "எனக்கு எத்தனை மெயில் வந்திருக்கு", "Chrome-ஐ மூடு", "இத translate பண்ணு"]),
        ("hi", ["क्रोम खोलो और मेरे मेल दिखाओ", "आज कौन सी तारीख है", "notepad kholo", "agla gaana chalao", "mujhe kitne email aaye hain"]),
        ("te", ["నోట్‌ప్యాడ్ తెరువు", "ఈరోజు వాతావరణం ఎలా ఉంది"]), ("ml", ["നോട്ട്പാഡ് തുറക്കൂ", "ഇന്ന് കാലാവസ്ഥ എങ്ങനെയുണ്ട്"]), ("kn", ["ನೋಟ್‌ಪ್ಯಾಡ್ ತೆರೆಯಿರಿ"]), ("bn", ["নোটপ্যাড খোলো"]),
        ("mr", ["आज हवामान कसे आहे"]), ("gu", ["નોટપેડ ખોલો"]), ("pa", ["ਨੋਟਪੈਡ ਖੋਲ੍ਹੋ"]), ("si", ["නෝට්පෑඩ් අරින්න"]),
        ("ar", ["افتح المفكرة"]), ("ur", ["نوٹ پیڈ کھولو"]), ("fa", ["دفترچه را باز کن چه خبر"]), ("ru", ["Открой блокнот"]), ("uk", ["Відкрий блокнот"]), ("el", ["Άνοιξε το σημειωματάριο"]), ("he", ["פתח את הפנקס"]),
        ("zh", ["打开记事本"]), ("ja", ["メモ帳を開いて"]), ("ko", ["메모장 열어 줘"]), ("th", ["เปิดโน้ตแพด"]),
        ("es", ["Abre el bloc de notas", "cierra esta ventana", "¿Qué tiempo hace hoy en Madrid?"]), ("fr", ["Ouvre le navigateur et montre mes messages", "quelle heure est-il"]), ("de", ["Öffne den Editor", "Wie ist das Wetter heute in Berlin", "mach die Musik lauter"]),
        ("it", ["apri il blocco note", "che tempo fa oggi"]), ("pt", ["abra o bloco de notas", "qual é a previsão do tempo para hoje"]),
    ];

    /// What the PC says by itself. All of it must be known in Tamil.
    static readonly string[] Own =
    [
        "Volume 40%", "Sound off", "Sound on", "Brightness 70%", "Play", "Pause", "Next track", "Previous track", "Notepad closed", "Chrome minimised", "Chrome on the left", "It is 14:05", "Today is Friday 25 December 2026",
        "Battery 80%, plugged in", "Battery 100%, full", "Battery 55%, about 2 h 5 min left", "Battery 55%, about 40 min left", "Battery 55%", "Connected over Wi-Fi", "Opened Notepad", "Clicked “Save”", "Typed 12 characters", "Pressed Ctrl+S",
        "Press “Delete account”?", "Shut down the PC?", "Go ahead?", "Open Bluetooth settings", "I will remember that", "Everything is forgotten", "Stopped", "You took over", "That did not work", "Cancelled", "Say yes, no or do it now",
        "Notepad was asked to close and is still open. It may be asking about unsaved work", "Paint is not open", "There is no single “Save” to click", "Took too long, so I stopped", "It still did not work after 4 other tries", "Working", "Done.",
        "Keep watch", "Look at what is watched", "Stop keeping watch", "I am not keeping watch for anything", "I am not keeping watch for that", "I keep watch: the download is finished. I will tell you here and on your phone", "I keep watch: x. I will tell you here", "I keep watch: the export is done. Then I do this: shut down",
        "I can only look at the screen when a model is connected. Open Settings > Models", "I already keep watch for 5 things. Say “stop watching” for one of them first", "No longer keeping watch: x", "No longer keeping watch for 2 things", "I kept watch until now, and it has not happened: x", "I cannot keep watch any longer. The model did not answer", "This will not happen any more: x",
        "The battery is full", "The battery is at 80 percent", "The download is finished: a.pdf", "The download has ended, but there is no new file. It may have been cancelled", "What you waited for", "What you waited for has happened", "Now I do this: shut down", "Timer", "Alarm", "Reminder", "Raptra asks", "Raptra has a question",
        "Send what is selected to the phone", "Send “rent.pdf” to the phone", "rent.pdf goes to your phone now", "a.pdf, b.pdf go to your phone now", "rent.pdf will be on your phone as soon as you open Raptra there", "I found no file like that", "No phone is linked. Link one in Settings > Phone", "There are 3 files like that: a.pdf, b.pdf, c.pdf. Say the whole name, or say “the newest”",
        "a.pdf is on the clipboard. Press Ctrl+V where it belongs", "a.pdf went to the printer", "a.pdf is in Downloads, in the folder Raptra", "Not all of the files came, so Raptra did not begin.",
        "I am on it.", "Should I?", "Windows has no Tamil voice yet. See Settings > Voice", "The PC is locked. Unlock it first: nobody can click on a locked screen, not even Raptra.", "Nothing yet. Say “remember that …” and I will keep it.", "2 things. This cannot be undone",
    ];

    public static void Run(Action<string, bool, object?> check)
    {
        foreach (var (code, said) in Spoken) foreach (var s in said) { var got = Tongue.Of(s); check($"language of “{s}”", got == code, $"{got}, wanted {code}"); }
        check("a name alone keeps the language", Tongue.Of("Spotify", "ta") == "ta" && Tongue.Of("", "ta") == "ta" && Tongue.Of("412", "hi") == "hi" && Tongue.Of("open it", "ta") == "en", null);
        static bool InTamil(string s) => s.Any(c => c is >= '\u0B80' and <= '\u0BFF');
        foreach (var s in Own) { var t = Tongue.Put(s, "ta"); check($"in Tamil: {s}", InTamil(t) && !t.Contains('$'), t); check($"English stays: {s}", Tongue.Put(s, "en") == s, Tongue.Put(s, "en")); }
        check("the user's own words stay", Tongue.Put("Opened Notepad", "ta").Contains("Notepad") && Tongue.Put("Clicked “Save as”", "ta").Contains("“Save as”") && Tongue.Put("I will remember: room 412", "ta").Contains("room 412"), Tongue.Put("I will remember: room 412", "ta"));
        check("what is not known stays as it is", Tongue.Put("Chennai is the capital", "ta") == "Chennai is the capital" && Tongue.Put("Volume 40%", "sw") == "Volume 40%", null);
        check("other languages", Tongue.Put("Done.", "hi") == "हो गया।" && Tongue.Put("Done", "hi") == "हो गया" && Tongue.Put("Done", "es") == "Hecho" && Tongue.Put("Stopped.", "de") == "Angehalten.", Tongue.Put("Done", "hi"));
        check("two sentences", Tongue.Put("That did not work. Looking for another way", "ta").Contains("வேறு வழி"), Tongue.Put("That did not work. Looking for another way", "ta"));
        foreach (var (said, want) in ((string, string)[])[("हाँ", "yes"), ("जी हाँ", "yes"), ("नहीं", "no"), ("अभी करो", "do it now"), ("sí", "yes"), ("Hazlo ahora", "do it now"), ("nein, danke", "no"), ("oui", "yes"), ("వద్దు", "no"), ("ശരി", "yes"), ("ಬೇಡ", "no"), ("الآن", ""), ("open notepad", ""), ("yes", ""), ("para la música", "")])
            check($"answer “{said}”", (Tongue.Answer(said) ?? "") == want, Tongue.Answer(said));
        check("names for the model", Tongue.Name("ta") == "Tamil" && Tongue.Name("zh") == "Chinese" && Tongue.Tag("ta") == "ta-IN" && Tongue.Knows("hi") && !Tongue.Knows("xx") && !Tongue.Knows(null), null);
        // An answer in one language must not be a plain word of an English command
        foreach (var w in (string[])["open", "close", "stop", "save", "no", "para", "halt", "stop"]) check($"“{w}” alone is no yes", Tongue.Answer(w) is not ("yes" or "do it now"), Tongue.Answer(w));
    }
}
