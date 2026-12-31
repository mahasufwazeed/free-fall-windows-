using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Raptra.Core;

namespace Raptra.Native;

public sealed partial class UiNode
{
    internal IUIAutomationElement Com = null!;
    /// Part of a web page inside an app, which runs in a program of its own.
    internal bool Page;
}

/// Windows UI Automation: reads what is on screen and presses things without the mouse.
public sealed partial class Uia
{
    const int MaxNodes = 3000, MaxDepth = 40, MaxValue = 200, MaxValueReads = 60;
    readonly IUIAutomation _uia;
    readonly IUIAutomationCacheRequest _tree, _kids, _one;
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
        _kids = Request(3, control); // element and children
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
        Fill(n, ref values);
        if (depth >= MaxDepth || e.GetCachedChildren(out var kids) < 0 || kids is null || kids.get_Length(out var len) < 0) return n;
        for (var i = 0; i < len && count < MaxNodes; i++)
            if (kids.GetElement(i, out var c) >= 0 && c is not null) n.Children.Add(Read(c, ref count, ref values, depth + 1));
        return n;
    }

    /// What stands in a field.
    static void Fill(UiNode n, ref int values)
    {
        if (n.Password || n.Role is not ("field" or "combobox") || !n.Can.HasFlag(Can.Value) || n.Offscreen || values >= MaxValueReads) return;
        values++;
        if (Pattern<IUIAutomationValuePattern>(n.Com, 10002) is { } v && v.get_CurrentValue(out var s) >= 0 && s is not null)
            n.Value = s.Length > MaxValue ? s[..MaxValue] : s;
    }

    // Windows that do not give everything at once. The brain waits 4 seconds for a list, so nothing here may take longer.
    const int Patience = 2600, StepTime = 900;
    static readonly System.Collections.Concurrent.ConcurrentDictionary<nint, uint> Refuses = new();
    internal static void Refused(nint hwnd) { if (Refuses.Count > 200) Refuses.Clear(); Refuses[hwnd] = Win32.PidOf(hwnd); }
    static bool Refusing(nint hwnd) => Refuses.TryGetValue(hwnd, out var pid) && pid == Win32.PidOf(hwnd); // a number of a window is used again

    static bool IsPage(string cls) => cls.StartsWith("Chrome_WidgetWin_", StringComparison.Ordinal);
    /// Web pages with a window of their own inside this one: WhatsApp, the new Outlook, Teams. A browser is none of them.
    internal static List<nint> Pages(nint hwnd)
    {
        var o = new List<nint>();
        if (IsPage(Win32.ClassName(hwnd))) return o;
        Win32.EnumChildWindows(hwnd, (c, _) =>
        {
            if (Win32.IsWindowVisible(c) && IsPage(Win32.ClassName(c)) && !o.Any(p => Win32.IsChild(p, c))) o.Add(c);
            return true;
        }, 0);
        return o;
    }
    public static bool HasPage(nint hwnd) => Pages(hwnd).Count > 0;
    /// Asked for everything at once, this kind of frame around a web page (WinUI) tries for 5 to 20 seconds and then gives
    /// nothing. The page itself answers in a tenth of a second.
    static bool Shy(nint hwnd) => Win32.ClassName(hwnd).StartsWith("WinUIDesktop", StringComparison.Ordinal);

    public UiNode? Window(nint hwnd)
    {
        var pages = Pages(hwnd);
        if (!Refusing(hwnd) && !(pages.Count > 0 && Shy(hwnd)))
        {
            var whole = Task.Run(() =>
            {
                int n = 0, v = 0;
                var from = Environment.TickCount64;
                var o = _uia.ElementFromHandleBuildCache(hwnd, _tree, out var e) >= 0 && e is not null ? Read(e, ref n, ref v, 0) : null;
                if (o is null && Win32.IsWindow(hwnd) || Environment.TickCount64 - from > 2 * Patience)
                    Refused(hwnd);
                return o;
            });
            try { if (whole.Wait(Patience) && whole.Result is { } all) return Hosted(all, hwnd, pages.Count > 0); }
            catch (AggregateException e) when (e.InnerException is COMException or InvalidCastException or UiaException) { throw e.InnerException; }
        }
        return Steps(hwnd, pages);
    }

    /// The pages in it first, each at once. Then the frame around them, level by level: that way nothing refuses, and what
    /// lies near the top is there even when the time runs out.
    UiNode? Steps(nint hwnd, List<nint> pages)
    {
        if (_uia.ElementFromHandleBuildCache(hwnd, _one, out var e) < 0 || e is null) return null;
        int count = 1, values = 0;
        var root = One(e);
        if (root.Password) return root;
        foreach (var p in pages)
        {
            if (_uia.ElementFromHandleBuildCache(p, _tree, out var page) >= 0 && page is not null) root.Children.Add(Read(page, ref count, ref values, 0));
            else if (_uia.ElementFromHandleBuildCache(p, _one, out page) >= 0 && page is not null) { var o = One(page); root.Children.Add(o); Levels(o, ref count, ref values, false); }
        }
        var frame = new UiNode { Com = e };
        Levels(frame, ref count, ref values, pages.Count > 0);
        root.Children.AddRange(frame.Children);
        return Hosted(root, hwnd, pages.Count > 0);
    }

    /// Whether all of it was read.
    bool Levels(UiNode top, ref int count, ref int values, bool skipPages)
    {
        var whole = true;
        var end = Environment.TickCount64 + (skipPages ? StepTime : 2 * StepTime);
        var next = new Queue<(UiNode Node, int Depth)>([(top, 0)]);
        while (next.TryDequeue(out var at) && count < MaxNodes && Environment.TickCount64 < end)
        {
            if (at.Node.Com.BuildUpdatedCache(_kids, out var e) < 0 || e is null || e.GetCachedChildren(out var kids) < 0) { whole = false; continue; }
            if (kids is null || kids.get_Length(out var len) < 0) continue; // nothing in it
            for (var i = 0; i < len && count < MaxNodes; i++)
            {
                if (kids.GetElement(i, out var c) < 0 || c is null) { whole = false; continue; }
                var n = One(c);
                if (skipPages && (IsPage(n.Class) || n.Class.EndsWith("WebView2", StringComparison.Ordinal))) continue; // read already
                count++;
                Fill(n, ref values);
                at.Node.Children.Add(n);
                if (!n.Password && at.Depth < MaxDepth) next.Enqueue((n, at.Depth + 1));
            }
        }
        return whole && next.Count == 0 && count < MaxNodes;
    }

    // A page inside an app runs in a helper process. To everybody it is the app: what has the keyboard there is a field of WhatsApp.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<uint, (long Until, bool Is)> Helpers = new();
    static bool Helper(uint pid)
    {
        var now = Environment.TickCount64;
        if (Helpers.TryGetValue(pid, out var known) && now < known.Until) return known.Is;
        if (Helpers.Count > 200) Helpers.Clear();
        var is_ = Processes.Exe(pid).Equals("msedgewebview2", StringComparison.OrdinalIgnoreCase);
        Helpers[pid] = (now + 60_000, is_);
        return is_;
    }
    static UiNode Hosted(UiNode n, nint window, bool deep)
    {
        var host = WindowList.OwnerOf(window).Pid;
        void Walk(UiNode x) { if (x.Pid != host && Helper(x.Pid)) (x.Pid, x.Page) = (host, true); if (deep) foreach (var c in x.Children) Walk(c); }
        if (host != 0) Walk(n);
        return n;
    }

    public UiNode? Focused() => _uia.GetFocusedElementBuildCache(_one, out var e) >= 0 && e is not null ? Hosted(One(e), Win32.GetForegroundWindow(), false) : null;
    public UiNode? At(double x, double y)
    {
        var p = new POINT { X = (int)Math.Floor(x), Y = (int)Math.Floor(y) };
        return _uia.ElementFromPointBuildCache(p, _one, out var e) >= 0 && e is not null ? Hosted(One(e), Win32.GetAncestor(Win32.WindowFromPoint(p), 2), false) : null;
    }
    public UiNode? Parent(UiNode n)
    {
        if (_walker.GetParentElementBuildCache(n.Com, _one, out var p) < 0 || p is null) return null;
        var o = One(p);
        if (o.Pid != n.Pid && Helper(o.Pid)) (o.Pid, o.Page) = (n.Pid, true);
        return o;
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
        var pages = Pages(hwnd);
        if (pages.Count == 0 || !(Shy(hwnd) || Refusing(hwnd))) return Secrets(hwnd);
        // Such a frame cannot be asked for all of them at once either.
        var all = new List<RectD>();
        foreach (var p in pages) { if (Secrets(p) is not { } some) return null; all.AddRange(some); }
        if (_uia.ElementFromHandleBuildCache(hwnd, _one, out var top) < 0 || top is null) return null;
        int count = 0, values = MaxValueReads;
        var frame = new UiNode { Com = top };
        if (!Levels(frame, ref count, ref values, true)) return null; // not sure is not the same as none
        void Walk(UiNode n) { if (n.Password && n.Rect is { W: > 0, H: > 0 }) all.Add(n.Rect); foreach (var c in n.Children) Walk(c); }
        Walk(frame);
        return all;
    }

    List<RectD>? Secrets(nint hwnd)
    {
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
    // Chromium pages have a small helper window for screen readers. Giving the cursor to a field goes through it, and it
    // passes the keyboard on to the page. Now and then it keeps it: then the field says that it has the cursor, Windows says
    // so too, and what is typed goes nowhere.
    const string Helping = "Chrome_RenderWidgetHostHWND";
    static nint KeysGoTo()
    {
        var g = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
        return Win32.GetGUIThreadInfo(0, ref g) ? g.hwndFocus : 0;
    }

    /// Whether the keys really go into the page that this field is part of. Null: it is in no page, or nobody can tell.
    public static bool? KeysReach(UiNode field)
    {
        if (KeysGoTo() is not (not 0 and var at)) return null;
        var c = Win32.ClassName(at);
        return c == Helping ? false : IsPage(c) ? true : field.Page ? false : null;
    }

    /// Passes the keyboard on from the helper window to its page.
    public static void PassKeysOn()
    {
        var at = KeysGoTo();
        if (at == 0 || Win32.ClassName(at) != Helping || Win32.GetAncestor(at, 1) is var page && !IsPage(Win32.ClassName(page))) return;
        uint me = Win32.GetCurrentThreadId(), its = Win32.GetWindowThreadProcessId(page, out _);
        if (!Win32.AttachThreadInput(me, its, true)) return;
        Win32.SetFocus(page);
        Win32.AttachThreadInput(me, its, false);
    }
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
