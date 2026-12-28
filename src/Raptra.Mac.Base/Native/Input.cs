using Raptra.Core;

namespace Raptra.Native;

/// Key names as the Mac numbers its keys.
public static class MacKeys
{
    public const ulong Shift = 0x20000, Control = 0x40000, Option = 0x80000, Command = 0x100000, Function = 0x800000;
    static readonly Dictionary<string, ushort> Named = new()
    {
        ["return"] = 0x24, ["enter"] = 0x24, ["ret"] = 0x24, ["↩"] = 0x24, ["tab"] = 0x30, ["space"] = 0x31, ["spacebar"] = 0x31, ["delete"] = 0x33, ["backspace"] = 0x33, ["bksp"] = 0x33, ["escape"] = 0x35, ["esc"] = 0x35,
        ["forwarddelete"] = 0x75, ["del"] = 0x75, ["home"] = 0x73, ["end"] = 0x77, ["pageup"] = 0x74, ["pagedown"] = 0x79, ["pgup"] = 0x74, ["pgdn"] = 0x79, ["page_up"] = 0x74, ["page_down"] = 0x79,
        ["left"] = 0x7B, ["right"] = 0x7C, ["down"] = 0x7D, ["up"] = 0x7E, ["arrowleft"] = 0x7B, ["arrowright"] = 0x7C, ["arrowdown"] = 0x7D, ["arrowup"] = 0x7E, ["help"] = 0x72, ["insert"] = 0x72, ["capslock"] = 0x39,
        ["cmd"] = 0x37, ["command"] = 0x37, ["⌘"] = 0x37, ["win"] = 0x37, ["windows"] = 0x37, ["super"] = 0x37, ["meta"] = 0x37, ["rightcmd"] = 0x36, ["rightcommand"] = 0x36, ["rightwin"] = 0x36,
        ["shift"] = 0x38, ["⇧"] = 0x38, ["rightshift"] = 0x3C, ["control"] = 0x3B, ["ctrl"] = 0x3B, ["ctl"] = 0x3B, ["⌃"] = 0x3B, ["rightcontrol"] = 0x3E, ["rightctrl"] = 0x3E,
        ["option"] = 0x3A, ["alt"] = 0x3A, ["opt"] = 0x3A, ["⌥"] = 0x3A, ["rightoption"] = 0x3D, ["rightalt"] = 0x3D, ["fn"] = 0x3F,
        ["f1"] = 0x7A, ["f2"] = 0x78, ["f3"] = 0x63, ["f4"] = 0x76, ["f5"] = 0x60, ["f6"] = 0x61, ["f7"] = 0x62, ["f8"] = 0x64, ["f9"] = 0x65, ["f10"] = 0x6D, ["f11"] = 0x67, ["f12"] = 0x6F,
        ["mute"] = 0x4A, ["volumedown"] = 0x49, ["volumeup"] = 0x48,
    };
    static readonly Dictionary<ushort, (ulong Flag, ulong Side)> Modifiers = new()
    {
        [0x37] = (Command, 0x8), [0x36] = (Command, 0x10), [0x38] = (Shift, 0x2), [0x3C] = (Shift, 0x4), [0x3B] = (Control, 0x1), [0x3E] = (Control, 0x2000), [0x3A] = (Option, 0x20), [0x3D] = (Option, 0x40), [0x3F] = (Function, 0),
    };
    public static ulong Flag(ushort code) => Modifiers.TryGetValue(code, out var m) ? m.Flag | m.Side : 0;
    /// These keys carry the mark of the function key, as on a real keyboard: some apps look for it.
    public static bool Marked(ushort code) => code is 0x73 or 0x77 or 0x74 or 0x79 or 0x75 or 0x7B or 0x7C or 0x7D or 0x7E or >= 0x60 and <= 0x7A;

    static string Sign(string k) => k switch { "plus" => "+", "minus" => "-", "equal" or "equals" => "=", "comma" => ",", "period" => ".", "slash" => "/", "backslash" => "\\", "semicolon" => ";", "quote" => "'", "backtick" => "`", _ => k };

    public static (ushort Code, bool Shifted) Code(string key)
    {
        var k = key.ToLowerInvariant();
        if (Named.TryGetValue(k, out var code)) return (code, false);
        k = Sign(k);
        if (k.Length != 1) throw new LineException($"unsupported Mac key: {key}");
        var c = Lib.Layout(k[0]);
        return c < 0 ? throw new LineException($"key '{key}' is not on this keyboard layout; use type \"{key}\"") : ((ushort)(c & 0xFFFF), c >= 0x10000);
    }
}

/// Posts mouse and keyboard input: the real ones (Drive), or events that only one app gets (Background).
public sealed class InputPoster
{
    public Held Held { get; } = new();
    public Func<bool> Cancelled = () => false;
    const int TypeGapMs = 12;
    ulong _flags;
    (MouseButton Button, double X, double Y, long At, int Count) _last;

    /// When Raptra itself let go of such a key the last time.
    long _letGo = long.MinValue / 2;

    void ModifierGuard()
    {
        var mine = Held.Keys.Select(k => Keys.TryVk(k, out var v) ? v : (ushort)0).ToHashSet();
        bool Down() => Keys.ModifierVks.Any(v => !mine.Contains(v) && Desktop.GetAsyncKeyState(v) < 0);
        // macOS takes keys in one after the other, so right behind a shortcut Raptra's own Command still counts as held.
        while (Environment.TickCount64 - _letGo < 800 && !Cancelled() && Down()) Thread.Sleep(3);
        if (Down())
            throw new LineException("release Shift, Control, Option and Command before Raptra types");
    }

    static void Send(int ok) { if (ok != 1) throw new LineException("macOS blocked this input. Allow Raptra in System Settings > Privacy & Security > Accessibility"); }
    static int Button(MouseButton b) => b switch { MouseButton.Left => 0, MouseButton.Right => 1, _ => 2 };

    /// One event. `pid` 0 is the real mouse and keyboard.
    static void One(InputEvent e, ref (double X, double Y) at, ref ulong flags, ref int buttons, ref (MouseButton Button, double X, double Y, long At, int Count) last, int pid, uint window)
    {
        switch (e.Kind)
        {
            case EventKind.Move:
                at = (e.X, e.Y);
                Send(Lib.Mouse(buttons != 0 ? Lib.Hand.Drag : Lib.Hand.Move, at.X, at.Y, buttons == 2 ? 1 : 0, 0, flags, pid, window, Arbiter.EventTag));
                break;
            case EventKind.ButtonDown:
                // The Mac does not count clicks by itself: the second one has to say that it is the second.
                var again = last.Button == e.Button && Math.Abs(last.X - at.X) + Math.Abs(last.Y - at.Y) < 4 && Environment.TickCount64 - last.At < 450 ? last.Count + 1 : 1;
                last = (e.Button, at.X, at.Y, Environment.TickCount64, again);
                buttons |= 1 << Button(e.Button);
                Send(Lib.Mouse(Lib.Hand.Down, at.X, at.Y, Button(e.Button), again, flags, pid, window, Arbiter.EventTag));
                break;
            case EventKind.ButtonUp:
                buttons &= ~(1 << Button(e.Button));
                Send(Lib.Mouse(Lib.Hand.Up, at.X, at.Y, Button(e.Button), Math.Max(1, last.Count), flags, pid, window, Arbiter.EventTag));
                break;
            case EventKind.Scroll: Send(Lib.Wheel(at.X, at.Y, Lines(e.Dy), Lines(e.Dx), pid, window, Arbiter.EventTag)); break;
            case EventKind.KeyDown or EventKind.KeyUp:
            {
                var (code, shifted) = MacKeys.Code(e.Key);
                var down = e.Kind == EventKind.KeyDown;
                if (MacKeys.Flag(code) is var f and not 0) flags = down ? flags | f : flags & ~f;
                Send(Lib.Key(code, down ? 1 : 0, flags | (shifted ? MacKeys.Shift : 0) | (MacKeys.Marked(code) ? MacKeys.Function : 0), pid, Arbiter.EventTag));
                break;
            }
            case EventKind.Unicode: Type(e.Text, pid, flags); break;
            case EventKind.Sleep: Thread.Sleep(e.Ms); break;
        }
    }
    static int Lines(long n) => n is >= -10_000 and <= 10_000 ? (int)n : throw new LineException("scroll distance exceeds the wheel range");

    static unsafe void Type(string text, int pid, ulong flags)
    {
        foreach (var s in TextElements(text))
        {
            // Return and Tab are keys: as letters they do nothing in many apps.
            if (s is "\n" or "\r" or "\t")
            {
                var code = (ushort)(s == "\t" ? 0x30 : 0x24);
                Send(Lib.Key(code, 1, flags, pid, Arbiter.EventTag));
                Send(Lib.Key(code, 0, flags, pid, Arbiter.EventTag));
                continue;
            }
            // Keep graphemes (for instance Tamil vowel signs) together in a single Unicode event.
            fixed (char* p = s) Send(Lib.Text(p, s.Length, pid, Arbiter.EventTag));
        }
    }

    static IEnumerable<string> TextElements(string text)
    {
        var it = System.Globalization.StringInfo.GetTextElementEnumerator(text.Replace("\r\n", "\n"));
        while (it.MoveNext()) yield return it.GetTextElement();
    }

    int _buttons;
    public void Drive(IReadOnlyList<InputEvent> events, Func<double, double, bool> mayReceive, Func<nint, bool> keysMayGoTo)
    {
        ModifierGuard();
        Lib.Cursor(out var cx, out var cy);
        (double X, double Y) at = (cx, cy);
        foreach (var e in events)
        {
            if (e.Kind == EventKind.Move) at = (e.X, e.Y);
            if (e.Kind is EventKind.Move or EventKind.ButtonDown or EventKind.Scroll && !mayReceive(at.X, at.Y)) throw new LineException("off_target_window");
            if (e.Kind is EventKind.KeyDown or EventKind.Unicode && !keysMayGoTo(Keyboard())) throw new LineException("off_target_window: the target app is not in front");
        }
        // Look every key up first: a bad one posts nothing at all.
        foreach (var e in events) if (e.Kind is EventKind.KeyDown or EventKind.KeyUp) MacKeys.Code(e.Key);
        var seen = Hooks.UserInput;
        int? app = null;
        at = (cx, cy);
        try
        {
            foreach (var e in events)
            {
                if (Cancelled()) throw new LineException("interrupted by the user");
                if (e.Kind != EventKind.Unicode) { One(e, ref at, ref _flags, ref _buttons, ref _last, 0, 0); if (e.Kind != EventKind.Sleep) Held.Apply(e); if (e.Kind == EventKind.KeyUp) _letGo = Environment.TickCount64; continue; }
                foreach (var element in TextElements(e.Text))
                {
                    Thread.Sleep(TypeGapMs);
                    // Check the first grapheme as well: a preceding click or shortcut can change focus.
                    if (Cancelled() || Hooks.UserInput != seen) throw new LineException("interrupted: user input while typing");
                    ModifierGuard();
                    if (!keysMayGoTo(Keyboard())) throw new LineException("off_target_window: the target app is no longer in front");
                    var front = Lib.Front();
                    if (app is { } a && a != front) throw new LineException("off_target_window: another window came to the front while typing");
                    app = front;
                    Type(element, 0, _flags);
                }
            }
        }
        catch { Release(true); throw; }
    }

    /// The window that gets the keys. An app without one, such as the Finder on an empty desktop, still gets them.
    static nint Keyboard() => WindowList.Front() is not { } f ? 0 : f.Hwnd != 0 ? f.Hwnd : WindowList.All().FirstOrDefault(w => w.Pid == f.Pid)?.Hwnd ?? 0;

    public List<string> Release(bool back)
    {
        if (Held.IsEmpty) return [];
        var names = Held.Names();
        Lib.Cursor(out var x, out var y);
        var at = (x, y);
        foreach (var e in Held.ReleaseEvents(back))
            try { One(e, ref at, ref _flags, ref _buttons, ref _last, 0, 0); } catch (LineException) { }
        Held.Clear();
        (_flags, _buttons, _letGo) = (0, 0, Environment.TickCount64);
        return names;
    }

    // Background: only the app itself gets the events

    public static void BackgroundPointer(IReadOnlyList<InputEvent> events, Func<nint, bool> allowed)
    {
        (double X, double Y) at = (0, 0);
        (ulong flags, int buttons, nint window) = (0UL, 0, (nint)0);
        (MouseButton, double, double, long, int) last = default;
        foreach (var e in events)
        {
            if (e.Kind == EventKind.Move) at = (e.X, e.Y);
            if (buttons == 0 && e.Kind is EventKind.Move or EventKind.ButtonDown or EventKind.Scroll)
            {
                window = Desktop.WindowFromPoint(new() { X = (int)Math.Floor(at.X), Y = (int)Math.Floor(at.Y) });
                if (window == 0 || !allowed(window)) throw new LineException("off_target_window");
            }
            One(e, ref at, ref flags, ref buttons, ref last, Lib.WindowPid((uint)window), (uint)window);
        }
    }

    public static void BackgroundKeys(IReadOnlyList<InputEvent> events, nint h)
    {
        if (Lib.WindowPid((uint)h) is var pid && pid == 0) throw new LineException("no_target_app");
        (double, double) at = default;
        (ulong flags, int buttons) = (0UL, 0);
        (MouseButton, double, double, long, int) last = default;
        foreach (var e in events) { One(e, ref at, ref flags, ref buttons, ref last, pid, (uint)h); if (e.Kind == EventKind.Unicode) Thread.Sleep(20); }
    }

    public static nint FocusIn(nint top) => top;
}
