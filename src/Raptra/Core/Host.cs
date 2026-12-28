namespace Raptra.Core;

/// Which computer this is. Almost everything is the same on both; what is not asks here.
public static class Host
{
    /// Tests set it, to try the words and the keys of a Mac on Windows.
    public static bool Mac { get; set; } = OperatingSystem.IsMacOS();
    public static string Wire => Mac ? "macos" : "windows";

    /// The same sentence for a Mac. The texts are written for a PC with Windows.
    public static string Here(string s)
    {
        if (!Mac) return s;
        foreach (var (pc, mac) in Said) s = s.Replace(pc, mac);
        return s;
    }
    static readonly (string, string)[] Said =
    [
        ("press Ctrl+Alt+Del, choose “Lock”, and sign in to Windows", "press Control+Command+Q, and sign in"), ("press Ctrl+Alt+Del, choose “Lock”, and sign in", "press Control+Command+Q, and sign in"),
        ("press the Windows key and L, and sign in to Windows", "press Control+Command+Q, and sign in"), ("sign in to Windows here", "sign in to this Mac"), ("a sign-in to Windows", "a sign-in to macOS"), ("signed in to Windows", "signed in to macOS"),
        ("Windows Settings > Privacy & security > ", "System Settings > Privacy & Security > "), ("Windows Settings", "System Settings"), ("Windows Credential Manager", "Keychain"), ("the Windows desktop", "the displays"),
        ("Windows itself", "macOS itself"), ("Windows", "macOS"), ("this PC", "this Mac"), ("This PC", "This Mac"), ("that PC", "that Mac"), ("your PC", "your Mac"), ("the PC", "the Mac"), ("The PC", "The Mac"), ("A PC", "A Mac"), ("a PC", "a Mac"),
        ("Start menu", "Applications folder"), ("the taskbar", "the menu bar"), ("Ctrl+Shift+Space", "Control+Shift+Space"),
    ];

    /// Shortcuts are written for Windows. On a Mac Command does what Ctrl does there, and a few are different altogether.
    public static string Chord(string keys)
    {
        if (!Mac) return keys;
        var k = keys.ToLowerInvariant();
        if (Chords.TryGetValue(k, out var other)) return other;
        var parts = k.Split('+');
        // "ctrl+=" and "ctrl++" keep their sign.
        return parts[0] is "ctrl" or "control" && !k.Contains("tab") ? "cmd" + k[parts[0].Length..] : k;
    }
    static readonly Dictionary<string, string> Chords = new()
    {
        ["alt+left"] = "cmd+[", ["alt+right"] = "cmd+]", ["ctrl+home"] = "cmd+up", ["ctrl+end"] = "cmd+down", ["ctrl+y"] = "cmd+shift+z", ["f5"] = "cmd+r", ["alt+f4"] = "cmd+q", ["home"] = "cmd+left", ["end"] = "cmd+right",
        ["win+d"] = "f11", ["f11"] = "ctrl+cmd+f", ["ctrl+h"] = "cmd+option+f",
    };
}
