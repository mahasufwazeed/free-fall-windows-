const title = (big, small, style = "", color = "var(--ink)") => `<div class="at" style="${style};color:${color}"><div class="big" style="font-size:62px">${big}</div>${small ? `<div style="font-size:23px;margin-top:16px;opacity:.68">${small}</div>` : ""}</div>`;
const card = (x, y, w, h, inside, style = "") => `<div class="card at" style="left:${x}px;top:${y}px;width:${w}px;height:${h}px;padding:22px 24px;${style}">${inside}</div>`;
const badge = i => `<div style="width:44px;height:44px;border-radius:12px;background:#fdeee7;display:grid;place-items:center;margin-bottom:14px">${icon(icons[i])}</div>`;
const words = (head, text) => `<div style="font-size:21px;font-weight:600">${head}</div><div class="soft" style="font-size:16.500px;margin-top:5px;line-height:1.42">${text}</div>`;
const said = (text, light = false) => `<div class="said ${light ? "light" : ""}">${wave()}${text}</div>`;

const hero = dark => `<div class="page ${dark ? "night dark" : "sky"}">
    ${dark ? Array.from({ length: 60 }, (_, i) => `<i class="at" style="left:${(i * 397) % 1600}px;top:${(i * 211) % 470}px;width:${1 + i % 2}px;height:${1 + i % 2}px;border-radius:9px;background:#fff;opacity:${0.25 + (i % 5) / 9}"></i>`).join("") : ""}
    <div class="at row" style="left:84px;top:76px;font-size:29px;font-weight:600;color:${dark ? "#fff" : "var(--ink)"};gap:14px">${drop(42, { glow: false })}Freefall</div>
    <div class="at big" style="left:80px;top:248px;font-size:112px;color:${dark ? "#fff" : "var(--ink)"}">Talk,<br>it clicks.</div>
    <div class="at" style="left:84px;top:516px;font-size:26px;line-height:1.45;color:${dark ? "#ffffffb8" : "#16171dc4"}">On your Windows PC,<br>or from your phone. Any model.</div>
    ${win("Contacts", contacts({ rows: 8 }), "position:absolute;left:640px;top:112px;width:800px;height:584px", { dark })}
    <svg class="at" style="left:0;top:0" width="1600" height="840" fill="none"><path d="M1190 742C1270 560 1200 330 1010 262" stroke="#ff6233" stroke-width="4" stroke-dasharray="1 13" stroke-linecap="round" opacity=".75"/><circle cx="985" cy="243" r="24" stroke="#ff6233" stroke-width="2.500" fill="#ff62332e"/></svg>
    <div class="at" style="left:985px;top:240px">${drop(74)}</div>
    <div class="at" style="left:930px;top:736px">${said("Hey Freefall, find Priya in Contacts", !dark)}</div>
    ${phone("phone-live", 236, "position:absolute;right:52px;top:250px")}
</div>`;

const arrow = (d, dash = "", color = "#ff6233", w = 2.6) => `<path d="${d}" stroke="${color}" stroke-width="${w}" ${dash ? `stroke-dasharray="${dash}"` : ""} stroke-linecap="round" marker-end="url(#${color === "#ff6233" ? "tip" : "grey"})"/>`;
const tips = `<defs>${[["tip", "#ff6233"], ["grey", "#8a8e9a"]].map(([n, c]) => `<marker id="${n}" viewBox="0 0 12 12" refX="9.500" refY="6" markerWidth="13" markerHeight="13" markerUnits="userSpaceOnUse" orient="auto"><path d="M2.500 2L9.500 6L2.500 10" fill="none" stroke="${c}" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"/></marker>`).join("")}</defs>`;

const how = () => `<div class="page paper">${title("How it works", "Clear commands run at once on your PC. For everything else a model looks at the screen and plans.", "left:90px;top:74px")}
    <svg class="at" style="left:0;top:0" width="1600" height="960" fill="none">${tips}
        ${arrow("M372 352H438")}${arrow("M372 640C412 640 400 440 438 440")}${arrow("M580 512V562")}
        ${arrow("M722 352C790 352 800 400 838 400", "")}${arrow("M722 640C790 640 760 470 838 470")}
        ${arrow("M1132 430H1192")}${arrow("M1340 640V546", "7 8", "#8a8e9a", 2.200)}
        <path d="M1488 430H1524V874H580V808" stroke="#ff6233" stroke-width="2.800" stroke-dasharray="1 9" stroke-linecap="round" marker-end="url(#tip)"/>
    </svg>
    ${card(90, 262, 282, 208, badge("mic") + words("At your PC", "“Hey Freefall”, two keys held down, or typed."))}
    ${card(90, 540, 282, 262, badge("phone") + words("From your phone", "Talk, type or tap, from any network. Encrypted from end to end. You see the screen live."))}
    ${card(438, 262, 284, 250, badge("bolt") + words("Clear commands", "“Open YouTube”, “click Save”, timers and sums: done on this PC, without a model."))}
    ${card(438, 562, 284, 240, words("Any model plans the rest", "").replace("font-size:21px","font-size:20px;white-space:nowrap") + `<div class="code" style="margin-top:12px;font-size:14.500px;line-height:1.95;padding:12px 16px;width:236px"><span style="color:#4cc38a">✓</span> click 640 212\n<span style="color:#4cc38a">✓</span> type "Priya"\n<span style="color:#ff8a5f">▸</span> press enter\n<span style="color:#6c7080">· done "Found her"</span></div>`)}
    ${card(838, 304, 294, 252, badge("shield") + words("Safety check", "Reads the name of the button first. Asks before it sends, deletes or pays."))}
    ${card(1192, 304, 296, 242, `<div style="margin-bottom:14px">${drop(46)}</div>` + words("It clicks", "In the background, or with your real mouse and keyboard."))}
    ${card(838, 640, 650, 162, words("You stay in charge", "Press Esc twice and everything stops, or say “stop” on your phone. No answer to a question means no. In Drive mode, move the mouse to take over."), "background:#fffdf6;border-color:#f0e4c4")}
    <div class="at" style="left:580px;width:944px;top:858px;text-align:center"><span style="background:#f5f3ee;padding:4px 18px;font-size:16.500px;font-weight:600;color:var(--ink2)">Fresh pictures of the screen</span></div>
</div>`;

const modes = () => {
    const mini = (more, inner = "") => `<div class="sky" style="height:290px;position:relative;overflow:hidden"><div class="win" style="position:absolute;left:28px;top:34px;width:266px;height:196px;border-radius:8px"><div class="bar" style="height:26px;font-size:11px;padding-left:10px">Contacts<div class="caps" style="transform:scale(.6);transform-origin:right"> ${caps("#24262e").replace('<div class="caps">', "").replace(/<\/div>$/, "")}</div></div><div style="padding:10px 12px"><div class="search" style="height:24px;font-size:11px;padding:0 8px">Search people</div>${["#c8643f", "#5b7fc7", "#8a63b8", "#3f9a7a"].map((c, i) => `<div class="row" style="height:28px;gap:9px"><i style="width:14px;height:14px;border-radius:50%;background:${c}"></i><i style="width:${[86, 70, 94, 62][i]}px;height:6px;border-radius:9px;background:#d3d6de"></i><i style="margin-left:auto;width:44px;height:6px;border-radius:9px;background:#e6e8ee"></i></div>`).join("")}</div></div>${more}</div>${inner}`;
    const pointer = (x, y) => `<svg class="at" style="left:${x}px;top:${y}px" width="24" height="26" viewBox="0 0 24 26"><path d="M4 2l0 18l4.600-4.200l3 7l3.300-1.400l-3-6.800l6.300-.4z" fill="#16171d" stroke="#fff" stroke-width="1.600"/></svg>`;
    const key = t => `<span style="background:#fff;border-radius:7px;padding:5px 11px;font-size:14px;font-weight:600;box-shadow:0 2px 6px #00000026">${t}</span>`;
    const one = (i, name, text, pic) => `<div class="card at" style="left:${90 + i * 360}px;top:262px;width:340px;height:420px;overflow:hidden">${pic}<div style="padding:22px 24px">${words(name, text)}</div></div>`;
    return `<div class="page paper">${title("Four ways to work. You stay in charge.", "Pick one in the panel. Drive is off until you allow it.", "left:90px;top:74px")}
        ${one(0, "Dry run", "Plans every step and shows it. Nothing is clicked.", mini(`<div class="at" style="left:96px;top:70px;opacity:.55">${drop(34, { glow: false })}</div><div class="code at" style="left:138px;top:146px;font-size:12.500px;line-height:1.75;padding:10px 14px;box-shadow:0 12px 30px #0000003d"><span style="color:#8a8e9a">Would do</span>\nclick 640 212\ntype "Priya"\npress enter</div>`))}
        ${one(1, "Background", "Works inside apps, even behind the one you use. Your mouse stays yours.", mini(`<div class="at" style="left:100px;top:72px">${drop(40)}</div><div class="at" style="left:142px;top:112px;background:#fff;border-radius:99px;padding:5px 13px;font-size:13px;font-weight:600;box-shadow:0 4px 12px #0003"><i style="display:inline-block;width:7px;height:7px;border-radius:9px;background:var(--orange);margin-right:7px"></i>Working</div>${pointer(278, 234)}<div class="at" style="right:14px;bottom:6px;font-size:12px;font-weight:600">Your mouse</div>`))}
        ${one(2, "Drive", "Uses your real mouse and keyboard. Move the mouse to take over.", mini(`${pointer(206, 72)}<div class="at" style="left:222px;top:86px">${drop(38)}</div><div class="at row" style="left:28px;bottom:16px;gap:7px;font-size:13px;font-weight:600">${key("Esc")}${key("Esc")}&nbsp;stops everything</div>`))}
        ${one(3, "Guide", "Points, circles and draws on your screen to show you how. Never clicks.", mini(`<svg class="at" style="left:0;top:0" width="340" height="290" fill="none"><defs><marker id="red" viewBox="0 0 12 12" refX="9" refY="6" markerWidth="17" markerHeight="17" markerUnits="userSpaceOnUse" orient="auto"><path d="M2 2L9 6L2 10" fill="none" stroke="#ee5a3c" stroke-width="2.200" stroke-linecap="round" stroke-linejoin="round"/></marker></defs><rect x="36" y="66" width="250" height="34" rx="9" stroke="#ee5a3c" stroke-width="4"/><path d="M236 214C262 190 262 150 232 110" stroke="#ee5a3c" stroke-width="4" stroke-linecap="round" marker-end="url(#red)"/></svg><div class="at" style="left:150px;top:206px;background:#ff6d4a;color:#fff;font-size:14px;font-weight:600;border-radius:8px;padding:6px 12px">Type the name here</div>`))}
    </div>`;
};

const hey = () => `<div class="page" style="background:linear-gradient(180deg,#1a2a5e 0,#3c4a8c 45%,#93719c 78%,#d98a72 100%)">
    ${title("“Hey Freefall”", "Say it from across the room. The name is heard on your PC, and nothing is sent for that.", "left:0;width:1600px;text-align:center;top:86px", "#fff")}
    ${[["hey-words-Dark", 40, "You talk, and see your words"], ["hey-answer-Dark", 820, "It answers on the screen, and out loud"]].map(([n, x, t]) => `<div class="at" style="left:${x}px;top:262px;width:740px;height:330px;border-radius:16px;overflow:hidden;background:linear-gradient(180deg,#243b78 0,#5a5e9c 60%,#a87c9d 100%);box-shadow:0 26px 60px #0000004d,inset 0 0 0 1px #ffffff2b">${shot(n, "position:absolute;left:-80px;bottom:0;width:900px")}</div><div class="at" style="left:${x}px;width:740px;top:618px;text-align:center;color:#ffffffde;font-size:22px">${t}</div>`).join("")}
</div>`;

const phones = () => `<div class="page paper">${title("Your PC, from anywhere", "Freefall for Android: at home, on the way, over any network. Encrypted from end to end.", "left:90px;top:74px")}
    ${[["phone-home", "Open apps and lock the PC", "One tap each"], ["phone-live", "See it live and talk", "With Gemini Live or OpenAI"], ["phone-ask", "It asks you first", "Before anything risky"], ["phone-lock", "Locked for others", "Not for your phone"]].map(([n, a, b], i) => `<div class="at" style="left:${108 + i * 356}px;top:250px;width:316px">${phone(n, 316)}</div><div class="at" style="left:${88 + i * 356}px;top:986px;width:356px;text-align:center"><div style="font-size:22px;font-weight:600">${a}</div><div class="soft" style="font-size:18px;margin-top:3px">${b}</div></div>`).join("")}
</div>`;

const app = dark => `<div class="page"><div class="at" style="left:20px;top:20px;width:470px;height:848px;border-radius:14px;overflow:hidden;box-shadow:0 0 0 1px ${dark ? "#ffffff22" : "#0000001c"}">${shot(`panel-working-${dark ? "Dark" : "Light"}`, "width:470px;display:block")}</div>
    <div class="at" style="left:520px;top:20px;width:846px;height:848px;border-radius:14px;overflow:hidden;box-shadow:0 0 0 1px ${dark ? "#ffffff22" : "#0000001c"}">${shot(`welcome-${dark ? "Dark" : "Light"}`, "width:872px;display:block;margin:0 0 0 -3px")}</div></div>`;

const states = dark => { const all = [["Idle", "Ready", "Rests by your mouse"], ["Listening", "Listening", "Rings follow your voice"], ["Thinking", "Thinking", "A light runs through it"], ["Working", "Working", "Flies to what it clicks"], ["Waiting", "Waiting for you", "Has a question"], ["Error", "Needs a look", "Shakes once"], ["Done", "Done", "And checked"]];
    return `<div class="page">${all.map(([n, a, b], i) => `<div class="at" style="left:${6 + i * 228}px;top:6px;width:216px;height:258px;border-radius:16px;overflow:hidden;background:${dark ? "#1b1e27" : "#fff"};box-shadow:0 0 0 1px ${dark ? "#2c303c" : "#e3e1da"}"><div style="height:168px;position:relative;overflow:hidden;background:${dark ? "#13151c" : "#f5f3ee"}">${shot(`state-${n}-${dark ? "Dark" : "Light"}`, `position:absolute;width:800px;left:${{ Idle: -296, Waiting: -368, Error: -358 }[n] ?? -342}px;top:-58px`)}</div><div style="padding:14px 18px"><div style="font-size:18px;font-weight:600;color:${dark ? "#fff" : "var(--ink)"}">${a}</div><div style="font-size:15px;color:${dark ? "#a3a8b6" : "var(--ink2)"}">${b}</div></div></div>`).join("")}</div>`; };

const ask = () => `<div class="page sky">${win("Mail", `<div style="padding:22px 28px;width:100%;font-size:17px"><div class="row" style="border-bottom:1px solid #00000014;padding-bottom:12px"><span class="soft" style="width:90px">To</span>Priya Raman</div><div class="row" style="border-bottom:1px solid #00000014;padding:12px 0"><span class="soft" style="width:90px">Subject</span>The 98 tickets</div><div style="padding:18px 0;line-height:1.6">Hi Priya,<br>the tickets are ready. Shall I bring them on Friday?</div><div style="background:var(--accent);color:#fff;display:inline-block;border-radius:6px;padding:9px 26px;font-weight:600">Send</div></div>`, "position:absolute;left:300px;top:70px;width:900px;height:360px", { app: "#d9622f" })}
    <div class="at" style="left:388px;top:326px">${drop(58, { color: "amber", mark: "pause" })}</div>${shot("ask-Light", "position:absolute;left:300px;top:440px;width:900px")}</div>`;

const compare = () => {
    const rows = [["Open source", "Yes, MIT", "Yes, MIT", "No"], ["Windows", "Full app: panel, voice, live, own installer", "Preview, in the terminal", "Not yet"], ["Mac and Linux", "No", "Mac app, Linux preview", "Mac only"], ["From your phone", "Yes, with an Android app", "No", "Not from OpenAI"], ["Models", "Any: Gemini, OpenAI, Anthropic, local …", "Any", "OpenAI only"], ["Price", "Free, you pay your model’s usage", "Free, you pay your model’s usage", "ChatGPT Pro, from $100 a month, or Business Premium"]];
    return `<div class="page paper">${title("Compared", "The same open brain, made for Windows and for your phone.", "left:90px;top:74px")}
        <div class="card at" style="left:366px;top:226px;width:440px;height:632px;border-color:#ffb79c;box-shadow:0 20px 60px #ff62332b"></div>
        ${[["", 90], [`<span class="row" style="gap:12px">${drop(32, { glow: false })}Freefall for Windows</span>`, 396], ["Freefall, the original", 850], ["OpenAI Skydive", 1210]].map(([t, x]) => `<div class="at" style="left:${x}px;top:262px;font-size:23px;font-weight:600">${t}</div>`).join("")}
        ${rows.map((r, i) => `<div class="at" style="left:90px;right:90px;top:${336 + i * 84}px;height:1px;background:#00000012"></div>${r.map((t, k) => `<div class="at row" style="left:${[90, 396, 850, 1210][k]}px;width:${[270, 390, 330, 310][k]}px;top:${338 + i * 84}px;height:82px;font-size:19px;line-height:1.3;${k === 0 || k === 1 ? "font-weight:600" : "color:var(--ink2)"}">${k === 1 && t !== "No" ? `<span style="flex:none;width:24px;height:24px;border-radius:50%;background:#dcf5ea;display:grid;place-items:center;margin-right:13px">${icon(`<path d="M6 12.500l4 4l8-9"/>`, 15, "#168a5b", 3)}</span>` : ""}${t}</div>`).join("")}`).join("")}
        <div class="at" style="left:90px;top:878px;font-size:16px;color:var(--ink3)">December 2026. Freefall 0.13.0, the original 0.3.2.</div>
    </div>`;
};

const logo = dark => `<div class="page row" style="gap:20px;justify-content:center;color:${dark ? "#fff" : "#16171d"}">${drop(104, { glow: false })}<div><div class="big" style="font-size:92px;letter-spacing:-.045em;line-height:.95">Freefall</div><div style="font-size:23px;font-weight:500;opacity:.7;margin-left:5px">for Windows and Android</div></div></div>`;

// The one that moves: said, clicked, done, and the same from the phone.
const between = (t, a, b) => Math.min(1, Math.max(0, (t - a) / (b - a))), soft = k => k < .5 ? 4 * k ** 3 : 1 - (-2 * k + 2) ** 3 / 2;
const talk = () => `<div class="page sky" style="height:600px"><div id="head" class="at big" style="left:0;width:960px;text-align:center;top:36px;font-size:62px"></div><div id="pc" class="at" style="left:130px;top:134px"></div><div id="hand" class="at" style="left:0;top:0"></div><div id="you" class="at" style="left:0;width:960px;top:516px;text-align:center"></div><div id="tel" class="at" style="left:716px;top:92px">${phone("phone-live", 214)}</div></div>`;
const wish = "Hey Freefall, find Priya in Contacts";
function at(t) {
    const $ = x => document.getElementById(x);
    if (!$("head")) return;
    const spoken = wish.slice(0, Math.round(between(t, .5, 2.300) * wish.length)), typed = "Priya".slice(0, Math.round(between(t, 3.500, 4.200) * 5));
    const done = t >= 5, away = soft(between(t, 7, 7.700));
    $("head").textContent = t < 2.500 ? "Talk." : t < 7.100 ? "It clicks." : "Or from your phone.";
    $("pc").innerHTML = win("Contacts", contacts({ typed, focus: t >= 3.150 && !done, caret: t >= 3.150 && !done && Math.floor(t * 2.500) % 2 === 0, rows: 6, on: done ? "Priya Raman" : "" }), "width:700px;height:368px");
    $("head").style.transform = `translateX(${-86 * away}px)`;
    $("pc").style.transform = `translateX(${-86 * away}px) scale(${1 - .1 * away})`;
    // From the words to the field, and on to what was found
    const [a, b, c] = [[470, 470], [472, 246], [438, 322]], f = soft(between(t, 2.450, 3.100)), g = soft(between(t, 4.500, 4.950));
    const [p, q, k] = t < 4.400 ? [a, b, f] : [b, c, g], x = p[0] + (q[0] - p[0]) * k + 60 * Math.sin(Math.PI * k), y = p[1] + (q[1] - p[1]) * k;
    const ring = between(t, 3.100, 3.500);
    $("hand").innerHTML = `${ring > 0 && ring < 1 ? `<i class="at" style="left:${b[0] - 26 * ring}px;top:${b[1] - 26 * ring}px;width:${52 * ring + 6}px;height:${52 * ring + 6}px;border-radius:50%;border:3px solid #ff6233;opacity:${1 - ring}"></i>` : ""}<div class="at" style="left:${x}px;top:${y}px;opacity:${between(t, 2.350, 2.500) * (1 - away)}">${drop(50, done ? { color: "green", mark: "check" } : {})}</div>`;
    $("you").innerHTML = `<div style="opacity:${between(t, .200, .400) * (1 - away)}">${said(done ? "Here she is: Priya Raman" : spoken || "…", true)}</div>`;
    $("tel").style.transform = `translateX(${300 * (1 - away)}px)`;
}

const all = {
    // What the test phone shows on its live page. Drawn only when it is named.
    desktop: { w: 1920, h: 1080, extra: true, draw: () => `<div class="page sky">${win("Contacts", contacts(), "position:absolute;left:150px;top:110px;width:1080px;height:640px")}${win("Note", `<div class="note">Call back this week:<br><br>- Clara, about the new pages<br>- Priya, 98 tickets<br></div>`, "position:absolute;right:140px;top:430px;width:620px;height:430px", { app: "#f2b13c" })}${taskbar}</div>` },
    "logo-light": { w: 560, h: 150, scale: 2, draw: () => logo(false) },
    "logo-dark": { w: 560, h: 150, scale: 2, draw: () => logo(true) },
    "hero-light": { w: 1600, h: 840, draw: () => hero(false) },
    "hero-dark": { w: 1600, h: 840, draw: () => hero(true) },
    "how-it-works": { w: 1600, h: 920, draw: how },
    modes: { w: 1600, h: 764, draw: modes },
    "hey-freefall": { w: 1600, h: 710, draw: hey },
    phone: { w: 1600, h: 1090, draw: phones },
    "app-light": { w: 1386, h: 888, draw: () => app(false) },
    "app-dark": { w: 1386, h: 888, draw: () => app(true) },
    "states-light": { w: 1596, h: 270, draw: () => states(false) },
    "states-dark": { w: 1596, h: 270, draw: () => states(true) },
    asks: { w: 1500, h: 620, draw: ask },
    talk: { w: 960, h: 600, moving: { seconds: 10.600, fps: 14, colors: 200 }, draw: talk },
    compare: { w: 1600, h: 940, draw: compare },
};
const list = () => Object.entries(all).map(([name, { draw, ...rest }]) => ({ name, ...rest }));
async function show(name) {
    document.body.innerHTML = all[name].draw();
    await document.fonts.ready;
    await Promise.all([...document.images].map(i => i.decode()));
    at(0);
}
