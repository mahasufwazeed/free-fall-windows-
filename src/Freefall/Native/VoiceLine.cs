using System.Runtime.InteropServices;
using Freefall.Core;

namespace Freefall.Native;

/// The Live model's voice on its way to a phone. The model sends ten seconds of it at once; they go out only a little ahead
/// of what can be heard, so that the relays do not drop any, and so that nearly nothing is left when the user interrupts.
public sealed class VoiceLine : IDisposable
{
    /// 200 ms: five messages a second, so that a relay that takes only a few has room for the rest.
    const int Piece = Media.SampleRate / 5 * 2;
    const double Ahead = 1.2;
    readonly Lock _gate = new();
    readonly Action<byte[]> _send;
    readonly Func<long> _clock;
    readonly byte _round;
    readonly List<byte> _rest = [];
    readonly Timer? _timer;
    Adpcm.Packer _pack = new();
    uint _n;
    long _came;
    double _until; // when the last piece that was sent will have been heard, in ms
    bool _over;
    long _skip = long.MinValue / 2;
    /// Seconds of speech that went out.
    public double Sent { get; private set; }

    /// `clock`: for tests, in milliseconds. Then `Go` is called by hand.
    public VoiceLine(byte round, Action<byte[]> send, Func<long>? clock = null)
    {
        (_round, _send, _clock) = (round, send, clock ?? (() => Environment.TickCount64));
        if (clock is null) _timer = new(_ => Go(), null, 30, 30);
    }

    public bool Speaking { get { lock (_gate) return _rest.Count > 0 || _clock() < _until; } }

    public void Play(ReadOnlySpan<byte> pcm)
    {
        lock (_gate)
        {
            if (_over) return;
            var now = _clock();
            // The rest of an answer nobody wants to hear comes without a pause.
            if (now - _skip < 700) { _skip = now; return; }
            _rest.AddRange(pcm);
            _came = now;
        }
        Go();
    }

    public void Go()
    {
        lock (_gate)
        {
            while (!_over)
            {
                var now = _clock();
                if (_until - now > Ahead * 1000) return;
                // The end of a sentence is seldom a whole piece.
                var n = _rest.Count >= Piece ? Piece : now - _came > 80 ? _rest.Count / 4 * 4 : 0;
                if (n == 0) { if (_rest.Count is > 0 and < 4 && now - _came > 80) _rest.Clear(); return; }
                var part = CollectionsMarshal.AsSpan(_rest)[..n].ToArray();
                _rest.RemoveRange(0, n);
                _send(new SoundPiece(_round, SoundKind.Sound, ++_n, _pack.Pack(MemoryMarshal.Cast<byte, short>(part))).ToBytes());
                _until = Math.Max(now, _until) + n / 2 * 1000.0 / Media.SampleRate;
                Sent += n / 2.0 / Media.SampleRate;
            }
        }
    }

    /// The user interrupted: silence, also for what is still on its way or waits in the phone.
    public void Hush()
    {
        lock (_gate)
        {
            if (_over || (_rest.Count == 0 && _clock() > _until + 500)) return;
            _rest.Clear();
            (_until, _pack) = (0, new());
            _send(new SoundPiece(_round, SoundKind.Hush, ++_n, []).ToBytes());
        }
    }
    /// The user wants silence without a word: also what the model still sends of this answer is left out.
    public void Skip() { lock (_gate) if (Speaking) _skip = _clock(); Hush(); }
    public void Dispose() { lock (_gate) { _over = true; _rest.Clear(); } _timer?.Dispose(); }
}
