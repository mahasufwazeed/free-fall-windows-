// The whole conversation, with the PC's own code. Run: RAPTRA_TESTS=<Raptra.Tests.exe> node --test web/tests/link.test.mjs
import { test, after, before } from 'node:test'
import assert from 'node:assert/strict'
import { appendFileSync, readFileSync, writeFileSync } from 'node:fs'
import { join, resolve } from 'node:path'
import { Link, Secret, fromBase64, readCode } from '../js/wire.js'
import { pieces } from '../js/film.js'
import { InOrder, Packer, QUIET, SOUND, loudness, piece, readPiece, unpack } from '../js/sound.js'
import { pc } from './pc.mjs'

const wait = ms => new Promise(r => setTimeout(r, ms))
async function until(what, f, ms = 12_000) { for (const end = Date.now() + ms; ;) { const x = f(); if (x) return x; if (Date.now() > end) throw new Error(`never: ${what}`); await wait(20) } }

let host, link
const now = { states: [], films: [], sounds: [], said: [], lines: [], arrived: [], lost: [] }
const told = { line: l => now.lines.push(l), said: o => { (o.t === 'state' ? now.states : now.said).push(o) }, film: b => now.films.push(b), sound: b => now.sounds.push(b), digits: d => { now.digits = d }, arrived: i => now.arrived.push(i), lost: w => now.lost.push(w) }
const state = () => now.states.at(-1)
const skip = !process.env.RAPTRA_TESTS && 'RAPTRA_TESTS is not set'

before(async () => { if (!skip) host = await pc(18850 + process.pid % 100, { picture: resolve('assets/deck.png') }) })
after(async () => { await link?.end(); await wait(400); host?.end() })

test('connecting: the same digits, and a secret of its own', { skip }, async () => {
  const c = readCode(host.code), secret = await Secret.of(c.secret)
  const first = new Link({ secret, relays: c.relays }, 'Test iPhone', told)
  const digits = await until('digits', () => now.digits)
  const seen = await host.says(/Asking Test iPhone (\d{4})/)
  assert.equal(/Asking Test iPhone (\d{4})/.exec(seen)[1], digits)
  const paired = await until('paired', () => now.said.find(o => o.t === 'paired'))
  assert.equal(paired.pc, 'TEST-PC')
  link = new Link({ secret: await Secret.of(fromBase64(paired.secret)), relays: c.relays }, 'Test iPhone', told)
  await first.end()
  await until('the state', () => state()?.pc === 'TEST-PC')
  assert.equal(now.lines.at(-1), 'here')
})

test('an order, its steps and the question before something risky', { skip }, async () => {
  const id = link.ask('do', { text: 'delete my account', spoken: false })
  await until('it arrived', () => now.arrived.includes(id))
  const q = await until('the question', () => state().question)
  assert.match(q.ask, /Delete account/)
  assert.ok(q.left > 40)
  link.ask('answer', { q: q.id, yes: true })
  await host.says(/answered True/)
  await until('done', () => state().task?.ended && state().task.landed)
})

test('the live picture: whole, then only what changes', { skip }, async () => {
  let last = 0, wholes = 0, bytes = 0
  const see = setInterval(() => { for (const b of now.films.splice(0)) { const f = pieces(b); assert.ok(f); bytes += b.length; wholes += f.whole; last = f.n; assert.ok(f.parts.every(p => p.jpeg[0] === 0xFF && p.jpeg[1] === 0xD8)); link.seen(f.n, false) } }, 5)
  link.ask('live', { on: true, look: Date.now(), soft: true, edge: 1280, rate: 200, whole: true }, true)
  link.ask('do', { text: 'long work', spoken: false })
  await until('a picture', () => wholes)
  const from = last
  await until('more of them', () => last > from + 5)
  clearInterval(see)
  assert.ok(wholes < 4 && bytes > 5000, `${wholes} whole, ${bytes} bytes`)
  link.ask('live', { on: false, look: Date.now() }, true)
  link.ask('stop')
  assert.match(await host.says(/live is over/), /, 0 lost/)
})

test('talking: both directions, and what is written', { skip }, async () => {
  const round = Date.now(), order = new InOrder(), heard = []
  now.sounds.length = 0
  link.ask('talk', { on: true, round }, true)
  await until('the model is there', () => state().talk?.on && state().talk.round === round)
  // A second of a tone goes there, in five pieces, and silence after it
  const tone = Int16Array.from({ length: 16000 }, (_, i) => 6000 * Math.sin(i / 6)), p = new Packer()
  let n = 0
  for (let at = 0; at < tone.length; at += 3200) { link.sound(piece(round, SOUND, ++n, p.pack(tone.subarray(at, at + 3200)))); await wait(200) }
  link.sound(piece(round, QUIET, ++n))
  assert.match(await host.says(/heard 1: 1\.0 s/), /loudness 4[0-9]{3}/)
  // and one comes from there
  const voice = join(host.cwd, 'voice.pcm')
  writeFileSync(voice, new Uint8Array(Int16Array.from({ length: 24000 }, (_, i) => 5000 * Math.sin(i / 8)).buffer))
  appendFileSync(join(host.cwd, 'host.cmd'), `say ${voice}\nit Here you are\n`)
  await until('a second of voice', () => { for (const b of now.sounds.splice(0)) for (const q of order.take(readPiece(b), Date.now())) if (q.kind === SOUND) heard.push(...unpack(q.body)); return heard.length >= 23000 })
  assert.ok(Math.abs(loudness(heard.slice(2000, 20000)) - 3535) < 300, `${loudness(heard.slice(2000, 20000))}`)
  assert.equal(order.lost, 0)
  await until('its words', () => now.said.some(o => o.t === 'words' && o.it === 'Here you are'))
  link.ask('say', { text: 'and this in writing', round })
  await until('an answer to what was written', () => now.said.some(o => o.t === 'words' && o.it === 'You wrote: and this in writing'))
  link.ask('talk', { on: false, round }, true)
  await until('it is over', () => !state().talk.on)
})

test('apps, icons, the seal, and leaving', { skip }, async () => {
  link.ask('apps', {}, true)
  const { apps } = await until('the apps', () => now.said.find(o => o.t === 'apps'))
  assert.ok(apps.length > 3 && apps.every(([id, name]) => /^[0-9a-f]{16}$/.test(id) && name))
  link.ask('icons', { of: apps.slice(0, 2).map(a => a[0]), edge: 96 })
  const { icons } = await until('the icons', () => now.said.find(o => o.t === 'icons'))
  assert.equal(Object.keys(icons).length, 2)
  link.ask('lock', { display: true, input: false, n: 1 }, true)
  await until('sealed', () => state().lock.display && !state().lock.input)
  link.ask('do', { text: 'remove this phone', spoken: false })
  await until('gone', () => now.said.some(o => o.t === 'gone'))
  assert.deepEqual(now.lost, [])
})
