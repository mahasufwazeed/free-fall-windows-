using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Freefall.Core;

namespace Freefall.Native;

[Flags] public enum Can { None = 0, Invoke = 1, Toggle = 2, Select = 4, Expand = 8, Value = 16, Legacy = 32 }

/// One element as read at one moment. Password fields carry only their place.
public sealed class UiNode
{
    public string Role = "group";
    public int ControlType;
    public string Name = "", Id = "", Help = "", Class = "";
    public string? Value;
    public bool Enabled, Password, Focused, Dialog, Offscreen;
    public uint Pid;
    public nint Hwnd;
    public RectD Rect;
    public Can Can;
    public List<UiNode> Children = [];
    internal IUIAutomationElement Com = null!;

    public bool IsField => Role is "field" or "combobox" or "document";
}

/// A row of the numbered table the model sees.
public sealed record ElementRow(int N, UiNode Node, string Role, string? Title, string? Label, string? Id, string? Value, bool Enabled, string? Dialog, long[] Rect)
{
    public JsonObject ToJson(bool numbered = true)
    {
        var o = new JsonObject { ["role"] = Role };
        if (numbered) o["n"] = N;
        void Put(string k, string? v) { if (!string.IsNullOrWhiteSpace(v)) o[k] = v.Length > 200 ? v[..200] : v; }
        Put("title", Title); Put("label", Label); Put("id", Id); Put("value", Value); Put("dialog", Dialog);
        if (!Enabled) o["enabled"] = false;
        (o["x"], o["y"], o["w"], o["h"]) = (Rect[0], Rect[1], Math.Max(0, Rect[2]), Math.Max(0, Rect[3]));
        return o;
    }
    /// Still the same element: same role and names, within a pixel of where it was.
    public bool Same(ElementRow b) => Role == b.Role && Title == b.Title && Label == b.Label && Id == b.Id
        && Rect.Zip(b.Rect).All(p => Math.Abs(p.First - p.Second) <= 1);
}

public sealed class UiaException(string message) : Exception(message);

/// Windows UI Automation: reads what is on screen and presses things without the mouse.
public sealed class Uia
{
    const int MaxNodes = 3000, MaxDepth = 40, MaxValue = 200, MaxElements = 150, MaxValueReads = 60;
    public const string SecureRole = "password";
    readonly IUIAutomation _uia;
    readonly IUIAutomationCacheRequest _tree, _one;
    readonly IUIAutomationTreeWalker _walker;

    public Uia()
    {
        object o;
        try { o = new CUIAutomation8(); } catch (COMException) { o = new CUIAutomation(); }
        _uia = (IUIAutomation)o;
        if (o is IUIAutomation2 two)
        {
            two.put_AutoSetFocus(0); // never pull a window to the front on its own
            two.put_ConnectionTimeout(2500);
            two.put_TransactionTimeout(2500);
        }
        Check(_uia.get_ControlViewCondition(out var control), "control view");
        Check(_uia.get_ControlViewWalker(out _walker), "walker");
        _tree = Request(7, control); // element, children, descendants
        _one = Request(1, control);
    }

    static void Check(int hr, string what) { if (hr < 0) throw new UiaException($"uia: {what}: 0x{hr:X8}"); }

    IUIAutomationCacheRequest Request(int scope, object filter)
    {
        Check(_uia.CreateCacheRequest(out var c), "cache request");
        foreach (var p in (int[])[30001, 30002, 30003, 30005, 30008, 30010, 30011, 30012, 30013, 30019, 30020, 30022, 30077, 30174, 30028, 30031, 30036, 30041, 30043, 30090, 30086, 30079, 30033, 30047, 30024]) c.AddProperty(p);
        c.put_TreeScope(scope);
        c.put_TreeFilter(filter);
        return c;
    }

    static string RoleOf(int t) => t switch
    {
        50000 or 50031 => "button", 50004 => "field", 50030 => "document", 50005 => "link", 50019 => "tab", 50011 => "menuitem",
        50029 => "cell", 50007 or 50024 => "row", 50002 => "checkbox", 50013 => "radio", 50003 => "combobox", 50015 or 50016 => "slider",
        50020 => "text", 50006 => "image", 50032 => "window", _ => "group",
    };

    static bool Bool(IUIAutomationElement e, int id) => e.GetCachedPropertyValue(id, out var v) >= 0 && v is true;

    static UiNode One(IUIAutomationElement e)
    {
        var n = new UiNode { Com = e };
        if (e.get_CachedControlType(out var t) >= 0) n.ControlType = t;
        n.Role = RoleOf(n.ControlType);
        n.Password = e.get_CachedIsPassword(out var pw) < 0 || pw != 0; // unknown counts as secret
        if (e.get_CachedBoundingRectangle(out var r) >= 0) n.Rect = r.ToRectD();
        n.Enabled = e.get_CachedIsEnabled(out var en) >= 0 && en != 0;
        n.Focused = e.get_CachedHasKeyboardFocus(out var f) >= 0 && f != 0;
        n.Offscreen = e.get_CachedIsOffscreen(out var off) >= 0 && off != 0;
        if (e.get_CachedProcessId(out var pid) >= 0) n.Pid = (uint)pid;
        if (e.get_CachedNativeWindowHandle(out var h) >= 0) n.Hwnd = h;
        if (n.Password) { n.Role = SecureRole; return n; }
        if (e.get_CachedName(out var s) >= 0) n.Name = s ?? "";
        if (e.get_CachedAutomationId(out s) >= 0) n.Id = s ?? "";
        if (e.get_CachedHelpText(out s) >= 0) n.Help = s ?? "";
        if (e.get_CachedClassName(out s) >= 0) n.Class = s ?? "";
        n.Dialog = Bool(e, 30174) || Bool(e, 30077) || (n.ControlType == 50032 && n.Class == "#32770");
        n.Can = (Bool(e, 30031) ? Can.Invoke : 0) | (Bool(e, 30041) ? Can.Toggle : 0) | (Bool(e, 30036) ? Can.Select : 0)
              | (Bool(e, 30028) ? Can.Expand : 0) | (Bool(e, 30043) ? Can.Value : 0) | (Bool(e, 30090) ? Can.Legacy : 0);
        n.Value = State(e, n);
        return n;
    }

    /// What a control shows without words, so the model can tell that its step worked.
    static string? State(IUIAutomationElement e, UiNode n)
    {
        if (n.Can.HasFlag(Can.Toggle) && e.GetCachedPropertyValue(30086, out var t) >= 0 && t is int on)
            return n.Role == "checkbox" ? on switch { 0 => "not checked", 1 => "checked", _ => "partly checked" } : on switch { 0 => "off", 1 => "on", _ => null };
        if (n.Role is "radio" or "tab" or "row" && n.Can.HasFlag(Can.Select) && Bool(e, 30079)) return "selected";
        if (n.Role == "slider" && Bool(e, 30033) && e.GetCachedPropertyValue(30047, out var v) >= 0 && v is double d) return d.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        return null;
    }

    static bool Selected(UiNode n) => Bool(n.Com, 30079);

    /// Ticked, selected or not, as it is right now: read again. Null when it has no such state.
    public string? StateNow(UiNode n)
    {
        if (n.Password || (n.Can & (Can.Toggle | Can.Select)) == 0 || n.Com.BuildUpdatedCache(_one, out var e) < 0 || e is null) return null;
        var now = One(e);
        return StateOf(now);
    }
    public static string? StateOf(UiNode n)
    {
        if (n.Can.HasFlag(Can.Toggle) && n.Com.GetCachedPropertyValue(30086, out var t) >= 0 && t is int on)
            return n.Role is "checkbox" or "row" or "cell" ? on switch { 0 => "not checked", 1 => "checked", _ => "partly checked" } : on switch { 0 => "off", 1 => "on", _ => null };
        return n.Role is "radio" or "tab" or "row" or "cell" && n.Can.HasFlag(Can.Select) ? Selected(n) ? "selected" : "not selected" : null;
    }
    /// The control around this place that can be ticked or selected.
    public UiNode? Stateful(UiNode? n)
    {
        for (var up = 0; n is not null && up < 4; up++, n = Parent(n))
            if (n.Password || n.IsField || n.Role is "window" or "document") return null;
            else if ((n.Can & (Can.Toggle | Can.Select)) != 0) return n;
        return null;
    }

    /// Ctrl+click on a list item: adds it to what is selected, or takes it out.
    public static string? SwitchSelected(UiNode n)
    {
        if (!n.Can.HasFlag(Can.Select) || Pattern<IUIAutomationSelectionItemPattern>(n.Com, 10010) is not { } s) return null;
        if (s.get_CurrentIsSelected(out var on) < 0) return null;
        var hr = on != 0 ? s.RemoveFromSelection() : s.AddToSelection();
        if (hr == unchecked((int)0x80040201)) throw new LineException("stale_target");
        if (hr < 0) throw new LineException("this list takes one item at a time");
        return "ax-press";
    }

    /// Selects this item and nothing else, as a plain click does. Lists of Windows Forms that take several items only add
    /// it when asked this way, and then the next button would work on more than was picked.
    int SelectOnly(IUIAutomationSelectionItemPattern s)
    {
        var hr = s.Select();
        if (hr < 0 || s.get_CurrentSelectionContainer(out var list) < 0 || list is null || list.BuildUpdatedCache(_tree, out var whole) < 0 || whole is null) return hr;
        int n = 0, v = 0;
        // Item by item: asked for what is selected, these lists name only the first one, and say they take only one.
        var on = Read(whole, ref n, ref v, 0).Children.Where(c => c.Can.HasFlag(Can.Select) && Selected(c)).ToList();
        if (on.Count < 2) return hr;
        foreach (var c in on) Pattern<IUIAutomationSelectionItemPattern>(c.Com, 10010)?.RemoveFromSelection();
        return s.AddToSelection();
    }

    /// Brings a list item into view by its name, also one that does not exist yet because it is far away. False: the
    /// lists here know all their items and it is not one of them. Null: cannot tell.
    public static bool? Reveal(UiNode root, string name)
    {
        var known = false;
        return Walk(root, false) ? true : known ? false : null;

        bool Walk(UiNode n, bool inList)
        {
            if (n.Password) return false;
            if (inList && n.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase) && Pattern<IUIAutomationScrollItemPattern>(n.Com, 10017) is { } here && here.ScrollIntoView() >= 0) return true;
            if (Lists.Contains(n.ControlType))
            {
                inList = true;
                if (Pattern<IUIAutomationItemContainerPattern>(n.Com, 10019) is { } box)
                {
                    if (box.FindItemByProperty(null, 30005, name, out var item) >= 0) known = true;
                    if (item is not null)
                    {
                        var made = Pattern<IUIAutomationVirtualizedItemPattern>(item, 10020) is { } v && v.Realize() >= 0;
                        if (Pattern<IUIAutomationScrollItemPattern>(item, 10017) is { } s && s.ScrollIntoView() >= 0 || made) return true;
                    }
                }
                // These always list every item they have.
                else if (n.Class.Contains("listbox", StringComparison.OrdinalIgnoreCase) || n.Class.Contains("SysListView32") || n.Class.Contains("SysTreeView32")) known = true;
            }
            foreach (var c in n.Children) if (Walk(c, inList)) return true;
            return false;
        }
    }

    static T? Pattern<T>(IUIAutomationElement e, int id) where T : class => e.GetCurrentPattern(id, out var p) >= 0 ? p as T : null;

    static UiNode Read(IUIAutomationElement e, ref int count, ref int values, int depth)
    {
        var n = One(e);
        count++;
        if (n.Password) return n; // never anything under it
        if (n.Role is "field" or "combobox" && n.Can.HasFlag(Can.Value) && !n.Offscreen && values < MaxValueReads)
        {
            values++;
            if (Pattern<IUIAutomationValuePattern>(e, 10002) is { } v && v.get_CurrentValue(out var s) >= 0 && s is not null)
                n.Value = s.Length > MaxValue ? s[..MaxValue] : s;
        }
        if (depth >= MaxDepth || e.GetCachedChildren(out var kids) < 0 || kids is null || kids.get_Length(out var len) < 0) return n;
        for (var i = 0; i < len && count < MaxNodes; i++)
            if (kids.GetElement(i, out var c) >= 0 && c is not null) n.Children.Add(Read(c, ref count, ref values, depth + 1));
        return n;
    }

    public UiNode? Window(nint hwnd)
    {
        int n = 0, v = 0;
        if (_uia.ElementFromHandleBuildCache(hwnd, _tree, out var e) >= 0 && e is not null) return Read(e, ref n, ref v, 0);
        // Some apps cannot give everything at once. Then part by part, leaving out only the part that fails.
        return _uia.ElementFromHandleBuildCache(hwnd, _one, out e) >= 0 && e is not null ? Parts(e, ref n, ref v, 0, Environment.TickCount64 + 1500) : null;
    }

    UiNode Parts(IUIAutomationElement e, ref int count, ref int values, int depth, long end)
    {
        var o = One(e);
        count++;
        if (o.Password || depth >= 12) return o;
        for (var hr = _walker.GetFirstChildElementBuildCache(e, _one, out var c); hr >= 0 && c is not null && count < MaxNodes && Environment.TickCount64 < end; hr = _walker.GetNextSiblingElementBuildCache(c, _one, out c))
            o.Children.Add(c.BuildUpdatedCache(_tree, out var whole) >= 0 && whole is not null ? Read(whole, ref count, ref values, depth + 1) : Parts(c, ref count, ref values, depth + 1, end));
        return o;
    }

    public UiNode? Focused() => _uia.GetFocusedElementBuildCache(_one, out var e) >= 0 && e is not null ? One(e) : null;
    public UiNode? At(double x, double y) =>
        _uia.ElementFromPointBuildCache(new POINT { X = (int)Math.Floor(x), Y = (int)Math.Floor(y) }, _one, out var e) >= 0 && e is not null ? One(e) : null;
    public UiNode? Parent(UiNode n) => _walker.GetParentElementBuildCache(n.Com, _one, out var p) >= 0 && p is not null ? One(p) : null;

    /// What pressing at this node means to a person: the control's name, and the text of the dialog around it.
    /// Null when it is not something to press (a row, a field, the page itself).
    public (string Role, string Name, string? Dialog)? Meaning(UiNode? hit)
    {
        if (hit is null || hit.Password) return null;
        (string Role, string Name)? control = null;
        string? inner = null, dialog = null;
        var closed = false;
        var n = hit;
        for (var up = 0; n is not null && up < 14; up++, n = Parent(n))
        {
            var name = ((string[])[n.Name, n.Help, n.Id]).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))?.Trim();
            if (control is null && !closed)
            {
                if (n.Role is "button" or "menuitem" or "link" or "checkbox" or "radio" or "slider") control = (n.Role, name ?? inner ?? "");
                else if (n.Role is "row" or "cell" or "tab" or "field" or "combobox" or "document" or "window" || n.Dialog) closed = true;
                else if (up < 4 && !string.IsNullOrWhiteSpace(n.Name)) inner ??= n.Name.Trim();
            }
            if (n.Dialog) { dialog = Around(n); break; }
        }
        if (control is null && hit.Role is "text" or "image" or "group" && inner is { Length: <= 40 }) control = (hit.Role, inner); // a button that only looks like one
        return control is { } c && (c.Name.Length > 0 || dialog is not null) ? (c.Role, c.Name, dialog) : null;
    }
    string? Around(UiNode d)
    {
        if (d.Com.BuildUpdatedCache(_tree, out var e) < 0 || e is null) return d.Name;
        int count = 0, values = MaxValueReads;
        return DialogText(Read(e, ref count, ref values, 0));
    }

    object? _secret;
    /// Where the password fields of one window are, so a screenshot can hide them. Null: could not tell.
    public List<RectD>? PasswordRects(nint hwnd)
    {
        if (_secret is null && _uia.CreatePropertyCondition(30019, true, out _secret) < 0) return null;
        if (_uia.ElementFromHandle(hwnd, out var e) < 0 || e is null) return null;
        if (e.FindAllBuildCache(7, _secret!, _one, out var found) < 0) return null;
        var o = new List<RectD>();
        if (found is null || found.get_Length(out var n) < 0) return o;
        for (var i = 0; i < Math.Min(n, 50); i++)
            if (found.GetElement(i, out var f) >= 0 && f.get_CachedBoundingRectangle(out var r) >= 0 && r.Right > r.Left) o.Add(r.ToRectD());
        return o;
    }

    /// Every window of the target, topmost first.
    public List<UiNode> Tree(IEnumerable<AppWindow> windows)
    {
        var o = new List<UiNode>();
        foreach (var w in windows) if (Window(w.OwnerHwnd) is { } n) o.Add(n);
        return o;
    }

    /// Is the place the keys go a password field? Not readable counts as yes.
    public bool FocusIsSecure()
    {
        if (_uia.GetFocusedElement(out var e) < 0 || e is null) return true;
        return e.get_CurrentIsPassword(out var pw) < 0 || pw != 0;
    }

    static readonly HashSet<string> Controls = ["button", "field", "link", "tab", "menuitem", "cell", "row", "checkbox", "radio", "combobox", "slider", "document"];

    static string DialogText(UiNode d)
    {
        var parts = new List<string>();
        var own = d.Name.Length > 0 ? d.Name : d.Help;
        if (own.Length > 0) parts.Add(own);
        var seen = 0;
        void Walk(UiNode n)
        {
            foreach (var c in n.Children)
            {
                if (seen++ >= 80 || c.Password) continue;
                if (c.Role == "text" && c.Name.Length > 0 && !parts.Contains(c.Name)) parts.Add(c.Name);
                Walk(c);
            }
        }
        Walk(d);
        var s = string.Join(' ', string.Join(' ', parts).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return s.Length > 200 ? s[..200] : s;
    }

    /// Controls first, then text and pictures, in reading order; at most 150.
    /// `pid`: only that process (Private mode); null accepts everything in the windows given.
    public static (List<ElementRow> Rows, bool Truncated) Table(IEnumerable<UiNode> roots, uint? pid, Mapping m)
    {
        var found = new List<(int G, UiNode N, string? Dialog, long[] R)>();
        void Walk(UiNode n, string? dialog)
        {
            if (pid is { } p && n.Pid != p) return;
            var r = m.ToFrame(n.Rect);
            long cx = r[0] + r[2] / 2, cy = r[1] + r[3] / 2;
            var inside = cx >= 0 && cy >= 0 && cx < m.Width && cy < m.Height && r[2] > 1 && r[3] > 1 && !n.Offscreen;
            if (n.Password) { if (inside) found.Add((n.Enabled ? 0 : 1, n, null, r)); return; }
            int g = Controls.Contains(n.Role) ? (n.Enabled ? 0 : 1) : n.Role is "text" or "image" ? 2 : -1;
            if (g >= 0 && inside && !(g == 2 && n.Name.Length == 0)) found.Add((g, n, dialog, r));
            var inner = n.Dialog && DialogText(n) is { Length: > 0 } t ? t : dialog;
            foreach (var c in n.Children) Walk(c, inner);
        }
        foreach (var r in roots) Walk(r, null);
        var rows = found.OrderBy(f => f.G).ThenBy(f => f.R[1]).ThenBy(f => f.R[0]).Take(MaxElements).Select((f, i) =>
        {
            static string? S(string s) => string.IsNullOrWhiteSpace(s) ? null : s;
            var n = f.N;
            return n.Password ? new ElementRow(i + 1, n, SecureRole, null, null, null, null, true, null, f.R)
                : new ElementRow(i + 1, n, n.Role, S(n.Name), S(n.Help), S(n.Id), n.Value, n.Enabled, f.Dialog, f.R);
        }).ToList();
        return (rows, found.Count > MaxElements);
    }

    const int MaxListed = 500, MaxAway = 400;
    static readonly HashSet<int> Lists = [50008, 50023, 50028, 50036]; // list, tree, data grid, table

    /// The same controls for Live's search, with more said about each: its state, which list it is in, and which list
    /// items lie further up or down (`away`: how many items). `Reachable`: would a click there land in this window?
    public static JsonArray Listing(IEnumerable<(UiNode Root, int Layer, Func<double, double, bool> Reachable)> windows, Mapping m)
    {
        var found = new List<(int G, JsonObject Row)>();
        var far = new List<JsonObject>();
        var seen = new HashSet<string>();
        var lists = 0;
        foreach (var (root, layer, reachable) in windows)
        {
            Walk(root, null, null, 0);

            void Walk(UiNode n, string? dialog, int? list, int away)
            {
                if (n.Password) return; // never named, never found
                var r = m.ToFrame(n.Rect);
                int g = Controls.Contains(n.Role) ? (n.Enabled ? 0 : 1) : n.Role is "text" or "image" && n.Name.Length > 0 ? 2 : -1;
                long cx = r[0] + r[2] / 2, cy = r[1] + r[3] / 2;
                var shown = cx >= 0 && cy >= 0 && cx < m.Width && cy < m.Height && r[2] > 1 && r[3] > 1 && !n.Offscreen && away == 0;
                if (g >= 0 && (shown ? reachable(n.Rect.X + n.Rect.W / 2, n.Rect.Y + n.Rect.H / 2) : away != 0 && n.Name.Length > 0 && far.Count < MaxAway) && seen.Add($"{n.Role}|{n.Name}|{string.Join(',', r)}|{(shown ? 0 : away)}|{(shown ? 0 : list)}"))
                {
                    var row = new ElementRow(0, n, n.Role, Text(n.Name), Text(n.Help), Text(n.Id), n.Value, n.Enabled, dialog, r).ToJson(false);
                    if (StateOf(n) is { } state) row["state"] = state;
                    if (n.Can.HasFlag(Can.Select)) row["selected"] = Selected(n);
                    if (list is { } l) row["list"] = l;
                    if (layer > 0) row["layer"] = layer;
                    if (shown) found.Add((g, row)); else { row["away"] = away; far.Add(row); }
                }
                var inner = n.Dialog && DialogText(n) is { Length: > 0 } t ? t : dialog;
                var items = n.Children.Where(c => c.Role is "row" || (c.Role is "checkbox" or "radio" && Lists.Contains(n.ControlType))).ToList();
                if (items.Count < 2 && !Lists.Contains(n.ControlType)) { foreach (var c in n.Children) Walk(c, inner, list, away); return; }
                // One list: which of its items can be seen, and how far away are the others?
                var id = ++lists;
                bool Seen(UiNode c) => !c.Offscreen && c.Rect.H > 1 && c.Rect.Y + c.Rect.H / 2 is var y && y >= n.Rect.Y && y <= n.Rect.Bottom;
                int first = items.FindIndex(Seen), last = items.FindLastIndex(Seen);
                foreach (var c in n.Children)
                {
                    var i = items.IndexOf(c);
                    Walk(c, inner, i < 0 ? list : id, i < 0 || first < 0 ? away : i < first ? i - first : i > last ? i - last : 0);
                }
            }
        }
        return new([.. found.OrderBy(f => f.G).ThenBy(f => (long)f.Row["y"]!).ThenBy(f => (long)f.Row["x"]!).Take(MaxListed).Select(f => (JsonNode)f.Row), .. far]);

        static string? Text(string s) => string.IsNullOrWhiteSpace(s) ? null : s;
    }

    /// Presses an element the way a screen reader would. Null when it has no press. A list row with a tick box is ticked at
    /// the box (`x`) and selected everywhere else, as with the mouse.
    public string? Press(UiNode n, double? x = null)
    {
        var e = n.Com;
        int hr;
        // One click on a list row selects it. Its "invoke" is often the double click (open), or adds it to the selection.
        // On web pages it is the click itself.
        var row = n.Role is "row" or "cell" && n.Can.HasFlag(Can.Select) && !(e.GetCachedPropertyValue(30024, out var made) >= 0 && made is "Chrome" or "Gecko");
        if (!row && n.Can.HasFlag(Can.Invoke) && Pattern<IUIAutomationInvokePattern>(e, 10000) is { } i) hr = i.Invoke();
        else if (n.Can.HasFlag(Can.Toggle) && !(x is { } at && n.Role is "row" or "cell" && n.Can.HasFlag(Can.Select) && at > n.Rect.X + n.Rect.H * 1.2) && Pattern<IUIAutomationTogglePattern>(e, 10015) is { } t) hr = t.Toggle();
        else if (n.Can.HasFlag(Can.Select) && Pattern<IUIAutomationSelectionItemPattern>(e, 10010) is { } s) hr = SelectOnly(s);
        else if (n.Can.HasFlag(Can.Expand) && Pattern<IUIAutomationExpandCollapsePattern>(e, 10005) is { } open)
        {
            hr = open.get_CurrentExpandCollapseState(out var st) >= 0 && st == 1 ? open.Collapse() : open.Expand();
        }
        else if (!n.IsField && n.Can.HasFlag(Can.Legacy) && Pattern<IUIAutomationLegacyIAccessiblePattern>(e, 10018) is { } l
                 && l.get_CurrentDefaultAction(out var a) >= 0 && !string.IsNullOrEmpty(a)) hr = l.DoDefaultAction();
        else return null;
        if (hr == unchecked((int)0x80040201)) throw new LineException("stale_target"); // the element is gone
        // A press that opens a dialog can outlast the call: it still went through.
        if (hr is < 0 and not unchecked((int)0x80131505)) throw new UiaException($"uia: press: 0x{hr:X8}");
        return "ax-press";
    }

    public static bool Focus(UiNode n) => n.Com.SetFocus() >= 0;
    public static bool HasFocus(UiNode n) => n.Com.get_CurrentHasKeyboardFocus(out var f) >= 0 && f != 0;
    public static bool IsPassword(UiNode n) => n.Com.get_CurrentIsPassword(out var p) < 0 || p != 0;

    /// Adds text to a field without focus. False when the field takes none this way.
    public static bool Append(UiNode n, string text)
    {
        if (n.Password || IsPassword(n) || Pattern<IUIAutomationValuePattern>(n.Com, 10002) is not { } v) return false;
        if (v.get_CurrentIsReadOnly(out var ro) < 0 || ro != 0) throw new LineException("the field is read-only");
        if (v.get_CurrentValue(out var now) < 0) return false;
        return v.SetValue((now ?? "") + text) >= 0;
    }
    public static string? ValueOf(UiNode n) => !IsPassword(n) && Pattern<IUIAutomationValuePattern>(n.Com, 10002) is { } v && v.get_CurrentValue(out var s) >= 0 ? s : null;
    public static bool SetValue(UiNode n, string text) => !n.Password && !IsPassword(n) && Pattern<IUIAutomationValuePattern>(n.Com, 10002) is { } v
        && v.get_CurrentIsReadOnly(out var ro) >= 0 && ro == 0 && v.SetValue(text) >= 0;
}

/// Where the password fields are in every window that shows, so each screenshot can hide them.
/// Some apps need seconds to answer, so windows are read beside the capture and a picture waits only briefly.
public sealed class SecretFields(Uia uia)
{
    sealed class Seen { public RectD Window; public string Title = ""; public long Next; public Task? Reading; public volatile List<RectD>? Fields; }
    readonly Dictionary<nint, Seen> _seen = [];
    readonly SemaphoreSlim _room = new(3);
    const int FrontWait = 400, OtherWait = 150;

    /// `pid`: only that app's windows (Private mode draws them without anything on top).
    public List<RectD> Look(uint? pid = null)
    {
        var (o, above, live) = (new List<RectD>(), new List<RectD>(), new HashSet<nint>());
        var show = new List<(Seen Win, List<RectD> Parts, bool Fresh)>();
        foreach (var w in WindowList.All())
        {
            if (!w.OnScreen || w.Pid == Processes.Self || WindowList.IsShell(w.Class) || (pid is { } p && w.Pid != p)) continue;
            var parts = pid is null ? PasswordManagers.VisibleParts(w.Rect, above) : [w.Rect];
            if (!w.SeeThrough && !w.Excluded) above.Add(w.Rect);
            if (parts.Count == 0) continue;
            live.Add(w.Hwnd);
            if (!_seen.TryGetValue(w.Hwnd, out var s)) _seen[w.Hwnd] = s = new();
            var changed = s.Window != w.Rect || s.Title != w.Title;
            if (s.Reading is null or { IsCompleted: true } && (changed || Environment.TickCount64 >= s.Next))
            {
                (s.Window, s.Title) = (w.Rect, w.Title);
                var (win, h, every) = (s, w.Hwnd, show.Count == 0 ? 200 : 2000);
                s.Reading = Task.Run(() => Read(win, h, every));
            }
            show.Add((s, parts, changed || s.Fields is null));
        }
        foreach (var gone in _seen.Keys.Where(h => !live.Contains(h)).ToList()) _seen.Remove(gone);

        // New or changed windows get a moment to answer; the one in front gets longer.
        if (show.Count > 0 && show[0].Fresh) show[0].Win.Reading?.Wait(FrontWait);
        Task.WaitAll([.. show.Skip(1).Where(x => x.Fresh && x.Win.Reading is not null).Select(x => x.Win.Reading!)], OtherWait);
        foreach (var (s, parts, _) in show)
            foreach (var f in s.Fields ?? []) foreach (var part in parts) if (f.Intersect(part) is { } shown) o.Add(shown);
        // The field being typed into is asked for directly: that is quick in every app.
        try { if (uia.Focused() is { Password: true, Rect: { W: > 0, H: > 0 } r } && (pid is null || uia.Focused()?.Pid == pid)) o.Add(r); } catch (COMException) { }
        return o;
    }

    void Read(Seen s, nint h, int every)
    {
        _room.Wait();
        var t = Environment.TickCount64;
        try
        {
            // A window that just opened may not list its fields yet, so an empty answer is asked again.
            var r = uia.PasswordRects(h);
            if (s.Fields is null && r is null or { Count: 0 } && Environment.TickCount64 - t < 120) { Thread.Sleep(60); r = uia.PasswordRects(h) ?? r; }
            if (r is not null) s.Fields = r;
        }
        catch (COMException) { }
        finally
        {
            var took = Environment.TickCount64 - t;
            s.Next = Environment.TickCount64 + Math.Max(every, took * 5);
            _room.Release();
        }
    }
}
