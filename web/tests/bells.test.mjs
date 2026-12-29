// "Tell me when it is done" in a real browser: the card, the bell, and the message that a closed page gets. The phone maker's
// push service is played by this test: it takes what the PC sends there, and reads it with the keys of the pretend phone.
// Run: RAPTRA_TESTS=<Raptra.Tests.exe> [CHROME=<path>] node --test web/tests/bells.test.mjs
import { after, test } from 'node:test'
import assert from 'node:assert/strict'
import { createDecipheriv, createECDH, createPublicKey, hkdfSync, randomBytes, verify } from 'node:crypto'
import { readFileSync } from 'node:fs'
import { createServer } from 'node:http'
import { runInNewContext } from 'node:vm'
import { enter, errors, host, linked, run, sees, send, shot, skip, tap, tell, text, type, until, wait } from './browser.mjs'

process.env.HOST_PUSH = '1'
const phone = createECDH('prime256v1'), auth = randomBytes(16), got = []
phone.generateKeys()
const maker = createServer((q, a) => { const all = []; q.on('data', d => all.push(d)).on('end', () => { got.push({ headers: q.headers, body: Buffer.concat(all), url: q.url }); a.writeHead(201); a.end() }) })
await new Promise(ok => maker.listen(0, '127.0.0.1', ok))
after(() => maker.close())

/** RFC 8291, from the side of the phone. */
function open(body) {
  const salt = body.subarray(0, 16), from = body.subarray(21, 21 + body[20]), sealed = body.subarray(21 + body[20])
  const ikm = Buffer.from(hkdfSync('sha256', phone.computeSecret(from), auth, Buffer.concat([Buffer.from('WebPush: info\0'), phone.getPublicKey(), from]), 32))
  const d = createDecipheriv('aes-128-gcm', Buffer.from(hkdfSync('sha256', ikm, salt, 'Content-Encoding: aes128gcm\0', 16)), Buffer.from(hkdfSync('sha256', ikm, salt, 'Content-Encoding: nonce\0', 12)))
  d.setAuthTag(sealed.subarray(-16))
  const plain = Buffer.concat([d.update(sealed.subarray(0, -16)), d.final()])
  return JSON.parse(plain.subarray(0, plain.lastIndexOf(2)).toString())
}

test('linked', { skip }, async () => {
  await send('Page.addScriptToEvaluateOnNewDocument', { source: `{
    const raw = s => Uint8Array.from(atob(s), c => c.charCodeAt(0)).buffer
    let sub = null, may = 'default'
    try { may = localStorage.getItem('test-may') ?? may } catch { }
    globalThis.pushed = { asked: 0, ended: 0 }
    const pushManager = { getSubscription: async () => sub, subscribe: async o => { pushed.key = o.applicationServerKey.length; pushed.seen = o.userVisibleOnly; return sub = { endpoint: 'http://127.0.0.1:${maker.address().port}/send/abc', options: { applicationServerKey: o.applicationServerKey.buffer },
      getKey: n => raw(n === 'auth' ? '${auth.toString('base64')}' : '${phone.getPublicKey('base64')}'), unsubscribe: async () => { pushed.ended++; sub = null; return true } } } }
    Object.defineProperty(navigator, 'serviceWorker', { value: { ready: Promise.resolve({ pushManager }), getRegistration: async () => ({ pushManager }), register: async () => ({}) } })
    globalThis.PushManager = class {}
    globalThis.Notification = class { static get permission() { return may } static async requestPermission() { pushed.asked++; localStorage.setItem('test-may', 'granted'); return may = 'granted' } }
  }` })
  await linked()
})

test('the PC keeps watch, and the page says for what', { skip }, async () => {
  await type('tell me when the download is finished')
  await enter()
  await sees(/KEEPING WATCH\s+the download is finished/i)
  await tell('sees 43 percent')
  await sees(/43 percent/)
  await shot('watch')
})

test('messages are asked for with a tap, and only once', { skip }, async () => {
  assert.equal(await run(() => pushed.asked), 0, 'nothing is asked without a tap')
  host.forget()
  await tap('Also tell me while Raptra is closed')
  await host.says(/takes messages at http:\/\/127\.0\.0\.1/)
  assert.deepEqual(await run(() => [pushed.asked, pushed.key, pushed.seen]), [1, 65, true])
  await sees(/You can close Raptra/)
})

test('it happens: a bell, once, that can be put away', { skip }, async () => {
  host.forget()
  await tell('happens The download is finished: film.mp4')
  await sees(/WHAT YOU WAITED FOR[\s\S]*The download is finished: film\.mp4/i)
  await host.says(/bellgot/)
  assert.doesNotMatch(await text(), /KEEPING WATCH/i)
  await shot('bell')
  await wait(9000) // it would come again by now, and the message to a closed phone would be out
  assert.equal(got.length, 0, 'no message to a phone that heard the bell')
  assert.equal(host.all.filter(x => /bellgot/.test(x)).length, 1)
  assert.equal((await text()).split('film.mp4').length, 2, 'one card')
  await tap('Put it away')
  await until('no card', async () => !/film\.mp4/.test(await text()))
})

test('while the page is closed a message comes, that only this phone can read', { skip }, async () => {
  await type('tell me when the export is done')
  await enter()
  await sees(/the export is done/)
  await send('Page.navigate', { url: 'about:blank' })
  await wait(1500)
  await tell('happens The export is done')
  await until('a message', async () => got.length > 0, 90_000)
  const { headers, body } = got[0], b = open(body)
  assert.equal(b.text, 'The export is done')
  assert.equal(b.t, 'bell')
  assert.equal(headers['content-encoding'], 'aes128gcm')
  assert.ok(!body.includes('export'), 'the push service reads nothing')
  // And it is the PC that this phone allowed
  const [, token, key] = /^vapid t=([\w.-]+), ?k=([\w-]+)$/.exec(headers.authorization), [h, c, s] = token.split('.'), raw = Buffer.from(key, 'base64url')
  const pub = createPublicKey({ key: { kty: 'EC', crv: 'P-256', x: raw.subarray(1, 33).toString('base64url'), y: raw.subarray(33).toString('base64url') }, format: 'jwk' })
  assert.ok(verify('sha256', Buffer.from(`${h}.${c}`), { key: pub, dsaEncoding: 'ieee-p1363' }, Buffer.from(s, 'base64url')))
  assert.equal(JSON.parse(Buffer.from(c, 'base64url')).aud, `http://127.0.0.1:${maker.address().port}`)
})

test('opened again, the bell is there, too, and the watch can be ended', { skip }, async () => {
  const { address } = await import('./browser.mjs')
  await send('Page.navigate', { url: address })
  await sees(/WHAT YOU WAITED FOR[\s\S]*The export is done/i, 30_000)
  await type('keep an eye on the price and tell me if it changes')
  await enter()
  await sees(/KEEPING WATCH/i)
  await run(() => document.querySelector('[aria-label^="Stop keeping watch"]').click())
  await until('nothing is watched', async () => !/KEEPING WATCH/i.test(await text()))
})

test('messages can be switched off again', { skip }, async () => {
  await tap('Settings')
  await sees(/WHILE RAPTRA IS CLOSED/i)
  await shot('bells-settings')
  host.forget()
  const flip = () => run(() => [...document.querySelectorAll('.choice')].find(b => b.innerText.startsWith('Messages')).click())
  await flip()
  await host.says(/takes no messages/)
  await until('ended', () => run(() => pushed.ended === 1))
  await flip()
  await host.says(/takes messages at/)
})

test('the kept worker shows what comes, whatever it is', async () => {
  const on = {}, shown = [], opened = []
  runInNewContext(readFileSync('web/sw.js', 'utf8'), { addEventListener: (n, f) => { on[n] = f }, registration: { showNotification: async (t, o) => { shown.push([t, o.body, o.tag]) } }, clients: { matchAll: async () => [], openWindow: async u => { opened.push(u) } }, Date, Promise })
  const push = async data => { let p; on.push({ data, waitUntil: x => { p = x } }); await p }
  await push({ json: () => ({ t: 'bell', id: 'x1', title: 'Timer', text: 'Tea is ready' }) })
  await push(null)
  await push({ json: () => { throw new Error('no JSON') } })
  await push({ json: () => ({ title: { a: 1 }, text: 'y'.repeat(900) }) })
  assert.deepEqual(shown.slice(0, 3), [['Timer', 'Tea is ready', 'x1'], ['Raptra', 'Your PC has something for you.', 'raptra'], ['Raptra', 'Your PC has something for you.', 'raptra']])
  assert.deepEqual([shown[3][0], shown[3][1].length], ['Raptra', 400])
  let closed = 0, p
  on.notificationclick({ notification: { close: () => closed++ }, waitUntil: x => { p = x } })
  await p
  assert.deepEqual([closed, ...opened], [1, './'])
})

test('no errors on the way', { skip }, () => assert.deepEqual(errors, []))
