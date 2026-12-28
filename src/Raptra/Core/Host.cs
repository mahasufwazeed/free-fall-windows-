using System.IO;

namespace Raptra.Core;

/// Which computer this is. Almost everything is the same on both; what is not asks here.
public static class Host
{
    /// Tests set it, to try the words and the keys of a Mac on Windows.
    public static bool Mac { get; set; } = OperatingSystem.IsMacOS();
    public static string Wire => Mac ? "macos" : "windows";

    /// Where Raptra's own files are. In a Mac app only programs lie next to the program; the rest is in "Resources".
    public static readonly string Files = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Resources")) is var r && OperatingSystem.IsMacOS() && Directory.Exists(Path.Combine(r, "brain")) ? r : AppContext.BaseDirectory;

    /// The same sentence for a Mac. The texts are written for a PC with Windows.
    public static string Here(string s)
    {
        if (!Mac) return s;
        foreach (var (pc, mac) in Said) s = s.Replace(pc, mac);
        return s;
    }
    static readonly (string, string)[] Said =
    [
        ("Windows Settings > Privacy & security > Microphone > Let desktop apps access your microphone", "System Settings > Privacy & Security > Microphone, and switch Raptra on"), ("Desktop apps need it switched on in Windows", "It has to be switched on in System Settings"),
        ("Open Windows settings", "Open System Settings"), ("add one in Windows once: Speech > Manage voices > Add voices", "add one in System Settings once: Accessibility > Read & Speak > System voice > Manage voices"),
        ("Start with Windows", "Start when I sign in"), ("quietly by the clock", "quietly in the menu bar"), ("in the corner by the clock", "in the corner"), ("It sits by the clock", "It sits in the menu bar"),
        ("Click the raptor next to the clock. If you do not see it, open the ˄ arrow there and drag it out.", "Click the raptor at the top right of the screen."),
        ("Apps running as administrator and the Windows permission prompt. Windows keeps both for you alone.", "The password windows of macOS. macOS keeps them for you alone."), ("For Windows 10 and 11.", "For macOS 14 and newer. A preview."),
        ("Use Ctrl, Alt or Shift with another key", "Use Control, Option, Command or Shift with another key"), ("Add Ctrl or Alt…", "Add Control or Option…"), ("“Open Notepad”", "“Open Notes”"), ("“snap left”", "“put it on the left”"),
        ("press Ctrl+Alt+Del, choose “Lock”, and sign in to Windows", "press Control+Command+Q, and sign in"), ("press Ctrl+Alt+Del, choose “Lock”, and sign in", "press Control+Command+Q, and sign in"),
        ("press the Windows key and L, and sign in to Windows", "press Control+Command+Q, and sign in"), ("sign in to Windows here", "sign in to this Mac"), ("a sign-in to Windows", "a sign-in to macOS"), ("signed in to Windows", "signed in to macOS"),
        ("Windows Settings > Privacy & security > ", "System Settings > Privacy & Security > "), ("Windows Settings", "System Settings"), ("Windows Credential Manager", "Keychain"), ("the Windows desktop", "the displays"),
        ("Windows itself", "macOS itself"), ("Windows", "macOS"), ("this PC", "this Mac"), ("This PC", "This Mac"), ("that PC", "that Mac"), ("your PC", "your Mac"), ("the PC", "the Mac"), ("The PC", "The Mac"), ("A PC", "A Mac"), ("a PC", "a Mac"),
        ("Start menu", "Applications folder"), ("the taskbar", "the menu bar"),
    ];

    /// The keys of a shortcut as they are written on this keyboard.
    public static string Keys(string keys) => !Mac ? keys : string.Join("+", keys.Split('+').Select(k => k switch { "Ctrl" => "Control", "Alt" => "Option", "Cmd" or "Win" => "Command", _ => k }));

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
