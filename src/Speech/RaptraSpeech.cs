// Turns speech into text and back with the engines built into Windows. Runs as its own
// small program (.NET Framework, part of every Windows 10 and 11), reads one request per
// line and answers with one line of JSON. No network, no files.
//
//   listen <culture or -> <base64 of 16-bit mono 24 kHz PCM>
//   say <rate -10..10> <base64 voice or -> <base64 text> [language, en-GB]    answers "novoice" when Windows has none for it
//   stop
//   info
// Commands ("volume up", "open Notepad", "click Save") are listened for while the user is still talking:
//   words <base64 of lines "kind TAB words">    kinds: phrase, ends (may be followed by "do it now"), opener, name, level, page
//   begin [answer]; screen <base64 names on the screen>; pcm <base64>...; end or drop
//   hands on|off; hpcm <base64>...              all the time, for "Hey Raptra, ...". npcm: the same while its own voice is in the room
//   follow <seconds>; enough                    listens on without the name; stops that
//   load                                        gets the sentence model ready
// Answers: wake (the name), waiting (it was said alone), words (what was understood so far), pause, then called (a command)
// or asked (the sentence, how sure, and its sound; empty when nothing came).
//   answer on|off; apcm <base64>...             while a question waits and the microphone is open anyway
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Speech.AudioFormat;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

[assembly: AssemblyTitle("Raptra speech helper")]
[assembly: AssemblyProduct("Raptra")]
[assembly: AssemblyVersion("1.0.0.0")]

static class RaptraSpeech
{
    static readonly object Out = new object();
    static SpeechSynthesizer voice;
    static string usual;
    /// For tests: nothing is played, so nobody at the PC hears them.
    static readonly bool Mute = Environment.GetEnvironmentVariable("RAPTRA_SILENT") == "1";
    static void Quiet() { if (voice != null) voice.SpeakAsyncCancelAll(); Modern.Stop(); }

    static string Q(string s)
    {
        var b = new StringBuilder("\"");
        foreach (var c in s ?? "")
            if (c == '"' || c == '\\') b.Append('\\').Append(c);
            else if (c < ' ' || c > '~') b.Append("\\u").Append(((int)c).ToString("x4"));
            else b.Append(c);
        return b.Append('"').ToString();
    }
    internal static void Note(string what) { Say("{\"kind\":\"note\",\"error\":" + Q(what) + "}"); }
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

    /// One pass over a recording, as free speech.
    static string Pass(RecognizerInfo info, byte[] pcm, out double confidence)
    {
        using (var e = new SpeechRecognitionEngine(info))
        {
            e.LoadGrammar(new DictationGrammar { Name = "free" });
            e.InitialSilenceTimeout = e.BabbleTimeout = TimeSpan.FromSeconds(12);
            e.EndSilenceTimeout = TimeSpan.FromMilliseconds(600);
            // Unsure is still better than silent: the request is shown before anything happens.
            string guess = null;
            float sure = 0;
            e.SpeechRecognitionRejected += (s, r) => { if (r.Result != null) { guess = r.Result.Text; sure = r.Result.Confidence; } };
            e.SetInputToAudioStream(new MemoryStream(pcm), Ear.Format);
            var parts = new List<string>();
            double sum = 0;
            for (var i = 0; i < 40; i++)
            {
                RecognitionResult r;
                guess = null;
                try { r = e.Recognize(); } catch (InvalidOperationException) { break; }
                var text = r != null ? r.Text : guess;
                if (string.IsNullOrEmpty(text)) { if (r == null) break; continue; }
                parts.Add(text.Replace("\t", " tab"));
                sum += r != null ? r.Confidence : sure;
            }
            confidence = parts.Count == 0 ? 0 : sum / parts.Count;
            return string.Join(" ", parts);
        }
    }

    /// British and American English side by side: whichever is surer. Other languages have one.
    public static List<RecognizerInfo> Ears(string culture)
    {
        var first = Pick(culture);
        var o = new List<RecognizerInfo>();
        if (first == null) return o;
        o.Add(first);
        if (first.Culture.TwoLetterISOLanguageName == "en")
        {
            var other = SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault(r => r.Culture.TwoLetterISOLanguageName == "en" && r.Culture.Name != first.Culture.Name);
            if (other != null) o.Add(other);
        }
        return o;
    }

    static bool HasSound(byte[] pcm)
    {
        for (var i = 0; i + 1 < pcm.Length; i += 2) if (Math.Abs((int)BitConverter.ToInt16(pcm, i)) > 250) return true;
        return false;
    }

    static void Listen(string culture, byte[] pcm)
    {
        var ears = Ears(culture);
        // English is written down by the model that hears it best. The recogniser of Windows is for all the others.
        var english = ears.Count == 0 ? culture.StartsWith("en", StringComparison.OrdinalIgnoreCase) : ears[0].Culture.TwoLetterISOLanguageName == "en";
        var written = english && HasSound(pcm) ? Writer.Write(pcm) : "";
        if (written.Length > 0)
        {
            Say("{\"kind\":\"heard\",\"text\":" + Q(written) + ",\"language\":\"en-US\",\"confidence\":" + Certain(written, pcm).ToString("0.00", CultureInfo.InvariantCulture) + "}");
            return;
        }
        if (ears.Count == 0) { Say("{\"kind\":\"heard\",\"error\":\"no_language\"}"); return; }
        double sure = 0;
        string text = "", language = ears[0].Culture.Name;
        if (HasSound(pcm))
        {
            var heard = ears.Select(i => Task.Run(() => { double c; var t = Pass(i, pcm, out c); return Tuple.Create(t, c, i.Culture.Name); })).ToArray();
            Task.WaitAll(heard);
            var best = heard.Select(h => h.Result).OrderByDescending(h => h.Item1.Length > 0).ThenByDescending(h => h.Item2).First();
            text = best.Item1; sure = best.Item2; language = best.Item3;
        }
        Say("{\"kind\":\"heard\",\"text\":" + Q(text) + ",\"language\":" + Q(language) + ",\"confidence\":" + sure.ToString("0.00", CultureInfo.InvariantCulture) + "}");
    }

    // Commands, while the user is still talking

    static List<Ear> ears, hands, answers;
    /// Without a key held down, a bare "yes" could be anyone's. These are not said by accident.
    static readonly string[] Yes = { "do it now", "yes do it", "yes do it now", "yes go ahead", "go ahead" }, No = { "no", "no don't", "don't do it", "cancel", "stop", "stop it" };
    static List<KeyValuePair<string, string>> words = new List<KeyValuePair<string, string>>();
    static Timer starter;
    static readonly object Turn = new object();
    static int turn;

    /// Only answers, and nothing else to choose from: a short "no" is easily lost among everything else that could be said.
    static List<Ear> asks;
    static bool asking;
    static readonly string[] Yeses = { "yes", "yes please", "okay", "do it", "do it now", "yes do it", "yes do it now", "go ahead", "yes go ahead" }, Noes = { "no", "no no", "no thanks", "don't", "don't do it", "no don't", "cancel", "stop", "never mind", "not now" };

    /// Said while a question waits, but no answer. They are listed so that they are not taken for one.
    static readonly string[] Later = { "yesterday", "do it later", "do it tomorrow", "do it again", "wait", "wait what", "hold on", "hold on a second", "not yet", "what is it", "what is that", "who is it from", "who is that", "what does it do", "show me", "show me first", "why", "let me see", "I do not know", "know what it is first", "yes but", "do I" };

    static void Begin(bool answer)
    {
        lock (Turn)
        {
            turn++;
            asking = answer;
            if (answer)
            {
                if (asks == null) asks = Ears("en-US").Where(i => i.Culture.TwoLetterISOLanguageName == "en").Select(i => new Ear(i, Yeses.Concat(Noes).Concat(Later).Select(w => new KeyValuePair<string, string>("phrase", w)).ToList(), Hear.Only)).ToList();
                foreach (var e in asks) { e.Open(); e.Start(null); }
            }
            if (ears == null) ears = Ears("en-US").Where(i => i.Culture.TwoLetterISOLanguageName == "en").Select(i => new Ear(i, words, Hear.Held)).ToList();
            foreach (var e in ears) e.Open();
            Talk.Clear();
            // The names on the screen come within a moment. Without them it starts anyway.
            var mine = turn;
            if (starter != null) starter.Dispose();
            starter = new Timer(_ => { lock (Turn) if (mine == turn && ears != null) foreach (var e in ears) e.Start(null); }, null, 400, Timeout.Infinite);
        }
    }
    static void Screen(string[] names) { lock (Turn) { shown = names; if (ears != null) foreach (var e in ears) e.Start(names); } }
    static string[] shown;

    static void End()
    {
        List<Ear> all;
        int mine;
        lock (Turn) { all = ears; mine = turn; }
        if (all == null) { Say("{\"kind\":\"command\",\"text\":\"\",\"confidence\":0}"); return; }
        var t = Stopwatch.StartNew();
        lock (Turn) foreach (var e in all) { e.Start(null); e.Close(); }
        double span;
        lock (Turn) span = Talk.Seconds();
        var best = Decide(all.Select(e => e.Wait(1500, span)).ToList());
        if (asking && asks != null)
        {
            foreach (var e in asks) e.Close();
            best = Answered(best, asks.Select(e => e.Wait(1500, span)).Where(h => h.Text.Length > 0).ToList());
        }
        Say("{\"kind\":\"command\",\"text\":" + Q(best.Text) + ",\"confidence\":" + best.Sure.ToString("0.00", CultureInfo.InvariantCulture) + ",\"ms\":" + t.ElapsedMilliseconds + "}");
    }

    /// Two that agree need less than one alone, and one alone needs more when the other heard no command at all. Several
    /// commands in one breath need the most. Talk that is no command is squeezed into one now and then, and gives itself
    /// away: one of its words does not fit at all (`Weakest`). The numbers come from 372 recordings, a third of them sentences.
    public static Heard Decide(List<Heard> heard)
    {
        var ok = heard.Where(h => h.Text.Length > 0).OrderByDescending(h => h.Sure).ToList();
        if (ok.Count == 0) return new Heard("", 0);
        // Questions to the model begin like this too. As a sentence, "what is the date" is still answered.
        if (ok[0].Text.Contains("what ") && ok[0].Sure < 0.9) return new Heard("", ok[0].Sure);
        // Numbers fit to a lot of talk.
        if ((ok[0].Text.Contains("volume ") || ok[0].Text.Contains("brightness ")) && ok[0].Text.Split(' ').Length > 2 && ok[0].Sure < 0.85) return new Heard("", ok[0].Sure);
        if (ok.Count > 1 && Same(ok[0].Text) == Same(ok[1].Text) && ok[0].Sure >= 0.5 && Math.Max(ok[0].Weakest, ok[1].Weakest) >= 0.3) return new Heard(ok[0].Text, Math.Max(ok[0].Sure, 0.8));
        var other = heard.Any(h => h.Talk);
        return ok.FirstOrDefault(h => h.Text.Contains(", then ") ? h.Sure >= 0.9 && h.Weakest >= 0.85 : other ? h.Sure >= 0.9 && h.Weakest >= 0.85 : h.Sure >= 0.8 && h.Weakest >= 0.4) ?? new Heard("", ok[0].Sure);
    }
    /// A yes counts when it won against everything else that could be said, and again among the answers. A no is
    /// believed much sooner: nothing happens then.
    static Heard Answered(Heard best, List<Heard> among)
    {
        bool yes = among.Count > 0 && among.All(h => Yeses.Contains(h.Text)) && among.Any(h => h.Sure >= 0.4), no = among.Any(h => Noes.Contains(h.Text) && h.Sure >= 0.5) || among.Count(h => Noes.Contains(h.Text) && h.Sure >= 0.2) > 1;
        // "yes" alone is short, and the start of other words ("yesterday").
        if (best.Text == "yes" && best.Sure < 0.85) yes = false;
        if (Yeses.Contains(best.Text)) return yes ? new Heard("do it now", best.Sure) : new Heard("", best.Sure);
        if (Noes.Contains(best.Text)) return no ? new Heard("no", best.Sure) : new Heard("", best.Sure);
        return best.Text.Length == 0 && no && !yes ? new Heard("no", 0.5) : best;
    }
    /// Different words for the same, which are easily mixed up. For "mute" and "unmute" the app knows which one makes sense.
    static string Same(string t)
    {
        switch (t) { case "unmute": return "mute"; case "save it": case "save this": return "save"; case "stop it": return "stop"; case "undo that": return "undo"; case "copy that": return "copy"; case "paste it": return "paste"; }
        return t;
    }

    /// How long the user talked, without the silence around it and the click of the keys.
    static class Talk
    {
        static readonly List<int> Peaks = new List<int>();
        const int Window = 240; // 10 ms
        public static void Clear() { Peaks.Clear(); }
        public static void Add(byte[] b) { for (var i = 0; i + 1 < b.Length; i += Window * 2) { var p = 0; for (var k = i; k + 1 < b.Length && k < i + Window * 2; k += 2) p = Math.Max(p, Math.Abs((int)BitConverter.ToInt16(b, k))); Peaks.Add(p); } }
        public static double Seconds()
        {
            if (Peaks.Count < 10) return 0;
            var o = Peaks.OrderBy(x => x).ToList();
            int floor = o[o.Count / 5], top = o[o.Count * 98 / 100], least = Math.Max(300, floor + (top - floor) / 10);
            // Runs of sound with short gaps joined; one that is very short and stands alone is a click.
            var runs = new List<int[]>();
            for (var i = 0; i < Peaks.Count; i++)
                if (Peaks[i] < least) continue;
                else if (runs.Count > 0 && i - runs[runs.Count - 1][1] <= 20) runs[runs.Count - 1][1] = i;
                else runs.Add(new[] { i, i });
            if (runs.Count > 1) runs.RemoveAll(x => x[1] - x[0] < 7);
            return runs.Count == 0 ? 0 : (runs[runs.Count - 1][1] - runs[0][0] + 1) / 100.0;
        }
    }

    // Without keys. "Hey Raptra" is heard by a small model of its own (Sherpa.cs), a bare "Raptra" by the recogniser of
    // Windows. What follows goes to the same recognisers as with the keys held, and is written down as a sentence as well.

    const int PerSecond = 48000;
    static readonly List<byte[]> Room = new List<byte[]>();
    /// The loudest moment of every 20 ms of it.
    static readonly List<int[]> Peaks = new List<int[]>();
    static long heardAll, dropped, quiet, own;
    static bool open, following;
    static Caller caller;
    /// Where the request begins, when that was, and where the last one was over.
    static long cut, since, overAt;
    static double patience;
    /// The commands are still being listened for; the app was told that it can answer, or that there was a pause.
    static bool commands, waiting, paused;
    /// What was written down so far, up to where in the sound, and when the words last changed.
    static string draft = "";
    static long draftTo, draftAt;
    static bool drafting;
    static int session;

    static void Hands(bool on)
    {
        if (hands != null) foreach (var e in hands) e.Dispose();
        hands = null;
        lock (Turn) { Room.Clear(); Peaks.Clear(); heardAll = dropped = quiet = own = overAt = 0; following = false; caller = null; session++; open = on; }
        if (!on) return;
        // About a second to load. Until then the recogniser of Windows is there.
        Task.Run(() =>
        {
            try { var ok = Caller.Load(); lock (Turn) if (ok && open) caller = new Caller(); Writer.Load(); Say("{\"kind\":\"names\",\"own\":" + (ok ? "true" : "false") + "}"); }
            catch (Exception e) { Say("{\"kind\":\"error\",\"error\":" + Q("the listening models: " + e.Message) + "}"); }
        });
        // American English hears this name best. One is enough: what follows is checked by both.
        var info = Ears("en-US").Where(i => i.Culture.TwoLetterISOLanguageName == "en").OrderByDescending(i => i.Culture.Name == "en-US").FirstOrDefault();
        if (info == null) return;
        hands = new List<Ear> { new Ear(info, words, Hear.Name) };
        foreach (var e in hands) { e.Named += Named; e.Open(); e.Start(null); }
    }
    static byte[] After(long at) { var m = new MemoryStream(); var p = dropped; foreach (var b in Room) { if (p + b.Length > at) { var o = (int)Math.Max(0, at - p); m.Write(b, o, b.Length - o); } p += b.Length; } return m.ToArray(); }
    static int Peak(byte[] b, int o, int n) { var p = 0; for (var k = o; k + 1 < b.Length && k < o + n; k += 2) p = Math.Max(p, Math.Abs((int)BitConverter.ToInt16(b, k))); return p; }
    static int[] Tops(byte[] b) { var o = new int[(b.Length + 959) / 960]; for (var i = 0; i < o.Length; i++) o[i] = Peak(b, i * 960, 960); return o; }
    /// The room without anyone talking: the quietest fifth of the last half minute.
    static int Floor() { var p = Peaks.SelectMany(x => x).ToArray(); if (p.Length == 0) return 100; Array.Sort(p); return p[p.Length / 5]; }
    static int Loud() { return Math.Max(300, Floor() * 3); }

    static readonly System.Text.RegularExpressions.Regex Called1 = new System.Text.RegularExpressions.Regex(@"^\W*(?:(?:hey|hay|heay|he|hi|hy|high|h|pay|py|ok|okay|okayk|a|the|and)\W+)?(?:w?rap\W?tra\w?|w?r[aeu]{0,3}[pbkc]{1,3}t{0,3}r[aou]{1,2}\w?|h?y?rapt?ra|rapt(?:or|ora|er|a|ure|urea?)|ratra)\b\W*", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// The recogniser of Windows heard the bare name. It counts only as the first word: "I saw a raptor" is not a
    /// call. And the sentence model has to have heard it, too.
    static void Named(double at)
    {
        byte[] said;
        long start;
        int mine;
        lock (Turn)
        {
            if (following) return;
            start = Math.Max(dropped, ((long)(at * PerSecond) + own) / 2 * 2);
            if (start < overAt) return;
            var before = After(Math.Max(dropped, start - PerSecond * 45 / 100)).Take((int)Math.Min(PerSecond * 45 / 100, start)).ToArray();
            int least = Loud(), loud = 0;
            for (var i = 0; i < before.Length - PerSecond / 20; i += 960) if (Peak(before, i, 960) > least) loud++;
            if (loud > 8) return;
            said = After(Math.Max(dropped, start - PerSecond / 5));
            mine = session;
        }
        if (Writer.Loaded && !Called1.IsMatch(Writer.Write(said))) return;
        lock (Turn) { if (following || mine != session || start < dropped) return; Follow(start, 6); }
        Say("{\"kind\":\"wake\"}");
    }

    /// From here on everything belongs to the request, until there is a pause.
    static void Follow(long at, double wait)
    {
        following = true;
        session++;
        cut = Math.Max(dropped, at) / 2 * 2; since = heardAll; patience = wait;
        draft = ""; draftTo = cut; draftAt = heardAll; drafting = false;
        waiting = paused = false;
        shown = null;
        if (caller != null) caller.Clear();
        Hearken();
    }
    /// The recognisers of the commands begin at the beginning.
    static void Hearken()
    {
        Begin(false);
        if (shown != null) foreach (var e in ears) e.Start(shown);
        commands = true;
        quiet = 0;
        var sofar = After(cut);
        Hear1(sofar, Tops(sofar));
    }
    static void Hear1(byte[] pcm, int[] tops)
    {
        if (commands) { Talk.Add(pcm); foreach (var e in ears) e.Add(pcm); }
        var least = Loud();
        for (var i = 0; i < tops.Length; i++) quiet = tops[i] > least ? 0 : quiet + Math.Min(960, pcm.Length - i * 960);
    }
    static void Enough()
    {
        if (!following) return;
        following = false; session++; overAt = heardAll;
        if (commands) { turn++; foreach (var e in ears) { e.Start(null); e.Close(); } commands = false; }
    }
    static void Tell(string kind, string text) { Say("{\"kind\":\"" + kind + "\",\"text\":" + Q(text) + "}"); }
    static string Named1(string text) { var t = Called1.Replace(text, "", 1); return t.Length == 0 || t.Length == text.Length ? t : char.ToUpperInvariant(t[0]) + t.Substring(1); }

    /// Writes along, in the background, while the user talks.
    static void Along()
    {
        if (drafting || !Writer.Loaded || heardAll - draftTo < PerSecond * 4 / 10 || (quiet > PerSecond * 4 / 10 && draftTo >= heardAll - quiet)) return;
        drafting = true;
        var pcm = After(cut);
        long to = heardAll;
        var mine = session;
        Task.Run(() =>
        {
            var t = "";
            try { t = Named1(Writer.Write(pcm)); } catch (Exception e) { Say("{\"kind\":\"error\",\"error\":" + Q(e.Message) + "}"); }
            lock (Turn) { if (mine != session) return; drafting = false; Drafted(t, to); }
        });
    }
    static void Drafted(string t, long to)
    {
        if (to < draftTo) return;
        draftTo = to;
        if (t == draft) return;
        draft = t; draftAt = heardAll; paused = false;
        Tell("words", t);
    }

    /// Sound from the room. `mine`: its own voice is in it, so only "Hey Raptra" counts.
    static void InRoom(byte[] pcm, bool mine)
    {
        lock (Turn)
        {
            if (!open) return;
            var tops = Tops(pcm);
            // Its own tone, while someone may begin to talk: kept, but it is nobody's voice.
            if (mine && following) tops = new int[tops.Length];
            Room.Add(pcm); Peaks.Add(tops); heardAll += pcm.Length;
            if (mine) own += pcm.Length;
            while (Room.Count > 0 && heardAll - dropped > PerSecond * 35L) { dropped += Room[0].Length; Room.RemoveAt(0); Peaks.RemoveAt(0); }
            if (!following)
            {
                if (caller == null) return;
                var late = caller.Add(pcm, tops.Max() > Math.Max(120, Floor() * 2));
                if (late == null) return;
                Follow(heardAll - (long)(late.Value * PerSecond), 6);
                Say("{\"kind\":\"wake\"}");
                return;
            }
            // Someone goes on after a pause: the commands are looked for in all of it.
            if (!commands && tops.Max() > Loud()) Hearken(); else Hear1(pcm, tops);
            Along();
            long said = heardAll - cut;
            var least = Loud();
            var nothing = draft.Length == 0 && Loudness(least) < 8;
            if (!waiting && nothing && quiet >= PerSecond / 2) { waiting = true; Tell("waiting", ""); }
            // Silence before the first word is not kept: it may be a long one, while something rings.
            if (nothing && quiet > PerSecond && cut < heardAll - PerSecond) { cut = heardAll - PerSecond; said = PerSecond; }
            var over = said > PerSecond * 30L;
            // In a noisy room it never gets quiet. When the words have stopped to change, the sentence is over as well.
            var stuck = draft.Length > 0 && heardAll - draftAt > PerSecond * 18 / 10;
            var idle = heardAll - since > patience * PerSecond && draft.Length == 0 && (Writer.Loaded || quiet > PerSecond / 2);
            if (idle && !nothing && quiet < PerSecond / 2 && !over && heardAll - since < (patience + 2) * PerSecond) idle = false; // just begun
            if (idle) { Enough(); Asked("", new byte[0]); return; }
            if (quiet < PerSecond / 2 && !over && !stuck) return;
            if (commands && !nothing)
            {
                foreach (var e in ears) { e.Start(null); e.Close(); }
                commands = false;
                var span = Talk.Seconds();
                var best = Decide(ears.Select(e => e.Wait(1500, span)).ToList());
                if (best.Text.Length > 0 && !Names.Contains(best.Text) && Agreed(best.Text)) { Enough(); Say("{\"kind\":\"called\",\"text\":" + Q(best.Text) + ",\"confidence\":" + best.Sure.ToString("0.00", CultureInfo.InvariantCulture) + "}"); return; }
            }
            if (nothing) return;
            if (!Writer.Loaded) { var all = After(cut); Enough(); Asked("", all); return; }
            // All of it is written down before anyone is told.
            if (draftTo < heardAll - quiet) Drafted(Named1(Writer.Write(After(cut))), heardAll);
            if (draft.Length == 0) return;
            if (!paused) { paused = true; Tell("pause", draft); }
            if (quiet < PerSecond && !over && !stuck) return;
            var pcm1 = After(cut);
            var text = draft;
            Enough();
            Asked(text, pcm1);
        }
    }
    static readonly System.Text.RegularExpressions.Regex Numbers = new System.Text.RegularExpressions.Regex(@"\b(?:ten|fifteen|twenty(?: five)?|thirty(?: five)?|forty(?: five)?|fifty(?: five)?|sixty(?: five)?|seventy(?: five)?|eighty(?: five)?|ninety(?: five)?|one hundred)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    /// Windows only knows the commands, so whatever is said sounds like one of them to it: "snooze" became "save this". The
    /// sentence model writes down what was really said. When that is something else, the command is not carried out, and
    /// the sentence is waited for. The same with "forty" and "thirty", which are easily mixed up in a noisy room.
    static bool Agreed(string command)
    {
        if (!Writer.Loaded) return true;
        if (draftTo < heardAll - quiet) Drafted(Named1(Writer.Write(After(cut))), heardAll);
        if (draft.Length == 0) return true;
        if (Alike(command, draft) < 0.5) return false;
        System.Text.RegularExpressions.Match a = Numbers.Match(command), b = Numbers.Match(draft);
        return !a.Success || !b.Success || string.Equals(a.Value, b.Value, StringComparison.OrdinalIgnoreCase);
    }
    /// How many 20 ms of the request are louder than the room.
    static int Loudness(int least) { var p = dropped; var c = 0; for (var i = 0; i < Room.Count; i++) { if (p >= cut) foreach (var x in Peaks[i]) if (x > least) c++; p += Room[i].Length; } return c; }
    static void Asked(string text, byte[] pcm)
    {
        Say("{\"kind\":\"asked\",\"text\":" + Q(text) + ",\"confidence\":" + (text.Length == 0 ? 0 : Certain(text, pcm)).ToString("0.00", CultureInfo.InvariantCulture) + ",\"pcm\":\"" + Convert.ToBase64String(pcm) + "\"}");
    }

    /// How sure it is that this was English, and these words. The sentence model does not say so itself: the spelling
    /// checker does, and where a word is strange, the recogniser of Windows has to have heard much the same.
    static double Certain(string text, byte[] pcm)
    {
        var strange = Spelling.Strange(text);
        if (strange == 0) return 0.9;
        var best = Ears("en-US").Where(i => i.Culture.TwoLetterISOLanguageName == "en").Select(i => Task.Run(() => { double c; return Alike(text, Pass(i, pcm, out c)); })).ToArray();
        Task.WaitAll(best);
        var alike = best.Length == 0 ? 0 : best.Max(b => b.Result);
        return alike >= 0.6 ? 0.8 : strange <= 0.2 ? 0.5 : 0.2;
    }
    /// How much of two texts is the same, letter by letter, 0 to 1.
    static double Alike(string a, string b)
    {
        a = new string(a.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()); b = new string(b.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        if (a.Length + b.Length == 0) return 1;
        var row = new int[b.Length + 1];
        for (var i = 1; i <= a.Length; i++) { var last = 0; for (var j = 1; j <= b.Length; j++) { var was = row[j]; row[j] = a[i - 1] == b[j - 1] ? last + 1 : Math.Max(row[j], row[j - 1]); last = was; } }
        return 2.0 * row[b.Length] / (a.Length + b.Length);
    }
    public static readonly string[] Names = { "raptra", "rap tra", "hey raptra", "okay raptra" };

    static void Answer(bool on)
    {
        if (answers != null) foreach (var e in answers) e.Dispose();
        answers = null;
        if (!on) return;
        var w = Yes.Concat(No).Concat(Later).Select(t => new KeyValuePair<string, string>("phrase", t)).ToList();
        answers = Ears("en-US").Where(i => i.Culture.TwoLetterISOLanguageName == "en").Select(i => new Ear(i, w, Hear.Answers)).ToList();
        foreach (var e in answers) { e.Caught += Caught; e.Open(); e.Start(null); }
    }
    static readonly List<Heard> Calls = new List<Heard>();
    static Timer judge;
    static void Caught(Heard h)
    {
        lock (Calls)
        {
            Calls.Add(h);
            if (judge != null) judge.Dispose();
            judge = new Timer(_ => Judge(), null, 160, Timeout.Infinite);
        }
    }
    static void Judge()
    {
        List<Heard> all;
        lock (Calls) { all = Calls.ToList(); Calls.Clear(); }
        if (all.Any(h => Later.Contains(h.Text) && h.Sure > 0.4)) return;
        var best = Decide(all);
        if (Yes.Contains(best.Text) && best.Sure < 0.85) return;
        if (best.Text.Length > 0) Say("{\"kind\":\"called\",\"text\":" + Q(best.Text) + ",\"confidence\":" + best.Sure.ToString("0.00", CultureInfo.InvariantCulture) + "}");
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
                                usual = voice.Voice == null ? null : voice.Voice.Name;
                                voice.SpeakCompleted += (s, e) => Say("{\"kind\":\"said\"}");
                            }
                            Quiet();
                            if (Mute) { var words1 = Text(a[3]).Length; Task.Run(() => { Thread.Sleep(Math.Min(3000, 200 + words1 * 12)); Say("{\"kind\":\"said\"}"); }); break; }
                            var rate = Math.Max(-10, Math.Min(10, int.Parse(a[1], CultureInfo.InvariantCulture)));
                            var chosen = a[2] == "-" ? null : Text(a[2]);
                            var tongue = (a.Length > 4 ? a[4] : "en").Split('-')[0].ToLowerInvariant();
                            var fits = voice.GetInstalledVoices().Where(v => v.Enabled && v.VoiceInfo.Culture.TwoLetterISOLanguageName == tongue).Select(v => v.VoiceInfo.Name).ToList();
                            if (tongue == "en" || fits.Count > 0)
                            {
                                voice.Rate = rate;
                                // The user's voice when it speaks this language, else one that does.
                                var name = chosen != null && (tongue == "en" || fits.Contains(chosen)) ? chosen : tongue == "en" ? null : fits[0];
                                try { if (name != null) voice.SelectVoice(name); else if (usual != null) voice.SelectVoice(usual); } catch (ArgumentException) { }
                                voice.SpeakAsync(Text(a[3]));
                            }
                            // The voices one adds in the Windows settings, Tamil and Hindi among them, are not in that list.
                            else if (!Modern.Say(tongue, Text(a[3]), rate, () => Say("{\"kind\":\"said\"}"))) Say("{\"kind\":\"novoice\",\"tongue\":" + Q(tongue) + "}");
                            break;
                        case "words":
                            words = Text(a[1]).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split('\t')).Where(l => l.Length == 2 && l[1].Trim().Length > 0).Select(l => new KeyValuePair<string, string>(l[0], l[1].Trim())).Distinct().ToList();
                            lock (Turn) { if (ears != null) foreach (var e in ears) e.Dispose(); ears = null; }
                            // Ready before the first word is spoken.
                            Begin(true); lock (Turn) { turn++; foreach (var e in ears.Concat(asks)) { e.Start(null); e.Close(); } }
                            if (hands != null) Hands(true);
                            Say("{\"kind\":\"ready\"}");
                            break;
                        case "begin": lock (Turn) Enough(); Begin(a.Length > 1 && a[1] == "answer"); break;
                        case "screen": Screen(a.Length > 1 && a[1].Length > 0 ? Text(a[1]).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries) : new string[0]); break;
                        case "pcm": { var pcm = Convert.FromBase64String(a[1]); lock (Turn) { Talk.Add(pcm); if (ears != null) foreach (var e in ears) e.Add(pcm); if (asking && asks != null) foreach (var e in asks) e.Add(pcm); } break; }
                        case "end": End(); break;
                        case "drop": lock (Turn) { turn++; if (ears != null) foreach (var e in ears) { e.Start(null); e.Close(); } if (asks != null) foreach (var e in asks) e.Close(); } break;
                        case "hands": Hands(a[1] == "on"); break;
                        case "answer": Answer(a[1] == "on"); break;
                        case "apcm": if (answers != null) { var pcm = Convert.FromBase64String(a[1]); foreach (var e in answers) e.Add(pcm); } break;
                        case "hpcm": { var pcm = Convert.FromBase64String(a[1]); if (hands != null) foreach (var e in hands) e.Add(pcm); InRoom(pcm, false); break; }
                        case "npcm": InRoom(Convert.FromBase64String(a[1]), true); break;
                        case "follow": lock (Turn) if (open) { Enough(); Follow(heardAll, double.Parse(a[1], CultureInfo.InvariantCulture)); } break;
                        case "enough": lock (Turn) Enough(); break;
                        case "load": Task.Run(() => { try { Writer.Load(); } catch (Exception e) { Say("{\"kind\":\"error\",\"error\":" + Q(e.Message) + "}"); } }); break;
                        case "stop": Quiet(); break;
                        case "info":
                            using (var s = new SpeechSynthesizer())
                                Say("{\"kind\":\"info\",\"voices\":[" + string.Join(",", s.GetInstalledVoices().Where(v => v.Enabled).Select(v => Q(v.VoiceInfo.Name)))
                                    + "],\"languages\":[" + string.Join(",", SpeechRecognitionEngine.InstalledRecognizers().Select(r => Q(r.Culture.Name)).Distinct()) + "]}");
                            break;
                    }
                }
                catch (Exception e) { Say("{\"kind\":" + Q(a[0] == "listen" ? "heard" : a[0] == "end" ? "command" : "error") + ",\"error\":" + Q(e.Message) + "}"); }
            }
        }
        return 0;
    }
}

/// Windows keeps a voice profile for its user. From the first things it hears it decides once whether that is the voice of a man
/// or of a woman, and holds on to it for good. After a sentence that is no command it was often wrong: "click save" went from
/// 99% to 77%, "do it now" from 96% to 56%. So the ears for commands get a profile of their own, called Raptra, in which
/// nothing is decided. The one of Windows stays as it is.
static class OwnProfile
{
    const string Id = @"HKEY_CURRENT_USER\Software\Microsoft\Speech\RecoProfiles\Tokens\{6B1D3C52-7E0A-4F6E-9B57-524150545241}", Recogniser = "{DAC9F469-0C67-4643-9258-87EC128C5941}";

    // Windows' own speech interface (sapi.h). Only what is used here has a name.
    [ComImport, Guid("C2B5F241-DAA0-4507-9E16-5A1EAA2B7A5C"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISpRecognizer
    {
        void _1(); void _2(); void _3(); void _4(); void _5(); void _6(); void _7(); void _8(); void _9(); void _10(); void _11();
        void SetRecoProfile(ISpObjectToken token);
    }
    [ComImport, Guid("14056581-E16C-11D2-BB90-00C04F8EE6C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISpDataKey
    {
        void _1(); void _2(); void _3(); void _4();
        void SetDWORD([MarshalAs(UnmanagedType.LPWStr)] string name, int value);
        void _6(); void _7(); void _8(); void _9();
        [PreserveSig] int DeleteValue([MarshalAs(UnmanagedType.LPWStr)] string name);
    }
    [ComImport, Guid("14056589-E16C-11D2-BB90-00C04F8EE6C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISpObjectToken
    {
        void _1(); void _2();
        void SetStringValue([MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string value);
        void _4(); void _5(); void _6(); void _7();
        void CreateKey([MarshalAs(UnmanagedType.LPWStr)] string name, out ISpDataKey key);
        void _9(); void _10(); void _11(); void _12();
        void SetId([MarshalAs(UnmanagedType.LPWStr)] string category, [MarshalAs(UnmanagedType.LPWStr)] string id, [MarshalAs(UnmanagedType.Bool)] bool create);
    }

    /// Before anything else is asked of it. When it does not work, the profile of Windows is used, as in every other program.
    public static void Give(SpeechRecognitionEngine e)
    {
        try
        {
            var mine = (ISpObjectToken)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("EF411752-3736-4CB4-9C8C-8EF4CCB58EFE")));
            mine.SetId(null, Id, true);
            mine.SetStringValue(null, "Raptra");
            ISpDataKey about;
            mine.CreateKey(Recogniser, out about);
            about.SetDWORD("Autodetection", 0);
            foreach (var decided in new[] { "Model Characteristic 1", "Model Characteristic 2" }) about.DeleteValue(decided);
            // .NET does not offer the profile, so it is given to what lies underneath.
            const BindingFlags F = BindingFlags.NonPublic | BindingFlags.Instance;
            var sapi = typeof(SpeechRecognitionEngine).GetField("_sapiRecognizer", F).GetValue(e);
            var proxy = sapi.GetType().GetField("_proxy", F).GetValue(sapi);
            ((ISpRecognizer)proxy.GetType().BaseType.GetField("_recognizer", F).GetValue(proxy)).SetRecoProfile(mine);
        }
        catch (Exception x) { RaptraSpeech.Note("own voice profile: " + x.GetType().Name + ": " + x.Message); }
    }
}

/// The voices of Windows itself (Settings > Time & language > Speech). They are only reached through Windows' newer
/// interface, by name: so nothing extra has to be installed or linked, and where it is missing there simply is no voice.
static class Modern
{
    static System.Media.SoundPlayer player;
    static int turn;

    public static void Stop() { Interlocked.Increment(ref turn); var p = player; if (p != null) p.Stop(); }

    public static bool Say(string tongue, string text, int rate, Action said)
    {
        try
        {
            var type = Type.GetType("Windows.Media.SpeechSynthesis.SpeechSynthesizer, Windows.Media, ContentType=WindowsRuntime");
            if (type == null) return false;
            object fits = null;
            foreach (var v in (System.Collections.IEnumerable)type.GetProperty("AllVoices", BindingFlags.Public | BindingFlags.Static).GetValue(null))
                if (((string)v.GetType().GetProperty("Language").GetValue(v)).Split('-')[0].ToLowerInvariant() == tongue) { fits = v; break; }
            if (fits == null) return false;
            var mine = Interlocked.Increment(ref turn);
            Task.Run(() =>
            {
                try
                {
                    var wav = Spoken(type, fits, text, rate);
                    if (mine != Volatile.Read(ref turn)) return;
                    using (var p = player = new System.Media.SoundPlayer(new MemoryStream(wav))) p.PlaySync();
                    if (mine == Volatile.Read(ref turn)) said();
                }
                catch (Exception) { said(); }
            });
            return true;
        }
        catch (Exception) { return false; }
    }

    /// The text as a WAV file.
    public static byte[] Spoken(Type type, object voice, string text, int rate)
    {
        var s = Activator.CreateInstance(type);
        type.GetProperty("Voice").SetValue(s, voice);
        try { var o = type.GetProperty("Options").GetValue(s); o.GetType().GetProperty("SpeakingRate").SetValue(o, Math.Pow(1.1, rate)); } catch (Exception) { }
        var op = type.GetMethod("SynthesizeTextToStreamAsync").Invoke(s, new object[] { text });
        var result = type.Assembly.GetType("Windows.Media.SpeechSynthesis.SpeechSynthesisStream") ?? Type.GetType("Windows.Media.SpeechSynthesis.SpeechSynthesisStream, Windows.Media, ContentType=WindowsRuntime");
        var ext = Assembly.Load("System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
        var asTask = ext.GetType("System.WindowsRuntimeSystemExtensions").GetMethods().First(m => m.Name == "AsTask" && m.IsGenericMethodDefinition && m.GetGenericArguments().Length == 1 && m.GetParameters().Length == 1);
        var task = (Task)asTask.MakeGenericMethod(result).Invoke(null, new[] { op });
        if (!task.Wait(15000)) throw new TimeoutException();
        var stream = task.GetType().GetProperty("Result").GetValue(task);
        var plain = (Stream)ext.GetType("System.IO.WindowsRuntimeStreamExtensions").GetMethods().First(m => m.Name == "AsStreamForRead" && m.GetParameters().Length == 1).Invoke(null, new[] { stream });
        using (var o = new MemoryStream()) { plain.CopyTo(o); return o.ToArray(); }
    }
}

/// What one recogniser made of it.
sealed class Heard
{
    public readonly string Text; public readonly double Sure, Weakest;
    /// It was talk, not a command.
    public bool Talk;
    public Heard(string text, double sure, double weakest = 1) { Text = text; Sure = sure; Weakest = weakest; }
}

/// Sound that is still arriving: reading waits for more, until it is closed.
sealed class Pipe : Stream
{
    readonly Queue<byte[]> _q = new Queue<byte[]>();
    int _at;
    long _read;
    bool _done;
    public void Add(byte[] b) { lock (_q) { if (_done) return; _q.Enqueue(b); Monitor.PulseAll(_q); } }
    public void Finish() { lock (_q) { _done = true; Monitor.PulseAll(_q); } }
    public override int Read(byte[] b, int o, int n)
    {
        lock (_q)
        {
            var got = 0;
            while (got < n)
            {
                while (_q.Count == 0 && !_done) Monitor.Wait(_q);
                if (_q.Count == 0) break;
                var f = _q.Peek();
                var k = Math.Min(n - got, f.Length - _at);
                Buffer.BlockCopy(f, _at, b, o + got, k);
                got += k; _at += k; _read += k;
                if (_at == f.Length) { _q.Dequeue(); _at = 0; }
            }
            return got;
        }
    }
    public override bool CanRead { get { return true; } }
    public override bool CanSeek { get { return false; } }
    public override bool CanWrite { get { return false; } }
    public override long Length { get { return -1; } }
    public override long Position { get { return _read; } set { } }
    public override long Seek(long o, SeekOrigin w) { return _read; }
    public override void SetLength(long v) { }
    public override void Write(byte[] b, int o, int n) { }
    public override void Flush() { }
}

/// What a recogniser is for: commands with the keys held, answers and nothing else, answers in an open microphone, or its name.
enum Hear { Held, Only, Answers, Name }

/// One Windows recogniser that knows only Raptra's commands, plus "something else" so that ordinary talk does not
/// have to be squeezed into one of them.
sealed class Ear : IDisposable
{
    public static readonly SpeechAudioFormatInfo Format = new SpeechAudioFormatInfo(24000, AudioBitsPerSample.Sixteen, AudioChannel.Mono);
    const string Other = "other", OnScreen = "screen";
    readonly SpeechRecognitionEngine _e;
    readonly CultureInfo _c;
    readonly Hear _for;
    readonly ManualResetEvent _over = new ManualResetEvent(true);
    readonly List<RecognitionResult> _got = new List<RecognitionResult>();
    Grammar _screen;
    Pipe _pipe;
    bool _on, _sent;
    public event Action<Heard> Caught;
    public event Action<double> Named;

    public Ear(RecognizerInfo info, List<KeyValuePair<string, string>> words, Hear what)
    {
        _c = info.Culture;
        _for = what;
        _e = new SpeechRecognitionEngine(info);
        OwnProfile.Give(_e);
        _e.UpdateRecognizerSetting("CFGConfidenceRejectionThreshold", 0); // every guess comes with how sure it is
        // It must hear tomorrow what it hears today.
        foreach (var learns in new[] { "AdaptationOn", "PersistedBackgroundAdaptation" }) try { _e.UpdateRecognizerSetting(learns, 0); } catch (Exception x) { if (!(x is KeyNotFoundException || x is ArgumentException || x is InvalidOperationException)) throw; }
        var open = what == Hear.Name || what == Hear.Answers;
        _e.EndSilenceTimeout = TimeSpan.FromMilliseconds(open ? 250 : 450);
        _e.EndSilenceTimeoutAmbiguous = TimeSpan.FromMilliseconds(what == Hear.Name ? 300 : open ? 450 : 700);
        if (what == Hear.Name) Listen();
        else
        {
            Func<string, string[]> of = k => words.Where(w => w.Key == k).Select(w => w.Value).Distinct().ToArray();
            Load("phrase", of("phrase"));
            Load("ends", of("ends"));
            Load("open", of("opener"), of("name"));
            Load("close", new[] { "close", "quit" }, of("name"));
            Load("level", of("level"), Enumerable.Range(0, 21).Select(i => Number(i * 5)).ToArray(), new[] { "percent" });
            Load("page", new[] { "open" }, of("page"), new[] { "settings" });
            // Names that are not on the screen or not installed. Without them, "press send" becomes "press enter" as soon as
            // there is no Send button. What it hears stays what was said, and the app or the model deals with it.
            if (what != Hear.Only)
            {
                var press = Start();
                press.Append(new Choices("click", "click on", "press"));
                press.Append(new Choices(Buttons));
                Now(press);
                _e.LoadGrammar(new Grammar(press) { Name = "else" });
                var apps = Apps.Except(of("name"), StringComparer.OrdinalIgnoreCase).ToArray();
                Load("else", of("opener"), apps);
                Load("else", new[] { "close", "quit" }, apps);
            }
            if (what != Hear.Only) { var o = Start(); o.AppendWildcard(); _e.LoadGrammar(new Grammar(o) { Name = Other }); }
        }
        _e.SpeechRecognized += (s, r) => Got(r.Result);
        _e.RecognizeCompleted += (s, r) => { _on = false; _over.Set(); };
    }

    static readonly string[] Buttons = ("save|save as|save all|send|send now|send message|reply|reply all|forward|archive|delete|remove|cancel|okay|apply|submit|confirm|continue|next|previous|back|home|search|find|filter|sort|"
        + "settings|options|preferences|profile|account|menu|more|more options|help|about|share|copy|paste|cut|undo|redo|edit|view|file|insert|format|tools|window|new|new message|new chat|new folder|new file|new document|new window|"
        + "compose|create|add|add to cart|buy now|cart|checkout|pay|order|sign in|sign out|sign up|log in|log out|login|register|subscribe|follow|like|comment|post|publish|upload|download|install|update|print|export|import|refresh|"
        + "start|run|record|call|video call|join|leave|accept|decline|reject|allow|block|skip|done|finish|try again|retry|learn more|read more|show more|show all|see all|view all|select all|clear|clear all|reset|restore|duplicate|"
        + "rename|move|pin|star|bookmark|favorites|history|downloads|notifications|messages|inbox|drafts|sent|spam|trash|contacts|calendar|photos|documents|name|password|email|username|address|phone|date|title|subject|description|"
        + "language|privacy|security|general|advanced|details|summary|overview|dashboard|reports|users|projects|tasks|maps|directions|translate|attach|attach file|camera|microphone").Split('|');
    static readonly string[] Apps = ("notepad|chrome|google chrome|edge|microsoft edge|firefox|whatsapp|telegram|signal|discord|slack|teams|zoom|skype|outlook|gmail|word|excel|powerpoint|onenote|spotify|youtube|netflix|instagram|facebook|twitter|"
        + "calculator|calendar|camera|photos|paint|file explorer|settings|task manager|terminal|visual studio|visual studio code|steam|photoshop|google maps|google drive|dropbox|downloads|documents|pictures|music|desktop").Split('|');

    /// The name, alone or with anything after it, against everything else and against words that sound close to it.
    void Listen()
    {
        var alone = new GrammarBuilder(new Choices(RaptraSpeech.Names)) { Culture = _c };
        var more = new GrammarBuilder(new Choices(RaptraSpeech.Names)) { Culture = _c };
        more.AppendWildcard();
        var near = new GrammarBuilder(new Choices("raptor", "rapture", "rapper", "wrap", "wrap it", "rap", "trap", "rather", "chapter", "after", "captain", "rabbit", "wrapped", "rapid", "laptop", "extra", "perhaps", "open")) { Culture = _c };
        near.AppendWildcard();
        var any = new GrammarBuilder { Culture = _c };
        any.AppendWildcard();
        foreach (var g in new[] { alone, more }) _e.LoadGrammar(new Grammar(g) { Name = "name" });
        foreach (var g in new[] { near, any }) _e.LoadGrammar(new Grammar(g) { Name = Other });
    }

    GrammarBuilder Start()
    {
        var g = new GrammarBuilder { Culture = _c };
        // The name may come first with the keys held too.
        if (_for == Hear.Held) g.Append(new GrammarBuilder(new Choices(RaptraSpeech.Names)) { Culture = _c }, 0, 1);
        return g;
    }
    /// The last part may be left out when there are three ("volume forty [percent]").
    void Load(string name, params string[][] parts)
    {
        if (parts.Any(p => p.Length == 0)) return;
        var g = Start();
        for (var i = 0; i < parts.Length; i++) if (name == "level" && i == 2) g.Append(new GrammarBuilder(new Choices(parts[i])) { Culture = _c }, 0, 1); else g.Append(new Choices(parts[i]));
        if (name == "close" || name == "ends") Now(g);
        _e.LoadGrammar(new Grammar(g) { Name = name });
    }
    void Now(GrammarBuilder g) { g.Append(new GrammarBuilder("do it now") { Culture = _c }, 0, 1); }
    static string Number(int n)
    {
        string[] o = { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen" },
            t = { "", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety" };
        return n == 100 ? "one hundred" : n < 20 ? o[n] : t[n / 10] + (n % 10 > 0 ? " " + o[n % 10] : "");
    }

    public void Open()
    {
        if (_on) { Close(); _over.WaitOne(1000); }
        lock (_got) _got.Clear();
        _pipe = new Pipe();
    }
    /// Starts to listen, once per turn. Until then the sound is kept, and it catches up faster than anyone talks.
    public void Start(string[] names)
    {
        if (_on || _pipe == null) return;
        _sent = names != null && names.Any(n => n.StartsWith("sent", StringComparison.OrdinalIgnoreCase));
        if (_screen != null) { _e.UnloadGrammar(_screen); _screen = null; }
        if (names != null && names.Length > 0)
        {
            // With a “#”: the numbers that Raptra shows on everything. They also count alone: "twelve".
            string[] numbers = names.Where(n => n[0] == '#').Select(n => n.Substring(1)).ToArray(), named = names.Where(n => n[0] != '#').ToArray();
            var ways = new List<GrammarBuilder>();
            if (named.Length > 0) { var a = new GrammarBuilder { Culture = _c }; a.Append(new Choices("click", "click on", "press")); a.Append(new Choices(named)); Now(a); ways.Add(a); }
            if (numbers.Length > 0) { var a = new GrammarBuilder { Culture = _c }; a.Append(new GrammarBuilder(new Choices("click", "press", "number", "click number", "right click", "double click")) { Culture = _c }, 0, 1); a.Append(new Choices(numbers)); ways.Add(a); }
            var g = Start();
            g.Append(new Choices(ways.ToArray()));
            try { _e.LoadGrammar(_screen = new Grammar(g) { Name = OnScreen }); } catch (Exception e) { if (!(e is FormatException || e is InvalidOperationException || e is ArgumentException)) throw; _screen = null; }
        }
        _over.Reset();
        _on = true;
        _e.SetInputToAudioStream(_pipe, Format);
        _e.RecognizeAsync(RecognizeMode.Multiple);
    }
    public void Add(byte[] pcm) { var p = _pipe; if (p != null) p.Add(pcm); }
    public void Close() { var p = _pipe; if (p != null) p.Finish(); }

    void Got(RecognitionResult r)
    {
        if (r == null || r.Grammar == null || string.IsNullOrEmpty(r.Text)) return;
        if (_for == Hear.Held || _for == Hear.Only) { lock (_got) _got.Add(r); return; }
        if (r.Grammar.Name == Other) return;
        if (_for == Hear.Answers) { if (Caught != null) Caught(new Heard(r.Text, r.Confidence, Weakest(r))); return; }
        var name = r.Words.FirstOrDefault(w => w.Text.StartsWith("rap"));
        if (Named != null && r.Audio != null && name != null && name.Confidence >= 0.9) Named(r.Audio.AudioPosition.TotalSeconds);
    }

    /// The words of the command itself. A clearly spoken "Raptra" says nothing about what came after it.
    static List<RecognizedWordUnit> Said(RecognitionResult r)
    {
        var w = r.Words.ToList();
        var name = w.FindIndex(x => x.Text.StartsWith("rap"));
        return name < 0 || name > 1 ? w : w.Skip(name + (name + 1 < w.Count && w[name].Text == "rap" && w[name + 1].Text == "tra" ? 2 : 1)).ToList();
    }
    static double Weakest(RecognitionResult r) { var w = Said(r); return w.Count == 0 ? 0 : w.Min(x => (double)x.Confidence); }
    static double Sure(RecognitionResult r) { var w = Said(r); return w.Count == r.Words.Count || w.Count == 0 ? r.Confidence : Math.Min(r.Confidence, w.Average(x => (double)x.Confidence)); }
    static int Syllables(string t) { return t.Split(' ').Sum(w => Math.Max(1, System.Text.RegularExpressions.Regex.Matches(System.Text.RegularExpressions.Regex.Replace(w, "(?<=[^aeiouy])e$", ""), "[aeiouy]+").Count)); }

    /// Everything that was said, if all of it was commands. `span`: how long the user talked. A command that covers only
    /// a part of that, or that nobody says that slowly, was not what was said.
    public Heard Wait(int ms, double span)
    {
        _over.WaitOne(ms);
        lock (_got)
        {
            if (_got.Any(r => r.Grammar.Name == Other)) return new Heard("", 0) { Talk = true };
            // Several in one breath are mostly talk that was cut into pieces. "Do it now" may follow after a pause.
            if (_got.Count == 0 || _got.Count > 2 || (_got.Count == 2 && _got[1].Text != "do it now")) return new Heard("", 0);
            var text = string.Join(", then ", _got.Select(r => r.Text));
            // "Send" is heard as "sent", or as "enter" when "sent" is not in the list. Nobody presses a folder: "press" means
            // Send, which asks before it sends. "Click sent" is the folder when there is one on the screen.
            text = System.Text.RegularExpressions.Regex.Replace(text, _sent ? "\\b(press) sent\\b" : "\\b(press|click|click on) sent\\b", "$1 send", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var pause = 0.5 * (_got.Count - 1) + (System.Text.RegularExpressions.Regex.IsMatch(text, "\\brap ?tra\\b") ? 0.7 : 0);
            if (_got.Sum(r => r.Audio == null ? 0 : r.Audio.Duration.TotalSeconds) < span * 0.85 - (pause > 0 ? 0.4 : 0) || span > 0.7 + 0.3 * Syllables(text) + pause) return new Heard("", 0);
            return new Heard(text, _got.Min(r => Sure(r)), _got.Min(r => Weakest(r)));
        }
    }
    public void Dispose() { Close(); _over.WaitOne(500); _e.Dispose(); }
}
