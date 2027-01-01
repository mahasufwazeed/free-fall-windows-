// The parts that need nobody else. Run: node --test web/tests/parts.test.mjs
import { test } from 'node:test'
import assert from 'node:assert/strict'
import * as wire from '../js/wire.js'
import * as sound from '../js/sound.js'
import { readFileSync } from 'node:fs'
import { pieces } from '../js/film.js'
import { Replies, speakable } from '../js/replies.js'
import { fine } from '../js/sound.js'
import { Tongue } from '../js/tongue.js'

const known = Uint8Array.from({ length: 32 }, (_, i) => i)
const unhex = s => Uint8Array.from(s.match(/../g), x => parseInt(x, 16))

test('keys as in the standard: RFC 5869, the first example', async () => assert.equal(wire.hex(await wire.derive(new Uint8Array(22).fill(11), unhex('000102030405060708090a0b0c'), unhex('f0f1f2f3f4f5f6f7f8f9'), 42)),
  '3cb25f25faacd57a90434f64d0362f2a2d2d0a90cf1a5a4c5db02d56ecc4c5bf34007208d5b887185865'))

test('the same topics as the PC and Android', async () => {
  const s = await wire.Secret.of(known)
  assert.equal(await s.topic('pc'), 'freefall/6bf05ac20326c3192aeae4bc47eb1365')
  assert.equal(await s.topic('phone'), 'freefall/6be281be44885f9a7603a69ece173c7b')
  assert.equal(s.mac.extractable || s.prk.extractable, false, 'nobody can read the secret out again')
})

test('nothing opens twice, changed, or when it is its own', async () => {
  const a = new Uint8Array(32).fill(1), b = new Uint8Array(32).fill(2), name = new Uint8Array(8)
  const phone = await wire.Session.of(name, a, b), pc = await wire.Session.of(name, b, a), all = []
  for (let i = 0; i < 70; i++) all.push(await phone.pack(Uint8Array.of(i)))
  assert.deepEqual(await pc.unpack(all[5]), Uint8Array.of(5))
  assert.equal(await pc.unpack(all[5]), null)
  assert.ok(await pc.unpack(all[2]))
  const bad = all[9].slice(); bad[20]++
  assert.equal(await pc.unpack(bad), null)
  assert.ok(await pc.unpack(all[9]))
  assert.ok(await pc.unpack(all[69]))
  assert.ok(await pc.unpack(all[3]), 'far behind, as a piece of a file is')
  assert.equal(await pc.unpack(all[3]), null)
  assert.equal(await phone.unpack(all[10]), null, 'its own')
  assert.equal(await pc.unpack(new Uint8Array(3)), null)
  const twice = await Promise.all([pc.unpack(all[60]), pc.unpack(all[60])])
  assert.equal(twice.filter(Boolean).length, 1, 'both relays bring it at the same moment')
  for (let i = 0; i < 1100; i++) await phone.pack(Uint8Array.of(1))
  assert.ok(await pc.unpack(await phone.pack(Uint8Array.of(9))))
  assert.equal(await pc.unpack(all[4]), null, 'too old')
})

test('codes', () => {
  const s = Buffer.from(known).toString('base64url')
  for (const from of ['raptra://pair?', 'https://example.github.io/raptra/#']) {
    const c = wire.readCode(` ${from}s=${s}&n=B%C3%BCro%20PC&r=me%3Ap%2540ss%40relay.example.com `)
    assert.equal(c.name, 'Büro PC')
    assert.deepEqual(c.secret, known)
    const [r] = wire.relays(c.relays)
    assert.deepEqual([r.host, r.user, r.password], ['relay.example.com', 'me', 'p@ss'])
  }
  for (const no of ['https://example.com', 'raptra://pair?s=abc&n=x', '', '#s=%%%']) assert.equal(wire.readCode(no), null, no)
})

test('relays: the doors for a web page', () => {
  assert.deepEqual(wire.relays('').map(r => r.doors[0]), ['wss://broker.emqx.io:8084/mqtt', 'wss://broker.hivemq.com:8884/mqtt'])
  assert.deepEqual(wire.relays('broker.emqx.io:8883').map(r => r.host), ['broker.emqx.io'])
  assert.equal(wire.relays('wss://me.example.com:9443/x')[0].doors[0], 'wss://me.example.com:9443/x')
  assert.ok(wire.relays('home.example.com:8883')[0].doors.every(d => d.startsWith('wss://home.example.com')))
  assert.deepEqual(wire.spare('').map(r => [r.doors, r.user, r.password]), [[['wss://public.cloud.shiftr.io/mqtt'], 'public', 'public'], [['wss://demo.tbmq.io/mqtt'], 'demo', undefined]])
  assert.deepEqual(wire.spare('home.example.com:8883'), [], 'never beside a relay of one’s own')
})

test('a network that lets only web pages through: they meet at the other relays', async () => {
  const real = globalThis.WebSocket, asked = []
  // Swallows what goes to other ports, as such networks do, and answers as a relay on 443.
  globalThis.WebSocket = class {
    constructor(url) { asked.push(url); if (new URL(url).port === '') setTimeout(() => this.onopen?.(), 5) }
    send(p) { const k = p[0] >> 4; const a = k === 1 ? [0x20, 2, 0, 0] : k === 8 ? [0x90, 3, 0, 1, 0] : null; if (k === 3) this.constructor.said++; if (a) setTimeout(() => this.onmessage?.({ data: new Uint8Array(a).buffer }), 5) }
    close() { }
    static said = 0
  }
  const lines = [], link = new wire.Link({ secret: await wire.Secret.of(known), relays: '' }, 'a phone', { line: l => lines.push(l) })
  try {
    await new Promise(r => setTimeout(r, 3000))
    assert.ok(asked.length && asked.every(u => new URL(u).port !== ''), 'at first only the usual ones')
    await new Promise(r => setTimeout(r, 2500))
    assert.deepEqual(link.relays.filter(r => r.up).map(r => r.host), ['public.cloud.shiftr.io', 'demo.tbmq.io'])
    assert.ok(globalThis.WebSocket.said >= 2, 'and says hello there')
    assert.ok(!lines.includes('nonet'))
  } finally { await link.end(); await new Promise(r => setTimeout(r, 350)); globalThis.WebSocket = real }
})

/** Made by the PC's own code, see Found.cs there. */
const note = unhex('04574ceee6c88e46088eef5979c1cf313fed56f09c791dd75baf2823c4dd0119f13ac68e13f2249945cf33579ad5ce6b677a3c4ac6f4f788ee8cde1979d77960db4d1a17067a23efa71fbf92e8c5ca062cd0bbaa6f17fafd8f12a251ea28f8e87b')

test('the last word of the PC: only this phone reads it, and then says so soon', async () => {
  const s = await wire.Secret.of(known), other = await wire.Secret.of(new Uint8Array(32))
  assert.deepEqual(await wire.readNote(s, note), { v: 1, why: 'off', at: 1798772914801, starts: true, hotspot: false })
  for (const [who, p] of [[other, note], [s, note.slice(0, 20)], [s, new Uint8Array(0)], [s, Uint8Array.from(note, (b, i) => i === 40 ? b ^ 1 : b)]]) assert.equal(await wire.readNote(who, p), null)
  const real = globalThis.WebSocket
  // A relay that keeps the note, and gives it before its yes.
  globalThis.WebSocket = class {
    constructor() { setTimeout(() => this.onopen?.(), 5) }
    send(p) {
      const k = p[0] >> 4, say = b => setTimeout(() => this.onmessage?.({ data: Uint8Array.from(b).buffer }), 5)
      if (k === 1) say([0x20, 2, 0, 0])
      if (k === 8) { const topic = p.slice(4, p.length - 1), n = topic.length + note.length; say([0x31, n & 127 | 128, n >> 7, ...topic, ...note]); say([0x90, 3, 0, 1, 0]) }
    }
    close() { }
  }
  const lines = [], words = [], link = new wire.Link({ secret: s, relays: 'wss://one.test/mqtt' }, 'a phone', { line: l => lines.push(l), word: w => words.push(w.why) })
  try {
    await new Promise(r => setTimeout(r, 4000))
    assert.deepEqual([lines.at(-1), words], ['silent', ['off']])
  } finally { await link.end(); await new Promise(r => setTimeout(r, 350)); globalThis.WebSocket = real }
})

test('what the phone says when nobody answers: the same as the Android app', () => {
  const now = 1798790000000, two = n => `${n}`.padStart(2, '0'), clock = t => `${two(new Date(t).getHours())}:${two(new Date(t).getMinutes())}`
  const says = (why, ago, more = {}) => wire.says({ why, at: now - ago, starts: false, hotspot: false, ...more }, now), t = clock(now - 60_000)
  assert.equal(says('off', 60_000, { starts: true }), `Your PC was shut down or restarted at ${t}. Sign in there, and it links by itself.`)
  assert.equal(says('off', 60_000), `Your PC was shut down or restarted at ${t}. Sign in and open Raptra there, and it links by itself.`)
  assert.equal(says('sleep', 60_000, { mac: true }), `Your Mac went to sleep at ${t}. Wake it up, and it links by itself.`)
  assert.equal(says('quit', 60_000), `Raptra was closed there at ${t}. Open it again, and it links by itself.`)
  assert.equal(says('update', 60_000), 'Raptra is being updated there. That takes a minute or two.')
  assert.equal(says('on', 60_000), 'Your PC is on, but its answer does not come through. Raptra keeps trying.')
  assert.equal(says('on', 900_000), `Your PC has been out of reach since about ${clock(now - 900_000)}: asleep, switched off or without internet.`)
  assert.ok(says('on', 900_000, { hotspot: true }).endsWith("It was on a phone's hotspot, which may be gone."))
  assert.ok(says('quit', 24 * 3_600_000).startsWith('Raptra was closed there yesterday at '))
  const d = new Date(now - 5 * 86_400_000)
  assert.equal(says('quit', 5 * 86_400_000), `Raptra was closed there on ${d.getDate()} ${d.toLocaleString('en', { month: 'long' })} at ${clock(+d)}. Open it again, and it links by itself.`)
  assert.equal(wire.says(null), says('something newer', 0))
  // Every sentence here stands in the Android app, too.
  const kt = readFileSync(new URL('../../phone/app/src/main/java/app/raptra/phone/Word.kt', import.meta.url), 'utf8').replaceAll('$it', '').replaceAll('$then', '')
  for (const part of ['Wake it up, and it links by itself.', 'was shut down or restarted', 'Somebody signed out there', 'and has not come back. Open it there.', 'Phones are switched off there. Switch them on in Raptra, Settings, Phone.', 'asleep, switched off or without internet.', 'but its answer does not come through. Raptra keeps trying.', 'Is it on and awake, and is Raptra open there?']) assert.ok(kt.includes(part), part)
})

test('the outbox: no faster than the relay takes it, sound first, only the newest state', () => {
  const o = new wire.Outbox(8), went = []
  for (let i = 0; i < 20; i++) o.add(`p${i}`, 0)
  o.add('state 1', 0, false, 'state'); o.add('state 2', 0, false, 'state'); o.add('sound', 0, true)
  for (let t = 0; t < 1000; t += 10) { const { packet } = o.next(t); if (packet) went.push(packet) }
  assert.equal(went[0], 'sound')
  assert.ok(went.length <= 8, `${went.length}`)
  let states = 0
  for (let t = 1000; t < 6000; t += 10) { const { packet } = o.next(t); if (packet?.startsWith('state')) { states++; assert.equal(packet, 'state 2') } }
  assert.equal(states, 1)
  assert.equal(o.next(6000).wait, -1)
})

test('sound: a quarter of the size, and still the same', () => {
  const pcm = Int16Array.from({ length: 6400 }, (_, i) => 9000 * Math.sin(i / 9) + 3000 * Math.sin(i / 2.3)), p = new sound.Packer()
  const back = [0, 3200].flatMap(at => [...sound.unpack(p.pack(pcm.subarray(at, at + 3200)))])
  let wrong = 0, all = 0
  for (let i = 200; i < pcm.length; i++) { wrong += (pcm[i] - back[i]) ** 2; all += pcm[i] ** 2 }
  assert.ok(all / wrong > 100, `signal to noise ${(10 * Math.log10(all / wrong)).toFixed(1)} dB`)
  const q = sound.readPiece(sound.piece(1735372800123, sound.SOUND, 70000, Uint8Array.of(9, 8)))
  assert.deepEqual([q.round, q.kind, q.n, [...q.body]], [Number(1735372800123n & 255n), 0, 70000, [9, 8]])
})

test('sound comes out once and in its order', () => {
  const o = new sound.InOrder(), p = n => ({ n }), got = []
  const take = (n, t) => got.push(...o.take(p(n), t).map(x => x.n))
  take(1, 0); take(1, 1); take(3, 10); take(2, 20); take(5, 30); take(6, 200)
  assert.deepEqual(got, [1, 2, 3])
  take(7, 400)
  assert.deepEqual(got, [1, 2, 3, 5, 6, 7])
  assert.equal(o.lost, 1)
  take(4, 410)
  assert.equal(got.length, 6)
})

test('the gate: the room is quiet, a voice opens it, the phone does not hear itself', () => {
  const g = new sound.Gate()
  for (let i = 0; i < 100; i++) assert.equal(g.hear(40 + i % 7, 0), false)
  let opened = -1
  for (let i = 0; i < 20; i++) if (g.hear(1500, 0) && opened < 0) opened = i
  assert.ok(opened >= 0 && opened <= 2, `${opened}`)
  for (let i = 0; i < 60; i++) g.hear(40, 0)
  assert.equal(g.open, false)
  for (let i = 0; i < 100; i++) assert.equal(g.hear(900, 3000), false, 'its own voice from the loudspeaker')
  let over = false
  for (let i = 0; i < 20; i++) over = g.hear(9000, 3000) && g.over
  assert.ok(over, 'the user interrupts')
})

test('the picture: what cannot be read is not shown', () => {
  const b = Buffer.alloc(1 + 4 + 8 + 1 + 2 + 8 + 4 + 3)
  b[0] = 2; b.writeUInt32BE(7, 1); [100, 50, 0xFFFF, 0xFFFF].forEach((x, i) => b.writeUInt16BE(x, 5 + 2 * i)); b[13] = 1
  b.writeUInt16BE(1, 14); [10, 20, 30, 30].forEach((x, i) => b.writeUInt16BE(x, 16 + 2 * i)); b.writeUInt32BE(3, 24)
  const f = pieces(b)
  assert.deepEqual([f.n, f.w, f.h, f.whole, f.parts[0].x, f.parts[0].jpeg.length], [7, 100, 50, true, 10, 3])
  assert.equal(pieces(b.subarray(0, 28)), null)
  assert.equal(pieces(b.subarray(0, 9)), null)
  b.writeUInt16BE(90, 16)
  assert.equal(pieces(b), null, 'a piece outside the picture')
})

test('the words of all languages are the ones of the Android app', () => {
  const words = f => readFileSync(new URL(f, import.meta.url), 'utf8').replaceAll('\r', '')
  assert.equal(words('../tongues.txt'), words('../../phone/app/src/main/assets/tongues.txt'))
  Tongue.load(words('../tongues.txt'))
  assert.deepEqual(['open the browser and search for trains', 'விளக்கை அணை', 'गाना बंद करो', 'öffne bitte die letzte Datei', 'yes'].map(t => Tongue.of(t, 'ta')), ['en', 'ta', 'hi', 'de', 'en'])
  assert.equal(Tongue.say('Done.', 'ta') === 'Done.', false)
  assert.deepEqual(['हाँ', 'nein, danke', 'अभी करो', 'open notepad'].map(t => Tongue.answer(t)), ['yes', 'no', 'now', undefined])
})

test('eight bits a sample: the ends, and noise far below the voice', () => {
  const tone = Int16Array.from({ length: 16000 }, (_, i) => 7000 * Math.sin(i / 5)), b = fine(tone)
  // G.711 as the PC unpacks it
  const back = Int16Array.from(b, x => { const u = ~x & 255, t = ((u & 15) << 3) + 132 << ((u & 112) >> 4); return u & 128 ? 132 - t : t - 132 })
  let s = 0, n = 0; for (let i = 0; i < tone.length; i++) { s += tone[i] ** 2; n += (tone[i] - back[i]) ** 2 }
  assert.ok(10 * Math.log10(s / n) > 34)
  assert.deepEqual([...fine(Int16Array.of(0, 32767, -32768))], [255, 128, 0])
})

test('what the phone says to an order: once, at the right time', () => {
  const r = new Replies(), s = (o = {}) => ({ line: 'Ready', lang: 'en', ...o }), said = []
  const at = (state, t, sent = true) => { const x = r.look(state, sent, t); if (x) said.push(`${x.kind}: ${x.words}`) }
  r.asked(s(), true, 0)
  at(s(), 100, false)
  at(s({ busy: true, line: 'Working', task: { id: '1' } }), 1000); at(s({ busy: true, task: { id: '1' } }), 1700)
  const q = { id: 'q', ask: 'Delete the file?', again: 0 }
  at(s({ busy: true, task: { id: '1' }, question: q }), 3000); at(s({ busy: true, task: { id: '1' }, question: q }), 3300); at(s({ busy: true, task: { id: '1' }, question: { ...q, again: 1 } }), 5000)
  const end = s({ task: { id: '1', ended: true, landed: true }, answer: 'It is **gone**.' })
  at(end, 6000); at(end, 6400); at(end, 7000)
  assert.deepEqual(said, ['taken: I am on it.', 'asks: I need your answer. Delete the file? Should I?', 'asks: I did not get that. Please say it again.', 'result: It is **gone**.'])
  assert.equal(speakable('It is **gone**. See https://example.com/x'), 'It is gone. See a link')
})
