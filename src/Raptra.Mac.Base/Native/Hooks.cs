using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Raptra.Core;

namespace Raptra.Native;

/// Watches the real mouse and keyboard, so Esc Esc works even while everything else is busy. It keeps nothing back, except
/// while they are locked, and the keys that call Raptra itself.
public sealed unsafe class Hooks : IDisposable
{
    static readonly Stopwatch Clock = Stopwatch.StartNew();
    public static double Now => Clock.Elapsed.TotalSeconds;
    static long _userInput;
    public static long UserInput => Interlocked.Read(ref _userInput);

    static Dictionary<uint, string>? _names;
    /// "" for a key that only writes, null for one that is held while another is pressed.
    public static string? KeyName(uint code)
    {
        if (code == 0x39 || MacKeys.Flag((ushort)code) != 0) return null;
        if (_names is null)
        {
            var all = new Dictionary<uint, string>();
            // A letter that is not on this keyboard has no name.
            foreach (var k in Keys.Telling) try { all.TryAdd(MacKeys.Code(k).Code, k == "forwarddelete" ? "delete" : k); } catch (LineException) { }
            _names = all;
        }
        return _names.GetValueOrDefault(code, "");
    }

    readonly BlockingCollection<(UserEventKind Kind, nint Tag, double T, uint Vk)> _events = new();
    readonly InputLock _lock = new();
    static Hooks? _one;
    ulong _was;

    public event Action<UserEventKind, nint, double, uint>? Input;
#pragma warning disable CS0067 // a Mac has no test that pretends to be a hand
    public event Action? RealHand;
#pragma warning restore CS0067
    /// A key that went down, with its modifiers: true when Raptra takes it for itself. Asked on the watcher's thread, so it has to be quick.
    public Func<ushort, ulong, bool, bool>? Mine;

    public bool Locked { get => _lock.On; set => _lock.On = value; }
    public long Kept => _lock.Kept;

    public Hooks()
    {
        _one = this;
        if (Lib.Hooks(&Seen) != 1) { _one = null; throw new InvalidOperationException("macOS did not allow the keyboard watcher that makes Esc Esc work. Allow Raptra under Accessibility"); }
        new Thread(() => { foreach (var e in _events.GetConsumingEnumerable()) try { Input?.Invoke(e.Kind, e.Tag, e.T, e.Vk); } catch (Exception x) { Log.Write($"input watcher: {x.Message}"); } })
        { IsBackground = true, Name = "raptra-input-events", Priority = ThreadPriority.AboveNormal }.Start();
    }

    [UnmanagedCallersOnly]
    static int Seen(int kind, long tag, uint code, ulong flags) { try { return _one?.Took(kind, (nint)tag, code, flags) == true ? 1 : 0; } catch (Exception e) { Log.Write($"input watcher: {e.Message}"); return 0; } }

    readonly HashSet<uint> _mine = [];
    bool Took(int kind, nint tag, uint code, ulong flags)
    {
        var ours = tag == Arbiter.EventTag;
        // The way to the sign-in of macOS stays open whatever is locked: Control, Command and Q.
        if (kind is 1 or 2 && code == 12 && (flags & (MacKeys.Command | MacKeys.Control)) == (MacKeys.Command | MacKeys.Control)) return false;
        if (kind == 3) { var down = MacKeys.Flag((ushort)code) is var f && (flags & f & 0xFFFF) != 0; kind = down ? 1 : 2; if (_lock.Keeps(down ? Hand.Down : Hand.Up, code, ours)) return true; Push(down ? UserEventKind.KeyDown : UserEventKind.KeyUp, tag, code); _was = flags; return false; }
        var hand = kind is 1 or 4 ? Hand.Down : kind is 2 or 5 ? Hand.Up : Hand.Other;
        if (_lock.Keeps(hand, kind is 4 or 5 ? InputLock.Button + code : code, ours)) return true;
        if (!ours && kind == 1 && Mine?.Invoke((ushort)code, flags, true) == true) { _mine.Add(code); return true; }
        if (!ours && kind == 2 && _mine.Remove(code)) { Mine?.Invoke((ushort)code, flags, false); return true; }
        Push(kind switch { 1 => code == 0x35 ? UserEventKind.Escape : UserEventKind.KeyDown, 2 => UserEventKind.KeyUp, 4 => UserEventKind.MouseDown, 5 => UserEventKind.MouseUp, 7 => UserEventKind.Wheel, _ => UserEventKind.MouseMove }, tag, code);
        return false;
    }

    void Push(UserEventKind k, nint tag, uint vk)
    {
        if (tag != Arbiter.EventTag && k is UserEventKind.KeyDown or UserEventKind.Escape or UserEventKind.MouseDown or UserEventKind.Wheel) Interlocked.Increment(ref _userInput);
        if (!_events.IsAddingCompleted) _events.TryAdd((k, tag, Now, vk));
    }

    public void Dispose() { Locked = false; _one = null; _events.CompleteAdding(); }
}
