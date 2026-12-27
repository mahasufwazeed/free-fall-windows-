using System.Text.Json;
using System.Text.Json.Nodes;
using Freefall.Core;
using Freefall.Native;

namespace Freefall.Agent;

/// The display lock and the keyboard and mouse lock. Both can be switched on here and on the phone. Off again: on the phone,
/// or here with a sign-in to Windows. Nothing at the PC itself says "unlock", or the lock would be worth nothing.
public sealed partial class AppState
{
    Locks _locks;
    public Locks Locks => _locks;
    /// Why something is not locked, or what the lock does not hold. For the phone.
    string? _lockNote;
    const string NoPhone = "Connect a phone first. With keyboard and mouse locked only the phone could use this PC.",
        AtPc = "Unlock it on your phone, or sign in to Windows here: press Ctrl+Alt+Del, choose “Lock”, and sign in",
        AdminFront = "A window that runs as administrator is in front on the PC. Its keyboard and mouse still reach that window.";
    long _secureAt, _frontAt;
    /// The last word of each phone about the locks. What comes late does not undo what came after it.
    readonly Dictionary<string, long> _lockSaid = [];
    public bool HasPhone => S.PhoneOn && S.Phones.Count > 0;

    /// Both, one or none. All of it, or nothing and the reason.
    public string? Lock(bool display, bool input, string by)
    {
        var (was, now) = (_locks, new Locks(display, input));
        if (now == was) return null;
        if (now.Any && _locked) return "Windows itself is locked on that PC. Nobody gets in there.";
        if (now.Input && !was.Input)
        {
            if (!HasPhone) return NoPhone;
            if (Hooks is null) return "Windows does not let Freefall watch the keyboard and mouse on this PC.";
        }
        if (Hooks is not null && !now.Input) Hooks.Locked = false;
        if (_overlay.Shade(now) is { } problem) { if (Hooks is not null) Hooks.Locked = was.Input; return problem; }
        if (Hooks is not null) Hooks.Locked = now.Input;
        _locks = now;
        _lockNote = now.Input && Desk.Touch ? "The PC has a touch screen. It still takes fingers."
            : now.Display && !was.Display && !Gamma.Works ? "The display of this PC (HDR, perhaps) shows the Start menu and messages of Windows above the blur." : null;
        Log.Write($"locks: {now.Say().ToLowerInvariant()} (by {by}{(was.Input && !now.Input ? $", {Hooks?.Kept} keys and movements were kept away" : "")})");
        if (now.Input && !was.Input)
        {
            (_secureAt, _frontAt) = (0, 0);
            // Nobody at the PC talks to it now, either.
            if (Talking) CancelTalk();
            if ((LiveOn || LiveStarting) && _call is null) { Log.Write("live: ended, the microphone of this PC is off while it is locked"); LeaveLive(null); }
        }
        if (now.Display && !was.Display) Speech.Stop();
        if (now.Input != was.Input) ListenAlong();
        KeepAwake();
        Changed(nameof(Locks), nameof(Indicator));
        return null;
    }

    public const string Unlocking = "Off again: on your phone, or with a sign-in to Windows.";
    /// A button at the PC. Without a phone it leads to where one is connected.
    public string? LockHere(bool display, bool input)
    {
        var why = Lock(display, input, "you");
        if (why == NoPhone) SettingsWanted?.Invoke("Phone");
        return why;
    }

    /// A clear command: what is locked now. Unlocking counts only when it was said on the phone.
    string Guarded(Quick q, bool phone)
    {
        var (shows, hands) = (q.Text != "input", q.Text != "display");
        if (q.N == 0 && _locks.Any && !phone) throw new LineException("open_failed: " + AtPc);
        var want = q.N == 1 ? new Locks(_locks.Display || shows, _locks.Input || hands) : new Locks(_locks.Display && !shows, _locks.Input && !hands);
        if (Lock(want.Display, want.Input, phone ? "the phone" : "you") is { } why) throw new LineException("open_failed: " + why);
        return want.Say();
    }

    void LockFromPhone(PhoneDevice d, JsonElement m)
    {
        var n = m.TryGetProperty("n", out var c) && c.ValueKind == JsonValueKind.Number && c.TryGetInt64(out var i) ? i : 0;
        if (n <= _lockSaid.GetValueOrDefault(d.Id)) return;
        _lockSaid[d.Id] = n;
        _lockNote = null;
        bool Is(string name, bool now) => m.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : now;
        if (Lock(Is("display", _locks.Display), Is("input", _locks.Input), "the phone") is { } why) { Log.Write($"locks: not changed: {why}"); _lockNote = why; }
    }
    JsonObject LocksForPhone() => new() { ["display"] = _locks.Display, ["input"] = _locks.Input, ["note"] = _lockNote };

    /// Whoever signed in to Windows at the PC may use it.
    void SignedIn()
    {
        if (!_locks.Any) return;
        Lock(false, false, "a sign-in to Windows");
        _lockNote = "Somebody signed in to Windows at the PC. The locks are off.";
        TellPhones(true);
    }

    /// Five times a second, while keyboard and mouse are locked.
    void LookAfterLocks()
    {
        if (!_locks.Input) return;
        var now = Environment.TickCount64;
        if (!HasPhone) { Lock(_locks.Display, false, "Freefall, no phone is connected any more"); return; }
        if (_locked) return;
        if (Desk.Secure) { if (_secureAt == 0 || now - _secureAt > 2000) Log.Write("locks: Ctrl+Alt+Del or another secure screen of Windows"); _secureAt = now; return; }
        if (Desk.Admins || now < _frontAt) return;
        _frontAt = now + 400;
        var front = Win32.GetForegroundWindow();
        var admin = front != 0 && Desk.Admin(Win32.PidOf(front));
        if (!admin) { if (_lockNote == AdminFront) _lockNote = null; return; }
        if (Locks.Slips(_locks.Input, admin, now, _secureAt))
        {
            Log.Write("locks: a window of an administrator was opened after Ctrl+Alt+Del, so Windows locks");
            _secureAt = 0;
            LockWindows();
            _lockNote = "Somebody at the PC pressed Ctrl+Alt+Del and opened a window with administrator rights. Windows was locked to keep them out. It has to be unlocked there.";
            return;
        }
        if (!Desk.Away(front)) _lockNote = AdminFront;
    }

    /// Windows' own lock: the way out when Freefall ends, or cannot hold its locks.
    static void LockWindows() { try { SystemControl.Run(new(Do.Lock), 0); } catch (LineException e) { Log.Write($"locks: {e.Message}"); } }
    /// Freefall ends, in whatever way. What was locked stays locked.
    public void LeaveLocked() { if (!_locks.Any) return; _locks = default; Gamma.Restore(); Log.Write("locks: Freefall ends while it is locked, so Windows locks"); LockWindows(); }
}
