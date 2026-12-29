// Files, a bell and the watch over the real relays on the internet, with the PC's own code. Not part of the usual tests: it
// needs the internet and moves about 10 MB, on a slow line for minutes. Run: RAPTRA_FAR=1 RAPTRA_TESTS=<Raptra.Tests.exe> node --test web/tests/far-files.test.mjs
import { test, after } from 'node:test'
import assert from 'node:assert/strict'
import { createHash, randomBytes } from 'node:crypto'
import { appendFileSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { Bells } from '../js/bells.js'
import { Files } from '../js/parcel.js'
import { Link, Secret, fromBase64, readCode } from '../js/wire.js'
import { pc } from './pc.mjs'

const skip = !process.env.RAPTRA_FAR ? 'RAPTRA_FAR is not set' : !process.env.RAPTRA_TESTS ? 'RAPTRA_TESTS is not set' : false
const wait = ms => new Promise(r => setTimeout(r, ms)), sum = b => createHash('sha256').update(b).digest('hex')
async function until(what, f, ms) { for (const end = Date.now() + ms; ;) { const x = f(); if (x) return x; if (Date.now() > end) throw new Error(`never: ${what}`); await wait(20) } }
let host, link
after(async () => { await link?.end(); await wait(400); host?.end() })

test('over the real relays', { skip }, async () => {
  host = await pc(0, { relay: '' })
  const c = readCode(host.code), now = { came: [], rang: [] }
  const files = new Files({ post: (o, key) => link?.post(o, key), piece: (b, other) => link?.piece(b, other), here: () => now.line === 'here' && !!now.state, changed: () => { }, came: (blob, name) => now.came.push({ blob, name }) })
  const bells = new Bells(o => link.post(o), b => now.rang.push(b))
  const told = { line: l => { now.line = l }, digits: () => { }, film: () => { }, sound: () => { }, arrived: () => { }, lost: () => { }, piece: b => files.got(b),
    said: o => { if (o.t === 'state') now.state = o; else if (o.t === 'paired') now.paired = o; else if (o.t === 'bell') bells.heard(o); else if (/^file/.test(o.t)) files.said(o) } }
  const first = new Link({ secret: await Secret.of(c.secret), relays: c.relays }, 'Far iPhone', told)
  await until('paired', () => now.paired, 60_000)
  link = new Link({ secret: await Secret.of(fromBase64(now.paired.secret)), relays: c.relays }, 'Far iPhone', told)
  await first.end()
  await until('the state', () => now.state, 40_000)

  const photo = randomBytes(3_000_000), t0 = Date.now(), item = files.send(new Blob([photo]), 'photo.jpg', 'image/jpeg')
  await until('it is there', () => item.state === 'there', 400_000)
  console.log(`to the PC: 3 MB in ${((Date.now() - t0) / 1000).toFixed(1)} s, ${item.way.lost} pieces lost`)
  link.ask('do', { text: 'what is this', spoken: false, files: [item.f] })
  const line = await host.says(/file photo\.jpg \|/, 20_000)
  assert.equal(line.split(' | ')[2], sum(photo))

  const paper = randomBytes(2_000_000), t1 = Date.now()
  writeFileSync(join(host.cwd, 'paper.pdf'), paper)
  appendFileSync(join(host.cwd, 'host.cmd'), `send ${join(host.cwd, 'paper.pdf')}\n`)
  await until('the paper', () => now.came.length, 400_000)
  console.log(`to the phone: 2 MB in ${((Date.now() - t1) / 1000).toFixed(1)} s`)
  assert.equal(sum(Buffer.from(await now.came[0].blob.arrayBuffer())), sum(paper))

  link.ask('do', { text: 'tell me when the export is done', spoken: false })
  await until('it keeps watch', () => now.state.watch?.[0]?.what === 'the export is done', 20_000)
  const t2 = Date.now()
  appendFileSync(join(host.cwd, 'host.cmd'), 'happens The export is done\n')
  await until('the bell', () => now.rang.length, 20_000)
  console.log(`the bell: ${Date.now() - t2} ms`)
  await wait(6000)
  assert.equal(now.rang.length, 1)
})
