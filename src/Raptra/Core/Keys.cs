namespace Raptra.Core;

/// Key names the brain uses, as Windows virtual keys.
public static class Keys
{
    public static readonly ushort[] ModifierVks = [0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0x5B, 0x5C];
    static readonly Dictionary<string, ushort> Named = new()
    {
        // On Windows the brain means the Delete key by "delete"; Backspace has its own name.
        ["delete"] = 0x2E, ["backspace"] = 0x08, ["bksp"] = 0x08, ["tab"] = 0x09, ["return"] = 0x0D, ["enter"] = 0x0D, ["ret"] = 0x0D, ["↩"] = 0x0D,
        ["capslock"] = 0x14, ["escape"] = 0x1B, ["esc"] = 0x1B, ["space"] = 0x20, ["spacebar"] = 0x20,
        ["pageup"] = 0x21, ["pagedown"] = 0x22, ["end"] = 0x23, ["home"] = 0x24, ["left"] = 0x25, ["up"] = 0x26, ["right"] = 0x27, ["down"] = 0x28,
        ["pgup"] = 0x21, ["pgdn"] = 0x22, ["page_up"] = 0x21, ["page_down"] = 0x22, ["arrowleft"] = 0x25, ["arrowup"] = 0x26, ["arrowright"] = 0x27, ["arrowdown"] = 0x28,
        ["printscreen"] = 0x2C, ["insert"] = 0x2D, ["forwarddelete"] = 0x2E, ["del"] = 0x2E, ["ins"] = 0x2D, ["help"] = 0x2F, ["menu"] = 0x5D, ["apps"] = 0x5D,
        ["cmd"] = 0x5B, ["win"] = 0x5B, ["windows"] = 0x5B, ["super"] = 0x5B, ["meta"] = 0x5B, ["command"] = 0x5B, ["⌘"] = 0x5B, ["rightcmd"] = 0x5C, ["rightwin"] = 0x5C, ["rightcommand"] = 0x5C,
        ["shift"] = 0xA0, ["rightshift"] = 0xA1, ["control"] = 0xA2, ["ctrl"] = 0xA2, ["ctl"] = 0xA2, ["⌃"] = 0xA2, ["⇧"] = 0xA0, ["rightcontrol"] = 0xA3, ["rightctrl"] = 0xA3,
        ["option"] = 0xA4, ["alt"] = 0xA4, ["opt"] = 0xA4, ["⌥"] = 0xA4, ["rightoption"] = 0xA5, ["rightalt"] = 0xA5, ["mute"] = 0xAD, ["volumedown"] = 0xAE, ["volumeup"] = 0xAF,
    };
    /// The keys that have a meaning by themselves, by one name each.
    public static readonly string[] Telling = [.. "abcdefghijklmnopqrstuvwxyz0123456789".Select(c => c.ToString()), .. Enumerable.Range(1, 12).Select(n => $"f{n}"), "enter", "tab", "space", "backspace", "forwarddelete", "escape", "home", "end", "pageup", "pagedown", "left", "right", "up", "down"];
    static readonly HashSet<ushort> Extended = [0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x2C, 0x2D, 0x2E, 0x5B, 0x5C, 0x5D, 0xA3, 0xA5, 0xAD, 0xAE, 0xAF];

    public static bool IsExtended(ushort vk) => Extended.Contains(vk);
    public static bool IsModifier(string key) => TryVk(key, out var vk) && ModifierVks.Contains(vk);

    /// Punctuation the model may spell out.
    static string Sign(string k) => k switch { "plus" => "+", "minus" => "-", "equal" or "equals" => "=", "comma" => ",", "period" => ".", "slash" => "/", "backslash" => "\\", "semicolon" => ";", "quote" => "'", "backtick" or "grave" => "`", _ => k };

    public static bool TryVk(string key, out ushort vk)
    {
        var k = key.ToLowerInvariant();
        if (Named.TryGetValue(k, out vk)) return true;
        if (k.Length is 2 or 3 && k[0] == 'f' && int.TryParse(k.AsSpan(1), out var n) && n is >= 1 and <= 12) { vk = (ushort)(0x70 + n - 1); return true; }
        if (k.Length == 1 && char.IsAsciiLetterOrDigit(k[0])) { vk = char.ToUpperInvariant(k[0]); return true; }
        vk = 0;
        return false;
    }

    /// The virtual key for `key` on the layout in front; `layout` answers VkKeyScanEx.
    public static ushort Resolve(string key, Func<char, short> layout)
    {
        if (TryVk(key, out var vk)) return vk;
        key = Sign(key.ToLowerInvariant());
        if (key.Length != 1) throw new LineException($"unsupported Windows key: {key}");
        var scan = layout(key[0]);
        if (scan == -1) throw new LineException($"key '{key}' is not on the target's keyboard layout");
        if (((scan >> 8) & 0x07) != 0) throw new LineException($"key '{key}' needs a modifier on this keyboard layout; use type \"{key}\"");
        return (ushort)(scan & 0xFF);
    }

    /// Chords that lock, sign out or belong to Windows itself; never sent. Any spelling, left or right key.
    public static bool IsSessionChord(IEnumerable<string> keys)
    {
        var pressed = keys.Select(k => TryVk(k, out var vk) ? vk switch { 0xA1 => (ushort)0xA0, 0xA3 => (ushort)0xA2, 0xA5 => (ushort)0xA4, 0x5C => (ushort)0x5B, _ => vk } : (ushort)0).ToHashSet();
        // On a Mac: Control+Command+Q locks, Shift+Command+Q signs out. Command+Q alone only closes the app.
        if (Host.Mac && pressed.IsSupersetOf([(ushort)0x5B, (ushort)'Q'])) return pressed.Contains(0xA2) || pressed.Contains(0xA0);
        return pressed.IsSupersetOf([(ushort)0x5B, (ushort)'L']) || pressed.IsSupersetOf([(ushort)0xA2, (ushort)0xA4, (ushort)0x2E]);
    }
}

public enum UserEventKind { KeyDown, Escape, KeyUp, MouseDown, MouseUp, MouseMove, Wheel }
public enum Decision { Ignore, Interrupt, KillAll }

/// Tells the user's own hands from the agent's: Esc twice stops everything, and any
/// real input takes over while the agent is acting.
public sealed class Arbiter
{
    public const int EventTag = 0x05C7D1FE;
    public const double EscWindow = 1.0;
    double? _lastEscape;
    readonly List<double> _moves = [];
    /// Moves within 0.25 s that count as the user taking over: relaxed 8, standard 3, strict 1.
    public int MovesToTakeOver { get; set; } = 3;

    public Decision Observe(UserEventKind kind, nint tag, double t, bool busy)
    {
        if (tag == EventTag) return Decision.Ignore;
        if (kind == UserEventKind.Escape)
        {
            if (_lastEscape is { } last && t - last is >= 0 and <= EscWindow) { _lastEscape = null; return Decision.KillAll; }
            _lastEscape = t;
            return busy ? Decision.Interrupt : Decision.Ignore;
        }
        if (!busy) { _moves.Clear(); return Decision.Ignore; }
        switch (kind)
        {
            case UserEventKind.KeyDown or UserEventKind.MouseDown or UserEventKind.Wheel: return Decision.Interrupt;
            case UserEventKind.MouseMove:
                _moves.RemoveAll(m => t - m > 0.25);
                _moves.Add(t);
                return _moves.Count >= MovesToTakeOver ? Decision.Interrupt : Decision.Ignore;
            default: return Decision.Ignore;
        }
    }

    public void Reset() { _lastEscape = null; _moves.Clear(); }
}
