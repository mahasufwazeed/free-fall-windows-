using System.Text.Json;
using Raptra.Core;

namespace Raptra.Native;

/// The controls that were read together. macOS keeps what they stand for until nobody here holds one of them any more.
sealed class Batch(long id) { ~Batch() => Lib.AxFree(id); }

public sealed partial class UiNode
{
    internal Batch? Of;
    internal long Com;
    /// 0 off, 1 on, 2 partly. Null: nothing to switch.
    internal int? On;
    internal bool Picked;
    /// The kind macOS gives it, such as AXPopUpButton.
    internal string Kind = "";
    internal List<string> Does = [];
    internal bool? Open;
}

/// The controls on the screen, as macOS describes them to a screen reader (Accessibility).
public sealed partial class Uia
{
    const int MaxValue = 200, Gone = -25202, NoAnswer = -25204, NotOffered = -25206;

    static readonly Dictionary<string, (string Role, int Type)> Roles = new()
    {
        ["AXButton"] = ("button", 0), ["AXMenuButton"] = ("button", 0), ["AXPopUpButton"] = ("button", 0), ["AXDisclosureTriangle"] = ("button", 0), ["AXColorWell"] = ("button", 0),
        ["AXTextField"] = ("field", 0), ["AXTextArea"] = ("field", 0), ["AXComboBox"] = ("combobox", 0), ["AXDateField"] = ("field", 0), ["AXTimeField"] = ("field", 0), ["AXWebArea"] = ("document", 0),
        ["AXLink"] = ("link", 0), ["AXRadioButton"] = ("radio", 0), ["AXCheckBox"] = ("checkbox", 0), ["AXMenuItem"] = ("menuitem", 0), ["AXMenuBarItem"] = ("menuitem", 0),
        ["AXRow"] = ("row", 0), ["AXCell"] = ("cell", 0), ["AXSlider"] = ("slider", 0), ["AXIncrementor"] = ("slider", 0), ["AXStaticText"] = ("text", 0), ["AXHeading"] = ("text", 0), ["AXImage"] = ("image", 0),
        ["AXWindow"] = ("window", 0), ["AXSheet"] = ("window", 0), ["AXDrawer"] = ("window", 0),
        ["AXList"] = ("group", 50008), ["AXOutline"] = ("group", 50023), ["AXTable"] = ("group", 50036), ["AXBrowser"] = ("group", 50008), ["AXGrid"] = ("group", 50028),
    };

    static UiNode One(JsonElement e, Batch of, RectD? clip)
    {
        var n = new UiNode { Of = of, Com = e.GetProperty("n").GetInt64(), Kind = e.Str("r"), Class = e.Str("s"), Pid = (uint)(e.Num("p") ?? 0), Rect = e.TryGetProperty("b", out var b) ? Displays.Rect(b) : default };
        (n.Role, n.ControlType) = Roles.GetValueOrDefault(n.Kind, ("group", 0));
        n.Enabled = !e.TryGetProperty("e", out var en) || en.ValueKind != JsonValueKind.False;
        n.Focused = e.Flag("f");
        if (n.Class == "AXSecureTextField") { (n.Role, n.Password) = (SecureRole, true); return n; }
        n.Does = [.. e.Items("a").Select(a => a.GetString() ?? "")];
        string value = e.TryGetProperty("v", out var v) ? v.ValueKind switch { JsonValueKind.String => v.GetString()!, JsonValueKind.Number => v.GetRawText(), JsonValueKind.True => "1", JsonValueKind.False => "0", _ => "" } : "";
        if (n.Kind == "AXRadioButton" && n.Class == "AXTabButton") n.Role = "tab";
        if (n.Kind == "AXTextArea" && n.Rect is { W: > 500, H: > 300 }) n.Role = "document";
        n.Name = First(e.Str("t"), e.Str("d"), n.Role == "text" ? value : "");
        n.Id = e.Str("i");
        n.Help = First(e.Str("ph"), e.Str("h"));
        n.Dialog = n.Kind == "AXSheet" || e.Flag("m") || n.Class is "AXDialog" or "AXSystemDialog" or "AXApplicationDialog" or "AXApplicationAlertDialog" or "AXApplicationAlert";
        if (n.Role is "checkbox" or "radio" or "tab") n.On = value switch { "0" => 0, "1" => 1, "2" => 2, _ => null };
        if (e.TryGetProperty("sel", out var sel)) n.Picked = sel.ValueKind == JsonValueKind.True;
        if (n.Role is "radio" or "tab") n.Picked = n.On == 1;
        if (e.TryGetProperty("x", out var x) && x.ValueKind is JsonValueKind.True or JsonValueKind.False) n.Open = x.GetBoolean();
        var press = n.Does.Contains("AXPress") || n.Does.Contains("AXPick");
        n.Can = (press && n.Role is not ("checkbox" or "radio" or "tab") ? Can.Invoke : 0) | (press && n.Role == "checkbox" ? Can.Toggle : 0)
              | (n.Role is "radio" or "tab" && press || n.Role is "row" or "cell" && e.Flag("ss") ? Can.Select : 0) | (n.Open is not null ? Can.Expand : 0) | (n.IsField && n.Kind != "AXWebArea" ? Can.Value : 0);
        n.Value = n.Role switch
        {
            "field" or "combobox" => value.Length > MaxValue ? value[..MaxValue] : value.Length > 0 ? value : null,
            "checkbox" => n.On switch { 0 => "not checked", 1 => "checked", 2 => "partly checked", _ => null },
            "radio" or "tab" or "row" => n.Picked ? "selected" : null,
            "slider" => value.Length > 0 ? value : null,
            "button" when n.Kind == "AXPopUpButton" => value.Length > 0 ? value : null,
            _ => null,
        };
        // A pop-up button says what is chosen, and seldom what for.
        if (n.Kind == "AXPopUpButton" && n.Name.Length == 0) n.Name = value;
        if (clip is { } c) n.Offscreen = n.Rect.Intersect(c) is null || !c.Contains(n.Rect.X + n.Rect.W / 2, n.Rect.Y + n.Rect.H / 2) && n.Role is not ("group" or "window" or "document");
        return n;
    }
    static string First(params string[] s) => s.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))?.Trim() ?? "";

    static UiNode Read(JsonElement e, Batch of, RectD? clip)
    {
        var n = One(e, of, clip);
        if (n.Password) return n;
        // What a scroll area does not show is out of sight, however large the list in it is.
        if (n.Kind is "AXScrollArea" or "AXWebArea" or "AXWindow" or "AXSheet") clip = clip is { } c ? c.Intersect(n.Rect) ?? n.Rect : n.Rect;
        if (n.ControlType != 0 && clip is { } shown) n.Rect = n.Rect.Intersect(shown) ?? n.Rect;
        foreach (var k in e.Items("c")) n.Children.Add(Read(k, of, clip));
        // A row, a link or a button often has its words in what lies inside.
        if (n.Name.Length == 0 && n.Role is "row" or "cell" or "link" or "button" or "checkbox" or "radio" or "tab" or "menuitem") n.Name = Inner(n);
        return n;
    }
    static string Inner(UiNode n)
    {
        var o = new List<string>();
        void Walk(UiNode x) { foreach (var c in x.Children) { if (o.Count >= 4 || c.Password) return; if (c.Role is "text" or "image" && c.Name.Length > 0) o.Add(c.Name); else if (c.Kind == "AXTextField" && c.Value is { Length: > 0 } v) o.Add(v); else Walk(c); } }
        Walk(n);
        var s = string.Join(' ', o.Distinct());
        return s.Length > 160 ? s[..160] : s;
    }

    static UiNode? Get((JsonElement E, long Batch)? r) => r is { } x ? Read(x.E, new Batch(x.Batch), null) : null;

    static bool Selected(UiNode n) => n.Picked;
    public string? StateNow(UiNode n) => n.Password || (n.Can & (Can.Toggle | Can.Select)) == 0 || Get(Lib.AxAgain(n.Com, false)) is not { } now ? null : StateOf(now);
    public static string? StateOf(UiNode n) =>
        n.Can.HasFlag(Can.Toggle) ? n.On switch { 0 => "not checked", 1 => "checked", 2 => "partly checked", _ => null }
        : n.Role is "radio" or "tab" or "row" or "cell" && n.Can.HasFlag(Can.Select) ? n.Picked ? "selected" : "not selected" : null;

    /// Command and a click on a list item: adds it to what is selected, or takes it out.
    public static string? SwitchSelected(UiNode n)
    {
        if (!n.Can.HasFlag(Can.Select) || Get(Lib.AxAgain(n.Com, false)) is not { } now) return null;
        var err = Lib.AxSet(n.Com, "AXSelected", now.Picked ? 0 : 1);
        if (err == Gone) throw new LineException("stale_target");
        if (err != 0) throw new LineException("this list takes one item at a time");
        return "ax-press";
    }

    public static bool? Reveal(UiNode root, string name)
    {
        var known = false;
        return Walk(root, false) ? true : known ? false : null;

        bool Walk(UiNode n, bool inList)
        {
            if (n.Password) return false;
            if (inList && n.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase) && (n.Does.Contains("AXScrollToVisible") || n.Role == "row") && Lib.AxDo(n.Com, "AXScrollToVisible") == 0) return true;
            if (n.ControlType != 0) (inList, known) = (true, known || n.Children.Count < 500);
            foreach (var c in n.Children) if (Walk(c, inList)) return true;
            return false;
        }
    }

    public UiNode? Window(nint window) => Lib.WindowPid((uint)window) is var pid && pid != 0 && pid != Processes.Self ? Get(Lib.AxWindow(pid, (uint)window)) : null;

    /// Never asked of Raptra itself: macOS would answer on this thread, and its windows belong to another.
    public UiNode? Focused() => Lib.Front() is var pid && pid != 0 && pid != Processes.Self ? Get(Lib.AxFocused(pid)) : null;
    public UiNode? At(double x, double y)
    {
        var h = Desktop.WindowFromPoint(new() { X = (int)Math.Floor(x), Y = (int)Math.Floor(y) });
        return h != 0 && Lib.WindowPid((uint)h) is var pid && pid != 0 && pid != Processes.Self ? Get(Lib.AxAt(pid, x, y)) : null;
    }
    public UiNode? Parent(UiNode n) => Get(Lib.AxParent(n.Com));
    string? Around(UiNode d) => Get(Lib.AxAgain(d.Com, true)) is { } whole ? DialogText(whole) : d.Name;

    public List<RectD>? PasswordRects(nint window)
    {
        if (Lib.WindowPid((uint)window) is var pid && (pid == 0 || pid == Processes.Self)) return [];
        return Lib.AxSecrets(pid, (uint)window) is { } e ? [.. e.EnumerateArray().Select(Displays.Rect)] : null;
    }

    public List<UiNode> Tree(IEnumerable<AppWindow> windows) => [.. windows.Select(w => Window(w.Hwnd)).OfType<UiNode>()];

    /// An app that names nothing with the keyboard: then macOS knows whether a password is being typed.
    /// macOS itself says when an app takes a password. Then only a look at the field can say that it is none.
    public bool FocusIsSecure() => Patient(Focused, () => Lib.Secure() == 1, "the focus");

    /// An app that is just moving its focus may not answer once. It is asked again for a moment. Without an answer it counts as a password.
    static bool Patient(Func<UiNode?> look, Func<bool> wary, string what)
    {
        var from = Environment.TickCount64;
        for (var i = 1; ; i++)
        {
            if (look() is { } n) { if (i > 1) Log.Write($"password check: {what} could be read at try {i}, after {Environment.TickCount64 - from} ms"); return n.Password; }
            if (!wary()) return false;
            if (Environment.TickCount64 - from > 900) { Log.Write($"password check: {what} could not be read in {i} tries, so it counts as one"); return true; }
            Thread.Sleep(40);
        }
    }

    /// Presses it the way a screen reader would. Null when it has no press.
    public string? Press(UiNode n, double? x = null)
    {
        int err;
        if (n.Does.Contains("AXPress")) err = Lib.AxDo(n.Com, "AXPress");
        else if (n.Role is "row" or "cell" && n.Can.HasFlag(Can.Select)) err = SelectOnly(n);
        else if (n.Does.Contains("AXPick")) err = Lib.AxDo(n.Com, "AXPick");
        else if (n.Open is { } open) err = Lib.AxSet(n.Com, n.Kind == "AXRow" ? "AXDisclosing" : "AXExpanded", open ? 0 : 1);
        else return null;
        if (err == NotOffered) return null;
        if (err == Gone) throw new LineException("stale_target");
        // A press that opens a dialog can outlast the call: it still went through.
        if (err is not (0 or NoAnswer)) throw new UiaException($"accessibility: press: {err}");
        return "ax-press";
    }
    static int SelectOnly(UiNode n)
    {
        for (var up = n; ; up = Get(Lib.AxParent(up.Com)) is { } p ? p : up)
        {
            if (up.Role is "row" || up.Role is not "cell") return Lib.AxSet(up.Com, "AXSelected", 1);
            if (Get(Lib.AxParent(up.Com)) is null) return Lib.AxSet(n.Com, "AXSelected", 1);
        }
    }

    public static bool Focus(UiNode n) => Lib.AxSet(n.Com, "AXFocused", 1) == 0;
    /// On a Mac a page inside an app is part of the app's own window.
    public static bool HasPage(nint window) => false;
    public static bool? KeysReach(UiNode field) => null;
    public static void PassKeysOn() { }
    public static bool HasFocus(UiNode n) => Get(Lib.AxAgain(n.Com, false)) is { Focused: true };
    public static bool IsPassword(UiNode n) => Patient(() => Get(Lib.AxAgain(n.Com, false)), () => true, "the field");

    public static bool Append(UiNode n, string text)
    {
        if (n.Password || IsPassword(n) || !n.Can.HasFlag(Can.Value)) return false;
        return Write(n, (Lib.AxText(n.Com) ?? "") + text);
    }
    public static string? ValueOf(UiNode n) => Get(Lib.AxAgain(n.Com, false)) is { Password: false } ? Lib.AxText(n.Com) : null;
    public static bool SetValue(UiNode n, string text) => !n.Password && !IsPassword(n) && n.Can.HasFlag(Can.Value) && Write(n, text);
    /// Some apps say yes and write nothing, so it is read again.
    static bool Write(UiNode n, string text) => Lib.AxWrite(n.Com, text) == 0 && (Lib.AxText(n.Com) ?? "").Contains(text.TrimEnd('\n'));
}
