// The website without a browser: does it understand orders, and does everything it points to exist?
import test from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync, existsSync, readdirSync, rmSync, statSync } from 'node:fs'
import { execFileSync } from 'node:child_process'
import { join } from 'node:path'
import { fits, sum, understand } from '../website/js/words.js'
import { mine, newest } from '../website/js/downloads.js'

const root = join(import.meta.dirname, '../website'), html = readFileSync(join(root, 'index.html'), 'utf8'), css = readFileSync(join(root, 'site.css'), 'utf8'), manual = readFileSync(join(root, 'manual.html'), 'utf8')
const words = s => s.replace(/<[^>]+>/g, ' ').replace(/&gt;/g, '>').replace(/&amp;/g, '&').replace(/\s+/g, ' ').trim()

// The same list the page makes of itself, read from its source.
const what = []
for (const m of html.matchAll(/<(?:section|div|article) class="([^"]+)"(?: id="([^"]+)")? data-names="([^"]+)"[^>]*>([\s\S]*?)<\/h[123]>/g)) what.push({ kind: 'part', id: m[2] ?? m[1].split(' ')[0], names: [m[3], ...m[3].split(' '), words(m[4].slice(m[4].lastIndexOf('<h')))] })
let q = 0; for (const m of html.slice(html.indexOf('class="faq"')).matchAll(/<details><summary>([^<]+)<\/summary><p>(.*?)<\/p>/g)) what.push({ kind: 'question', id: `faq-${q++}`, names: [m[1], `${m[1]} ${words(m[2])}`] })
for (const name of ['What is new', 'Workflows', 'Compare', 'Phone', 'Open source', 'Manual', 'Get Raptra', 'See the code', 'Take part', 'Open the manual', 'All devices', 'Send', 'Download for Windows', 'Download for Android', 'Portfolio', 'LinkedIn', 'What is new in this version', 'All orders in the handbook', 'Contributing']) what.push({ kind: 'button', id: name, names: [name] })
const go = text => { const o = understand(text, what); return `${o.do}${o.id ? ` ${o.id}` : ''}${o.to ? ` ${o.to}` : ''}${o.now ? ' now' : ''}` }

test('orders to go somewhere', () => {
  const want = { 'take me to the downloads': 'go download', 'Show me the downloads': 'go download', 'go to the phone part': 'go phone', 'where is privacy': 'go privacy', 'show safety': 'go safety', questions: 'go questions', 'who made this': 'go maker', 'how it works': 'go strike', 'show me how it works': 'go strike', stances: 'go stances', 'டவுன்லோட் காட்டு': 'go download', 'go to the top': 'scroll top', 'scroll down': 'scroll down', 'scroll up': 'scroll up', 'கீழே போ': 'scroll down', 'go to the end': 'scroll end' }
  Object.assign(want, { 'show the workflows': 'go workflows', 'what is new': 'go new', 'show me the comparison': 'go compare', 'show the advantages': 'go why', 'take me to the manual': 'go first', 'show me how to use it': 'go first', 'show me the source code': 'go open', 'open source': 'go open', 'go to the pack': 'go pack', 'show numbers': 'go numbers' })
  Object.assign(want, { 'show me the videos': 'go videos', 'play the video': 'go videos', 'watch the video': 'go videos', videos: 'go videos', 'watch me': 'go learn', 'see how it works': 'go strike' })
  for (const [say, is] of Object.entries(want)) assert.equal(go(say), is, say)
})
test('downloads ask first, unless told to do it now', () => {
  const want = { 'download for windows': 'ask get-windows', 'download the android app': 'ask get-android', 'get it for my iphone': 'ask get-ios', 'install raptra on my mac': 'ask get-mac', 'download for a mac with intel': 'ask get-mac-intel', 'download it': 'ask get-mine', 'download for windows, do it now': 'ask get-windows now', 'விண்டோஸ் டவுன்லோட் பண்ணு': 'ask get-windows', 'ஆண்ட்ராய்டு பதிவிறக்கம் செய்': 'ask get-android', 'ஐபோன் டவுன்லோட்': 'ask get-ios' }
  for (const [say, is] of Object.entries(want)) assert.equal(go(say), is, say)
})
test('buttons', () => {
  const want = { 'press send': 'press Send', 'Click on LinkedIn': 'press LinkedIn', 'press send, do it now': 'press Send now', 'press all devices': 'press All devices', 'press the moon': 'lost' }
  for (const [say, is] of Object.entries(want)) assert.equal(go(say), is, say)
})
test('questions are answered by the questions', () => {
  const at = t => `faq faq-${what.filter(w => w.kind === 'question').findIndex(w => w.names[0].includes(t))}`
  for (const [say, t] of [['is it free', 'really free'], ['does it work without the internet?', 'without the internet'], ['is there a linux version', 'Linux'], ['can i talk to it in tamil', 'Tamil'], ['why does windows warn me', 'warn me'], ['is there an app in the app store', 'App Store'], ['what if a task gets interrupted', 'interrupted'], ['can i delete what it remembers', 'remember']]) assert.equal(go(say), at(t), say)
})
test('the rest', () => {
  for (const [say, is] of Object.entries({ 'Happy New Year!': 'cheer', 'புத்தாண்டு வாழ்த்துகள்': 'cheer', 'make the eyes blue': 'eyes', 'make the text bigger': 'text', 'read this to me': 'read', 'seal the page': 'seal', stop: 'stop', 'what time is it': 'say', 'open notepad and write a poem': 'lost', '': 'lost' })) assert.equal(understand(say, what).do, is, say)
  assert.equal(understand('டவுன்லோட் காட்டு', what).ta, true)
})
test('sums', () => {
  for (const [say, is] of Object.entries({ 'what is 15 percent of 240?': '15% of 240 = 36', '200 plus 10 percent': '200 + 10% = 220', '12 times 7': '12 × 7 = 84', '7.5 / 2': '7.5 ÷ 2 = 3.75', '0.1 + 0.2': '0.1 + 0.2 = 0.3', '5 / 0': null, 'open 2 windows': null })) assert.equal(sum(say), is, say)
  assert.equal(fits('', 'download'), 0)
})

test('knows the device', async () => {
  const like = (userAgent, more = {}) => mine({ userAgent, maxTouchPoints: 0, ...more })
  assert.equal((await like('Mozilla/5.0 (Windows NT 10.0; Win64; x64)')).os, 'windows')
  assert.equal((await like('Mozilla/5.0 (Linux; Android 15; Pixel 9)')).os, 'android')
  assert.equal((await like('Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X)')).os, 'ios')
  assert.equal((await like('Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)', { maxTouchPoints: 5 })).os, 'ios', 'an iPad says it is a Mac')
  assert.deepEqual(await like('Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)'), { os: 'mac', intel: false })
  assert.deepEqual(await like('Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)', { userAgentData: { getHighEntropyValues: async () => ({ architecture: 'x86' }) } }), { os: 'mac', intel: true })
  assert.equal((await like('Mozilla/5.0 (X11; Linux x86_64)')).os, 'other')
})
test('takes only a clean answer from GitHub', async () => {
  const says = body => newest(async () => ({ ok: true, json: async () => body }))
  const good = await says({ tag_name: 'v1.4.0', assets: [{ name: 'RaptraSetup.exe', size: 230400000, digest: `sha256:${'a'.repeat(64)}` }, { name: 'x', size: 1, digest: 'sha256:<b>' }] })
  assert.equal(good.version, '1.4.0'); assert.deepEqual(good.files[0], { name: 'RaptraSetup.exe', size: '230 MB', sum: 'a'.repeat(64) }); assert.equal(good.files[1].sum, undefined)
  assert.equal(await says({ tag_name: '<img>', assets: [] }), null); assert.equal(await newest(async () => ({ ok: false })), null); assert.equal(await newest(async () => { throw 1 }), null)
})

test('everything the page points to is there', () => {
  const all = page => { const ids = new Set([...page.matchAll(/\bid="([^"]+)"/g)].map(m => m[1])); assert.equal(ids.size, [...page.matchAll(/\bid="/g)].length, 'an id is there twice'); return ids }, home = all(html), book = all(manual)
  for (const [page, ids] of [[html, home], [manual, book]]) {
    for (const [, to] of page.matchAll(/(?:href|for|aria-controls|aria-labelledby|aria-describedby)="#?([^"]+)"/g)) if (!/[/.:]/.test(to)) assert.ok(ids.has(to), `#${to}`)
    for (const [, to] of page.matchAll(/href="manual\.html#([^"]+)"/g)) assert.ok(book.has(to), `manual #${to}`)
    for (const [, to] of page.matchAll(/href="\.\/#([^"]+)"/g)) assert.ok(home.has(to), `front page #${to}`)
    for (const [, f] of page.matchAll(/(?:src|href|content|poster)="((?:pictures|films|fonts|js)\/[^"]+|\w+\.css)"/g)) assert.ok(existsSync(join(root, f)), f)
    for (const i of page.match(/<img [^>]*>/g)) assert.match(i, /class="still".*alt=""|alt="[^"]+"/, i.slice(0, 60))
    for (const a of page.matchAll(/href="(http[^"]+)"/g)) assert.match(a[1], /^https:/)
  }
  for (const f of readdirSync(join(root, 'pictures'))) assert.ok(`${html}${manual}${css}`.includes(`pictures/${f}`), `nobody shows ${f}`)
  for (const f of readdirSync(join(root, 'films'))) assert.ok(html.includes(`films/${f}`), `nobody shows ${f}`)
  for (const [, f] of css.matchAll(/url\(([^)#]+)\)/g)) assert.ok(existsSync(join(root, f)), f)
  for (const js of readdirSync(join(root, 'js'))) for (const [, id] of readFileSync(join(root, 'js', js), 'utf8').matchAll(/\$\('#([\w-]+)/g)) assert.ok((js === 'manual.js' ? book : home).has(id), `${js}: #${id}`)
})
test('each download has its file name, size and fingerprint', () => {
  for (const f of ['RaptraSetup.exe', 'Raptra-Android.apk', 'Raptra-Mac-Apple.zip', 'Raptra-Mac-Intel.zip']) {
    assert.ok(html.includes(`href="https://github.com/mahasufwazeed/raptra/releases/latest/download/${f}"`), f); assert.match(html, new RegExp(`data-size="${f}">\\d+ MB<`)); assert.match(html, new RegExp(`data-sum="${f}">[0-9a-f]{64}<`)); assert.ok(manual.includes(`releases/latest/download/${f}"`), `manual: ${f}`)
  }
  // Both pages are made for the same version.
  const of = page => [/data-version>([\d.]+)</.exec(page)[1], /data-sum="RaptraSetup\.exe">([0-9a-f]+)</.exec(page)[1]]; assert.deepEqual(of(html), of(manual))
  // An iPhone gets its code without a click.
  assert.match(html, /<figure class="code" id="ios-code"><img src="pictures\/iphone-code\.svg"/)
})
test('only characters that the fonts have', () => {
  // As in the subsets that were made of Roboto Flex and Noto Sans Tamil.
  for (const [name, page] of [['index.html', html], ['manual.html', manual]]) for (const c of new Set(words(page.replace(/<(script|style)[\s\S]*?<\/\1>/g, '')))) assert.match(c, /[ -~\u00a0©·×ÄÖÜäöüßé–—‘’“”…€→↗−•°\u0b80-\u0bff\u200c\u200d]/, `${name}: ${c}`)
})
test('it is light', () => {
  const all = d => readdirSync(join(root, d), { withFileTypes: true }).filter(e => e.name !== 'out' && e.name !== 'films').reduce((n, e) => n + (e.isDirectory() ? all(join(d, e.name)) : statSync(join(root, d, e.name)).size), 0)
  assert.ok(all('.') < 1_000_000, `${all('.')} bytes`)
  // The videos wait until somebody presses play, and start before they are there completely.
  for (const v of html.match(/<video [^>]*>/g)) { assert.match(v, /preload="none"/); assert.match(v, /poster="/); assert.match(v, /aria-label="[^"]+"/); assert.doesNotMatch(v, /autoplay/) }
  for (const f of readdirSync(join(root, 'films'))) { const b = readFileSync(join(root, 'films', f)); assert.ok(b.length < 12_000_000, `${f}: ${b.length} bytes`); assert.ok(b.indexOf('moov') > 0 && b.indexOf('moov') < b.indexOf('mdat'), `${f} cannot start early`) }
})
test('publishing takes only what visitors need, with the full address', () => {
  const out = join(root, 'out'), run = (...a) => execFileSync(process.execPath, [join(root, 'publish.mjs'), ...a], { encoding: 'utf8', stdio: 'pipe', env: { ...process.env, VERCEL_PROJECT_PRODUCTION_URL: '' } })
  try {
    run('raptra.vercel.app'); const page = readFileSync(join(out, 'index.html'), 'utf8')
    assert.ok(page.includes('<meta property="og:image" content="https://raptra.vercel.app/pictures/share.jpg">')); assert.ok(page.includes('<link rel="canonical" href="https://raptra.vercel.app/">'))
    assert.deepEqual(readdirSync(out).sort(), ['404.html', 'LICENSE', 'films', 'fonts', 'index.html', 'js', 'manual.css', 'manual.html', 'pictures', 'robots.txt', 'site.css', 'sitemap.xml'])
    for (const [, f] of page.matchAll(/(?:src|href|poster)="((?:pictures|films|fonts|js)\/[^"]+|site\.css)"/g)) assert.ok(existsSync(join(out, f)), f)
    assert.ok(readFileSync(join(out, 'manual.html'), 'utf8').includes('<link rel="canonical" href="https://raptra.vercel.app/manual">')); assert.match(readFileSync(join(out, 'robots.txt'), 'utf8'), /Sitemap: https:\/\/raptra\.vercel\.app\/sitemap\.xml/)
    run(); assert.equal(readFileSync(join(out, 'index.html'), 'utf8'), html); assert.equal(readFileSync(join(out, 'manual.html'), 'utf8'), manual)
    assert.throws(() => run('"><script>'))
  } finally { rmSync(out, { recursive: true, force: true }) }
  const v = JSON.parse(readFileSync(join(root, 'vercel.json'), 'utf8')); assert.deepEqual(v.git.deploymentEnabled, { '**': false, main: true }); assert.equal(v.outputDirectory, 'out'); assert.equal(v.cleanUrls, true)
})
