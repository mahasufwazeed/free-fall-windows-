// Files: the rules alone, on a line made up here that loses and delays. Run: node --test web/tests/files.test.mjs
import { test } from 'node:test'
import assert from 'node:assert/strict'
import * as parcel from '../js/parcel.js'
import { Outbox } from '../js/wire.js'

const bytes = n => { const b = new Uint8Array(n); for (let i = 0; i < n; i += 65536) crypto.getRandomValues(b.subarray(i, Math.min(n, i + 65536))); return b }
const same = async (blob, b) => Buffer.from(await blob.arrayBuffer()).equals(Buffer.from(b))

/** The same line as in tests/Raptra.Tests/Files.cs, in made-up time. */
function over(size, loses, delay, rate, seed) {
  let x = seed * 7919
  const random = () => (x = (x * 48271) % 2147483647) / 2147483647
  const from = new parcel.Sending(size), there = new Set(), pieces = [], answers = []
  let now = 0, free = 0, sent = 0
  for (; now < 600_000 && !from.done; now += 5) {
    for (let n; (n = from.next(now)) !== null;) { sent++; free = Math.max(free, now) + parcel.lengthOf(size, n) * 1000 / rate; if (random() >= loses) pieces.push([free + delay, n]) }
    while (pieces.length && pieces[0][0] <= now) {
      there.add(pieces.shift()[1])
      let to = 0
      while (there.has(to)) to++
      const more = [...there].filter(n => n > to).sort((a, b) => a - b).slice(0, 40)
      if (random() >= loses) answers.push([now + delay, to, more, there.size === from.count])
    }
    while (answers.length && answers[0][0] <= now) { const [, to, more, done] = answers.shift(); from.got(to, more, done, now) }
  }
  return { done: from.done, seconds: now / 1000, sent, lost: from.lost, count: from.count }
}

test('a good line: whole, and nothing twice', () => { const r = over(10e6, 0, 300, 1.5e6, 1); assert.ok(r.done && r.sent === r.count && r.seconds < 20, JSON.stringify(r)) })
test('a slow line gets no more than it can take', () => { const r = over(3e6, 0, 400, 60e3, 2); assert.ok(r.done && r.sent <= r.count + 3 && r.seconds < 75, JSON.stringify(r)); const c = over(1e6, 0, 500, 20e3, 8); assert.ok(c.done && !c.lost, JSON.stringify(c)) })
for (const rate of [12e3, 8e3, 5e3]) test(`a very slow line, ${rate / 1000} KB a second`, () => { const r = over(1.5e6, 0, 1500, rate, 4); assert.ok(r.done && r.sent <= r.count + 6 && r.seconds < 1.5e6 / rate * 1.5, JSON.stringify(r)) })
for (const [loses, seed] of [[0.02, 3], [0.1, 4], [0.3, 5]]) test(`a line that loses ${loses * 100}%`, () => { const r = over(4e6, loses, 300, 8e5, seed); assert.ok(r.done, JSON.stringify(r)) })

test('pieces look the same as on the PC', () => {
  const p = parcel.pack('0123456789abcdef', 70000, Uint8Array.of(1, 2, 3))
  assert.equal(Buffer.from(p).toString('hex'), '04' + '0123456789abcdef' + '00011170' + '010203')
  assert.deepEqual(parcel.read(p), { f: '0123456789abcdef', n: 70000 })
  assert.equal(parcel.read(p.slice(0, 13)), null)
})

/** Two ends, 20 ms apart. */
function pair(loses = 0) {
  const line = { cut: false, pieces: 0 }, came = [], ends = []
  const make = i => new parcel.Files({
    post: o => line.eats?.(o) || later(() => ends[1 - i].said(JSON.parse(JSON.stringify(o)))), piece: b => { line.pieces++; later(() => ends[1 - i].got(b)) },
    here: () => !line.cut, changed: () => { }, came: (blob, name) => came.push({ to: i, blob, name }),
  })
  const later = f => { if (!line.cut && Math.random() >= loses) setTimeout(f, 20) }
  ends.push(make(0), make(1))
  return { a: ends[0], b: ends[1], came, line }
}
const until = async (f, ms = 8000) => { const end = Date.now() + ms; while (!f()) { if (Date.now() > end) return false; await new Promise(r => setTimeout(r, 10)) } return true }

test('several files, one after the other, over a line that loses some', async () => {
  const { a, came } = pair(0.05), one = bytes(1_300_000), two = bytes(90_000)
  const items = [a.send(new Blob([one]), 'photo.jpg'), a.send(new Blob([two]), 'letter.pdf'), a.send(new Blob([]), 'empty.txt')]
  assert.ok(await until(() => items.every(i => i.state === 'there'), 30_000), JSON.stringify(items.map(i => [i.state, i.part])))
  assert.deepEqual(came.map(c => c.name), ['photo.jpg', 'letter.pdf', 'empty.txt'])
  assert.ok(await same(came[0].blob, one) && await same(came[1].blob, two))
  a.forget(items)
  assert.equal(a.out.length, 0)
})
test('the last answer gets lost: it is asked for again', async () => {
  for (const n of [0, 300_000]) {
    const { a, came, line } = pair()
    let eaten = 0
    line.eats = o => o.done === true && eaten++ < 2
    const item = a.send(new Blob([bytes(n)]), 'x.txt')
    assert.ok(await until(() => item.state === 'there'), `${n}: ${item.state} ${eaten}`)
    assert.deepEqual([came.length, eaten], [1, 3])
  }
})
test('after a break it goes on, and not from the beginning', async () => {
  const { a, b, came, line } = pair(), film = bytes(8_000_000), item = a.send(new Blob([film]), 'film.mov')
  assert.ok(await until(() => item.part > 0.2))
  const had = item.part
  line.cut = true; line.pieces = 0
  await new Promise(r => setTimeout(r, 300))
  line.cut = false
  a.anew()
  assert.ok(await until(() => came.length === 1))
  assert.ok(await same(came[0].blob, film))
  assert.ok(line.pieces <= item.way.count * (1 - had) + 26, `${line.pieces} after ${had}`)
  assert.equal(b.comes.size, 0)
})
test('taken back, refused, and vanished', async () => {
  const { a, b, came } = pair(), item = a.send(new Blob([bytes(6_000_000)]), 'x.mov')
  assert.ok(await until(() => b.comes.size === 1))
  a.drop(item)
  assert.ok(await until(() => b.comes.size === 0))
  assert.equal(came.length, 0)
  const no = a.send(new Blob([bytes(10)]), 'y.txt')
  a.said({ t: 'fileno', f: no.f, why: 'It is too large.' })
  assert.deepEqual([no.state, no.why], ['failed', 'It is too large.'])
  const gone = a.send({ size: 5, type: '', slice: () => ({ arrayBuffer: async () => { throw new Error('NotReadable') } }) }, 'z.txt')
  assert.ok(await until(() => gone.state === 'failed'))
  assert.match(gone.why, /Choose it again/)
  b.comes.clear() // it was only played that the PC refused one, so this end still waits
})
test('what the PC may send, and what not', async () => {
  const { b, came } = pair()
  b.said({ t: 'file', f: '../../x', name: 'x', size: 5 }); b.said({ t: 'file', f: '00112233445566aa', name: 'x', size: -1 }); b.said({ t: 'file', f: '00112233445566ab', name: 'x', size: 9e9 })
  assert.equal(b.comes.size, 0)
  b.said({ t: 'file', f: '00112233445566ac', name: '..\\..\\a/b\u202Etxt.exe', size: 2 })
  b.got(parcel.pack('00112233445566ac', 5, Uint8Array.of(1, 2))); b.got(parcel.pack('00112233445566ac', 0, Uint8Array.of(1)))
  assert.equal(came.length, 0)
  b.got(parcel.pack('00112233445566ac', 0, Uint8Array.of(1, 2)))
  assert.equal(came[0].name, 'btxt.exe')
})
test('in front of the relay a file never holds up anything else', () => {
  const o = new Outbox(8), order = []
  for (let i = 0; i < 4; i++) o.add(4, 0, false, null, true)
  o.add(0, 0); o.add(3, 0, true)
  for (let i = 0; i < 3; i++) order.push(o.next(0).packet)
  assert.deepEqual(order, [3, 0, 4])
  assert.deepEqual(o.next(0, true), { wait: 40 })
  o.add(1, 0)
  assert.equal(o.next(0, true).packet, 1, 'the line is full, but an order goes')
})
test('kinds and sizes', () => {
  assert.deepEqual(['a.JPG', 'b.mov', 'c.pdf', 'd', 'e.mp3'].map(n => parcel.kindOf(n)), ['photo', 'film', 'paper', 'paper', 'sound'])
  assert.deepEqual([999, 24_400, 1_250_000, 3.2e9].map(parcel.size), ['999 bytes', '24 KB', '1.3 MB', '3.2 GB'])
})
