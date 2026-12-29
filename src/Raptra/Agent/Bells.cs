using System.Text.Json;
using System.Text.Json.Nodes;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.Agent;

/// What a phone has to hear of even when nobody looks at it: something the user waited for, a reminder, a question. It is sent
/// until the phone says that it has it, and it waits for a phone that is away. A page that is closed is woken by its browser.
public sealed class Bells(Action<PhoneDevice, JsonObject, string?> post, Func<PhoneDevice, bool> here, Action<PhoneDevice, JsonObject, int> push)
{
    sealed class Bell { public required PhoneDevice To; public required JsonObject What; public long Until, Began, Sent; public bool Pushed; public int Keep; }
    readonly List<Bell> _all = [];
    long _look;
    public int Waiting => _all.Count;

    public void Ring(PhoneDevice to, string kind, string title, string text, TimeSpan keep, long now, string? id = null)
    {
        if (_all.Count > 40) _all.RemoveAt(0);
        var o = new JsonObject { ["t"] = "bell", ["id"] = id ?? Guid.NewGuid().ToString("N"), ["kind"] = kind, ["title"] = Cut(title, 100), ["text"] = Cut(text, 400), ["at"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
        _all.Add(new() { To = to, What = o, Began = now, Until = now + (long)keep.TotalMilliseconds, Sent = long.MinValue / 2, Keep = (int)keep.TotalSeconds });
        _look = 0;
        Tick(now);
    }
    static string Cut(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";

    /// The phone has it.
    public void Got(PhoneDevice d, string id) => _all.RemoveAll(b => b.To.Id == d.Id && b.What["id"]!.GetValue<string>() == id);
    /// Answered, or no longer true.
    public void Off(string id) => _all.RemoveAll(b => b.What["id"]!.GetValue<string>() == id);
    public void Forget(string phone) => _all.RemoveAll(b => b.To.Id == phone);

    public void Tick(long now)
    {
        if (_all.Count == 0 || now - _look < 500) return;
        _look = now;
        _all.RemoveAll(b => now > b.Until);
        foreach (var b in _all)
        {
            if (here(b.To) && now - b.Sent > 4000) { b.Sent = now; post(b.To, (JsonObject)b.What.DeepClone(), "bell " + b.What["id"]); }
            // Nobody took it: the phone is away, or it sleeps with the page still open.
            if (!b.Pushed && now - b.Began > 5000) { b.Pushed = true; push(b.To, (JsonObject)b.What.DeepClone(), Math.Max(60, b.Keep)); }
        }
    }
}
