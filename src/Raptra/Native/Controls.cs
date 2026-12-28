using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Raptra.Core;

namespace Raptra.Native;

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

/// What the controls that were read mean, whichever system they come from.
public sealed partial class Uia
{
    public const string SecureRole = "password";
    const int MaxElements = 150;

    /// The control around this place that can be ticked or selected.
    public UiNode? Stateful(UiNode? n)
    {
        for (var up = 0; n is not null && up < 4; up++, n = Parent(n))
            if (n.Password || n.IsField || n.Role is "window" or "document") return null;
            else if ((n.Can & (Can.Toggle | Can.Select)) != 0) return n;
        return null;
    }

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
