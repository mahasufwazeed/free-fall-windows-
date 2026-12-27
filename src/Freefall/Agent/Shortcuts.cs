using System.Text.Json;
using System.Text.Json.Nodes;
using Freefall.Core;
using Freefall.Native;

namespace Freefall.Agent;

/// The apps of this PC on the first page of the phone: which there are, what they look like, and opening one with a tap.
public sealed partial class AppState
{
    const int IconsAtOnce = 12;

    async void AppsToPhone(PhoneDevice d)
    {
        var all = await System.Threading.Tasks.Task.Run(() => Opener.List(20)); // what was installed a moment ago is in it
        var o = new JsonObject { ["t"] = "apps", ["apps"] = new JsonArray([.. all.Select(a => (JsonNode)new JsonArray(a.Id, a.Name))]) };
        if (all.Count == 0) o["why"] = T("Windows did not say which apps there are. Please try again.");
        Log.Write($"phone: asked which apps there are ({all.Count})");
        Phones.Post(d, o);
    }

    async void IconsToPhone(PhoneDevice d, JsonElement m)
    {
        if (!m.TryGetProperty("of", out var of) || of.ValueKind != JsonValueKind.Array) return;
        var edge = m.TryGetProperty("edge", out var e) && e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out var n) ? Math.Clamp(n, 32, 128) : 48;
        var ids = of.EnumerateArray().Take(IconsAtOnce).Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).Where(AppList.IsId).Distinct().ToList();
        if (ids.Count == 0) return;
        var o = await System.Threading.Tasks.Task.Run(() =>
        {
            var known = ids.Select(Opener.ById).OfType<AppEntry>().ToList();
            var icons = AppIcons.Of([.. known.Select(a => a.Path)], edge);
            var all = new JsonObject();
            // One without a picture is named as well, or the phone would ask for it again and again.
            foreach (var id in ids) all[id] = known.FindIndex(a => a.Id == id) is >= 0 and var i && icons[i] is { } png ? Convert.ToBase64String(png) : "";
            return all;
        });
        Phones.Post(d, new() { ["t"] = "icons", ["edge"] = edge, ["icons"] = o });
    }

    /// A tap on a shortcut. It opens beside everything else: what is on the phone's page stays there. Only what would get in
    /// the way of a running task waits, because its next click would go into the window that just came to the front.
    async void OpenFromPhone(PhoneDevice d, string id)
    {
        var (ok, said) = await OpenApp(id);
        Phones.Post(d, new() { ["t"] = "opened", ["app"] = id, ["ok"] = ok, ["said"] = T(said) });
        TellPhones(true);
    }
    async System.Threading.Tasks.Task<(bool Ok, string Said)> OpenApp(string id)
    {
        if (_locked) return (false, "The PC is locked. Unlock it first: nothing can be opened on a locked screen.");
        if (Mode == Mode.Guide) return (false, "Freefall is in Guide mode on the PC: it only shows, and opens nothing. Switch to Drive or Background there.");
        if (S.PrivateMode) return (false, "Freefall is in Private mode on the PC and works in one app only.");
        if (Confirming is not null) return (false, "Freefall asks something. Answer that first.");
        if (Running) return (false, "Freefall is still working. Tap Stop first, or wait until it is done.");
        if (_session is not { Open: true }) return (false, "The brain on the PC is not running yet.");
        if (!AppList.IsId(id) || await System.Threading.Tasks.Task.Run(() => Opener.ById(id)) is not { } app) return (false, "That app is not on the PC any more. Take it off your shortcuts.");
        var (wrong, said) = await RunDirect([new Quick(Do.Open, app.Name) { App = app.Path }], false, true);
        if (Mode == Mode.DryRun && wrong is null) return (false, "Freefall only plans on the PC and opens nothing. Switch to Drive or Background there.");
        // Without a new window in front Windows may still be busy with it, or asks the person at the PC.
        return wrong is not null ? (false, wrong) : (true, said == new Quick(Do.Open, app.Name).Said ? $"{app.Name} was started. No window came to the front yet." : $"{app.Name} is open");
    }
}
