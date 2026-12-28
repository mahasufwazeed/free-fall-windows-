using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Raptra.Core;

namespace Raptra.Native;

public sealed partial class UiNode { internal IUIAutomationElement Com = null!; }

/// Windows UI Automation: reads what is on screen and presses things without the mouse.
public sealed partial class Uia
{
    const int MaxNodes = 3000, MaxDepth = 40, MaxValue = 200, MaxValueReads = 60;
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
