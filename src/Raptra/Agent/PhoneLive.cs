using System.Text.Json;
using System.Text.Json.Nodes;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.Agent;

/// Live with the phone: the same conversation with the same model as on the PC, with the same tools and the same questions.
/// Only the microphone and the loudspeaker are those of the phone. The key stays here.
public sealed partial class AppState
{
    /// The phone that talks with the Live model.
    sealed class Call(PhoneDevice phone, long round, VoiceLine voice)
    {
        /// This long without a word from it, and the phone is gone. On the way from Wi-Fi to mobile data it is silent for some seconds.
        public const int Gone = 20_000;
        public readonly PhoneDevice Phone = phone;
        public readonly long Round = round;
        public readonly VoiceLine Voice = voice;
        public readonly InOrder In = new();
        public readonly Wider Wider = new();
        public readonly Lock Gate = new();
        public readonly long Began = Environment.TickCount64;
        public long HeardAt = Environment.TickCount64;
        public bool Quiet = true, Over;
        public double Heard;
        public string You = "", It = "", Shown = "";
        public long WordsAt, WeighedAt = Environment.TickCount64;
        /// The first words of an answer were sent.
        public bool Answers;
        int _came, _lost;
        /// Much of what the user says does not arrive.
        public bool Weak;
        /// Every few seconds. One piece that is gone says nothing.
        public void Weigh()
        {
            var (came, lost) = (In.Came - _came, In.Lost - _lost);
            (_came, _lost, WeighedAt) = (In.Came, In.Lost, Environment.TickCount64);
            if (came + lost >= 10) Weak = lost * 100 / (came + lost) >= (Weak ? 5 : 12);
        }
    }
    volatile Call? _call;
    /// Live has to end first, before it can go on with the phone.
    bool _handOver;
    long _handOverAt;
    /// The question about the company came from a phone: a yes to it does not switch on the microphone of the PC.
    bool _callAsks;
    /// Why there is no conversation with the phone, for the phone.
    string? _callWhy;
    /// Each time a phone wants to talk it counts one up. What comes late belongs to an earlier conversation.
    readonly Dictionary<string, long> _callsOver = [];
    long _callLast;
    public bool PhoneTalks => _call is not null && (LiveOn || LiveStarting);

    void FromPhoneLive(PhoneDevice d, JsonElement m)
    {
        var round = m.TryGetProperty("round", out var r) && r.ValueKind == JsonValueKind.Number && r.TryGetInt64(out var i) ? i : 0;
        if (round <= 0) return;
        if (!m.TryGetProperty("on", out var on) || on.ValueKind != JsonValueKind.True)
        {
            _callsOver[d.Id] = Math.Max(_callsOver.GetValueOrDefault(d.Id), round);
            if (_call is { } now && now.Phone.Id == d.Id && now.Round <= round) { Log.Write("live: ended on the phone"); LeaveLive(null); }
            return;
        }
        _callLast = Math.Max(_callLast, round);
        if (round <= _callsOver.GetValueOrDefault(d.Id) || _call is { } c && c.Phone.Id == d.Id && c.Round >= round) return;
        _callWhy = null;
        if (_locked) { _callWhy = "The PC is locked. Unlock it first: nobody can click on a locked screen, not even Raptra."; return; }
        if (_session is not { Open: true }) { _callWhy = "The brain on the PC is not running yet."; return; }
        var was = LiveOn || LiveStarting;
        _call?.Voice.Dispose();
        _call = new(d, round, new((byte)round, piece => Phones.Sound(d, piece)));
        Phones.CountAnew(d);
        if (Talking) CancelTalk();
        KeepAwake();
        if (!was) { StartLive(); return; }
        // It runs already, perhaps with the microphone of the PC: it ends there and goes on here.
        Log.Write("live: goes on with the phone");
        (_handOver, _handOverAt) = (true, Environment.TickCount64);
        CloseMic();
        _player.Flush();
        _session.StopLive();
    }
    /// Said during the conversation while a question was open. The model hears nothing of it, so only a clear answer counts,
    /// and nothing else that was said becomes a new request.
    const string TapIt = "Tap the answer for this one, or give it on the PC.";
    void SaidToQuestion(Confirmation c, string text)
    {
        var said = text.Length > 400 ? null : Quick.Parse(text, Quick_Around());
        if (said is [{ What: Do.Yes }] && c.HandsOnly) { _phoneNote = TapIt; return; }
        if (said is [{ What: Do.Yes or Do.No or Do.Stop } a]) { AnswerConfirm(a.What == Do.Yes, "you, by voice on the phone"); return; }
        _unclear++;
        _phoneNote = Unclear;
        Say(Status.Waiting, Unclear);
    }
    /// Written on the phone while the conversation goes on. The model takes it like something that was said.
    void WrittenToLive(PhoneDevice d, JsonElement m)
    {
        var text = m.Text("text").Trim();
        if (FilesOf(m) is { Count: > 0 } ids) { OrderWithFiles(d, text, false, null, ids, m.TryGetProperty("round", out var of) && of.ValueKind == JsonValueKind.Number && of.TryGetInt64(out var its) ? its : 0); return; }
        if (text.Length == 0) return;
        if (text.Length > 4000) text = text[..4000];
        // Asked while it was on its way.
        if (Confirming is { } q) { SaidToQuestion(q, text); return; }
        var round = m.TryGetProperty("round", out var r) && r.ValueKind == JsonValueKind.Number && r.TryGetInt64(out var i) ? i : 0;
        if (_call is not { } c || c.Phone.Id != d.Id || c.Round != round || !LiveOn || _handOver || _session is not { Open: true } s) { _phoneNote = "That did not reach the Live model, because the conversation is over. Please send it again."; return; }
        Log.Write($"phone: wrote to Live ({text.Length} characters)"); // never the words
        _phoneNote = null;
        if (Tongue.Of(text, _tongue) is var now && now != _tongue) { _tongue = now; if (Missions) s.Speak(now); }
        c.Voice.Hush(); // who writes no longer listens
        (c.You, c.It, Caption) = (text, "", $"“{text}”");
        s.WriteLive(text, Quick.Parse(text, Quick_Around()) is [{ What: Do.Stop }]);
    }
    /// Which Live model to talk with, chosen on the phone. Only one that has a key.
    void AgentFromPhone(string name)
    {
        if (Providers.Live.FirstOrDefault(l => l.Label == name) is not { Spec: not null } l || l.Spec == NextLive.Spec || !KeyVault.Has(l.Key)) return;
        if (LiveOn || LiveStarting) LeaveLive(null);
        Log.Write($"live: {l.Label} was chosen on the phone");
        S.LiveSpec = l.Spec;
        Save(brain: true); // it gets only the keys it needs
    }

    /// Over, for the user as well as for the model.
    void LeaveLive(string? why) { _wantLive = false; _session?.StopLive(); EndLive(why); }

    void EndCall(string? why)
    {
        if (_call is not { } c) return;
        _handOver = false;
        _callWhy = why;
        _callsOver[c.Phone.Id] = Math.Max(_callsOver.GetValueOrDefault(c.Phone.Id), c.Round);
        _call = null;
        lock (c.Gate) c.Over = true;
        c.Voice.Dispose();
        Log.Write($"phone: talked for {(Environment.TickCount64 - c.Began) / 1000} s ({c.Heard:0} s of sound came, {c.In.Lost} pieces lost, {c.Voice.Sent:0} s of voice went out; packets over {Phones.Came(c.Phone)})");
        KeepAwake();
        Changed(nameof(Indicator), nameof(PhoneTalks));
    }

    /// Sound from the phone. Comes from the relays' own threads, from two of them at the same time.
    void PhoneSound(PhoneDevice d, SoundPiece p)
    {
        if (_letter is { } l && l.Phone.Id == d.Id && p.Round == (byte)l.Round) { l.Add(p); return; }
        if (_call is not { } c || c.Phone.Id != d.Id || p.Round != (byte)c.Round) return;
        lock (c.Gate)
        {
            if (c.Over) return;
            c.HeardAt = Environment.TickCount64;
            foreach (var q in c.In.Take(p, c.HeardAt))
            {
                if (q.Kind == SoundKind.Hush) { c.Voice.Skip(); continue; } // tapped on the phone
                c.Quiet = q.Kind == SoundKind.Quiet;
                if (q.Kind != SoundKind.Sound || q.Body.Length > 4000) continue;
                var pcm = Adpcm.Unpack(q.Body);
                c.Heard += pcm.Length / 16000.0;
                if (!LiveOn) continue;
                var wide = c.Wider.Up(pcm);
                _session?.Audio(wide);
                // A phone without a speech service of its own sends the answer to a question here.
                if (_answering) Speech.Answer(wide);
            }
        }
    }

    /// With every tick, five times a second.
    void LookAfterCall()
    {
        if (_call is not { } c) return;
        var silent = Environment.TickCount64 - Interlocked.Read(ref c.HeardAt);
        if (silent > Call.Gone || !S.PhoneOn || S.Phones.All(x => x.Id != c.Phone.Id))
        {
            Log.Write("live: the phone is gone");
            LeaveLive("The PC did not hear the phone any more.");
            return;
        }
        // The brain said nothing about the end of the conversation that ran before.
        if (_handOver && Environment.TickCount64 - _handOverAt > 8000) { LeaveLive("Live on the PC did not end in time. Please try again."); return; }
        // The model listens to a steady sound. Where the phone sends nothing, that is silence; a piece that is only late is not.
        if (LiveOn && !_handOver) lock (c.Gate) if (c.Quiet || silent > 1500) _session?.Audio(new byte[Media.SampleRate / 5 * 2]);
        if (Environment.TickCount64 - c.WeighedAt > 4000)
        {
            var was = c.Weak;
            lock (c.Gate) c.Weigh();
            if (c.Weak != was) Log.Write(c.Weak ? "phone: much of its sound gets lost on the way" : "phone: its sound arrives again");
        }
        // Not with every word, but the beginning of an answer at once: it can be heard already.
        var begins = c.It.Length > 0 && !c.Answers;
        c.Answers = c.It.Length > 0;
        if ((begins || Environment.TickCount64 - c.WordsAt >= 400) && $"{c.You}\n{c.It}" is var words && words != c.Shown)
        {
            (c.Shown, c.WordsAt) = (words, Environment.TickCount64);
            Phones.Post(c.Phone, new() { ["t"] = "words", ["round"] = c.Round, ["you"] = Cut(c.You, 400), ["it"] = Cut(c.It, 400) }, "words");
        }
    }

    (long At, string[] Names) _agents = (-10_000, []);
    /// What the phone needs to know to offer it.
    JsonObject LiveForPhone()
    {
        if (Environment.TickCount64 - _agents.At > 5000) _agents = (Environment.TickCount64, [.. Providers.Live.Where(l => KeyVault.Has(l.Key)).Select(l => l.Label)]);
        var now = LiveOn || LiveStarting ? _liveNow : NextLive;
        var o = new JsonObject
        {
            ["name"] = now.Label, ["company"] = Disclosure.Recipient(now.Spec), ["agents"] = new JsonArray([.. _agents.Names.Select(n => (JsonNode)n)]),
            ["on"] = LiveOn && _call is not null && !_handOver, ["starting"] = _call is not null && !LiveOn || _handOver, ["round"] = _call?.Round ?? 0, ["last"] = _callLast, ["here"] = LiveOn && _call is null, ["weak"] = _call is { Weak: true } && LiveOn, ["why"] = _callWhy is { } why ? T(why) : null,
        };
        // What runs, or what was done last, with the name of the button.
        if (_call is not null && LiveOn) o["step"] = Steps.LastOrDefault() is { State: "active" or "waiting" } s ? Rows([s])[0]!.DeepClone()
            : _talkedLive?.Steps.LastOrDefault() is { } r ? new JsonObject { ["text"] = Cut(r.Text, 200), ["state"] = r.Status, ["time"] = r.Status == "done" ? $"{r.Ms / 1000:0.0} s" : "" } : null;
        return o;
    }
}
