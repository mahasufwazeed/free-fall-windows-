import { EYES, bird, brackets, feathers, field, note, phone, plate, pointer, shop, shot, win } from "./parts.js";
const VOLT = EYES.ready;
const head = (text, style) => `<div class="at head" style="${style}">${text}</div>`;

// The app at work, and the phone that watches.
const deck = () => field(1600, 960, `
    <div class="at" style="left:56px;top:38px">${shot("panel-working-Dark", "width:1016px;display:block")}</div>
    <svg class="at" style="left:0;top:0" width="1600" height="960" fill="none"><path d="M1010 640C1090 700 1110 700 1180 640" stroke="${VOLT}" stroke-width="3" stroke-dasharray="2 12" stroke-linecap="round"/></svg>
    ${phone("phone-live", 344, "position:absolute;left:1168px;top:100px")}`);

// From the words to the strike: one long dive.
const path = () => {
    const stops = [["You", "“Hey Raptra”, two keys held down, a few typed words, or your phone."], ["Ear", "Clear orders like “open YouTube” are understood on the PC itself. No model, no waiting."], ["Brain", "For everything else, the model you picked looks at the screen and makes a plan."], ["Guard", "Reads the name of the button first. Sending, deleting, paying? It asks you."], ["Strike", "Clicks, types, opens. Then it looks again to see whether it worked."]];
    return field(1600, 1000, `
        ${head(`From your words<br><span class="volt">to the strike</span>`, "right:96px;top:84px;text-align:right")}
        <svg class="at" style="left:0;top:0" width="1600" height="1000" fill="none"><defs><linearGradient id="dive" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="${VOLT}" stop-opacity=".08"/><stop offset="1" stop-color="${VOLT}"/></linearGradient></defs><path d="M150 40L1490 906" stroke="url(#dive)" stroke-width="5"/><path d="M110 60L1420 906" stroke="url(#dive)" stroke-width="2" opacity=".5"/></svg>
        ${stops.map(([n, t], i) => plate(70 + i * 262, 62 + i * 168, 360, 148, `<div class="row" style="gap:12px"><span class="name volt">${i + 1}</span><span class="name">${n}</span></div><div style="font-size:18px;line-height:1.36;margin-top:9px;color:#c6ccc0">${t}</div>`, { spark: i === 4 ? VOLT : i === 3 ? EYES.waits : "", pad: "18px 24px" })).join("")}
        <div class="at" style="left:1486px;top:868px">${bird(70, { trail: 3 })}</div>
        ${plate(70, 740, 560, 190, `<div class="name" style="color:${EYES.trouble}">Esc Esc</div><div style="font-size:19px;line-height:1.42;margin-top:10px;color:#c6ccc0">stops everything, at any moment. On the phone it is the red button. A question without an answer means no. In Strike, moving the mouse takes over.</div>`, { fill: "#0d1013" })}`);
};

const stances = () => {
    const mini = (style, inner = "") => `<div class="win at" style="width:216px;height:148px;border-radius:6px;box-shadow:0 14px 30px #0009;${style}"><div class="bar" style="height:20px;padding-left:9px"><i style="background:#7d8a94;width:9px;height:9px;margin:0"></i></div><div class="in" style="padding:12px 14px">${[96, 128, 74].map(w => `<div style="width:${w}px;height:7px;background:#cfd5cc;margin-bottom:10px"></div>`).join("")}<div style="width:74px;height:26px;border-radius:4px;background:#3a4147;margin-top:15px"></div>${inner}</div></div>`;
    const all = [
        ["Scout", EYES.thinks, "Circles above and shows every step it would take. Touches nothing.", `${mini("left:64px;top:128px;opacity:.75")}<svg class="at" style="left:0;top:0" width="344" height="300"><path d="M172 74L52 288H292Z" fill="${EYES.thinks}" opacity=".16"/></svg><div class="at" style="left:140px;top:34px">${bird(64, { eye: EYES.thinks })}</div>${brackets(70, 208, 92, 44, EYES.thinks, 10, 2.5)}`],
        ["Shadow", VOLT, "Works inside apps, unseen, even behind the window you are in. Your mouse stays yours.", `${mini("left:32px;top:54px")}<div class="at" style="left:58px;top:92px">${bird(56, { line: true })}</div>${mini("left:122px;top:152px")}${pointer(262, 226, 1.15)}`],
        ["Strike", EYES.waits, "Takes your real mouse and keyboard, for stubborn apps. Off until you allow it.", `${mini("left:72px;top:98px")}${brackets(78, 178, 92, 44, VOLT, 10, 3)}<div class="at" style="left:90px;top:134px">${bird(68, { trail: 4, line: true })}</div>${pointer(138, 204, 1.15)}`],
        ["Coach", EYES.hears, "Draws on your screen and shows you how. You do the clicking.", `${mini("left:64px;top:104px")}<svg class="at" style="left:0;top:0" width="344" height="300" fill="none" stroke="${EYES.hears}" stroke-width="4"><path d="M258 92C300 134 270 206 178 206"/><path d="M194 192L176 206L194 220"/><path d="M70 186h92v40h-92z"/></svg><div class="at" style="left:214px;top:36px">${bird(58, { eye: EYES.hears })}</div>`],
    ];
    return field(1600, 700, `${head(`Four stances. <span class="volt">You pick.</span>`, "left:70px;top:62px")}
        ${all.map(([n, c, t, pic], i) => plate(70 + i * 369, 168, 353, 462, `<div style="position:absolute;left:4px;right:4px;top:4px;height:300px;overflow:hidden">${pic}</div><div style="position:absolute;left:26px;right:22px;top:318px"><div class="row" style="gap:12px"><i style="width:22px;height:5px;background:${c}"></i><span class="name">${n}</span></div><div style="font-size:18px;line-height:1.36;margin-top:9px;color:#c6ccc0">${t}</div></div>`, { pad: "0" })).join("")}`);
};

const eyes = () => field(1600, 330, [["Ready", "At rest", "ready"], ["Listening", "Hears you", "hears"], ["Thinking", "Makes a plan", "thinks"], ["Working", "On its way", "ready", 4], ["Waiting", "Asks you", "waits"], ["Trouble", "Look, please", "trouble"], ["Done", "And checked", "done"]].map(([n, t, e, trail = 0], i) => `<div class="at" style="left:${52 + i * 215}px;top:62px;width:206px;text-align:center"><div style="display:inline-block">${bird(108, { eye: EYES[e], trail })}</div><div class="name" style="margin-top:26px;font-size:24px;color:${EYES[e]}">${n}</div><div class="soft" style="font-size:18px;margin-top:5px">${t}</div></div>`).join(""), 40);

const asks = () => field(1600, 610, `${win("Mail", `<div style="padding:20px 30px;font-size:18px"><div style="border-bottom:1px solid #0000001c;padding-bottom:11px"><span style="display:inline-block;width:96px;color:#6b747b">To</span>Priya Raman</div><div style="border-bottom:1px solid #0000001c;padding:11px 0"><span style="display:inline-block;width:96px;color:#6b747b">Subject</span>The lamp for the living room</div><div style="padding:16px 0 18px;line-height:1.6">Hi Priya,<br>it costs 49 €. Shall I order two?</div><div style="background:#3a4147;color:#fff;display:inline-block;border-radius:5px;padding:9px 30px;font-weight:600">Send</div></div>`, "position:absolute;left:330px;top:56px;width:940px;height:316px")}
    ${brackets(349, 279, 125, 67, EYES.waits, 14, 3.5)}<div class="at" style="left:486px;top:272px">${bird(76, { eye: EYES.waits, line: true })}</div>
    <div class="at" style="left:347px;top:396px">${shot("ask-Dark", "width:906px;display:block")}</div>`);

const phones = () => field(1600, 1040, `${head(`Your PC <span class="volt">in your pocket</span>`, "left:70px;top:66px")}
    ${[["phone-home", "Orders", "Apps with one tap, and the seal"], ["phone-live", "Live view", "See it and talk with it"], ["phone-ask", "Question", "Nothing risky without you"], ["phone-lock", "Sealed", "Locked for all but your phone"]].map(([n, a, b], i) => `<div class="at" style="left:${84 + i * 372}px;top:${176 + (i % 2) * 44}px;width:316px">${phone(n, 316)}<div style="margin:22px 0 0 6px"><div class="row" style="gap:12px"><i style="width:22px;height:5px;background:${VOLT}"></i><span class="name" style="font-size:24px">${a}</span></div><div class="soft" style="font-size:18px;margin-top:5px;white-space:nowrap">${b}</div></div></div>`).join("")}`);

const hey = () => field(1600, 570, `${head(`Say <span class="volt">“Hey Raptra”</span>`, "left:0;right:0;top:64px;text-align:center")}<div class="at soft" style="left:0;right:0;top:146px;text-align:center;font-size:23px">The name is heard on your PC. Nothing is sent for that.</div>
    ${[["hey-words-Dark", 20, "It spreads its wings and writes along"], ["hey-answer-Dark", 810, "It answers, on the screen and out loud"]].map(([n, x, t]) => `<div class="at" style="left:${x}px;top:176px;width:770px;height:300px;overflow:hidden">${shot(n, "position:absolute;left:-140px;bottom:0;width:1050px")}</div><div class="at" style="left:${x}px;width:770px;top:500px;text-align:center;font-size:21px;color:#c6ccc0">${t}</div>`).join("")}`);

// What the test phone shows in its live view. Drawn only when it is named.
const desktop = () => `<div style="position:relative;width:100vw;height:100vh;background:radial-gradient(1500px 900px at 70% 20%,#33424a 0,#1d262c 60%,#141a1f 100%)">${win("Shop", `<div style="zoom:1.75">${shop()}</div>`, "position:absolute;left:110px;top:90px;width:1120px;height:560px", "#e8a33d")}${win("Note", `<div style="zoom:1.5">${note("49 €")}</div>`, "position:absolute;right:110px;top:500px;width:680px;height:420px", "#4f7f8f")}<div class="at row" style="left:0;right:0;bottom:0;height:56px;background:#0f1418e6;justify-content:center;gap:16px">${["#e8a33d", "#4f7f8f", "#c2553f", "#7d8a94"].map(c => `<i style="width:30px;height:30px;border-radius:7px;background:${c}"></i>`).join("")}${bird(32, { glow: false })}</div></div>`;

// The one that moves. It sees, it dives, it strikes; and the same from the phone.
const between = (t, a, b) => Math.min(1, Math.max(0, (t - a) / (b - a))), soft = k => k < .5 ? 4 * k ** 3 : 1 - (-2 * k + 2) ** 3 / 2, dive = k => k * k * (3 - 2 * k);
const wish = "Hey Raptra, write the price of the table lamp into the note";
const motion = () => `<div class="field flat" style="--cut:34px"><div id="words" class="at" style="left:34px;top:34px"></div><div id="scene" class="at" style="left:0;top:0;width:960px;height:560px"></div><div id="you" class="at" style="left:0;width:960px;top:476px;text-align:center"></div><div id="tel" class="at" style="left:720px;top:42px">${phone("phone-live", 208)}</div></div>`;
function at(t) {
    const $ = x => document.getElementById(x);
    if (!$("words")) return;
    const spoken = wish.slice(0, Math.round(between(t, .4, 2.400) * wish.length)), typed = "49 €".slice(0, Math.round(between(t, 5.600, 6.200) * 4)), done = t >= 6.500, away = soft(between(t, 8.300, 9)), last = t >= 8.500;
    const phase = last ? 3 : t < 2.600 ? -1 : t < 4 ? 0 : t < 4.700 ? 1 : 2;
    $("words").innerHTML = `<div class="head" style="font-size:46px;line-height:1.12;white-space:nowrap">${last ? `Or from<br>your phone.` : ["Sees.", "Dives.", "Strikes."].map((w, i) => `<div style="color:${i === phase ? VOLT : i < phase ? "#f2f5ec" : "#39414a"}">${w}</div>`).join("")}</div>`;
    // First over the whole shop, then onto the price, and on into the note
    const scan = soft(between(t, 2.700, 3.300)), aim = soft(between(t, 3.300, 3.800)), d1 = dive(between(t, 4, 4.550)), d2 = dive(between(t, 5, 5.500));
    const mix = (a, b, k) => a.map((v, i) => v + (b[i] - v) * k);
    const whole = [232, 60, 456, 252], price = [237, 213, 44, 27], line = [628, 361, 60, 29];
    const box = t < 5 ? mix(whole, price, aim) : mix(price, line, d2);
    const perch = [104, 268], hit = [297, 200], put = [716, 350];
    const [x, y] = t < 5 ? [perch[0] + (hit[0] - perch[0]) * d1, perch[1] + (hit[1] - perch[1]) * d1 - 92 * Math.sin(Math.PI * d1)] : [hit[0] + (put[0] - hit[0]) * d2, hit[1] + (put[1] - hit[1]) * d2 - 70 * Math.sin(Math.PI * d2)];
    const flies = (d1 > .04 && d1 < .97) || (d2 > .04 && d2 < .97), eye = done ? EYES.done : t < 2.600 && t > .3 ? EYES.hears : t < 4 && t >= 2.600 ? EYES.thinks : VOLT;
    const flash = Math.max(between(t, 4.550, 4.620) * (1 - between(t, 4.620, 4.950)), between(t, 5.500, 5.560) * (1 - between(t, 5.560, 5.900)));
    $("scene").innerHTML = `${win("Lamps", `<div style="zoom:.62">${shop()}</div>`, "position:absolute;left:222px;top:52px;width:476px;height:270px", "#e8a33d")}${win("Note", `<div style="zoom:.78">${note(typed, t > 5.500 && !done && Math.floor(t * 3) % 2 === 0)}</div>`, "position:absolute;left:520px;top:222px;width:330px;height:214px", "#4f7f8f")}
        ${scan > 0 && !done ? `<div style="opacity:${scan}">${brackets(...box, flash > .1 ? "#ffffff" : t < 4 ? EYES.thinks : VOLT, Math.min(16, box[3] * .36), 3)}</div>` : ""}${done ? brackets(...line, EYES.done, 11, 3) : ""}
        <div class="at" style="left:${x - 31}px;top:${y - 31}px">${bird(62, { eye, trail: flies ? 4 : 0, line: true })}</div>`;
    $("scene").style.cssText += `;transform-origin:0 0;transform:translate(${-150 * away}px, ${120 * away}px) scale(${1 - .14 * away});opacity:${1 - .35 * away}`;
    $("you").innerHTML = `<div style="opacity:${between(t, .15, .35) * (1 - away)};display:inline-block;position:relative;height:50px;padding:0 26px;line-height:50px;font-size:19px;background:#050607;clip-path:polygon(0 0,calc(100% - 14px) 0,100% 14px,100% 100%,14px 100%,0 calc(100% - 14px));border-left:4px solid ${done ? EYES.done : EYES.hears}">${done ? "Done. The lamp costs 49 €." : spoken || "…"}</div>`;
    $("tel").style.transform = `translateX(${280 * (1 - away)}px)`;
}

const all = {
    desktop: { w: 1920, h: 1080, extra: true, draw: desktop },
    deck: { w: 1600, h: 960, draw: deck },
    path: { w: 1600, h: 1000, draw: path },
    stances: { w: 1600, h: 700, draw: stances },
    eyes: { w: 1600, h: 330, draw: eyes },
    asks: { w: 1600, h: 610, draw: asks },
    phone: { w: 1600, h: 1040, draw: phones },
    hey: { w: 1600, h: 570, draw: hey },
    dive: { w: 960, h: 560, moving: { seconds: 11, fps: 12, colors: 128, dither: "none" }, draw: motion },
};
globalThis.at = at;
globalThis.list = () => Object.entries(all).map(([name, { draw, ...rest }]) => ({ name, ...rest }));
globalThis.show = async name => {
    document.body.innerHTML = all[name].draw();
    await document.fonts.ready;
    await Promise.all([...document.images].map(i => i.decode()));
    at(0);
};
