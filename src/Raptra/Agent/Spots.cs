using Raptra.Core;
using Raptra.Native;

namespace Raptra.Agent;

/// How a control is told apart from all others with words a person would use: by its name, or by its name and what stands next to
/// it. Both ways are made for each other: `Of` gives only what `Find` leads back to the same control.
public static class Spots
{
    static bool Says(UiNode n) => n.Role is "text" or "image" or "cell";
    /// Can be pressed, or written into.
    public static bool Presses(UiNode n) => n.Role is "button" or "link" or "tab" or "menuitem" or "row" or "cell" or "checkbox" or "radio" or "slider" or "combobox" || (n.Role is "image" or "text" or "group" && (n.Can & (Can.Invoke | Can.Toggle)) != 0);
    public static bool Takes(UiNode n) => n.Role is "field" or "combobox" or "document";

    public static UiNode? Find(IReadOnlyList<UiNode> scene, string name, string near, bool field)
    {
        if (near.Length == 0)
        {
            if (!field) return Executor.Named(scene, name);
            return Executor.Named([.. scene.Where(Takes)], name) ?? (Executor.Named(scene, name) is { } n && Takes(n) ? n : null);
        }
        var want = Quick.Plain(near);
        var anchors = scene.Where(n => Quick.Plain(n.Name) == want).ToList();
        if (anchors.Count == 0) anchors = [.. scene.Where(n => Quick.Plain(n.Name).StartsWith(want + " "))];
        // The row and the words in it are the same place. Two places that say the same are none.
        if (want.Length == 0 || anchors.Count == 0 || anchors.MinBy(a => a.Rect.W * a.Rect.H) is not { } at || anchors.Exists(a => a.Rect.Intersect(at.Rect) is null)) return null;
        var called = Quick.Plain(name);
        var pool = scene.Where(n => n.Enabled && !anchors.Contains(n) && (name.Length > 0 ? Quick.Plain(n.Name) == called && (!field || Takes(n)) : n.Name.Trim().Length == 0 && (field ? Takes(n) : Presses(n) && !Takes(n)))).ToList();
        // A button and the words on it.
        if (!field && name.Length > 0 && pool.Exists(n => !Says(n))) pool.RemoveAll(Says);
        return pool.MinBy(n => Far(at.Rect, n.Rect));
    }

    /// What is in the same line is nearer than what is above or below it.
    static double Far(RectD a, RectD b)
    {
        double x = Math.Max(0, Math.Max(a.X - (b.X + b.W), b.X - (a.X + a.W))), y = Math.Max(0, Math.Max(a.Y - (b.Y + b.H), b.Y - (a.Y + a.H)));
        return y * 4 + x + (Math.Abs(a.Y + a.H / 2 - b.Y - b.H / 2) * 2 + Math.Abs(a.X + a.W / 2 - b.X - b.W / 2)) / 50;
    }

    public static bool Same(UiNode a, UiNode b) => ReferenceEquals(a, b) || a.Role == b.Role && a.Name == b.Name && Math.Abs(a.Rect.X - b.Rect.X) < 4 && Math.Abs(a.Rect.Y - b.Rect.Y) < 4 && Math.Abs(a.Rect.W - b.Rect.W) < 6;

    /// Null: nothing here tells it apart, or it is not there any more.
    public static Lesson.Spot? Of(UiNode n, IReadOnlyList<UiNode> scene)
    {
        if (scene.FirstOrDefault(x => Same(x, n)) is not { } it) return null;
        var field = Takes(it) && it.Role != "combobox";
        bool Leads(string name, string near) => Find(scene, name, near, field) is { } f && (Same(f, it) || !field && f.Rect.Intersect(it.Rect) is { } o && o.W * o.H > 0.8 * Math.Min(f.Rect.W * f.Rect.H, it.Rect.W * it.Rect.H) && Math.Min(f.Rect.W * f.Rect.H, it.Rect.W * it.Rect.H) > 0);
        // Who it is stays, while the time and the first words of a chat change.
        foreach (var who in it.Role == "row" ? (string[])[First(it.Name), Short(it.Name)] : [Short(it.Name)])
            if (who.Length > 0 && Leads(who, "")) return new(who, "", field);
        var name = Short(it.Name);
        foreach (var by in scene.Where(x => !Same(x, it) && x.Name != it.Name && !Takes(x)).OrderBy(x => Far(it.Rect, x.Rect)).Take(16).Select(x => x.Role == "row" ? First(x.Name) : x.Name.Trim()).Where(x => x.Length is > 1 and <= 60))
            if (Leads(name, by)) return new(name, by, field);
        return null;
    }

    /// The name of a chat or a mail goes on with its time and its first words. The first part is who it is.
    public static string Short(string name)
    {
        name = name.Trim();
        return name.Length <= 60 && !name.Contains('\n') ? name : First(name) is { Length: <= 60 } who ? who : "";
    }
    static string First(string name) => name.Trim() is var n && n.IndexOfAny(['\n', ',', ';', '\t']) is > 1 and var cut ? n[..cut].Trim() : n;
}
