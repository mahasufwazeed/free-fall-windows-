// The app in Safari on a simulated iPhone, with the PC's own code on the other side. Only on a Mac with Xcode.
// Run: RAPTRA_TESTS=<Raptra.Mac.Tests> [IPHONE="iPhone 16"] [IPHONE_ID=<udid>] [SHOTS=<folder>] node --test web/tests/iphone.test.mjs
import { test, before, after } from 'node:test'
import assert from 'node:assert/strict'
import { execFileSync, spawn } from 'node:child_process'
import { join, resolve } from 'node:path'
import { pc } from './pc.mjs'
import { serve } from './serve.mjs'

const skip = !process.env.RAPTRA_TESTS ? 'RAPTRA_TESTS is not set' : process.platform !== 'darwin' ? 'no Mac' : false
const wait = ms => new Promise(r => setTimeout(r, ms))
const simctl = (...args) => execFileSync('xcrun', ['simctl', ...args], { encoding: 'utf8', timeout: 1_500_000 })
const DRIVER = 'http://localhost:4790', ELEMENT = 'element-6066-11e4-a52e-4f735466cecf'
let host, server, driver, session, phone, address, hash

async function ask(method, path, body) {
  const r = await fetch(DRIVER + path, { method, headers: { 'content-type': 'application/json' }, body: body ? JSON.stringify(body) : undefined, signal: AbortSignal.timeout(200_000) })
  const { value } = await r.json()
  if (!r.ok) throw new Error(`${value?.error}: ${value?.message}`)
  return value
}
const go = url => ask('POST', `/session/${session}/url`, { url })
const run = (f, ...args) => ask('POST', `/session/${session}/execute/sync`, { script: `return (${f})(...arguments)`, args })
const later = (f, ...args) => ask('POST', `/session/${session}/execute/async`, { script: `const done = arguments[arguments.length - 1]; (${f})(...[...arguments].slice(0, -1)).then(done, e => done('failed: ' + e))`, args })
const text = () => run(() => [...document.querySelectorAll('.page')].at(-1)?.innerText ?? '')
const errors = () => run(() => (window.seen ?? []).join('\n'))
async function until(what, f, ms = 20_000) { for (const end = Date.now() + ms; ;) { const x = await f(); if (x) return x; if (Date.now() > end) throw new Error(`never: ${what}. On the screen:\n${await text()}\nThe page:\n${await errors()}\nThe PC:\n${(host?.all ?? []).filter(l => !l.startsWith('CODE ')).slice(-8).join('\n')}`); await wait(150) } }
const sees = (what, ms) => until(`${what}`, async () => what.exec(await text()), ms)
/** Apple's driver brings neither taps nor letters to a page in the simulator, not even to a plain one. So both are made inside the page here,
 *  and ios/RaptraUITests does them with a finger and the iPhone's keyboard. */
const listen = () => run(() => { if (!window.seen) { window.seen = []; addEventListener('error', e => seen.push(`error: ${e.message}`)); addEventListener('unhandledrejection', e => seen.push(`rejected: ${e.reason?.message ?? e.reason}`)) } })
async function tap(name) {
  await listen()
  const b = await until(`a button “${name}”`, () => run(name => [...document.querySelectorAll('button')].filter(b => !b.closest('[inert]') && !b.disabled && (b.getAttribute('aria-label') === name || b.innerText.trim() === name)).at(-1) ?? null, name))
  await run(b => b.click(), b)
  await wait(200)
}
async function type(words) {
  await run(words => { const e = [...document.querySelectorAll('textarea')].at(-1); e.focus(); e.value = words; e.dispatchEvent(new InputEvent('input', { bubbles: true, inputType: 'insertText' })) }, words)
  await tap('Send')
}
const shot = name => { if (process.env.SHOTS) simctl('io', phone.udid, 'screenshot', join(process.env.SHOTS, `iphone-${name}.png`)) }

before(async () => {
  if (skip) return
  const all = Object.entries(JSON.parse(simctl('list', 'devices', 'available', '-j')).devices).filter(([k]) => k.includes('iOS')).flatMap(([k, d]) => d.map(x => ({ ...x, ios: k.split('.').at(-1) })))
  phone = all.find(d => d.udid === process.env.IPHONE_ID) ?? all.filter(d => process.env.IPHONE ? d.name === process.env.IPHONE : /^iPhone \d+$/.test(d.name)).at(-1) ?? all.find(d => d.name.startsWith('iPhone'))
  console.log(`${phone.name}, ${phone.ios}`)
  if (phone.state !== 'Booted') simctl('boot', phone.udid)
  simctl('bootstatus', phone.udid, '-b')
  try { execFileSync('open', ['-a', 'Simulator', '--args', '-CurrentDeviceUDID', phone.udid]) } catch (e) { console.log(`no window for the simulator: ${e.message}`) }
  driver = spawn('/usr/bin/safaridriver', ['-p', '4790'], { stdio: 'inherit' })
  driver.on('exit', c => console.log(`safaridriver ended: ${c}`))
  const port = 18700 + process.pid % 90 * 2
  server = await serve(port + 1)
  address = `http://localhost:${port + 1}/`
  for (let i = 0; i < 120; i++) { try { await ask('GET', '/status'); break } catch (e) { if (i === 119) throw e; await wait(500) } }
  // Safari's first start takes longer than its driver waits, so it is opened before, and asked more than once.
  try { simctl('openurl', phone.udid, address); await wait(20_000); shot('safari') } catch (e) { console.log(`opening Safari: ${e.message}`) }
  for (let i = 1; !session; i++) try { session = (await ask('POST', '/session', { capabilities: { alwaysMatch: { browserName: 'safari', platformName: 'iOS', 'safari:useSimulator': true, 'safari:deviceUDID': phone.udid } } })).sessionId } catch (e) { console.log(`try ${i}: ${e.message}`); if (i === 6) throw e; await wait(5000) }
}, { timeout: 1_900_000 })
after(async () => {
  host?.end(); server?.close()
  if (session) await ask('DELETE', `/session/${session}`).catch(() => { })
  driver?.kill()
})

test('linking: the code in the address, and the same digits', { skip }, async () => {
  // Start the five-minute pairing window after Safari and Simulator have warmed up.
  host = await pc(Number(new URL(address).port) - 1, { picture: resolve('assets/deck.png') })
  hash = '#' + host.code.replace(/^raptra:\/\/pair\?/, '')
  await go(address + hash)
  await wait(1500)
  shot('first')
  // In Safari it first asks to be put on the home screen. The simulator's driver cannot leave Safari, so it is linked here.
  await sees(/to the home screen/i)
  await tap('Link it here in Safari instead')
  const digits = (await sees(/Allow it on TEST-PC\s+(\d)\s+(\d)\s+(\d)\s+(\d)/)).slice(1).join('')
  shot('digits')
  assert.match(await host.says(/Asking \w.* \d{4}/), new RegExp(digits))
  await sees(/Linked · Shadow/)
  shot('linked')
  assert.equal(await run(() => location.hash), '')
})

test('typing an order, and the question before something risky', { skip }, async () => {
  await type('delete my account')
  await sees(/RAPTRA ASKS[\s\S]*Press “Delete account”[\s\S]*Do it now/)
  shot('question')
  await tap('Do it now')
  await host.says(/answered True/)
  await sees(/STRUCK[\s\S]*20:40/)
  shot('answer')
})

test('opened again: still linked, without any code', { skip }, async () => {
  await go(address)
  await sees(/Linked · /)
})

test('its loudspeaker can play, and it can hear, as far as this phone says', { skip }, async () => {
  const has = await run(() => ({ secure: isSecureContext, crypto: !!crypto.subtle, worklet: 'audioWorklet' in (window.AudioContext ?? {}).prototype, microphone: !!navigator.mediaDevices?.getUserMedia, voices: speechSynthesis.getVoices().length, agent: navigator.userAgent }))
  console.log(has)
  assert.ok(has.crypto && has.worklet && has.microphone)
})

test('the PC on the phone, live', { skip }, async () => {
  await tap('Live: see the PC and talk')
  await wait(2500)
  console.log(`the picture: ${await run(() => { const c = document.querySelector('.monitor canvas'); return c && c.width + '×' + c.height })}`)
  shot('live')
  // On a Mac the PC of the test shows a page full of text: light, with dark words, and a square that is blue.
  await until('the picture', () => run(() => { const c = document.querySelector('.monitor canvas'); if (!c?.height) return false; const g = c.getContext('2d').getImageData(0, 0, c.width, c.height).data; let light = 0, dark = 0, colour = 0; for (let i = 0; i < g.length; i += 4 * 37) { if (g[i] > 200 && g[i + 2] > 200) light++; else if (Math.max(g[i], g[i + 1], g[i + 2]) < 110) dark++; else if (Math.abs(g[i] - g[i + 2]) > 80) colour++ } return light > 100 && dark > 100 && colour > 5 }))
  await tap('Close')
  await sees(/Linked · /)
})

test('apps, the seal and the settings', { skip }, async () => {
  await tap('Add apps')
  const first = await until('the list', () => run(() => document.querySelector('button.app > span.grow')?.textContent.trim()), 25_000)
  shot('apps')
  await run(() => document.querySelector('button.app').click())
  await until('selected app', () => run(() => document.querySelector('button.app')?.getAttribute('aria-checked') === 'true'))
  await tap('Done')
  await tap(`Open ${first}`)
  await host.says(/would open/)
  await tap('Lock display, keyboard and mouse')
  await sees(/Sealed/)
  shot('sealed')
  await tap('Unlock')
  await sees(/Seal the PC/)
  await tap('Settings')
  await sees(/Live agent/)
  shot('settings')
  await tap('Cut the link')
  await tap('Really cut the link?')
  await sees(/Link your PC/i)
  await host.says(/"t":"leave"/)
  assert.equal(await later(async () => { const r = indexedDB.open('raptra', 1); return new Promise(ok => { r.onsuccess = () => { const q = r.result.transaction('pc').objectStore('pc').count(); q.onsuccess = () => ok(q.result) } }) }), 0)
})
