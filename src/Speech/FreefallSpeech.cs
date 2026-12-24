// Turns speech into text and back with the engines built into Windows. Runs as its own
// small program (.NET Framework, part of every Windows 10 and 11), reads one request per
// line and answers with one line of JSON. No network, no files.
//
//   listen <culture or -> <base64 of 16-bit mono 24 kHz PCM>
//   say <rate -10..10> <base64 voice or -> <base64 text>
//   stop
//   names <base64 of app names, one per line>   (so "open <app>" is heard right)
//   info
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Speech.AudioFormat;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using System.Text;

[assembly: AssemblyTitle("Freefall speech helper")]
[assembly: AssemblyProduct("Freefall for Windows")]
[assembly: AssemblyVersion("0.3.1.0")]

static class FreefallSpeech
{
    static readonly object Out = new object();
    static SpeechSynthesizer voice;
    static string[] names = new string[0];

    static string Q(string s)
    {
        var b = new StringBuilder("\"");
        foreach (var c in s ?? "")
            if (c == '"' || c == '\\') b.Append('\\').Append(c);
            else if (c < ' ' || c > '~') b.Append("\\u").Append(((int)c).ToString("x4"));
            else b.Append(c);
        return b.Append('"').ToString();
    }
    static void Say(string json) { lock (Out) { Console.Out.WriteLine(json); Console.Out.Flush(); } }
    static string Text(string b64) { return Encoding.UTF8.GetString(Convert.FromBase64String(b64)); }

    static RecognizerInfo Pick(string culture)
    {
        var all = SpeechRecognitionEngine.InstalledRecognizers();
        if (culture != "-")
        {
            var hit = all.FirstOrDefault(r => r.Culture.Name.Equals(culture, StringComparison.OrdinalIgnoreCase))
                ?? all.FirstOrDefault(r => r.Culture.TwoLetterISOLanguageName.Equals(culture.Split('-')[0], StringComparison.OrdinalIgnoreCase));
            return hit;
        }
        var ui = CultureInfo.InstalledUICulture;
        return all.FirstOrDefault(r => r.Culture.Name == ui.Name) ?? all.FirstOrDefault(r => r.Culture.TwoLetterISOLanguageName == ui.TwoLetterISOLanguageName) ?? all.FirstOrDefault();
    }

    static readonly string[] Verbs = { "open", "close", "click", "press", "scroll down", "scroll up", "go back", "search for", "type", "switch to", "show me", "find", "stop", "play", "pause", "zoom in", "zoom out", "new tab", "copy", "paste", "undo" };

    /// One pass over the recording. `commands`: the short phrases people actually say come first.
    static string Pass(RecognizerInfo info, byte[] pcm, bool commands, out double confidence)
    {
        using (var e = new SpeechRecognitionEngine(info))
        {
            if (commands)
            {
                e.LoadGrammar(new Grammar(new GrammarBuilder(new Choices(Verbs)) { Culture = info.Culture }) { Name = "verb", Priority = 1 });
                var g = new GrammarBuilder(new Choices(Verbs)) { Culture = info.Culture };
                g.AppendDictation();
                e.LoadGrammar(new Grammar(g) { Name = "command", Priority = 1 });
                if (names.Length > 0)
                {
                    var how = new Choices("open", "start", "launch", "switch to", "go to", "close");
                    var app = new GrammarBuilder(how) { Culture = info.Culture };
                    app.Append(new Choices(names));
                    e.LoadGrammar(new Grammar(app) { Name = "app", Priority = 3, Weight = 1 });
                    var then = new GrammarBuilder(how) { Culture = info.Culture };
                    then.Append(new Choices(names));
                    then.Append(new Choices("and", "and type", "and search for", "and click", "and write", "then"));
                    then.AppendDictation();
                    e.LoadGrammar(new Grammar(then) { Name = "app and more", Priority = 3, Weight = 1 });
                }
            }
            e.LoadGrammar(new DictationGrammar { Name = "free" });
            e.InitialSilenceTimeout = e.BabbleTimeout = TimeSpan.FromSeconds(12);
            e.EndSilenceTimeout = TimeSpan.FromMilliseconds(600);
            // Unsure is still better than silent: the request is shown before anything happens.
            string guess = null;
            float sure = 0;
            e.SpeechRecognitionRejected += (s, r) => { if (r.Result != null) { guess = r.Result.Text; sure = r.Result.Confidence; } };
            e.SetInputToAudioStream(new MemoryStream(pcm), new SpeechAudioFormatInfo(24000, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
            var parts = new List<string>();
            double sum = 0;
            for (var i = 0; i < 40; i++)
            {
                RecognitionResult r;
                guess = null;
                try { r = e.Recognize(); } catch (InvalidOperationException) { break; }
                var text = r != null ? r.Text : guess;
                if (string.IsNullOrEmpty(text)) { if (r == null) break; continue; }
                parts.Add(text);
                sum += r != null ? r.Confidence : sure;
            }
            confidence = parts.Count == 0 ? 0 : sum / parts.Count;
            return string.Join(" ", parts);
        }
    }

    static bool HasSound(byte[] pcm)
    {
        for (var i = 0; i + 1 < pcm.Length; i += 2) if (Math.Abs((int)BitConverter.ToInt16(pcm, i)) > 250) return true;
        return false;
    }

    static void Listen(string culture, byte[] pcm)
    {
        var info = Pick(culture);
        if (info == null) { Say("{\"kind\":\"heard\",\"error\":\"no_language\"}"); return; }
        double sure = 0;
        var text = "";
        if (HasSound(pcm))
        {
            text = Pass(info, pcm, true, out sure);
            if (text.Length == 0 || sure < 0.35)
            {
                double other;
                var free = Pass(info, pcm, false, out other);
                if (text.Length == 0 || (free.Length > 0 && other > sure)) { text = free; sure = other; }
            }
        }
        Say("{\"kind\":\"heard\",\"text\":" + Q(text) + ",\"language\":" + Q(info.Culture.Name) + ",\"confidence\":" + sure.ToString("0.00", CultureInfo.InvariantCulture) + "}");
    }

    static int Main()
    {
        Console.InputEncoding = Encoding.ASCII;
        Console.OutputEncoding = Encoding.ASCII;
        // A push to talk of 60 s is about 4 MB of text on one line.
        using (var input = new StreamReader(Console.OpenStandardInput(), Encoding.ASCII, false, 1 << 16))
        {
            string line;
            while ((line = input.ReadLine()) != null)
            {
                var a = line.Split(' ');
                try
                {
                    switch (a[0])
                    {
                        case "listen": Listen(a[1], Convert.FromBase64String(a[2])); break;
                        case "say":
                            if (voice == null)
                            {
                                voice = new SpeechSynthesizer();
                                voice.SetOutputToDefaultAudioDevice();
                                voice.SpeakCompleted += (s, e) => Say("{\"kind\":\"said\"}");
                            }
                            voice.SpeakAsyncCancelAll();
                            voice.Rate = Math.Max(-10, Math.Min(10, int.Parse(a[1], CultureInfo.InvariantCulture)));
                            if (a[2] != "-") try { voice.SelectVoice(Text(a[2])); } catch (ArgumentException) { }
                            voice.SpeakAsync(Text(a[3]));
                            break;
                        case "names": names = Text(a[1]).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).Distinct().Take(400).ToArray(); break;
                        case "stop": if (voice != null) voice.SpeakAsyncCancelAll(); break;
                        case "info":
                            using (var s = new SpeechSynthesizer())
                                Say("{\"kind\":\"info\",\"voices\":[" + string.Join(",", s.GetInstalledVoices().Where(v => v.Enabled).Select(v => Q(v.VoiceInfo.Name)))
                                    + "],\"languages\":[" + string.Join(",", SpeechRecognitionEngine.InstalledRecognizers().Select(r => Q(r.Culture.Name)).Distinct()) + "]}");
                            break;
                    }
                }
                catch (Exception e) { Say("{\"kind\":" + Q(a[0] == "listen" ? "heard" : "error") + ",\"error\":" + Q(e.Message) + "}"); }
            }
        }
        return 0;
    }
}
