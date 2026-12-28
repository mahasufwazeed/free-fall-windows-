// Draws the pictures of the README. Usage: node tools/pictures/make.mjs <folder with the app's own pictures> <output folder> [name ...]
// The app's own pictures come from `Raptra.Tests pictures <folder>` and, for the phone, from screenshots.
// Needs Chrome (or CHROME=<path>), and for the moving one ffmpeg (FFMPEG=<path>).
import { spawn, execFileSync } from "node:child_process";
import { copyFileSync, mkdtempSync, mkdirSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join, resolve, dirname } from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const [shots, out, ...only] = process.argv.slice(2);
const here = dirname(fileURLToPath(import.meta.url));
const chrome = process.env.CHROME ?? "C:/Program Files/Google/Chrome/Application/chrome.exe";
const home = mkdtempSync(join(tmpdir(), "pictures-"));
mkdirSync(out, { recursive: true });
const p = spawn(chrome, ["--headless=new", "--remote-debugging-port=0", `--user-data-dir=${home}`, "--allow-file-access-from-files", "--hide-scrollbars", "--no-first-run", "--force-color-profile=srgb", "about:blank"], { stdio: ["ignore", "ignore", "pipe"] });
const address = await new Promise((ok, no) => { let s = ""; p.stderr.on("data", d => { s += d; const m = s.match(/ws:\/\/\S+/); if (m) ok(m[0]); }); p.on("exit", () => no(new Error("Chrome ended: " + s))); });
const base = new URL(address).host;
const tab = (await (await fetch(`http://${base}/json/list`)).json()).find(t => t.type === "page");
const ws = new WebSocket(tab.webSocketDebuggerUrl);
await new Promise(ok => ws.onopen = ok);
let n = 0; const waits = new Map(), events = [];
ws.onmessage = m => { const d = JSON.parse(m.data); if (d.id) { const w = waits.get(d.id); waits.delete(d.id); d.error ? w[1](new Error(d.error.message)) : w[0](d.result); } else for (const e of events.filter(e => e[0] === d.method)) e[1](d.params); };
const send = (method, params = {}) => new Promise((ok, no) => { waits.set(++n, [ok, no]); ws.send(JSON.stringify({ id: n, method, params })); });
const run = async s => { const r = await send("Runtime.evaluate", { expression: s, awaitPromise: true, returnByValue: true }); if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description ?? r.exceptionDetails.text); return r.result.value; };
await send("Page.enable");
const loaded = new Promise(ok => events.push(["Page.loadEventFired", ok]));
await send("Page.navigate", { url: `${pathToFileURL(join(here, "pictures.html"))}?shots=${encodeURIComponent(pathToFileURL(resolve(shots)) + "/")}` });
await loaded;
await send("Emulation.setDefaultBackgroundColorOverride", { color: { r: 0, g: 0, b: 0, a: 0 } });
try {
    for (const { name, w, h, scale = 1, moving, extra } of await run("list()")) {
        if (only.length ? !only.includes(name) : extra) continue;
        await send("Emulation.setDeviceMetricsOverride", { width: w, height: h, deviceScaleFactor: scale, mobile: false });
        await run(`show(${JSON.stringify(name)})`);
        const shoot = async to => writeFileSync(to, Buffer.from((await send("Page.captureScreenshot", { format: "png", optimizeForSpeed: !!moving })).data, "base64"));
        if (!moving) { await shoot(join(out, name + ".png")); console.log(name, w * scale, "x", h * scale); continue; }
        const frames = join(home, name); mkdirSync(frames);
        const count = Math.round(moving.seconds * moving.fps);
        let was = "";
        for (let i = 0; i < count; i++) { // A picture that stays the same is not drawn again
            await run(`at(${i / moving.fps})`);
            const now = await run("document.body.innerHTML"), to = join(frames, String(i).padStart(4, "0") + ".png");
            if (now === was) copyFileSync(join(frames, String(i - 1).padStart(4, "0") + ".png"), to); else await shoot(to);
            was = now;
        }
        execFileSync(process.env.FFMPEG ?? "ffmpeg", ["-y", "-loglevel", "error", "-framerate", String(moving.fps), "-i", join(frames, "%04d.png"), "-vf", `split[a][b];[a]palettegen=max_colors=${moving.colors ?? 160}:stats_mode=diff[p];[b][p]paletteuse=dither=${moving.dither ?? "bayer:bayer_scale=4"}:diff_mode=rectangle`, "-loop", "0", join(out, name + ".gif")]);
        console.log(name, count, "frames");
    }
} finally { await send("Browser.close").catch(() => { }); await new Promise(ok => p.exitCode !== null ? ok() : p.on("exit", ok)); try { rmSync(home, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 }); } catch { } }
