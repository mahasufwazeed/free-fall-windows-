// Draws the icons and the logo of all the apps. Usage: node tools/brand/make.mjs [folder for the page's pictures]
// Needs Chrome (or CHROME=<path>).
import { spawn } from "node:child_process";
import { mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { BONE, INK, MARK, SHADE, VOLT, cut, mark, svg, word, WORD } from "./brand.js";

const root = join(dirname(fileURLToPath(import.meta.url)), "../.."), home = mkdtempSync(join(tmpdir(), "brand-"));
const chrome = spawn(process.env.CHROME ?? "C:/Program Files/Google/Chrome/Application/chrome.exe", ["--headless=new", "--remote-debugging-port=0", `--user-data-dir=${home}`, "--hide-scrollbars", "--no-first-run", "--force-color-profile=srgb", "about:blank"], { stdio: ["ignore", "ignore", "pipe"] });
const address = await new Promise((ok, no) => { let s = ""; chrome.stderr.on("data", d => { s += d; const m = s.match(/ws:\/\/\S+/); if (m) ok(m[0]); }); chrome.on("exit", () => no(new Error("Chrome ended: " + s))); });
const tab = (await (await fetch(`http://${new URL(address).host}/json/list`)).json()).find(t => t.type === "page"), ws = new WebSocket(tab.webSocketDebuggerUrl);
await new Promise(ok => ws.onopen = ok);
let n = 0; const waits = new Map(); ws.onmessage = m => { const d = JSON.parse(m.data); if (d.id) { waits.get(d.id)(d.result); waits.delete(d.id); } };
const send = (method, params = {}) => new Promise(ok => { waits.set(++n, ok); ws.send(JSON.stringify({ id: n, method, params })); });
await send("Emulation.setDefaultBackgroundColorOverride", { color: { r: 0, g: 0, b: 0, a: 0 } });
async function png(w, h, drawing, scale = 1) {
    await send("Emulation.setDeviceMetricsOverride", { width: w, height: h, deviceScaleFactor: scale, mobile: false });
    await send("Runtime.evaluate", { expression: `document.documentElement.innerHTML = ${JSON.stringify(`<body style="margin:0">${drawing.replace("<svg ", `<svg style="display:block" `)}</body>`)}` });
    return Buffer.from((await send("Page.captureScreenshot", { format: "png" })).data, "base64");
}
/// The icon of a program: a dark plate with two corners cut off. Small ones have a simpler bird, and more of it.
const plate = s => {
    const small = s <= 24, edge = s >= 48 ? `<path d="${cut(.5 * s / 48, .5 * s / 48, s - s / 48, s - s / 48, s * .2)}" fill="none" stroke="#fff" stroke-opacity=".12" stroke-width="${s / 48}"/>` : "";
    return svg(s, s, `<path d="${cut(0, 0, s, s, s * .2)}" fill="url(#steel)"/>${edge}${mark(s / 2, s * (small ? .54 : .53), s * (small ? .88 : .74), { small, shade: s >= 64 ? SHADE : "", glow: s >= 64 })}`);
};
function ico(images) {
    const head = Buffer.alloc(6 + 16 * images.length); head.writeUInt16LE(1, 2); head.writeUInt16LE(images.length, 4);
    let at = head.length;
    images.forEach(([s, b], i) => { const o = 6 + 16 * i; head[o] = head[o + 1] = s & 255; head.writeUInt16LE(1, o + 4); head.writeUInt16LE(32, o + 6); head.writeUInt32LE(b.length, o + 8); head.writeUInt32LE(at, o + 12); at += b.length; });
    return Buffer.concat([head, ...images.map(i => i[1])]);
}
/// The same for a Mac: a list of pictures, each with four letters that say how large it is.
function icns(images) {
    const kinds = { 32: ["ic11"], 64: ["ic12"], 128: ["ic07"], 256: ["ic08", "ic13"], 512: ["ic09", "ic14"], 1024: ["ic10"] };
    const parts = images.flatMap(([s, b]) => kinds[s].map(k => { const head = Buffer.alloc(8); head.write(k, 0, "latin1"); head.writeUInt32BE(b.length + 8, 4); return Buffer.concat([head, b]); }));
    const all = Buffer.concat(parts), head = Buffer.alloc(8); head.write("icns", 0, "latin1"); head.writeUInt32BE(all.length + 8, 4);
    return Buffer.concat([head, all]);
}
const vector = (paths, size, view) => `<?xml version="1.0" encoding="utf-8"?>\n<!-- Drawn by tools/brand/make.mjs -->\n<vector xmlns:android="http://schemas.android.com/apk/res/android" android:width="${size}dp" android:height="${size}dp" android:viewportWidth="${view}" android:viewportHeight="${view}">\n${paths}\n</vector>\n`;
const shape = (d, c = "#FFFFFFFF") => `        <path android:fillColor="${c}" android:pathData="${d}" />`;
try {
    const images = []; for (const s of [16, 20, 24, 32, 40, 48, 64, 128, 256]) images.push([s, await png(s, s, plate(s))]);
    writeFileSync(join(root, "src/Raptra/Assets/raptra.ico"), ico(images));
    writeFileSync(join(root, "src/Raptra/Assets/logo.png"), images.at(-1)[1]);
    // On a Mac an icon keeps some air around it.
    const mac = []; for (const s of [32, 64, 128, 256, 512, 1024]) mac.push([s, await png(s, s, svg(s, s, `<svg x="${s * .09}" y="${s * .09}" width="${s * .82}" height="${s * .82}" viewBox="0 0 ${s} ${s}">${plate(s)}</svg>`))]);
    writeFileSync(join(root, "src/Raptra.Mac/raptra.icns"), icns(mac));
    const res = join(root, "phone/app/src/main/res");
    writeFileSync(join(res, "drawable-nodpi/icon_back.png"), await png(432, 432, svg(432, 432, `<rect width="432" height="432" fill="url(#air)"/>`)));
    writeFileSync(join(res, "drawable-nodpi/icon_front.png"), await png(432, 432, svg(432, 432, mark(216, 222, 236, { shade: SHADE, glow: 1 }))));
    // One colour only: Android's own coloured icons, and the small one of a message.
    const alone = [MARK.wing, MARK.cheeks].map(d => shape(d)).join("\n");
    writeFileSync(join(res, "drawable/icon_mono.xml"), vector(`    <group android:scaleX="0.546" android:scaleY="0.546" android:translateX="26.7" android:translateY="24.7">\n${alone}\n    </group>`, 108, 108));
    writeFileSync(join(res, "drawable/bird.xml"), vector(`    <group android:translateY="-6">\n${alone}\n    </group>`, 24, 100));
    // The iPhone cuts the corners itself, so its icon fills the square.
    for (const e of [180, 512]) writeFileSync(join(root, `web/icons/${e}.png`), await png(e, e, svg(e, e, `<rect width="${e}" height="${e}" fill="url(#steel)"/>${mark(e / 2, e * .53, e * .68, { shade: SHADE, glow: e / 256 })}`)));
    writeFileSync(join(root, "web/icons/64.png"), await png(64, 64, plate(64)));
    const to = process.argv[2];
    if (to) {
        const w = 1280, h = 420, ww = 110 * WORD.w / 100;
        for (const [name, back, ink, eye, soft] of [["banner-dark", "", BONE, VOLT, "#9aa196"], ["banner-light", "", INK, "#6f9e00", "#545c53"]])
            writeFileSync(join(to, name + ".png"), await png(w, 300, svg(w, 300, `${back}${mark(250, 150, 270, { head: ink, eye, shade: ink === BONE ? SHADE : "#2c333a", glow: ink === BONE })}${word(450, 76, 110, ink)}<text x="455" y="240" font-family="Bahnschrift" font-size="25" letter-spacing="10.5" fill="${ink === BONE ? VOLT : "#4d6b00"}">SEES. DIVES. STRIKES.</text>`), 2));
        writeFileSync(join(to, "icon.png"), await png(256, 256, plate(256)));
    }
} finally { await send("Browser.close"); await new Promise(ok => chrome.exitCode !== null ? ok() : chrome.on("exit", ok)); try { rmSync(home, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 }); } catch { } }
