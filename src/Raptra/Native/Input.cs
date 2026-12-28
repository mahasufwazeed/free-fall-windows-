using System.Runtime.InteropServices;
using Raptra.Core;

namespace Raptra.Native;

/// Posts mouse and keyboard input: the real ones (Drive), or messages to one app's
/// windows that leave the pointer and the keyboard focus alone (Background).
public sealed class InputPoster
{
    public Held Held { get; } = new();
    nint? _heldLayout;
    /// True after a stop: a long line of typing ends at the next letter.
    public Func<bool> Cancelled = () => false;
    const int TypeGapMs = 15;

    static bool Down(ushort vk) => Win32.GetAsyncKeyState(vk) < 0;

    void ModifierGuard()
    {
        var mine = Held.Keys.Select(k => Keys.TryVk(k, out var v) ? v : (ushort)0).ToHashSet();
        if (Keys.ModifierVks.Any(v => !mine.Contains(v) && Down(v)))
            throw new LineException("release Shift, Ctrl, Alt and Win before Raptra types");
    }

    static nint FrontLayout() => Win32.GetKeyboardLayout(Win32.GetWindowThreadProcessId(Win32.GetForegroundWindow(), out _));

    static INPUT Mouse(uint flags, int dx = 0, int dy = 0, int data = 0) =>
        new() { type = 0, u = new() { mi = new() { dx = dx, dy = dy, mouseData = unchecked((uint)data), dwFlags = flags, dwExtraInfo = Arbiter.EventTag } } };
    static INPUT Key(ushort vk, ushort scan, uint flags) =>
        new() { type = 1, u = new() { ki = new() { wVk = vk, wScan = scan, dwFlags = flags, dwExtraInfo = Arbiter.EventTag } } };

    /// Windows can swap the mouse buttons for left-handed use, and it swaps what programs send too.
    static MouseButton Physical(MouseButton b) => Win32.GetSystemMetrics(23) == 0 ? b : b switch { MouseButton.Left => MouseButton.Right, MouseButton.Right => MouseButton.Left, _ => b };

    static int Absolute(double p, int origin, int size)
    {
        var px = (long)Math.Floor(p) - origin;
        if (size <= 0 || px < 0 || px >= size) throw new LineException("pointer outside the Windows desktop");
        return (int)Math.Ceiling((px + 0.5) * 65536.0 / size - 0.5);
    }

    static int Wheel(long lines)
    {
        var u = lines * (120 / Planner.LinesPerNotch);
        return u is >= short.MinValue and <= short.MaxValue ? (int)u : throw new LineException("scroll distance exceeds the Windows wheel range");
    }

    List<INPUT> Records(InputEvent e, nint layout)
    {
        switch (e.Kind)
        {
            case EventKind.Move:
                return [Mouse(0x0001 | 0x8000 | 0x4000, Absolute(e.X, Win32.GetSystemMetrics(76), Win32.GetSystemMetrics(78)), Absolute(e.Y, Win32.GetSystemMetrics(77), Win32.GetSystemMetrics(79)))];
            case EventKind.ButtonDown: return [Mouse(Physical(e.Button) switch { MouseButton.Left => 0x2u, MouseButton.Right => 0x8u, _ => 0x20u })];
            case EventKind.ButtonUp: return [Mouse(Physical(e.Button) switch { MouseButton.Left => 0x4u, MouseButton.Right => 0x10u, _ => 0x40u })];
            case EventKind.Scroll:
            {
                var o = new List<INPUT>();
                if (e.Dy != 0) o.Add(Mouse(0x0800, data: Wheel(e.Dy)));
                if (e.Dx != 0) o.Add(Mouse(0x1000, data: -Wheel(e.Dx)));
                return o;
            }
            case EventKind.KeyDown or EventKind.KeyUp:
            {
                var vk = Keys.Resolve(e.Key, c => Win32.VkKeyScanExW(c, layout));
                return [Key(vk, (ushort)Win32.MapVirtualKeyW(vk, 0), (Keys.IsExtended(vk) ? 1u : 0) | (e.Kind == EventKind.KeyUp ? 2u : 0))];
            }
            case EventKind.Unicode: return [.. Units(e.Text).SelectMany(u => u.Vk != 0
                ? new[] { Key(u.Vk, 0, 0), Key(u.Vk, 0, 2) } : [Key(0, u.Unit, 4), Key(0, u.Unit, 6)])];
            default: return [];
        }
    }

    static IEnumerable<(ushort Vk, char Unit)> Units(string text)
    {
        foreach (var c in text.Replace("\r\n", "\n"))
            yield return c switch { '\n' or '\r' => ((ushort)0x0D, '\0'), '\t' => ((ushort)0x09, '\0'), _ => ((ushort)0, c) };
    }

    static bool Send(List<INPUT> r) => r.Count == 0 || Win32.SendInput((uint)r.Count, [.. r], Marshal.SizeOf<INPUT>()) == r.Count;

    /// Real input. `mayReceive(x, y)`: is what lies there allowed; `keysMayGoTo(hwnd)`: the window in front.
    public void Drive(IReadOnlyList<InputEvent> events, Func<double, double, bool> mayReceive, Func<nint, bool> keysMayGoTo)
    {
        ModifierGuard();
        Win32.GetCursorPos(out var cur);
        (double X, double Y) at = (cur.X, cur.Y);
        foreach (var e in events)
        {
            if (e.Kind == EventKind.Move) at = (e.X, e.Y);
            if (e.Kind is EventKind.Move or EventKind.ButtonDown or EventKind.Scroll && !mayReceive(at.X, at.Y)) throw new LineException("off_target_window");
            if (e.Kind is EventKind.KeyDown or EventKind.Unicode && !keysMayGoTo(Win32.GetForegroundWindow())) throw new LineException("off_target_window: the target app is not in front");
        }
        var layout = _heldLayout ?? FrontLayout();
        // Resolve everything first: a bad key posts nothing at all.
        foreach (var e in events) if (e.Kind != EventKind.Unicode) Records(e, layout);
        var seen = Hooks.UserInput;
        nint? window = null;
        var focus = nint.Zero;
        var back = false;
        try
        {
            foreach (var e in events)
            {
                if (Cancelled()) throw new LineException("interrupted by the user");
                if (e.Kind == EventKind.Sleep) { Thread.Sleep(e.Ms); continue; }
                if (e.Kind != EventKind.Unicode) { Post(e, layout); continue; }
                var runes = e.Text.Replace("\r\n", "\n").EnumerateRunes().ToList();
                for (var i = 0; i < runes.Count; i++)
                {
                    if (i > 0)
                    {
                        Thread.Sleep(TypeGapMs);
                        if (Cancelled() || Hooks.UserInput != seen) throw new LineException("interrupted: user input while typing");
                        ModifierGuard();
                        var front = Win32.GetForegroundWindow();
                        if (!keysMayGoTo(front)) throw new LineException("off_target_window: the target app is no longer in front");
                        if (window is { } w && w != front && !SameSearch(w, front))
                        {
                            // Something popped up by itself. One chance to go on where the text belongs; never into the
                            // new window, and not when the app itself opened it (a question it asks, for example).
                            if (back || front == 0 || Win32.PidOf(front) == Win32.PidOf(w) || !Returned(w, focus, () => Cancelled() || Hooks.UserInput != seen))
                                throw new LineException("off_target_window: another window came to the front while typing");
                            (back, front) = (true, w);
                        }
                        if (window != front) focus = FocusIn(front);
                        window = front;
                    }
                    Post(new(EventKind.Unicode) { Text = runes[i].ToString() }, layout);
                }
            }
        }
        catch { Release(true); throw; }
        finally { _heldLayout = Held.IsEmpty ? null : layout; }
    }

    /// Windows' search is several windows: typing in the Start menu brings up the next one.
    static readonly HashSet<string> Search = new(StringComparer.OrdinalIgnoreCase) { "StartMenuExperienceHost", "SearchHost", "SearchApp", "SearchUI" };
    static bool SameSearch(nint a, nint b)
    {
        if (b == 0 || !Search.Contains(Processes.Exe(Win32.PidOf(a))) || !Search.Contains(Processes.Exe(Win32.PidOf(b)))) return false;
        Thread.Sleep(150);
        return true;
    }

    /// The window is in front again, with the same field, within a moment.
    static bool Returned(nint window, nint focus, Func<bool> stop)
    {
        for (var i = 0; i < 30; i++)
        {
            if (stop() || !Win32.IsWindow(window)) return false;
            if (Win32.GetForegroundWindow() == window) { Thread.Sleep(60); return FocusIn(window) == focus; }
            if (i == 15) Win32.Activate(window);
            Thread.Sleep(40);
        }
        return false;
    }

    void Post(InputEvent e, nint layout)
    {
        if (!Send(Records(e, layout)))
            throw new LineException("Windows blocked this input. The app in front may be running as administrator, or a secure screen is open");
        Held.Apply(e);
    }

    /// Lets go of everything held. `back`: a stop, so a held button first returns to where it went down.
    public List<string> Release(bool back)
    {
        if (Held.IsEmpty) return [];
        var names = Held.Names();
        var layout = _heldLayout ?? FrontLayout();
        foreach (var e in Held.ReleaseEvents(back))
            try { Send(Records(e, layout)); } catch (LineException) { }
        Held.Clear();
        _heldLayout = null;
        return names;
    }

    // Background: messages to one app's own windows.

    static nint Lp(int x, int y) => unchecked((int)(((uint)(ushort)y << 16) | (ushort)x));
    static void PostMsg(nint h, uint m, nint w, nint l)
    {
        if (!Win32.PostMessageW(h, m, w, l)) throw new LineException("Windows blocked this input. That app may be running as administrator");
    }

    public static void BackgroundPointer(IReadOnlyList<InputEvent> events, Func<nint, bool> allowed)
    {
        (double X, double Y) at = (0, 0);
        nint buttons = 0, grabbed = 0;
        (nint Window, MouseButton Button, double X, double Y, int Count) last = default;
        nint Under()
        {
            var h = Win32.WindowFromPoint(new POINT { X = (int)Math.Floor(at.X), Y = (int)Math.Floor(at.Y) });
            return h != 0 && allowed(h) ? h : throw new LineException("off_target_window");
        }
        foreach (var e in events)
            switch (e.Kind)
            {
                case EventKind.Move:
                    at = (e.X, e.Y);
                    if (buttons != 0) Mouse(0x200, buttons);
                    break;
                case EventKind.ButtonDown or EventKind.ButtonUp:
                {
                    var (dn, up, mk) = e.Button switch { MouseButton.Left => (0x201u, 0x202u, 1), MouseButton.Right => (0x204u, 0x205u, 2), _ => (0x207u, 0x208u, 0x10) };
                    if (e.Kind == EventKind.ButtonDown)
                    {
                        buttons |= mk;
                        grabbed = Under();
                        // Every second press in one place is the double click Windows itself would report.
                        var again = last.Window == grabbed && last.Button == e.Button && Math.Abs(last.X - at.X) + Math.Abs(last.Y - at.Y) < 4 ? last.Count + 1 : 1;
                        last = (grabbed, e.Button, at.X, at.Y, again);
                        Mouse(again % 2 == 0 && Win32.WantsDoubleClicks(grabbed) ? dn + 2 : dn, buttons);
                    }
                    else { buttons &= ~mk; Mouse(up, buttons); if (buttons == 0) grabbed = 0; }
                    break;
                }
                case EventKind.Scroll:
                {
                    var h = Under();
                    var lp = Lp((int)Math.Floor(at.X), (int)Math.Floor(at.Y));
                    if (e.Dy != 0) PostMsg(h, 0x20A, unchecked((nint)((uint)(ushort)(short)Wheel(e.Dy) << 16)), lp);
                    if (e.Dx != 0) PostMsg(h, 0x20E, unchecked((nint)((uint)(ushort)(short)-Wheel(e.Dx) << 16)), lp);
                    break;
                }
                case EventKind.Sleep: Thread.Sleep(e.Ms); break;
            }

        void Mouse(uint msg, nint w)
        {
            var h = grabbed != 0 ? grabbed : Under();
            var p = new POINT { X = (int)Math.Floor(at.X), Y = (int)Math.Floor(at.Y) };
            Win32.ScreenToClient(h, ref p);
            PostMsg(h, msg, w, Lp(p.X, p.Y));
        }
    }

    public static void BackgroundKeys(IReadOnlyList<InputEvent> events, nint h)
    {
        foreach (var e in events)
            switch (e.Kind)
            {
                case EventKind.KeyDown or EventKind.KeyUp:
                {
                    if (Keys.IsModifier(e.Key)) throw new LineException("shortcuts with modifiers need that app in front, or Strike (the mode with the real keyboard), on Windows");
                    if (!Keys.TryVk(e.Key, out var vk)) { if (e.Kind == EventKind.KeyDown) foreach (var c in e.Key) PostMsg(h, 0x102, c, 1); break; }
                    Key(vk, e.Kind == EventKind.KeyUp);
                    break;
                }
                case EventKind.Unicode:
                    foreach (var (vk, unit) in Units(e.Text))
                        if (vk != 0) { Key(vk, false); Key(vk, true); } else PostMsg(h, 0x102, unit, 1);
                    break;
                case EventKind.Sleep: Thread.Sleep(e.Ms); break;
            }

        void Key(ushort vk, bool up)
        {
            var l = 1u | ((Win32.MapVirtualKeyW(vk, 0) & 0xFF) << 16) | (Keys.IsExtended(vk) ? 1u << 24 : 0) | (up ? 3u << 30 : 0);
            PostMsg(h, up ? 0x101u : 0x100u, vk, unchecked((int)l));
        }
    }

    /// The control that would get the keys inside one window.
    public static nint FocusIn(nint top)
    {
        var g = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
        var t = Win32.GetWindowThreadProcessId(top, out _);
        if (!Win32.GetGUIThreadInfo(t, ref g)) return top;
        return g.hwndFocus != 0 ? g.hwndFocus : g.hwndCaret != 0 ? g.hwndCaret : g.hwndActive != 0 ? g.hwndActive : top;
    }
}
