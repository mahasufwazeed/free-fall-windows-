using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.Agent;

/// An order that is spoken into a phone which cannot write it down itself, such as an iPhone with Raptra on its home screen.
/// Its sound comes here and takes the same way as what is said into the microphone of the PC: first the commands, which stay
/// on this PC, then Windows or the company the user chose.
public sealed partial class AppState
{
    /// One order on its way.
    sealed class Letter(PhoneDevice phone, long round)
    {
        /// The files this order is about.
        public List<string> Files = [];
        const int Most = 60 * Media.SampleRate * 2;
        public readonly PhoneDevice Phone = phone;
        public readonly long Round = round;
        readonly InOrder _in = new();
        readonly Wider _wider = new();
        readonly MemoryStream _pcm = new();
        public int Came { get { lock (_in) return _in.Came + _in.Lost; } }
        public int Lost { get { lock (_in) return _in.Lost; } }
        /// From two relays at the same time.
        public void Add(SoundPiece p) { lock (_in) Write(_in.Take(p, Environment.TickCount64)); }
        void Write(List<SoundPiece> all) { foreach (var q in all) if (q.Kind is SoundKind.Sound or SoundKind.Fine && q.Body.Length <= 8000 && _pcm.Length < Most) _pcm.Write(_wider.Up(q.Kind == SoundKind.Fine ? Mulaw.Unpack(q.Body) : Adpcm.Unpack(q.Body))); }
        public byte[] All { get { lock (_in) { Write(_in.Rest()); return _pcm.ToArray(); } } }
    }
    volatile Letter? _letter;
    /// The files that belong to the words that are being written down.
    List<string> _voiceFiles = [];
    /// Whose words are being written down right now. Null: those of the user at the PC.
    PhoneDevice? _voiceFrom;
    /// What comes late belongs to an earlier order.
    readonly Dictionary<string, long> _lettersOver = [];

    /// `on`: the user begins. Not on: that was all, in so many pieces, or never mind.
    async void VoiceFromPhone(PhoneDevice d, JsonElement m)
    {
        long N(string name) => m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : 0;
        bool Is(string name) => m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
        var round = N("round");
        if (round <= _lettersOver.GetValueOrDefault(d.Id)) return;
        if (Is("on"))
        {
            if (_letter is { } old && old.Phone.Id == d.Id && old.Round >= round) return;
            _letter = new(d, round);
            _session?.Hot(10);
            if (Commandable) _ = Speech.Ready(); // so that it knows the commands when the sentence is over
            return;
        }
        if (_letter is not { } l || l.Phone.Id != d.Id || l.Round != round) return;
        _lettersOver[d.Id] = round;
        if (Is("drop")) { _letter = null; return; }
        // The last pieces may still be on their way.
        for (var (all, end) = (N("n"), Environment.TickCount64 + 2500); l.Came < all && Environment.TickCount64 < end;) await System.Threading.Tasks.Task.Delay(50);
        if (_letter == l) _letter = null;
        l.Files = FilesOf(m);
        _voiceFiles = l.Files;
        var pcm = l.All;
        Log.Write($"phone: said something ({pcm.Length / 48000.0:0.0} s, {l.Lost} pieces lost)");
        void No(string why) { _phoneNote = why; TellPhones(true); }
        if (LiveOn || LiveStarting) { No("Live is on. Open the live view to talk with it, or end it first."); return; }
        if (Talking || _voiceFrom is not null) { No("Raptra is listening to someone else right now. Please say it again."); return; }
        if (pcm.Length < Media.SampleRate * 2 * 0.3) { Heard(d, "", true); return; }
        if (!S.Covers(Recipients)) { NeedsConsent = true; No($"Raptra asks on the PC whether {Disclosure.List(AskedRecipients)} may get your screen. Answer it there once."); return; }
        _phoneNote = null;
        _voiceFrom = d;
        try
        {
            var command = Commandable && SpeechHelper.Available ? await CommandIn(pcm) : "";
            // Both ears have to agree before it is a command. Windows writes it down here, so nothing leaves the PC for this.
            (string Text, double Sure) written = ("", 0);
            var here = S.VoiceLocal || (Confirming is not null && !(Missions && _session is { Open: true }));
            if (here || command.Length > 0) try { written = await Speech.Listen(pcm, here ? S.Language : ""); } catch (Exception e) when (!here && e is InvalidOperationException or TimeoutException) { }
            if (command.Length > 0 && l.Files.Count == 0 && Agree.Fits(command, written.Text) && (!_locked || OnlyThePc(command)))
            {
                (_viaPhone, _orderFrom, Caption) = (true, d, $"“{command}”");
                Rest();
                if (TryHere(command, true)) { _voiceFrom = null; Heard(d, command, true); TellPhones(true); return; }
            }
            if (here) { Log.Write($"heard: {written.Text.Length} characters, {written.Sure:P0} sure"); WrittenDown(written.Text, written.Sure >= 0.45); return; } // never the words
            _ = GiveUp(d);
            await Sentence(pcm);
        }
        catch (Exception e) when (e is InvalidOperationException or TimeoutException or IOException or System.ComponentModel.Win32Exception) { Log.Write($"phone: not written down: {e.Message}"); WrittenDown("", true); }
        if (_session is not { Open: true } && !S.VoiceLocal && _voiceFrom is not null) { _voiceFrom = null; No("The brain on the PC is not running yet."); }
    }
    /// A command, as Windows itself hears it. Empty: none.
    async System.Threading.Tasks.Task<string> CommandIn(byte[] pcm)
    {
        await System.Threading.Tasks.Task.WhenAny(Speech.Ready(), System.Threading.Tasks.Task.Delay(6000));
        if (!Speech.CanCommand || Talking) return "";
        Speech.Begin(Confirming is not null);
        await System.Threading.Tasks.Task.WhenAny(TellNames(), System.Threading.Tasks.Task.Delay(900));
        for (var i = 0; i < pcm.Length; i += 9600) Speech.Pcm(pcm[i..Math.Min(pcm.Length, i + 9600)]);
        return await Speech.End() ?? "";
    }
    /// Nobody writes it down: the next order must not wait for that.
    async System.Threading.Tasks.Task GiveUp(PhoneDevice d)
    {
        await System.Threading.Tasks.Task.Delay(20_000);
        if (_voiceFrom == d) WrittenDown("", true);
    }

    /// The words are there. Not `sure`: the user reads them on the phone first, and sends them from there.
    void WrittenDown(string text, bool sure)
    {
        if (_voiceFrom is not { } d) return;
        _voiceFrom = null;
        text = text.Trim();
        Heard(d, text, sure);
        if (Confirming is not null) { if (text.Length > 0) OnlyAnswer(text); }
        else if (text.Length == 0) Say(Status.Idle, null);
        else if (sure) { Caption = $"“{text}”"; if (_voiceFiles.Count > 0 && Confirming is null) OrderWithFiles(d, text, true, null, _voiceFiles); else OrderFromPhone(d, text, true, null); }
        else Say(Status.Idle, null);
        TellPhones(true);
    }
    void Heard(PhoneDevice d, string text, bool sure) => Phones.Post(d, new() { ["t"] = "heard", ["text"] = Cut(text, 2000), ["sure"] = sure });
}
