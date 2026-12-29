// Files in a real browser: to the PC with an order, and from the PC.
// Run: RAPTRA_TESTS=<Raptra.Tests.exe> [CHROME=<path>] [SHOTS=<folder>] [SIZE=390x844] node --test web/tests/send.test.mjs
import { test } from 'node:test'
import assert from 'node:assert/strict'
import { createHash, randomBytes } from 'node:crypto'
import { existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join, resolve } from 'node:path'
import { address, enter, errors, hash, hears, host, linked, run, sees, send, shot, skip, tap, tell, text, type, until, wait } from './browser.mjs'

test('linked', { skip }, linked)

/** As if they were picked in the phone's own window. */
async function choose(...paths) {
  const { root } = await send('DOM.getDocument'), { nodeId } = await send('DOM.querySelector', { nodeId: root.nodeId, selector: 'input[type=file]' })
  await send('DOM.setFileInputFiles', { nodeId, files: paths })
}
const sum = b => createHash('sha256').update(b).digest('hex')
const escaped = s => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')
/** What the PC says of a file that came, and whether it is the same. */
async function came(name, bytes, ms = 30_000) {
  const l = await host.says(new RegExp(`file ${escaped(name)} \\|`), ms), [, size, hash, look] = l.split(' | ')
  assert.deepEqual([+size, hash], [bytes.length, sum(bytes)], name)
  return look
}

test('files: chosen, seen, one taken off, and sent with an order', { skip }, async () => {
  host.forget()
  const photo = readFileSync('assets/deck.png'), big = randomBytes(6_000_000), letter = Buffer.from('Rent 850 euros'), dir = host.cwd
  writeFileSync(join(dir, 'big book.pdf'), big); writeFileSync(join(dir, 'வாடகை கடிதம்.txt'), letter); writeFileSync(join(dir, 'not this.txt'), 'no')
  await choose(resolve('assets/deck.png'), join(dir, 'வாடகை கடிதம்.txt'), join(dir, 'not this.txt'), join(dir, 'big book.pdf'))
  await sees(/deck\.png[\s\S]*big book\.pdf/)
  await until('the photo', () => run(() => document.querySelector('.picked img')?.naturalWidth > 100))
  await tap('Take not this.txt off')
  await until('three', () => run(() => document.querySelectorAll('.picked .parcel').length === 3))
  await type('what is the rent')
  await shot('files')
  await enter()
  await sees(/ON ITS WAY TO TEST-PC[\s\S]*what is the rent/i)
  await shot('files-going')
  await came('deck.png', photo); await came('வாடகை கடிதம்.txt', letter); await came('big book.pdf', big)
  await host.says(/all 3 files, with “what is the rent”/)
  await sees(/STRUCK[\s\S]*what is the rent/i)
  assert.ok(!/not this/.test(await text()))
  assert.deepEqual(await run(() => [raptra.ui.picked.length, raptra.ui.bundle, raptra.files.out.length, raptra.store.recent.includes('what is the rent')]), [0, null, 0, false])
  assert.ok(!existsSync(join(dir, 'got', 'not this.txt')))
})

test('the field is one line high again after a long order', { skip }, async () => {
  const high = () => run(() => document.querySelector('textarea').offsetHeight), low = await high()
  await type('tell me when the download of the large film about the birds of the mountains is finished')
  assert.ok(await high() > low, 'it never grew')
  // On an iPhone the tap on Send takes the focus away before the page hears of it.
  await run(() => document.activeElement.blur())
  await tap('Send')
  await until('one line', async () => await high() === low)
  await sees(/keeping watch/i)
  await tap('Stop keeping watch: the download of the large film about the birds of the mountains is finished')
  await until('it is over', async () => !/keeping watch/i.test(await text()))
})
test('a file without words, a film with its small pictures, and one with a spoken order', { skip }, async () => {
  host.forget()
  await choose(resolve('assets/deck.png'))
  await tap('Send')
  await sees(/They are in Downloads/)
  assert.match(await came('deck (2).png', readFileSync('assets/deck.png')), /no look/)
  await tap('Clear')
  // A film: a square that wanders through three scenes
  await choose(resolve('web/tests/walk.mp4'))
  await until('a picture of the film', () => run(() => document.querySelector('.picked img')?.naturalWidth === 144))
  await shot('film')
  await hears('what happens in the film')
  await tap('Talk')
  await sees(/STRUCK[\s\S]*what happens in the film/i, 20_000)
  assert.ok(+/look (\d+)/.exec(await host.says(/file walk\.mp4 \|/))[1] > 3000)
  assert.deepEqual(await run(() => [raptra.ui.picked.length, raptra.ui.bundle, raptra.files.out.length]), [0, null, 0])
  await tap('Clear')
})

test('files on the live page, for the model that talks', { skip }, async () => {
  host.forget()
  await tap('Live: see the PC and talk')
  await until('the model', () => run(() => raptra.live.live))
  await choose(resolve('assets/deck.png'))
  await sees(/deck\.png/)
  await shot('live-files')
  await type('look at this')
  await tap('Send')
  await sees(/You wrote: look at this/)
  await host.says(/all 1 files, with “look at this”/)
  await tap('Close')
  await sees(/Linked · /)
})

test('too large, switched off, and taken back on the way', { skip }, async () => {
  host.forget()
  await run(() => { const s = raptra.ui.state; raptra.ui.state = { ...s, files: 1000 }; raptra.add([new File([new Uint8Array(2000)], 'large.zip')]) })
  await sees(/large\.zip is larger than 1 KB/)
  await run(() => { raptra.ui.state = { ...raptra.ui.state, files: 0 }; raptra.add([new File(['x'], 'x.zip')]) })
  await sees(/takes no files/)
  await run(() => { const { files, ...old } = raptra.ui.state; raptra.ui.state = old; raptra.add([new File(['x'], 'x.zip')]) })
  await sees(/update Raptra on the PC/)
  await run(() => { raptra.ui.state = { ...raptra.ui.state, files: 3e8 }; raptra.ui.filesNote = null; raptra.add([new File([new Uint8Array(40e6)], 'long.mov')]) })
  await tap('Send')
  await sees(/ON ITS WAY TO TEST-PC[\s\S]*long\.mov/i)
  await tap('Take it back')
  await host.says(/never came/)
  await until('nothing on the way', () => run(() => !raptra.files.busy && !raptra.ui.bundle))
})

test('files stay with the user: for a yes, while the PC is just coming back, and when an order got lost', { skip }, async () => {
  host.forget()
  const many = n => until(`${n} chosen`, () => run(n => raptra.ui.picked.length === n && document.querySelectorAll('.picked .parcel').length === n, n))
  await choose(resolve('assets/deck.png'))
  await many(1)
  await tell('ask')
  await sees(/RAPTRA ASKS/i)
  await type('yes')
  await enter()
  await host.says(/"t":"do".*"text":"yes"/)
  await until('no question any more', async () => !/RAPTRA ASKS/i.test(await text()))
  await many(1)
  assert.ok(!host.all.some(l => /"text":"yes".*files/.test(l)))
  // The camera covered the page, and the line is only coming back.
  await run(() => { raptra.ui.line = 'looking'; raptra.add([new File(['Rent 850 euros'], 'rent.txt', { type: 'text/plain' })]); raptra.ui.line = 'here' })
  await many(2)
  assert.equal(await run(() => raptra.ui.filesNote), null)
  // Everything is there before the order, but the order gets lost.
  await until('both there', () => run(() => raptra.ui.picked.every(p => p.item.state === 'there')))
  await run(() => { const { link } = raptra; raptra.ask = link.ask; link.ask = (kind, more) => { const what = { t: kind, id: 'lost', ...more }; setTimeout(() => link.told.lost(what), 700); return 'lost' } })
  await type('keep them')
  await enter()
  await sees(/ON ITS WAY TO TEST-PC[\s\S]*keep them/i)
  await sees(/Not sent: TEST-PC did not answer/)
  await many(2)
  assert.equal(await run(() => raptra.ui.text), 'keep them')
  await run(() => { raptra.link.ask = raptra.ask })
  await tap('Send')
  await host.says(/all 2 files, with “keep them”/)
  await until('nothing on the way', () => run(() => !raptra.ui.bundle && !raptra.ui.picked.length))
})

test('a large file from the PC shows how far it is', { skip }, async () => {
  const f = '00000000000000aa'
  await run(async f => {
    const { pack, PIECE } = await import('./js/parcel.js')
    raptra.files.said({ t: 'file', f, name: 'plan.pdf', size: 1_500_000 })
    for (let n = 0; n < 5; n++) raptra.files.got(pack(f, n, new Uint8Array(PIECE)))
  }, f)
  await sees(/COMING FROM TEST-PC\s+plan\.pdf\s+41 % of 1\.5 MB/i, 5000)
  await shot('coming')
  await run(f => raptra.files.said({ t: 'filestop', f }), f)
  await until('it is gone again', async () => !/coming from/i.test(await text()))
})
test('a file from the PC', { skip }, async () => {
  host.forget()
  await tell(`send ${resolve('assets/deck.png')}`)
  await sees(/FROM TEST-PC[\s\S]*deck\.png/i, 20_000)
  await host.says(/went to the phone: deck\.png/)
  assert.equal(await run(async () => [...new Uint8Array(await crypto.subtle.digest('SHA-256', await raptra.ui.came[0].blob.arrayBuffer()))].map(b => b.toString(16).padStart(2, '0')).join('')), sum(readFileSync('assets/deck.png')))
  await shot('from-pc')
  // It is still there when the page is opened again.
  await send('Page.navigate', { url: address })
  await wait(300)
  await sees(/FROM TEST-PC[\s\S]*deck\.png/i)
  await tap('Put away')
  await until('put away', async () => !/deck\.png/.test(await text()))
})

test('a link that was copied on the PC: read at once, and taken with one tap', { skip }, async () => {
  const at = join(tmpdir(), `raptra-link-${process.pid}`), file = join(at, 'Copied text 2026-12-29.txt'), link = 'https://example.org/a?b=1&c=வணக்கம்'
  mkdirSync(at, { recursive: true })
  writeFileSync(file, link + '\n')
  try {
    await tell(`send ${file}`)
    await sees(/https:\/\/example\.org\/a\?b=1&c=வணக்கம்/, 20_000)
    await run(() => { Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText: async t => { window.taken = t } } }) })
    await tap('Copy')
    await until('taken', async () => await run(() => window.taken) === link)
    await sees(/Copied/)
    await shot('link-from-pc')
    await tap('Put away')
  } finally { rmSync(at, { recursive: true, force: true }) }
})

test('nothing went wrong on the way', { skip }, () => assert.deepEqual(errors, []))
