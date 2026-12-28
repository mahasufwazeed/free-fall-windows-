namespace Raptra.Core;

/// Says a command line the way a person would: "Click", "Type 12 characters", "Press Ctrl+C".
public static class Describe
{
    static string KeyName(string k) => k.ToLowerInvariant() switch
    {
        "ctrl" or "control" => "Ctrl", "cmd" or "command" or "win" or "super" or "meta" => "Win", "alt" or "option" or "opt" => "Alt", "shift" => "Shift",
        "return" or "enter" => "Enter", "escape" or "esc" => "Esc", "backspace" or "bksp" => "Backspace", "delete" or "forwarddelete" or "del" => "Delete",
        "up" => "Up", "down" => "Down", "left" => "Left", "right" => "Right", "space" => "Space", "tab" => "Tab",
        "pageup" => "Page Up", "pagedown" => "Page Down", "home" => "Home", "end" => "End",
        var s => s.Length == 1 ? s.ToUpperInvariant() : char.ToUpperInvariant(s[0]) + s[1..],
    };
    static string Chord(IEnumerable<string> keys) => Host.Keys(string.Join("+", keys.Select(KeyName)));

    public static string Line(string raw)
    {
        Line l;
        try { l = LineParser.Parse(raw); } catch (LineException) { return "Next step"; }
        return l.Verb switch
        {
            Verb.Move => "Move the pointer",
            Verb.Click => l.Button == MouseButton.Right ? "Right-click" : l.Button == MouseButton.Middle ? "Middle-click" : l.Count > 1 ? "Double-click" : "Click",
            Verb.Double => "Double-click",
            Verb.Drag => "Drag",
            Verb.Scroll => l.Y2 != 0 ? (l.Y2 > 0 ? "Scroll down" : "Scroll up") : "Scroll sideways",
            Verb.Type or Verb.TypeElement => l.Text.Length == 1 ? "Type 1 character" : $"Type {l.Text.Length} characters",
            Verb.Press => $"Press {Chord(l.Keys)}",
            Verb.Hold => $"Hold {Chord(l.Keys)}",
            Verb.Release => l.Keys[0] == "all" ? "Let go of all keys" : $"Let go of {Chord(l.Keys)}",
            Verb.Wait => "Wait a moment",
            Verb.PressElement => "Press a control",
            Verb.FocusElement => "Go to a field",
            Verb.Open => $"Open {l.Text}",
            Verb.Copy => "Copy a picture of the screen",
            Verb.Draw => l.Draw!.Shape switch { DrawShape.Answer => "Write the answer", DrawShape.Erase => "Erase a drawing", DrawShape.Step => $"Mark step {l.Draw.Step}", _ => "Draw on the screen" },
            Verb.Point => "Point at it",
            Verb.Clear => "Clear the drawings",
            _ => "Next step",
        };
    }

    /// The brain's question (`click 10 20 (button "Delete")`) as a person would ask it. `kept` is what the history
    /// keeps: never the text to be typed.
    public static (string Ask, string Why, string Kept) Question(string summary)
    {
        var (line, why) = (summary.Trim(), "");
        if (line.EndsWith(')') && line.LastIndexOf(" (", StringComparison.Ordinal) is > 0 and var i) (line, why) = (line[..i], line[(i + 2)..^1]);
        Line l;
        try { l = LineParser.Parse(line); }
        catch (LineException) { var s = summary.Trim(); return s.Length == 0 ? ("Go ahead?", "", "Next step") : (char.ToUpperInvariant(s[0]) + s[1..] + "?", "", line.StartsWith("type", StringComparison.OrdinalIgnoreCase) ? "Type" : char.ToUpperInvariant(s[0]) + s[1..]); }
        var kept = Line(line);
        var a = why.IndexOf('"');
        var b = why.LastIndexOf('"');
        var name = b > a ? why[(a + 1)..b] : "";
        if (name.Length > 60) name = name[..60] + "…";
        var ask = l.Verb switch
        {
            Verb.Type or Verb.TypeElement => $"Type “{(l.Text.Length > 80 ? l.Text[..80] + "…" : l.Text)}”",
            Verb.Click or Verb.PressElement when name.Length > 0 => $"{(l.Button == MouseButton.Right ? "Right-click" : "Press")} “{name}”",
            _ => name.Length > 0 ? $"{kept} on “{name}”" : kept,
        };
        if (why.StartsWith("the focused element is unknown")) why = "Raptra cannot tell which field has the keyboard.";
        else if (name.Length > 0) why = "";
        else if (why.Length > 0) why = char.ToUpperInvariant(why[0]) + why[1..] + ".";
        return (ask + "?", why, kept);
    }

    /// Why a step did not run, for the person watching.
    public static string Failure(string error) => error.Split(':')[0] switch
    {
        "off_target_window" => "Another window was in the way",
        "off_target_app" => "That is not the shared app",
        "stale_target" => "The screen changed first",
        "no_frame_mapping" => "The screenshot was too old",
        "no_target_app" => "No app to act in",
        "element_disabled" => "That control is greyed out",
        "no_field" => "No text field has the keyboard",
        "background_focus" => "That app is behind another window",
        "secure_field" => "Password field: it asks you first",
        "open_not_found" => "That app is not installed",
        "open_invalid_url" => "Not a web address it may open",
        "open_failed" => "Windows did not open it",
        "draw_secure_field" => "It never draws on a password field",
        "draw_paused" => "Drawing is off",
        "draw_limit" => "Too many drawings",
        _ => error.Contains("not allowed by the user") ? "You did not allow it"
            : error.Contains("stopped by the user") || error.Contains("interrupted") ? "Stopped by you"
            : error.Contains("administrator") ? "That app runs as administrator" : error.Contains("release Shift") ? "You were holding a key" : "It did not work",
    };
}
