// A chat app as WhatsApp is built today: a frame with a web page inside, which runs in a helper process. Everybody in it is
// invented, and nothing goes anywhere: what is "sent" is written to the log.
// Usage: Raptra.Tests lists chat <title> <x> <y> <log file> <layout file>
// The title says how the page behaves: "shy" gives the cursor away once after a click, "deaf" never takes it.
using System.IO;
using System.Text;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using D = System.Drawing;
using F = System.Windows.Forms;

namespace Raptra.Tests;

static class Chats
{
    const string Page = """
        <!doctype html><html lang="en"><meta charset="utf-8"><title>Chats</title>
        <style>
        body{margin:0;font:14px Segoe UI;display:flex;height:100vh;background:#111;color:#eee}
        #side{width:300px;border-right:1px solid #333;display:flex;flex-direction:column}
        input{margin:10px;padding:8px;background:#222;color:#eee;border:0}
        #list{overflow:auto;flex:1} .chat{padding:10px;height:44px;border-bottom:1px solid #222;cursor:pointer} .top{display:flex;justify-content:space-between} .last{color:#999}
        #main{flex:1;display:flex;flex-direction:column} header{padding:14px;background:#181818} #talk{flex:1;padding:14px;overflow:auto}
        #foot{display:flex;padding:10px;background:#181818;position:relative} #box{flex:1;min-height:20px;padding:8px;background:#222;outline:0} #grey{position:absolute;left:60px;top:19px;color:#888;pointer-events:none}
        </style>
        <div id="side"><input id="find" aria-label="Search or start a new chat" placeholder="Search or start a new chat"><div id="list" role="grid" aria-label="Chat list"></div></div>
        <div id="main"><header><span id="who"></span></header><div id="talk" role="application"><p>Not exactly</p></div>
        <div id="foot"><button aria-label="Attach">+</button><div id="box" role="textbox" contenteditable="true" tabindex="0"></div><span id="grey" aria-hidden="false">Type a message</span><button aria-label="Voice message">o</button></div></div>
        <script>
        const say = s => chrome.webview.postMessage(s + (/^(sent|chat|ready|search)/.test(s) ? "" : " @" + Math.round(performance.now()))), mode = "MODE";
        const people = [["Nila 7B","10:07 am","Ok"],["Nila 9C","9:55 am","Nila 7B is not here"],["Arun Tailor","9:18 am","Tomorrow"],["Book club","Yesterday","Arun: page 40"],...Array.from({length:60},(_,i)=>["Person "+(i+1),"Monday","Hello "+(i+1)]),["Zara Last","Sunday","Bye"]];
        const $ = id => document.getElementById(id); let now = "", gave = false;
        function draw(f="") { $("list").replaceChildren(...people.filter(p => p[0].toLowerCase().includes(f.toLowerCase())).slice(0, 25).map(p => { const d = document.createElement("div"); d.setAttribute("role","row"); d.innerHTML = `<div class="chat" role="gridcell" tabindex="-1" aria-label="${p[0]} ${p[1]} ${p[2]}"><div class="top" role="gridcell" aria-label="${p[0]} ${p[1]}"><span>${p[0]}</span><span>${p[1]}</span></div><div class="last">${p[2]}</div></div>`; d.onclick = () => open(p[0]); return d; })); }
        function open(who) { now = who; $("who").textContent = who; $("box").textContent = ""; $("grey").hidden = false; $("box").setAttribute("aria-label", "Type a message to " + who); $("box").setAttribute("aria-placeholder", "Type a message"); say("chat " + who); }
        $("find").oninput = e => { draw(e.target.value); say("search " + e.target.value); };
        $("box").oninput = () => { $("grey").hidden = $("box").textContent.length > 0; say("holds " + $("box").textContent); };
        $("box").onkeydown = e => { if (e.key === "Enter" && !e.shiftKey) { e.preventDefault(); const t = $("box").textContent; $("box").textContent = ""; $("grey").hidden = false; if (t) { const p = document.createElement("p"); p.textContent = t; $("talk").append(p); say("sent to " + now + ": " + t); } else say("enter with nothing"); } };
        $("box").addEventListener("blur", () => say("cursor left"));
        $("box").addEventListener("focus", () => { say("cursor came"); if (mode === "deaf") setTimeout(() => $("find").focus(), 0); if (mode === "shy" && !gave) { gave = true; setTimeout(() => { $("box").blur(); say("gave the cursor away"); }, 15); } });
        document.addEventListener("keydown", e => { if (!$("box").contains(document.activeElement) && document.activeElement !== $("find") && !["Control", "Shift", "Alt", "Meta", "Tab", "Escape"].includes(e.key) && !e.ctrlKey) say("stray key " + e.key); });
        draw(); open("Arun Tailor"); if (mode === "draft") { $("box").textContent = "Words that wait"; $("grey").hidden = true; } setTimeout(() => say("ready"), 200);
        </script></html>
        """;

    /// Outside the screen it must not take the keyboard from whoever is working there.
    sealed class Quiet(bool on) : F.Form { protected override bool ShowWithoutActivation => on; }

    public static void Show(string[] a, Action<string> log, Action<D.Rectangle> ready, Action<Func<nint>> window)
    {
        F.Application.EnableVisualStyles();
        var form = new Quiet(int.Parse(a[2]) < -2000) { Text = a[1], StartPosition = F.FormStartPosition.Manual, Location = new(int.Parse(a[2]), int.Parse(a[3])), ClientSize = new(1000, 640) };
        window(() => form.Handle);
        var view = new WebView2 { Dock = F.DockStyle.Fill };
        form.Controls.Add(view);
        form.Shown += async (_, _) =>
        {
            var home = Path.Combine(Path.GetDirectoryName(a[4])!, "webview-" + Environment.ProcessId);
            await view.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(null, home));
            view.CoreWebView2.WebMessageReceived += (_, m) => { var s = m.TryGetWebMessageAsString(); if (s == "ready") ready(form.RectangleToScreen(form.ClientRectangle)); else log(s); };
            view.CoreWebView2.NavigateToString(Page.Replace("MODE", a[1].Contains("shy") ? "shy" : a[1].Contains("deaf") ? "deaf" : a[1].Contains("draft") ? "draft" : ""));
        };
        // Never left behind if a test run is stopped.
        var end = new F.Timer { Interval = 420000, Enabled = true };
        end.Tick += (_, _) => form.Close();
        F.Application.Run(form);
    }

    /// `chat <folder>`: what is read of such a window, without mouse and keyboard.
    public static int Read(string folder)
    {
        int ok = 0, bad = 0;
        void Check(string what, bool good, object? got = null) { if (good) ok++; else { bad++; Console.WriteLine($"  FAIL {what} (got {got})"); } }
        Directory.CreateDirectory(folder);
        using var on = new FixtureApp(folder, "Chat window draft", -6000, 160, "chat");
        var uia = new Raptra.Native.Uia();
        IEnumerable<Raptra.Native.UiNode> All(Raptra.Native.UiNode n) => n.Children.SelectMany(All).Prepend(n);
        // The first question wakes the page up; it needs a moment until it describes itself.
        Raptra.Native.UiNode? Tree() { for (var i = 0; i < 40; i++) { if (uia.Window(on.Window) is { } t && All(t).Any(n => n.Name.StartsWith("Type a message to"))) return t; Thread.Sleep(100); } return uia.Window(on.Window); }
        Check("it has a page inside", Raptra.Native.Uia.Pages(on.Window).Count == 1 && Raptra.Native.Uia.HasPage(on.Window), Raptra.Native.Uia.Pages(on.Window).Count);
        void Look(string how)
        {
            var all = All(Tree()!).ToList();
            var field = all.FirstOrDefault(n => n.Name == "Type a message to Arun Tailor");
            Check($"{how}: the field for the message", field is { Role: "field", Password: false }, field?.Role);
            Check($"{how}: the search field", all.Any(n => n is { Role: "field", Name: "Search or start a new chat" }));
            Check($"{how}: the people", all.Any(n => n.Name == "Nila 7B 10:07 am") && all.Any(n => n.Name == "Arun Tailor 9:18 am"));
            Check($"{how}: nothing twice", all.Count(n => n.Name == "Attach") == 1, all.Count(n => n.Name == "Attach"));
            Check($"{how}: all of it is this app", all.All(n => n.Pid == on.Pid), string.Join(" ", all.Select(n => n.Pid).Distinct()));
            Check($"{how}: the words that wait in the field", field is not null && Raptra.Native.Uia.ValueOf(field)?.Trim() == "Words that wait", field is null ? "no field" : Raptra.Native.Uia.ValueOf(field));
            var t = System.Diagnostics.Stopwatch.StartNew();
            for (var i = 0; i < 5; i++) uia.Window(on.Window);
            Check($"{how}: quickly", t.ElapsedMilliseconds < 5 * 700, t.ElapsedMilliseconds / 5);
            Check($"{how}: no password fields, and it is sure of it", uia.PasswordRects(on.Window) is { Count: 0 });
        }
        Look("at once");
        // As if the frame had refused before.
        Raptra.Native.Uia.Refused(on.Window);
        Look("step by step");
        Console.WriteLine($"chat window: {ok} passed, {bad} failed");
        return bad;
    }
}
