using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Freefall.Core;

namespace Freefall.Native;

/// Watches the real mouse and keyboard on its own thread, so Esc Esc works even while
/// everything else is busy. It never swallows or changes input.
public sealed class Hooks : IDisposable
{
    static readonly Stopwatch Clock = Stopwatch.StartNew();
    public static double Now => Clock.Elapsed.TotalSeconds;
    static long _userInput;
    /// Counts the user's own keys, clicks and scrolls (typing stops when it changes).
    public static long UserInput => Interlocked.Read(ref _userInput);

    readonly HookProc _kb, _ms; // kept alive while the hooks are in
    readonly Thread _thread;
    uint _id;
    readonly ManualResetEventSlim _ready = new();
    string? _error;
    readonly BlockingCollection<(UserEventKind Kind, nint Tag, double T, uint Vk)> _events = new();

    /// Called off the hook thread, in order.
    public event Action<UserEventKind, nint, double, uint>? Input;

    public Hooks()
    {
        _kb = Keyboard;
        _ms = Mouse;
        _thread = new(Run) { IsBackground = true, Name = "freefall-hooks", Priority = ThreadPriority.Highest };
        _thread.Start();
        if (!_ready.Wait(5000)) throw new InvalidOperationException("The keyboard watcher did not start");
        if (_error is not null) throw new InvalidOperationException(_error);
        new Thread(() => { foreach (var e in _events.GetConsumingEnumerable()) try { Input?.Invoke(e.Kind, e.Tag, e.T, e.Vk); } catch (Exception x) { Log.Write($"input watcher: {x.Message}"); } })
        { IsBackground = true, Name = "freefall-input-events", Priority = ThreadPriority.AboveNormal }.Start();
    }

    void Run()
    {
        var mod = Win32.GetModuleHandleW(null);
        var a = Win32.SetWindowsHookExW(13, _kb, mod, 0);
        var b = Win32.SetWindowsHookExW(14, _ms, mod, 0);
        _id = Win32.GetCurrentThreadId();
        if (a == 0 || b == 0) _error = "Windows did not allow the keyboard watcher that makes Esc Esc work";
        _ready.Set();
        if (_error is null) while (Win32.GetMessageW(out var m, 0, 0, 0) > 0) { Win32.TranslateMessage(ref m); Win32.DispatchMessageW(ref m); }
        if (a != 0) Win32.UnhookWindowsHookEx(a);
        if (b != 0) Win32.UnhookWindowsHookEx(b);
    }

    void Push(UserEventKind k, nint tag, uint vk = 0)
    {
        if (tag != Arbiter.EventTag && k is UserEventKind.KeyDown or UserEventKind.Escape or UserEventKind.MouseDown or UserEventKind.Wheel) Interlocked.Increment(ref _userInput);
        if (!_events.IsAddingCompleted) _events.TryAdd((k, tag, Now, vk));
    }

    nint Keyboard(int code, nint w, nint l)
    {
        if (code == 0)
        {
            var k = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(l);
            if (w is 0x100 or 0x104) Push(k.vkCode == 0x1B ? UserEventKind.Escape : UserEventKind.KeyDown, k.dwExtraInfo, k.vkCode);
            else if (w is 0x101 or 0x105) Push(UserEventKind.KeyUp, k.dwExtraInfo, k.vkCode);
        }
        return Win32.CallNextHookEx(0, code, w, l);
    }

    nint Mouse(int code, nint w, nint l)
    {
        if (code == 0)
        {
            var tag = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(l).dwExtraInfo;
            switch (w)
            {
                case 0x200: Push(UserEventKind.MouseMove, tag); break;
                case 0x201 or 0x204 or 0x207 or 0x20B: Push(UserEventKind.MouseDown, tag); break;
                case 0x202 or 0x205 or 0x208 or 0x20C: Push(UserEventKind.MouseUp, tag); break;
                case 0x20A or 0x20E: Push(UserEventKind.Wheel, tag); break;
            }
        }
        return Win32.CallNextHookEx(0, code, w, l);
    }

    public void Dispose()
    {
        Win32.PostThreadMessageW(_id, 0x12, 0, 0);
        _events.CompleteAdding();
    }
}
