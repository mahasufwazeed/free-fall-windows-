namespace Freefall.Core;

/// What a hand does with a key or a button. `Other`: it moves the mouse or turns the wheel.
public enum Hand { Down, Up, Other }

/// Nobody at the PC gets through while this is on; what Freefall itself sends does. Used by one thread only, but for `On`.
public sealed class InputLock
{
    /// Buttons of the mouse are counted from here, keys below.
    public const uint Button = 0x1000;
    volatile bool _on;
    long _kept;
    /// Went down before the lock, and is still held. Its way up has to get through, or it would stay down for ever.
    readonly HashSet<uint> _held = [];
    public bool On { get => _on; set => _on = value; }
    public long Kept => Interlocked.Read(ref _kept);

    public bool Keeps(Hand hand, uint what, bool ours)
    {
        if (ours) return false;
        var on = _on;
        if (hand == Hand.Up && _held.Remove(what)) return false;
        if (hand == Hand.Down && !on) _held.Add(what);
        if (on) Interlocked.Increment(ref _kept);
        return on;
    }
}

/// Which of the two locks are on, and when something about them has to be done.
public readonly record struct Locks(bool Display, bool Input)
{
    public bool Any => Display || Input;
    public bool Both => Display && Input;

    /// What the display says, and how whoever may do that gets the PC back.
    public (string Title, string How) Words() => (Input ? "This PC is locked" : "This display is locked",
        Input ? "Only the connected phone can see and use it.\nTo unlock it here: press Ctrl+Alt+Del, choose “Lock”, and sign in to Windows."
              : "Only the connected phone can see it.\nTo unlock it here: press the Windows key and L, and sign in to Windows.");

    /// In one line, for the panel and the log.
    public string Say() => Both ? "Display, keyboard and mouse are locked" : Display ? "The display is locked" : Input ? "Keyboard and mouse are locked" : "Nothing is locked";

    /// Somebody at the PC pressed Ctrl+Alt+Del and opened a window that runs as administrator, such as the Task Manager.
    /// Freefall does not see the keyboard there, so Windows itself has to lock.
    public const int Suspect = 60_000;
    public static bool Slips(bool input, bool adminInFront, long now, long secureAt) => input && adminInFront && secureAt > 0 && now - secureAt < Suspect;
}
