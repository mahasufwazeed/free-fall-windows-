using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Raptra.Agent;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.Tests;

/// "Tell me when the download is finished": the sentence, the waiting, and the bell on the phone. Without a screen, a model or the internet.
static class Watches
{
    static readonly DateTime Now = new(2026, 12, 29, 14, 0, 0);
    static readonly Around At = Around.Nothing with { Clock = Now };

    public static void Run(Action<string, bool, object?> check)
    {
        Sentences(check);
        Kinds(check);
        Waiting(check);
        Ringing(check);
        Pushing(check);
    }

    static void Sentences(Action<string, bool, object?> check)
    {
        Quick? P(string s) => Quick.Parse(s, At) is [var q] ? q : null;
        foreach (var (said, what, then) in new[]
        {
            ("Tell me when the download is finished", "the download is finished", ""),
            ("let me know when Anna replies", "Anna replies", ""),
            ("Please notify me on my phone as soon as the render in Blender is done.", "the render in Blender is done", ""),
            ("tell me once the build has failed or finished", "the build has failed or finished", ""),
            ("Keep an eye on the screen and tell me when the export is complete", "the export is complete", ""),
            ("watch the queue and let me know when it is my turn", "it is my turn (the queue)", ""),
            ("keep watch and tell me if someone writes", "someone writes", ""),
            ("When the installation is finished, restart the computer", "the installation is finished", "restart the computer"),
            ("As soon as the upload is done then send me a screenshot", "the upload is done", "send me a screenshot"),
            ("once the video is exported, tell me", "the video is exported", ""),
            ("tell me when the battery is at 80 percent", "the battery is at 80 percent", ""),
            ("Let me know when Teams is closed", "Teams is closed", ""),
            ("let me know when the Shop opens", "the Shop opens", ""),
            ("keep an eye on the oven timer page", "the oven timer page: finished, failed, or it needs me", ""),
            ("டவுன்லோட் முடிஞ்சதும் சொல்லு", "டவுன்லோட் முடிஞ்சதும்", ""),
            ("download mudinjathum enakku sollu", "download mudinjathum", ""),
        })
            check($"“{said}” keeps watch", P(said) is { What: Do.Watch } q && q.Text == what && q.Then == then, $"{P(said)?.What} {P(said)?.Text} / {P(said)?.Then}");
        foreach (var other in new[] { "tell me when the shop opens", "tell me when Einstein was born", "tell me when the next train leaves", "when you are finished, close the window", "once I have finished, save the file", "watch a movie on netflix", "tell me if it rains tomorrow",
            "when is the meeting over", "monitor brightness 40", "tell me when it is 5 o'clock", "remind me when to call mum" })
            check($"“{other}” does not", P(other) is null or { What: not Do.Watch }, P(other)?.Text);
        check("for how long", P("let me know when the page changes for the next 2 hours") is { N: 7200, Text: "the page changes" } && P("let me know when the page changes") is { N: 21_600 }, P("let me know when the page changes for the next 2 hours"));
        check("and not for ever", P("let me know when the page changes within 90 hours") is { N: 86_400 }, P("let me know when the page changes within 90 hours")?.N);
        check("what is watched, and enough of it", P("what are you watching?") is { What: Do.Watched } && P("stop watching") is { What: Do.NoWatch, Text: "" } && P("stop keeping an eye on the export") is { What: Do.NoWatch, Text: "the export" } && P("stop") is { What: Do.Stop }, P("stop watching"));
        check("a model may keep watch", Quick.FromLine("system tell me when the shop opens") is { What: Do.Watch, Text: "the shop opens" }, Quick.FromLine("system tell me when the shop opens"));
        check("but nothing follows on it that the user did not say", Quick.FromLine("system when the page is loaded, shut down the computer") is null && Quick.FromLine("system tell me when it is done, then shut down the computer") is null or { Then: "" }, Quick.FromLine("system when the page is loaded, shut down the computer"));
        check("runs beside a task, and answers with words", new Quick(Do.Watch, "x") is { Beside: true, Tells: true, Asks: false }, null);
    }

    static void Kinds(Action<string, bool, object?> check)
    {
        Vigil V(string s, int? battery = 50, bool loads = false, string? runs = null) => Vigils.Make(new(Do.Watch, s, 3600), Now, battery, loads, a => runs is not null && a.Equals(runs, StringComparison.OrdinalIgnoreCase) ? runs : null);
        check("the battery needs no model", V("the battery is at 80 percent") is { Kind: "battery", Level: 80, Up: true } && V("the battery is at 20%") is { Kind: "battery", Level: 20, Up: false }, V("the battery is at 80 percent").Kind);
        check("full and low", V("the battery is full") is { Level: 100, Up: true } && V("the battery is low") is { Level: 15, Up: false } && V("the battery drops below 60 percent") is { Level: 60, Up: false }, null);
        check("a PC without one looks at the screen", V("the battery is full", null).Kind == "look", null);
        check("a download that runs", V("the download is finished", loads: true).Kind == "download" && V("டவுன்லோட் முடிஞ்சதும்", loads: true).Kind == "download", V("டவுன்லோட் முடிஞ்சதும்", loads: true).Kind);
        check("one that only stands on the screen", V("the download is finished").Kind == "look" && V("the download page changes", loads: true).Kind == "look", null);
        check("an app that closes", V("Teams is closed", runs: "Teams") is { Kind: "closes", App: "Teams" } && V("Teams is closed").Kind == "look", null);
        check("files that are still written", Vigils.Unfinished("a.zip.crdownload") && Vigils.Unfinished("b.PART") && !Vigils.Unfinished("c.zip"), null);
        foreach (var (reply, word, text) in new[] { ("YES: The export is done, 3 files", "yes", "The export is done, 3 files"), ("**NO** – 43 percent", "no", "43 percent"), ("never, it was cancelled\nmore", "", ""), ("NEVER: cancelled\nmore", "never", "cancelled more"), ("Yes it has", "", "") })
            check($"“{reply.Split('\n')[0]}” is understood", Vigils.Reply(reply) is var r && (word.Length == 0 ? r is null : r == (word, text)), Vigils.Reply(reply));
    }

    static void Waiting(Action<string, bool, object?> check)
    {
        var now = Now;
        int? battery = 50;
        List<(string, DateTime, bool)> loads = [];
        string? runs = "Teams";
        List<byte[]>? sees = [[1, 2, 3]];
        var asked = new List<string>();
        var over = new List<(Vigil V, string Text, bool Happened)>();
        var changed = 0;
        var all = new Vigils();
        var w = new Watchman(all, new()
        {
            Battery = () => battery, Loads = () => loads, Running = a => runs == a ? a : null, Look = _ => System.Threading.Tasks.Task.FromResult((sees, sees is null ? "The PC is locked" : (string?)null)),
            Ask = (v, p) => { asked.Add(v.Id); return true; }, Over = (v, t, h) => over.Add((v, t, h)), Changed = () => changed++,
        });
        void Go(double seconds) { for (var end = now.AddSeconds(seconds); now < end;) { now = now.AddSeconds(1); w.Tick(now); } }
        Vigil Add(string what, string then = "", bool load = false, int length = 3600) { over.Clear(); asked.Clear(); var v = Vigils.Make(new(Do.Watch, what, length) { Then = then }, now, battery, load, a => a.Equals(runs, StringComparison.OrdinalIgnoreCase) ? runs : null); all.Add(v); return v; }

        Add("the battery is at 80 percent");
        Go(60); check("50 percent is not 80", over.Count == 0 && all.All[0].Seen == "50 percent", over.Count);
        battery = 81; Go(30); check("81 is, and it is said once", over is [{ Happened: true, Text: "The battery is at 81 percent" }] && all.All.Count == 0, over.Count);
        battery = 82; Go(60); check("and never again", over.Count == 1, over.Count);

        loads = [("old.zip", now.AddDays(-3), false), ("film.mp4.crdownload", now, true)];
        Add("the download is finished", load: true);
        Go(30); check("it still loads", over.Count == 0 && all.All[0].Seen == "still loading", null);
        loads = [("old.zip", now.AddDays(-3), false)]; Go(4); loads.Add(("film.mp4", now, false)); Go(10);
        check("finished, with its name", over is [{ Happened: true, Text: "The download is finished: film.mp4" }], over.FirstOrDefault().Text);
        loads = [("old.zip", now.AddDays(-3), false), ("x.part", now, true)];
        Add("the download is finished", "shut down the computer", load: true); Go(8);
        loads = [("old.zip", now.AddDays(-3), false)]; Go(20);
        check("one that was cancelled is no reason to shut down", over is [{ Happened: false }], over.FirstOrDefault().Text);

        Add("Teams is closed");
        Go(20); check("Teams is open", over.Count == 0, null);
        runs = null; Go(12); check("Teams has closed", over is [{ Happened: true, Text: "Teams has closed" }], over.FirstOrDefault().Text);

        // The screen
        var v = Add("the export is done");
        Go(2); check("it looks at once", asked.Count == 1, asked.Count);
        Go(40); check("and does not ask twice before the answer", asked.Count == 1, asked.Count);
        w.Saw(v.Id, "no", "43 percent", null, now); check("what it saw last", all.All[0].Seen == "43 percent" && over.Count == 0, all.All[0].Seen);
        Go(120); check("the same screen costs no question", asked.Count == 1, asked.Count);
        sees = [[4]]; Go(20); check("a new one does", asked.Count == 2, asked.Count);
        w.Saw("another", "yes", "", null, now); check("an answer for another one is none", over.Count == 0, null);
        w.Saw(v.Id, "yes", "The export is done, 3 files", null, now); check("it has happened", over is [{ Happened: true, Text: "The export is done, 3 files" }] && all.All.Count == 0, over.FirstOrDefault().Text);
        w.Saw(v.Id, "yes", "again", null, now); check("a late answer changes nothing", over.Count == 1, over.Count);

        v = Add("the render is done", "send me a screenshot"); Go(2); w.Saw(v.Id, "yes", "done", null, now);
        check("before something follows on it, it looks again", over.Count == 0, over.Count);
        Go(5); check("a moment later, also when the screen is the same", asked.Count == 2, asked.Count);
        w.Saw(v.Id, "no", "a new one began", null, now); check("a yes that was wrong is taken back", over.Count == 0, over.Count);
        sees = [[5]]; Go(60); w.Saw(v.Id, "yes", "done", null, now); Go(5); w.Saw(v.Id, "yes", "done", null, now);
        check("twice yes is a yes", over is [{ Happened: true }] && over[0].V.Then == "send me a screenshot", over.Count);

        v = Add("the page changes"); Go(2); w.Saw(v.Id, "never", "The page shows an error", null, now);
        check("what cannot happen any more is said, too", over is [{ Happened: false, Text: "The page shows an error" }], over.FirstOrDefault().Text);

        sees = null; v = Add("the page changes"); Go(60); check("a locked PC: it waits, and says why", asked.Count == 0 && over.Count == 0 && v.Seen == "The PC is locked", v.Seen);
        sees = [[6]]; Go(60); check("and goes on after that", asked.Count == 1, asked.Count);
        for (var i = 0; i < 10 && over.Count == 0; i++) { w.Saw(v.Id, "", "", "HTTP 429", now); Go(400); }
        check("a model that never answers is not asked for ever", over is [{ Happened: false }] && over[0].Text.StartsWith("I cannot keep watch any longer") && asked.Count is >= 3 and <= 6, $"{asked.Count} {over.FirstOrDefault().Text}");

        v = Add("the page changes", length: 7200); sees = [[7]]; Go(2);
        Go(100); check("a question that got lost is asked again", asked.Count == 1, asked.Count); Go(40); check("a moment later", asked.Count == 2, asked.Count);
        w.Saw(v.Id, "no", "nothing", null, now); var n = 0; for (var i = 0; i < 720; i++) { sees = [BitConverter.GetBytes(++n)]; Go(10); w.Saw(v.Id, "no", "nothing", null, now); }
        check("a screen that always changes costs less with the time", asked.Count is > 60 and < 160, asked.Count);
        check("and the time runs out", over is [{ Happened: false }] && over[0].Text.Contains("it has not happened"), over.FirstOrDefault().Text);

        v = Add("the page changes"); Go(2);
        check("the user ends it", w.Forget(v.Id) && !w.Forget(v.Id) && all.All.Count == 0 && over.Count == 0, over.Count);
        w.Saw(v.Id, "yes", "", null, now); Go(20); check("and it stays ended", over.Count == 0, over.Count);
    }

    static void Ringing(Action<string, bool, object?> check)
    {
        PhoneDevice a = new() { Id = "a" }, b = new() { Id = "b" };
        var there = new HashSet<string> { "a" };
        var sent = new List<(string To, string Id)>();
        var pushed = new List<string>();
        var bells = new Bells((d, o, _) => sent.Add((d.Id, o["id"]!.GetValue<string>())), d => there.Contains(d.Id), (d, _, _) => pushed.Add(d.Id));
        long now = 1_000_000;
        void Go(int ms) { for (var end = now + ms; now < end;) { now += 100; bells.Tick(now); } }
        bells.Ring(a, "watch", "T", "x", TimeSpan.FromHours(1), now, "one"); bells.Ring(b, "watch", "T", "x", TimeSpan.FromHours(1), now, "one");
        check("a bell goes out at once", sent is [("a", "one")], sent.Count);
        Go(3000); bells.Got(a, "one"); Go(20_000);
        check("a phone that has it hears it once", sent.Count == 1 && !pushed.Contains("a"), sent.Count);
        check("one that is away is woken once", pushed is ["b"], pushed.Count);
        there.Add("b"); Go(1000); check("and gets it when it is back", sent.Last() == ("b", "one"), sent.Last());
        Go(9000); check("until it says so", sent.Count(s => s.To == "b") is 2 or 3, sent.Count); bells.Got(b, "one"); check("then nothing waits", bells.Waiting == 0, bells.Waiting);
        there.Clear(); bells.Ring(b, "timer", "T", "x", TimeSpan.FromMinutes(1), now); Go(70_000); there.Add("b"); Go(5000);
        check("an old timer does not ring", bells.Waiting == 0 && sent.Count(s => s.To == "b") <= 3, sent.Count);
    }

    static void Pushing(Action<string, bool, object?> check)
    {
        // The example of the standard itself (RFC 8291, appendix A).
        var to = new PushPlace("https://push.example.net/push/JzLQ3raZJfFBR0aqvOMsLrt54w4rJUsV", "BCVxsr7N_eNgVRqvHtD0zTZsEc6-VV-JvLexhqUzORcxaOzi6-AYWXvTBHm4bjyPjs7Vd8pZGH6SRpkNtoIAiw4", "BTBZMqHH6r4Tts7J_aSIgg");
        var pub = WebPush.Raw("BP4z9KsN6nGRTbVYI_c7VJSPQTBtkgcy27mlmlMoZIIgDll6e3vCYLocInmYWAmS6TlzAC8wEqKK6PBru3jl7A8");
        using var mine = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, D = WebPush.Raw("yfWPiYE-n46HLnH0KqZOF1fJJU3MYrct3AELtAQ-oRw"), Q = new() { X = pub[1..33], Y = pub[33..] } });
        var made = WebPush.Url(WebPush.Pack("When I grow up, I want to be a watermelon"u8, to, mine, WebPush.Raw("DGv6ra1nlYgDCS1FRnbzlw")));
        check("the example of the standard comes out the same", made == "DGv6ra1nlYgDCS1FRnbzlwAAEABBBP4z9KsN6nGRTbVYI_c7VJSPQTBtkgcy27mlmlMoZIIgDll6e3vCYLocInmYWAmS6TlzAC8wEqKK6PBru3jl7A_yl95bQpu6cVPTpK4Mqgkf1CXztLVBSt2Ks3oZwbuwXPXLWyouBWLVWGNWQexSgSxsj_Qulcy4a-fN", made);
        var key = WebPush.NewKey();
        var signed = WebPush.Signed(key, "https://web.push.apple.com/abc", PairCode.Web, DateTimeOffset.UtcNow).Split('.');
        var open = WebPush.Raw(WebPush.Public(key));
        using var see = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new() { X = open[1..33], Y = open[33..] } });
        check("signed so that the service can check it", signed.Length == 3 && see.VerifyData(Encoding.ASCII.GetBytes(signed[0] + "." + signed[1]), WebPush.Raw(signed[2]), HashAlgorithmName.SHA256) && Encoding.UTF8.GetString(WebPush.Raw(signed[1])).Contains("\"aud\":\"https://web.push.apple.com\""), signed.Length);
        JsonElement J(string at) => JsonDocument.Parse(new JsonObject { ["endpoint"] = at, ["p256dh"] = to.P256dh, ["auth"] = to.Auth }.ToJsonString()).RootElement;
        foreach (var good in new[] { "https://web.push.apple.com/QGx", "https://fcm.googleapis.com/fcm/send/x", "https://updates.push.services.mozilla.com/wpush/v2/x", "https://db5p.notify.windows.com/w/?token=x" }) check($"a browser's own service: {new Uri(good).Host}", PushPlace.Read(J(good)) is not null, null);
        foreach (var bad in new[] { "http://web.push.apple.com/x", "https://web.push.apple.com:8443/x", "https://evil.example/x", "https://web.push.apple.com.evil.example/x", "https://u:p@fcm.googleapis.com/x", "https://localhost/x", "file:///c:/x", "" }) check($"and nowhere else: {bad}", PushPlace.Read(J(bad)) is null, null);
        check("keys that are none", PushPlace.Read(JsonDocument.Parse("""{"endpoint":"https://web.push.apple.com/x","p256dh":"AAAA","auth":"AAAA"}""").RootElement) is null && PushPlace.Read(JsonDocument.Parse("""{"endpoint":"https://web.push.apple.com/x","p256dh":"***","auth":"?"}""").RootElement) is null, null);
    }
}
