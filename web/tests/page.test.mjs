// The whole app in a real browser, with a pretend microphone and the PC's own code on the other side.
// Run: RAPTRA_TESTS=<Raptra.Tests.exe> [CHROME=<path>] [SHOTS=<folder>] [SIZE=390x844] node --test web/tests/page.test.mjs
import { test, before, after } from 'node:test'
import assert from 'node:assert/strict'
import { spawn } from 'node:child_process'
import { existsSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join, resolve } from 'node:path'
import { pc } from './pc.mjs'
import { serve } from './serve.mjs'

const exe = process.env.CHROME ?? ['C:/Program Files/Google/Chrome/Application/chrome.exe', '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome', '/usr/bin/google-chrome'].find(existsSync)
const skip = !process.env.RAPTRA_TESTS ? 'RAPTRA_TESTS is not set' : !exe ? 'no Chrome' : false
const wait = ms => new Promise(r => setTimeout(r, ms))
let host, server, chrome, home, send, address
const errors = []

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
async function run(f, ...args) {
  const r = await send('Runtime.evaluate', { expression: `(${f})(...${JSON.stringify(args)})`, awaitPromise: true, returnByValue: true, userGesture: true })
  if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description ?? r.exceptionDetails.text)
  return r.result.value
}
async function until(what, f, ms = 12_000) { for (const end = Date.now() + ms; ;) { const x = await f(); if (x) return x; if (Date.now() > end) throw new Error(`never: ${what}. On the screen:\n${await text()}\n${errors.join('\n')}`); await wait(40) } }
const text = () => run(() => [...document.querySelectorAll('.page')].at(-1)?.innerText ?? '')
const sees = (what, ms) => until(`${what}`, async () => what.exec(await text()), ms)
const button = name => run(name => { const b = [...document.querySelectorAll('button')].filter(b => !b.closest('[inert]') && !b.disabled && (b.getAttribute('aria-label') === name || b.innerText.trim() === name)).at(-1); if (!b) return null; b.scrollIntoView({ block: 'nearest' }); const r = b.getBoundingClientRect(); return { x: r.x + r.width / 2, y: r.y + r.height / 2 } }, name)
/** With a finger, where the button is. */
async function tap(name) {
  const p = await until(`a button “${name}”`, () => button(name), 5000)
  await send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [p] })
  await send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] })
  await wait(60)
}
async function type(words) {
  await run(() => { const e = [...document.querySelectorAll('textarea')].at(-1); e.focus(); e.select() })
  await send('Input.insertText', { text: words })
  await wait(60)
}
const enter = () => send('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Enter', code: 'Enter', windowsVirtualKeyCode: 13, text: '\r' })
/** What an iPhone's keyboard says when it names no key. */
const onlyBreak = () => run(() => { document.activeElement.dispatchEvent(new InputEvent('beforeinput', { inputType: 'insertLineBreak', bubbles: true, cancelable: true })) })
const shot = async name => { if (process.env.SHOTS) writeFileSync(join(process.env.SHOTS, `${name}.png`), Buffer.from((await send('Page.captureScreenshot', { format: 'png' })).data, 'base64')) }
const tell = line => fetch(`${address}pc/do?${encodeURIComponent(line)}`), hears = words => fetch(`${address}pc/hears?${encodeURIComponent(words)}`)
let hash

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

test('linking: the code in the address, the same digits, and nothing of it left', { skip }, async () => {
  await send('Page.navigate', { url: address + hash })
  await tap('Link TEST-PC')
  const digits = (await sees(/Allow it on TEST-PC\s+(\d)\s+(\d)\s+(\d)\s+(\d)/)).slice(1).join('')
  await shot('digits')
  assert.match(await host.says(/Asking \w.* \d{4}/), new RegExp(digits))
  await sees(/Linked · Shadow/)
  assert.equal(await run(() => location.hash), '')
  // Not even this page can read the secret it keeps.
  assert.deepEqual(await run(async () => { const k = (await new Promise(ok => { const r = indexedDB.open('raptra', 1); r.onsuccess = () => { const q = r.result.transaction('pc').objectStore('pc').get('pc'); q.onsuccess = () => { r.result.close(); ok(q.result) } } })); return [k.mac.extractable, k.prk.extractable, Object.keys(k).sort().join()] }), [false, false, 'id,mac,name,prk,relays'])
})

test('typing an order, and the question before something risky', { skip }, async () => {
  await type('delete my account')
  await enter()
  await sees(/RAPTRA ASKS[\s\S]*Press “Delete account”[\s\S]*Do it now/)
  await shot('question')
  await tap('Do it now')
  await host.says(/answered True/)
  await sees(/STRUCK[\s\S]*20:40/)
  await shot('answer')
  await tap('Clear')
  await sees(/Strike again/i)
})

test('an order that is spoken', { skip }, async () => {
  await hears('?whole to my own')
  await tap('Talk')
  await sees(/Listening/)
  await wait(1500)
  await shot('listening')
  // It notices by itself that the user has finished. Not sure: the words come into the field first.
  await sees(/Is this right\? Then send it\./)
  assert.equal(await run(() => document.querySelector('textarea').value), 'whole to my own')
  const [, long, loud] = /an order of ([\d.]+) s, loudness (\d+)/.exec(await host.says(/an order of/))
  assert.ok(long > 1.5 && long < 6 && loud > 300, `${long} s, loudness ${loud}`)
  await type('')
  await run(() => { const e = document.querySelector('textarea'); e.value = ''; e.dispatchEvent(new Event('input', { bubbles: true })) })
  host.forget()
  await hears('what is on the screen')
  await tap('Talk')
  await sees(/STRUCK[\s\S]*what is on the screen/i)
  assert.equal(await run(() => document.querySelector('textarea').value), '')
  // Never mind
  host.forget()
  await tap('Talk')
  await sees(/Listening/)
  await tap('Cancel')
  await host.says(/"drop":true/)
})

test('the live view: the picture, a talk, and a question in it', { skip }, async () => {
  await tap('Live: see the PC and talk')
  await until('the picture', () => run(() => { const c = document.querySelector('.monitor canvas'), g = c.getContext('2d').getImageData(0, c.height / 2 | 0, c.width, 1).data; return new Set(g).size > 20 }))
  await until('the model', () => run(() => raptra.live.live))
  const [, , long, loud] = /heard (\d+): ([\d.]+) s, loudness (\d+)/.exec(await host.says(/heard \d+: /, 20_000))
  assert.ok(long > 1.2 && long < 6 && loud > 300, `${long} s, loudness ${loud}`)
  await tell('it The biggest order this month is 4 200 euros.')
  await sees(/The biggest order this month/)
  await shot('live')
  const voice = join(host.cwd, 'voice.pcm')
  writeFileSync(voice, new Uint8Array(Int16Array.from({ length: 24000 * 3 }, (_, i) => 5000 * Math.sin(i / 8)).buffer))
  await tell(`say ${voice}`)
  await sees(/Talk or tap to interrupt/)
  await tap('Interrupt')
  await host.says(/a tap: silence/)
  await sees(/Just talk, or type/)
  await tell('ask')
  await sees(/RAPTRA ASKS/)
  await shot('live-question')
  await tap('No')
  await until('no question any more', async () => !/RAPTRA ASKS/.test(await text()))
  await host.says(/"t":"answer".*"yes":false/)
  await type('and this in writing')
  await onlyBreak()
  await sees(/You wrote: and this in writing/)
  await tap('Close the microphone')
  await sees(/It does not hear you/)
  await tap('End the talk')
  await sees(/Tap the microphone to talk with/)
  await host.says(/talk is over/)
  await tap('Close')
  await sees(/Linked · /)
  await host.says(/live is over/)
})

test('opened again: still linked, without any code', { skip }, async () => {
  await send('Page.navigate', { url: address })
  await wait(300)
  await sees(/Linked · /)
  // The old code in the address of the home screen changes nothing.
  await send('Page.navigate', { url: address + '?home' + hash })
  await sees(/Linked · /)
})

test('apps, the seal and the settings', { skip }, async () => {
  await tap('Add apps')
  const first = await until('the list', () => run(() => document.querySelector('button.app > span.grow')?.textContent.trim()), 15_000)
  await run(() => document.querySelector('button.app').click())
  await tap('Done')
  await until('its picture', () => run(() => document.querySelector('.plate img')?.naturalWidth > 20))
  await tap(`Open ${first}`)
  await host.says(/would open/)
  await tap('Lock display, keyboard and mouse')
  await sees(/Sealed/)
  await tap('Unlock')
  await sees(/Seal the PC/)
  await tap('Settings')
  await sees(/Live agent/)
  await tap('Cut the link')
  await tap('Really cut the link?')
  await sees(/Link your PC/i)
  await host.says(/"t":"leave"/)
  assert.equal(await run(async () => (await indexedDB.databases()).length && await new Promise(ok => { const r = indexedDB.open('raptra', 1); r.onsuccess = () => { const q = r.result.transaction('pc').objectStore('pc').count(); q.onsuccess = () => { r.result.close(); ok(q.result) } } })), 0)
})

test('nothing went wrong on the way', { skip }, () => assert.deepEqual(errors, []))
