// The page in a real browser, with a pretend microphone and the PC's own code on the other side. Each test file has its own.
import { before, after } from 'node:test'
import { spawn } from 'node:child_process'
import { existsSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join, resolve } from 'node:path'
import { pc } from './pc.mjs'
import { serve } from './serve.mjs'

const exe = process.env.CHROME ?? ['C:/Program Files/Google/Chrome/Application/chrome.exe', '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome', '/usr/bin/google-chrome'].find(existsSync)
export const skip = !process.env.RAPTRA_TESTS ? 'RAPTRA_TESTS is not set' : !exe ? 'no Chrome' : false
export const wait = ms => new Promise(r => setTimeout(r, ms))
export let host, address, send
let server, chrome, home
export const errors = []

/** Something like speech: a voice that swells with every syllable. `file` is spoken once, after a second. */
function speech(file) {
  const rate = 48000, said = process.env.SPEECH ? new Int16Array(new Uint8Array(readFileSync(process.env.SPEECH)).buffer) : null, long = said ? said.length / 24000 : 1.8, all = new Int16Array(rate * 30)
  for (let i = 0; i < rate * long; i++) { const t = i / rate, f = 130 + 25 * Math.sin(t * 5); let y = 0; for (let k = 1; k < 18; k++) y += Math.sin(2 * Math.PI * f * k * t + k) / k; all[rate + i] = said ? said[i >> 1] : y * 5200 * Math.max(0, Math.sin(t * Math.PI * 4)) ** 0.7 }
  const b = Buffer.alloc(44 + all.length * 2)
  b.write('RIFF', 0); b.writeUInt32LE(b.length - 8, 4); b.write('WAVEfmt ', 8); b.writeUInt32LE(16, 16); b.writeUInt16LE(1, 20); b.writeUInt16LE(1, 22); b.writeUInt32LE(rate, 24); b.writeUInt32LE(rate * 2, 28); b.writeUInt16LE(2, 32); b.writeUInt16LE(16, 34); b.write('data', 36); b.writeUInt32LE(all.length * 2, 40)
  Buffer.from(all.buffer).copy(b, 44)
  writeFileSync(file, b)
}
async function browser() {
  home = mkdtempSync(join(tmpdir(), 'raptra-page-'))
  speech(join(home, 'speech.wav'))
  chrome = spawn(exe, ['--headless=new', '--remote-debugging-port=0', `--user-data-dir=${home}`, '--no-first-run', '--use-fake-ui-for-media-stream', '--use-fake-device-for-media-stream', `--use-file-for-fake-audio-capture=${join(home, 'speech.wav')}`, '--mute-audio', '--autoplay-policy=user-gesture-required', 'about:blank'], { stdio: ['ignore', 'ignore', 'pipe'] })
  const at = await new Promise((ok, no) => { let s = ''; chrome.stderr.on('data', d => { s += d; const m = /ws:\/\/\S+/.exec(s); if (m) ok(m[0]) }); chrome.on('exit', () => no(new Error(`Chrome ended: ${s}`))) })
  const tab = (await (await fetch(`http://${new URL(at).host}/json/list`)).json()).find(t => t.type === 'page'), ws = new WebSocket(tab.webSocketDebuggerUrl), waits = new Map()
  await new Promise(ok => { ws.onopen = ok })
  ws.onmessage = m => {
    const d = JSON.parse(m.data)
    if (d.id) { waits.get(d.id)(d); waits.delete(d.id) }
    else if (d.method === 'Runtime.exceptionThrown') errors.push(d.params.exceptionDetails.exception?.description ?? d.params.exceptionDetails.text)
    else if (d.method === 'Log.entryAdded' && d.params.entry.level === 'error') errors.push(`${d.params.entry.text} ${d.params.entry.url ?? ''}`)
    else if (d.method === 'Runtime.consoleAPICalled' && ['error', 'warning'].includes(d.params.type)) errors.push(d.params.args.map(a => a.value ?? a.description).join(' '))
  }
  let n = 0
  send = (method, params = {}) => new Promise((ok, no) => { waits.set(++n, d => d.error ? no(new Error(d.error.message)) : ok(d.result)); ws.send(JSON.stringify({ id: n, method, params })) })
  await Promise.all(['Runtime.enable', 'Log.enable', 'Page.enable'].map(m => send(m)))
  const [width, height] = (process.env.SIZE ?? '390x844').split('x').map(Number)
  await send('Emulation.setDeviceMetricsOverride', { width, height, deviceScaleFactor: 2, mobile: true })
  await send('Emulation.setTouchEmulationEnabled', { enabled: true })
}
/** In the page. */
export async function run(f, ...args) {
  const r = await send('Runtime.evaluate', { expression: `(${f})(...${JSON.stringify(args)})`, awaitPromise: true, returnByValue: true, userGesture: true })
  if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description ?? r.exceptionDetails.text)
  return r.result.value
}
export async function until(what, f, ms = 12_000) { for (const end = Date.now() + ms; ;) { const x = await f(); if (x) return x; if (Date.now() > end) throw new Error(`never: ${what}. On the screen:\n${await text()}\n${errors.join('\n')}`); await wait(40) } }
export const text = () => run(() => [...document.querySelectorAll('.page')].at(-1)?.innerText ?? '')
export const sees = (what, ms) => until(`${what}`, async () => what.exec(await text()), ms)
export const button = name => run(name => { const b = [...document.querySelectorAll('button')].filter(b => !b.closest('[inert]') && !b.disabled && (b.getAttribute('aria-label') === name || b.innerText.trim() === name)).at(-1); if (!b) return null; b.scrollIntoView({ block: 'nearest' }); const r = b.getBoundingClientRect(); return { x: r.x + r.width / 2, y: r.y + r.height / 2 } }, name)
/** With a finger, where the button is. */
export async function tap(name) {
  const p = await until(`a button “${name}”`, () => button(name), 5000)
  await send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [p] })
  await send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] })
  await wait(60)
}
export async function type(words) {
  await run(() => { const e = [...document.querySelectorAll('textarea')].at(-1); e.focus(); e.select() })
  await send('Input.insertText', { text: words })
  await wait(60)
}
/** A finger that stays down for a while, and what happens meanwhile. */
export async function press(name, meanwhile, ms) {
  const at = await until(`“${name}”`, () => run(name => { const b = [...document.querySelectorAll('button')].find(b => !b.closest('[inert]') && !b.disabled && b.getAttribute('aria-label') === name); if (!b) return null; b.scrollIntoView({ block: 'center' }); const r = b.getBoundingClientRect(); return { x: r.x + r.width / 2, y: r.y + r.height / 2 } }, name))
  const mouse = type => send('Input.dispatchMouseEvent', { type, ...at, button: 'left', buttons: type === 'mousePressed' ? 1 : 0, clickCount: 1 })
  await mouse('mousePressed')
  await meanwhile?.()
  await wait(ms)
  await mouse('mouseReleased')
}
export const enter = () => send('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Enter', code: 'Enter', windowsVirtualKeyCode: 13, text: '\r' })
/** What an iPhone's keyboard says when it names no key. */
export const onlyBreak = () => run(() => { document.activeElement.dispatchEvent(new InputEvent('beforeinput', { inputType: 'insertLineBreak', bubbles: true, cancelable: true })) })
export const shot = async name => { if (process.env.SHOTS) writeFileSync(join(process.env.SHOTS, `${name}.png`), Buffer.from((await send('Page.captureScreenshot', { format: 'png' })).data, 'base64')) }
export const tell = line => fetch(`${address}pc/do?${encodeURIComponent(line)}`), hears = words => fetch(`${address}pc/hears?${encodeURIComponent(words)}`)
export let hash

before(async () => {
  if (skip) return
  const port = 18900 + process.pid % 90 * 2
  ;[host] = await Promise.all([pc(port, { picture: resolve('assets/deck.png') }), browser()])
  server = await serve(port + 1, host)
  address = `http://localhost:${port + 1}/`
  hash = '#' + host.code.replace(/^raptra:\/\/pair\?/, '')
})
after(async () => {
  host?.end(); server?.close()
  if (chrome) { await Promise.race([send('Browser.close').catch(() => { }), wait(2000)]); chrome.kill(); await wait(300); try { rmSync(home, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 }) } catch { } }
})

/** Every file begins with this: a new phone is linked. */
export async function linked() {
  await send('Page.navigate', { url: address + hash })
  await tap('Link TEST-PC')
  await sees(/Linked · Shadow/, 20_000)
}
