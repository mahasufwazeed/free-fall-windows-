// The website without a browser: does it understand orders, and does everything it points to exist?
import test from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync, existsSync, readdirSync, rmSync, statSync } from 'node:fs'
import { execFileSync } from 'node:child_process'
import { join } from 'node:path'
import { fits, sum, understand } from '../website/js/words.js'
import { mine, newest } from '../website/js/downloads.js'

const root = join(import.meta.dirname, '../website'), html = readFileSync(join(root, 'index.html'), 'utf8'), css = readFileSync(join(root, 'site.css'), 'utf8')
const words = s => s.replace(/<[^>]+>/g, ' ').replace(/&gt;/g, '>').replace(/&amp;/g, '&').replace(/\s+/g, ' ').trim()

// The same list the page makes of itself, read from its source.
const what = []
for (const m of html.matchAll(/<(?:section|div) class="([^"]+)"(?: id="([^"]+)")? data-names="([^"]+)"[^>]*>([\s\S]*?)<\/h[12]>/g)) what.push({ kind: 'part', id: m[2] ?? m[1].split(' ')[0], names: [m[3], ...m[3].split(' '), words(m[4].slice(m[4].lastIndexOf('<h')))] })
let q = 0; for (const m of html.matchAll(/<details><summary>([^<]+)<\/summary><p>(.*?)<\/p>/g)) what.push({ kind: 'question', id: `faq-${q++}`, names: [m[1], `${m[1]} ${words(m[2])}`] })
for (const name of ['How it works', 'Phone', 'GitHub', 'Get Raptra', 'All devices', 'Send', 'Download for Windows', 'Download for Android', 'Portfolio', 'LinkedIn', 'What is new in this version', 'All orders in the handbook', 'Contributing']) what.push({ kind: 'button', id: name, names: [name] })
const go = text => { const o = understand(text, what); return `${o.do}${o.id ? ` ${o.id}` : ''}${o.to ? ` ${o.to}` : ''}${o.now ? ' now' : ''}` }

test('orders to go somewhere', () => {
  const want = { 'take me to the downloads': 'go download', 'Show me the downloads': 'go download', 'go to the phone part': 'go phone', 'where is privacy': 'go privacy', 'show safety': 'go safety', questions: 'go questions', 'who made this': 'go maker', 'how it works': 'go strike', 'show me how it works': 'go strike', stances: 'go stances', 'டவுன்லோட் காட்டு': 'go download', 'go to the top': 'scroll top', 'scroll down': 'scroll down', 'scroll up': 'scroll up', 'கீழே போ': 'scroll down', 'go to the end': 'scroll end' }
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
  const ids = new Set([...html.matchAll(/\bid="([^"]+)"/g)].map(m => m[1])); assert.equal(ids.size, [...html.matchAll(/\bid="/g)].length, 'an id is there twice')
  for (const [, to] of html.matchAll(/(?:href|for|aria-controls)="#?([^"]+)"/g)) if (!/[/.:]/.test(to)) assert.ok(ids.has(to), `#${to}`)
  for (const [, f] of html.matchAll(/(?:src|href|content)="((?:pictures|fonts|js)\/[^"]+|site\.css)"/g)) assert.ok(existsSync(join(root, f)), f)
  for (const [, f] of css.matchAll(/url\(([^)#]+)\)/g)) assert.ok(existsSync(join(root, f)), f)
  for (const js of readdirSync(join(root, 'js'))) for (const [, id] of readFileSync(join(root, 'js', js), 'utf8').matchAll(/\$\('#([\w-]+)/g)) assert.ok(ids.has(id), `${js}: #${id}`)
  for (const i of html.match(/<img [^>]*>/g)) assert.match(i, /class="still".*alt=""|alt="[^"]+"/, i.slice(0, 60))
  for (const a of html.matchAll(/href="(http[^"]+)"/g)) assert.match(a[1], /^https:/)
})
test('each download has its file name, size and fingerprint', () => {
  for (const f of ['RaptraSetup.exe', 'Raptra-Android.apk', 'Raptra-Mac-Apple.zip', 'Raptra-Mac-Intel.zip']) {
    assert.ok(html.includes(`href="https://github.com/mahasufwazeed/raptra/releases/latest/download/${f}"`), f); assert.match(html, new RegExp(`data-size="${f}">\\d+ MB<`)); assert.match(html, new RegExp(`data-sum="${f}">[0-9a-f]{64}<`))
  }
})
test('it is light', () => {
  const all = d => readdirSync(join(root, d), { withFileTypes: true }).filter(e => e.name !== 'out').reduce((n, e) => n + (e.isDirectory() ? all(join(d, e.name)) : statSync(join(root, d, e.name)).size), 0)
  assert.ok(all('.') < 900_000, `${all('.')} bytes`)
})
test('publishing takes only what visitors need, with the full address', () => {
  const out = join(root, 'out'), run = (...a) => execFileSync(process.execPath, [join(root, 'publish.mjs'), ...a], { encoding: 'utf8', stdio: 'pipe', env: { ...process.env, VERCEL_PROJECT_PRODUCTION_URL: '' } })
  try {
    run('raptra.vercel.app'); const page = readFileSync(join(out, 'index.html'), 'utf8')
    assert.ok(page.includes('<meta property="og:image" content="https://raptra.vercel.app/pictures/share.jpg">')); assert.ok(page.includes('<link rel="canonical" href="https://raptra.vercel.app/">'))
    assert.deepEqual(readdirSync(out).sort(), ['404.html', 'LICENSE', 'fonts', 'index.html', 'js', 'pictures', 'robots.txt', 'site.css'])
    for (const [, f] of page.matchAll(/(?:src|href)="((?:pictures|fonts|js)\/[^"]+|site\.css)"/g)) assert.ok(existsSync(join(out, f)), f)
    run(); assert.equal(readFileSync(join(out, 'index.html'), 'utf8'), html)
    assert.throws(() => run('"><script>'))
  } finally { rmSync(out, { recursive: true, force: true }) }
  const v = JSON.parse(readFileSync(join(root, 'vercel.json'), 'utf8')); assert.deepEqual(v.git.deploymentEnabled, { '**': false, main: true }); assert.equal(v.outputDirectory, 'out')
})
