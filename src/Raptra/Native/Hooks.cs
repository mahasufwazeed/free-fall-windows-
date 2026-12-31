using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Raptra.Core;

namespace Raptra.Native;

/// Watches the real mouse and keyboard on its own thread, so Esc Esc works even while
/// everything else is busy. It swallows nothing, except while they are locked: then only what Raptra itself sends gets through.
public sealed class Hooks : IDisposable
{
    static readonly Stopwatch Clock = Stopwatch.StartNew();
    public static double Now => Clock.Elapsed.TotalSeconds;
    static long _userInput;
    /// Counts the user's own keys, clicks and scrolls (typing stops when it changes).
    public static long UserInput => Interlocked.Read(ref _userInput);

    static Dictionary<uint, string>? _names;
    /// "" for a key that only writes, null for one that is held while another is pressed.
    public static string? KeyName(uint vk)
    {
        if (vk is 0x10 or 0x11 or 0x12 or 0x14 || Keys.ModifierVks.Contains((ushort)vk)) return null;
        _names ??= Keys.Telling.Select(k => (k, Keys.TryVk(k, out var v) ? v : 0)).DistinctBy(x => x.Item2).ToDictionary(x => (uint)x.Item2, x => x.k == "forwarddelete" ? "delete" : x.k);
        return _names.GetValueOrDefault(vk, "");
    }

    readonly HookProc _kb, _ms; // kept alive while the hooks are in
    readonly Thread _thread;
    uint _id;
    readonly ManualResetEventSlim _ready = new();
    string? _error;
    readonly BlockingCollection<(UserEventKind Kind, nint Tag, double T, uint Vk)> _events = new();

    /// Called off the hook thread, in order.
    public event Action<UserEventKind, nint, double, uint>? Input;

    /// Decides, for each event, whether the lock lets it through.
    readonly InputLock _lock = new();
    Timer? _again;
    const uint Renew = 0x8001;
    /// Tests only: a real hand, not one that a test pretends to be, ends both locks at once.
    static readonly bool Polite = Environment.GetEnvironmentVariable("RAPTRA_LOCK") == "polite";
    public event Action? RealHand;
    double _hand;

    /// Nobody at the PC can use its keyboard and mouse. Ctrl+Alt+Del stays with Windows, no program gets to see it.
    public bool Locked
    {
        get => _lock.On;
        set
        {
            if (_lock.On == value) return;
            _lock.On = value;
            _again?.Dispose();
            // Windows drops a watcher that once answered too late, and says nothing about it. A new one takes its place now and then.
            _again = value ? new(_ => Win32.PostThreadMessageW(_id, Renew, 0, 0), null, 0, 4000) : null;
        }
    }
    /// How much the lock has kept away.
    public long Kept => _lock.Kept;

    public Hooks()
    {
        _kb = Keyboard;
        _ms = Mouse;
        _thread = new(Run) { IsBackground = true, Name = "raptra-hooks", Priority = ThreadPriority.Highest };
        _thread.Start();
        if (!_ready.Wait(5000)) throw new InvalidOperationException("The keyboard watcher did not start");
        if (_error is not null) throw new InvalidOperationException(_error);
        new Thread(() => { foreach (var e in _events.GetConsumingEnumerable()) try { Input?.Invoke(e.Kind, e.Tag, e.T, e.Vk); } catch (Exception x) { Log.Write($"input watcher: {x.Message}"); } })
        { IsBackground = true, Name = "raptra-input-events", Priority = ThreadPriority.AboveNormal }.Start();
    }

    void Run()
    {
        var mod = Win32.GetModuleHandleW(null);
        var a = Win32.SetWindowsHookExW(13, _kb, mod, 0);
        var b = Win32.SetWindowsHookExW(14, _ms, mod, 0);
        _id = Win32.GetCurrentThreadId();
        if (a == 0 || b == 0) _error = "Windows did not allow the keyboard watcher that makes Esc Esc work";
        _ready.Set();
        if (_error is null) while (Win32.GetMessageW(out var m, 0, 0, 0) > 0)
        {
            if (m.message != Renew) { Win32.TranslateMessage(ref m); Win32.DispatchMessageW(ref m); continue; }
            // The new one first: there is no moment without one.
            if (Win32.SetWindowsHookExW(13, _kb, mod, 0) is var x and not 0) { Win32.UnhookWindowsHookEx(a); a = x; }
            if (Win32.SetWindowsHookExW(14, _ms, mod, 0) is var y and not 0) { Win32.UnhookWindowsHookEx(b); b = y; }
        }
        if (a != 0) Win32.UnhookWindowsHookEx(a);
        if (b != 0) Win32.UnhookWindowsHookEx(b);
    }

    void Push(UserEventKind k, nint tag, uint vk = 0)
    {
        if (tag != Arbiter.EventTag && k is UserEventKind.KeyDown or UserEventKind.Escape or UserEventKind.MouseDown or UserEventKind.Wheel) Interlocked.Increment(ref _userInput);
        if (!_events.IsAddingCompleted) _events.TryAdd((k, tag, Now, vk));
    }

    bool Keeps(Hand hand, uint what, nint tag, bool byProgram)
    {
        if (Polite && !byProgram && tag != Arbiter.EventTag) { Locked = false; if (Now - _hand > 0.2) { _hand = Now; ThreadPool.QueueUserWorkItem(_ => RealHand?.Invoke()); } }
        return _lock.Keeps(hand, what, tag == Arbiter.EventTag);
    }

    nint Keyboard(int code, nint w, nint l)
    {
        if (code == 0)
        {
            var k = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(l);
            if (Keeps(w is 0x100 or 0x104 ? Hand.Down : Hand.Up, k.vkCode, k.dwExtraInfo, (k.flags & 0x12) != 0)) return 1;
            if (w is 0x100 or 0x104) Push(k.vkCode == 0x1B ? UserEventKind.Escape : UserEventKind.KeyDown, k.dwExtraInfo, k.vkCode);
            else if (w is 0x101 or 0x105) Push(UserEventKind.KeyUp, k.dwExtraInfo, k.vkCode);
        }
        return Win32.CallNextHookEx(0, code, w, l);
    }

    nint Mouse(int code, nint w, nint l)
    {
        if (code == 0)
        {
            var m = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(l);
            var tag = m.dwExtraInfo;
            // 0x201 to 0x208: down and up of the left, right and middle button; 0x20B and 0x20C: of the ones at the side.
            var button = w is 0x20B or 0x20C ? 4 + (m.mouseData >> 16) : (uint)(w - 0x201) / 3 + 1;
            if (Keeps(w is 0x201 or 0x204 or 0x207 or 0x20B ? Hand.Down : w is 0x202 or 0x205 or 0x208 or 0x20C ? Hand.Up : Hand.Other, InputLock.Button + button, tag, (m.flags & 3) != 0)) return 1;
            switch (w)
            {
                case 0x200: Push(UserEventKind.MouseMove, tag); break;
                case 0x201 or 0x204 or 0x207 or 0x20B: Push(UserEventKind.MouseDown, tag, button - 1); break;
                case 0x202 or 0x205 or 0x208 or 0x20C: Push(UserEventKind.MouseUp, tag, button - 1); break;
                case 0x20A or 0x20E: Push(UserEventKind.Wheel, tag); break;
            }
        }
        return Win32.CallNextHookEx(0, code, w, l);
    }

    public void Dispose()
    {
        Locked = false;
        Win32.PostThreadMessageW(_id, 0x12, 0, 0);
        _events.CompleteAdding();
    }
}
