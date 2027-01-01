// Raptra on an iPhone: what the screen shows, and what a tap does. The same pages as on Android.
import { Bells, Push, vigils } from './bells.js'
import { h, show } from './dom.js'
import { diamond, hunt, monitor, raptor, sign, wings, wordmark } from './draw.js'
import { Film } from './film.js'
import { Live } from './live.js'
import { Order } from './order.js'
import { Files, kindOf, lookAt, size, typeOf } from './parcel.js'
import { Speak } from './speak.js'
import { Tongue } from './tongue.js'
import { Link, Secret, fromBase64, readCode, says, everyRelay as relays } from './wire.js'
import { chime, wake } from './audio.js'
import * as kept from './store.js'
const { store } = kept

const MOST = 24, SMALL = 48, LARGE = 96
const phone = /iPad|Macintosh/.test(navigator.userAgent) && navigator.maxTouchPoints > 1 ? 'iPad' : /iPhone/.test(navigator.userAgent) ? 'iPhone' : /Android/.test(navigator.userAgent) ? 'Android phone' : /Mac/.test(navigator.userAgent) ? 'Mac' : 'Browser'
const apple = phone === 'iPhone' || phone === 'iPad'
// Safari 26 on an iPhone keeps Share inside its ••• menu.
const tucked = phone === 'iPhone' && +(/Version\/(\d+)/.exec(navigator.userAgent)?.[1] ?? 0) >= 26
const native = !!globalThis.webkit?.messageHandlers?.raptraNative
const inside = native || navigator.standalone === true || matchMedia('(display-mode: standalone)').matches

// What the screen shows

const ui = {
  pc: null, line: 'looking', word: null, state: null, stateAt: 0, sending: null, problem: null, locking: null, locking0: 0, pictureProblem: null,
  page: '', text: '', check: false, typing: false, code: '', closer: false, sure: false, search: '', full: false, copied: false,
  joining: null, digits: null, joinProblem: null, offered: null, ready: false,
  picked: [], bundle: null, filesNote: null, came: [],
  apps: [], appsProblem: null, opening: null, said: null, icons: new Map(),
}
let link = null, pairing = null
const root = document.getElementById('app')
let due = 0
function changed() { due ||= requestAnimationFrame(() => { due = 0; draw() }) }

const film = new Film(() => { if (film.now && ui.pictureProblem) ui.pictureProblem = null; if (film.now !== film.was || film.old !== film.wasOld) { film.was = film.now; film.wasOld = film.old; changed() } })
const here = () => ui.line === 'here' && !!ui.state
const to = {
  ask: (kind, more, instead) => { open(); const id = link?.ask(kind, more, instead); if (more?.files && ui.bundle) ui.bundle.order = id; return id }, sound: b => link?.sound(b),
  along: () => along(), unsent: () => unsent(),
  talk: (on, round) => { open(); link?.ask('talk', { on, round }, true); if (watching) watch(false) },
}
const files = new Files({
  post: (o, key) => link?.post(o, key), piece: (b, other) => link?.piece(b, other), here: () => here(),
  changed: () => { stayAwake(files.busy || ui.page === 'live'); settled(); changed() }, came: (blob, name) => { const c = { id: crypto.randomUUID(), name, blob, at: Date.now() }; ui.came.unshift(c); kept.keepCame(c.id, blob, name); if (!live.on && ui.touched && store.talk) chime().catch(() => { }); top(); changed() },
})
const order = new Order(to, changed)
const live = new Live(() => ({ state: ui.state, here: here(), pc: ui.pc?.name ?? 'The PC' }), to, changed)
const push = new Push(store, place => to.ask('push', { place }, true), changed)
const bells = new Bells(o => link?.post(o), b => {
  if (document.visibilityState !== 'visible') return
  // In a talk with the Live model the card is enough.
  if (!live.on && store.talk && ui.touched) { chime().catch(() => { }); setTimeout(() => { if (!live.on && document.visibilityState === 'visible') speak.say(b.text, ui.state?.lang || 'en') }, 900) }
  top()
})
const speak = new Speak(() => ({ state: ui.state, here: ui.line === 'here', delivered: !ui.sending, hearing: order.on || order.waits || live.on }), changed)

// The link

function open() {
  if (!ui.pc || link) return
  ui.line = 'looking'
  const mine = link = new Link(ui.pc, phone, {})
  const on = f => (...a) => { if (link === mine) { f(...a); changed() } }
  mine.told = {
    line: on(now => { const back = now === 'here' && ui.line !== now; ui.line = now; if (back && watching) watch(true); if (back) files.anew() }),
    word: on(w => { ui.word = w }),
    said: on(hear), sound: b => { if (link === mine) live.sound(b) },
    picture: on(jpeg => { ui.pictureProblem = null; film.show(jpeg, () => { }) }),
    piece: b => { if (link === mine) files.got(b) },
    film: p => { if (link === mine) film.show(p, (n, missing) => mine.seen(n, missing)) },
    arrived: on(id => { order.arrived(id); if (ui.bundle?.order === id) { ui.bundle.told = true; settled() } if (ui.sending?.id === id) { ui.sending = null; speak.look() } }),
    lost: on(what => {
      const pc = ui.pc?.name ?? 'The PC'
      if (ui.sending?.id === what.id) ui.sending = null
      if (what.files) unsent()
      if (what.t === 'do') ui.problem = `Not sent: ${pc} did not answer.`
      else if (what.t === 'voice') { order.over(); order.problem = `${pc} did not answer.` }
      else if (what.t === 'screen' || what.t === 'live') { if (watching && !film.now) ui.pictureProblem = `${pc} did not answer.` }
      else if (what.t === 'talk') { if (what.on) live.end(`${pc} did not answer.`) }
      else if (['answer', 'reply', 'stop'].includes(what.t)) ui.problem = `That did not reach ${pc}.`
      else if (what.t === 'open') opened(`${pc} did not answer, so nothing was opened.`, false)
      else if (what.t === 'apps') ui.appsProblem = `${pc} did not answer.`
      else if (what.t === 'say') live.lost()
      else if (what.t === 'lock') { ui.locking = null; ui.problem = `${pc} did not answer, so its locks are as they were.` }
      if (!['screen', 'live', 'talk', 'agent', 'lock', 'open', 'apps', 'icons', 'say', 'voice'].includes(what.t)) speak.lost('That did not reach the PC. Is it on and awake?')
    }),
  }
}
function close() { link?.end(); link = null }
/** Why the PC cannot be reached, and what to do. Null while it can, or while it is still being looked for. */
const noWay = () => navigator.onLine === false ? 'This phone has no internet right now.' : 'This network lets Raptra through to none of its relays. Try mobile data, or another Wi-Fi.'
const away = () => ui.line === 'nonet' ? noWay() : ui.line === 'silent' ? says(ui.word) : null

// Files that go along with an order. They start travelling as soon as they are chosen.

const chooser = document.body.appendChild(Object.assign(document.createElement('input'), { type: 'file', multiple: true, hidden: true }))
chooser.addEventListener('change', () => { add([...chooser.files]); chooser.value = '' })
const TOGETHER = 20
/** Why no file can go. Null: one can. The camera and the photos cover this page for a while, so the PC may just be coming back: then what it said last counts. */
function noFiles() {
  const pc = ui.pc?.name ?? 'The PC', most = ui.state?.files
  return !ui.state ? null : most === undefined ? 'To send files, update Raptra on the PC.' : !most ? `${pc} takes no files. That is switched off there, in Settings > Phone.` : null
}
function choosing() { ui.filesNote = here() ? noFiles() : 'The PC is not there yet.'; if (!ui.filesNote) chooser.click(); changed() }
function add(list) {
  if (!list.length) return
  if (ui.filesNote = noFiles()) { changed(); return }
  const most = ui.state?.files ?? Infinity, large = list.filter(f => f.size > most), fine = list.filter(f => f.size <= most), room = TOGETHER - ui.picked.length
  if (large.length) ui.filesNote = `${large.length > 1 ? `${large.length} files are` : `${large[0].name} is`} larger than ${size(most)}, the most over this connection.`
  else if (fine.length > room) ui.filesNote = `${TOGETHER} files at once are the most.`
  for (const file of fine.slice(0, room)) {
    const type = file.type || typeOf(file.name), kind = kindOf(file.name, type), p = { file, name: file.name, type, kind, item: files.send(file, file.name, type), thumb: kind === 'photo' ? URL.createObjectURL(file) : null, look: null }
    p.ready = lookAt(file, file.name, type).then(l => { if (!l || p.item.state === 'gone') return; p.look = l.look; if (l.small) p.thumb = URL.createObjectURL(l.small); files.send(l.look, 'look.jpg', 'image/jpeg', p.item.f); changed() })
    ui.picked.push(p)
  }
  changed()
}
function putOff(p) { files.drop(p.item); if (p.thumb) URL.revokeObjectURL(p.thumb); ui.picked = ui.picked.filter(x => x !== p); if (!ui.picked.length) ui.filesNote = null; changed() }
function again(p) { files.drop(p.item); p.item = files.send(p.file, p.name, p.type); if (p.look) files.send(p.look, 'look.jpg', 'image/jpeg', p.item.f); ui.filesNote = null; changed() }
const failed = () => { if (!ui.picked.some(p => p.item.state === 'failed')) return false; ui.filesNote = 'Not all of them can go. Tap one to try again, or take it off.'; changed(); return true }
/** Their numbers, once what the phone makes of them for the model is on its way, too. */
const numbers = async all => { await Promise.race([Promise.all(all.map(p => p.ready)), new Promise(r => setTimeout(r, 15_000))]); return all.map(p => p.item.f) }
/** For an order that was spoken. Until the PC has understood it, they stay in sight. */
async function along() { return ui.state?.question ? [] : numbers(ui.picked.filter(p => p.item.state !== 'failed')) }
/** An order has them now. What is still travelling is shown until it is there. */
function hand(text, told = false) { if (!ui.picked.length) return; ui.bundle = { all: ui.picked, text, told }; ui.picked = []; ui.filesNote = null; settled() }
function settled() {
  const all = ui.bundle?.all
  // An order that has not reached the PC yet may still come back, and they with it.
  if (!all || !ui.bundle.told || all.some(p => ['waits', 'goes'].includes(p.item.state))) return
  ui.bundle = null
  files.forget(all.map(p => p.item))
  for (const p of all) if (p.thumb) URL.revokeObjectURL(p.thumb)
}
/** The order did not get out: they are where they were. */
function unsent() { const b = ui.bundle; if (!b) return; ui.picked = [...b.all, ...ui.picked]; ui.text ||= b.text; ui.bundle = null }
function takeBack() { for (const p of ui.bundle?.all ?? []) files.drop(p.item); ui.bundle = ui.sending = null; to.ask('stop'); changed() }
document.addEventListener('dragover', e => { if (e.dataTransfer?.types.includes('Files')) e.preventDefault() })
document.addEventListener('drop', e => { if (e.dataTransfer?.files.length) { e.preventDefault(); if (ui.pc) add([...e.dataTransfer.files]) } })

// Files that came from the PC

const shares = c => { try { return navigator.canShare?.({ files: [new File([c.blob], c.name, { type: c.blob.type || typeOf(c.name) })] }) } catch { return false } }
async function save(c) {
  if (shares(c)) { try { await navigator.share({ files: [new File([c.blob], c.name, { type: c.blob.type || typeOf(c.name) })] }); return } catch (e) { if (e.name === 'AbortError') return } }
  const a = Object.assign(document.createElement('a'), { href: URL.createObjectURL(c.blob), download: c.name })
  a.click()
  setTimeout(() => URL.revokeObjectURL(a.href), 60_000)
}
async function take(c) { try { await navigator.clipboard.writeText(c.words); c.taken = true } catch { ui.problem = 'It could not be copied. Hold a finger on the text to select it.' } changed() }
function putAway(c) { if (c.url) URL.revokeObjectURL(c.url); ui.came = ui.came.filter(x => x !== c); kept.dropCame(c.id); changed() }

function hear(o) {
  const pc = ui.pc?.name ?? 'The PC'
  if (o.t === 'state') {
    if (ui.locking && (same(locksOf(o), ui.locking) || !same(locksOf(o), locksOf(ui.state)) || o.lock?.note)) ui.locking = null
    ui.state = o
    ui.stateAt = performance.now()
    push.look(o.push)
    if (o.note && order.waits) order.over()
    speak.look()
    live.look()
    if (o.question?.id !== ui.asked) { ui.asked = o.question?.id; if (o.question && !live.on) { if (ui.touched && store.talk) chime().catch(() => { }); top() } }
  } else if (o.t === 'heard') {
    if (!order.waits) return
    order.over()
    if (!o.text) { order.problem = 'I could not hear that. Please say it again.'; speak.say(Tongue.say('I could not hear that. Please say it again.', store.tongue), store.tongue); return }
    if (!o.sure && !Tongue.answer(o.text)) { ui.text = o.text; ui.check = true; return }
    ui.you = o.text
    if (!ui.picked.length) remember(o.text)
    if (order.took) hand(o.text, true)
    order.took = false
    speak.asked(true)
  } else if (o.t === 'words') live.words(o)
  else if (o.t === 'bell') bells.heard(o)
  else if (o.t === 'apps') { const all = apps(o.apps); ui.appsProblem = o.why || null; if (all.length) { ui.apps = all; keepShortcuts(store.shortcuts.map(c => all.find(a => a[0] === c[0]) ?? c)) } }
  else if (o.t === 'icons') iconsCame(o)
  else if (o.t === 'opened') { if (o.app === ui.opening) opened(o.said, !!o.ok) }
  else if (o.t === 'noscreen') ui.pictureProblem = o.why
  else if (/^file/.test(o.t)) files.said(o)
  else if (o.t === 'gone') forget(`${pc} removed this phone. Connect it again if that was not meant.`)
}

// What the user wants

function ask(text, spoken = false) {
  const t = text.trim()
  if (!t) return
  ui.problem = order.problem = null
  ui.you = null
  const id = to.ask('do', { text: t, spoken })
  if (!id) return
  ui.sending = { id, text: t }
  remember(t)
  speak.asked(spoken)
  top()
  changed()
}
/** The same with the files that were chosen. Without words they are only kept on the PC. */
async function askWith(text) {
  const t = text.trim(), all = ui.picked
  ui.problem = order.problem = ui.you = null
  hand(t)
  top()
  changed()
  const numbered = await numbers(all)
  if (all.some(p => p.item.state === 'gone')) return // taken back meanwhile
  const id = to.ask('do', { text: t, spoken: false, files: numbered })
  if (!id) return
  ui.sending = { id, text: t || 'Keep it on the PC' }
  if (t) store.tongue = Tongue.of(t, store.tongue)
  speak.asked(false)
  changed()
}
const small = t => !!Tongue.answer(t) || /^(yes|yeah|yep|ok|okay|sure|do it( now)?|go ahead|stop|cancel|never mind|thank you|thanks|that's all|continue the task)$/i.test(t.trim().replace(/[.!]+$/, ''))
function remember(t) { if (!Tongue.answer(t)) store.tongue = Tongue.of(t, store.tongue); if (!small(t)) store.recent = [t, ...store.recent.filter(x => x !== t)].slice(0, 6) }
function answer(q, yes) { speak.quiet(); order.cancel(); ui.given = q; to.ask('answer', { q, yes }); changed() }
function stop() { speak.quiet(); to.ask('stop'); live.end('Stopped.'); changed() }
function clear() { ui.problem = ui.you = null; to.ask('clear') }
function top() { requestAnimationFrame(() => root.querySelector('.remote .scroll')?.scrollTo({ top: 0, behavior: 'smooth' })) }

const locksOf = s => s?.lock ? { display: !!s.lock.display, input: !!s.lock.input } : null
const same = (a, b) => a?.display === b?.display && a?.input === b?.input
function lock(want) { ui.problem = null; ui.locking = want; ui.locking0 = Math.max(ui.locking0 + 1, Date.now()); to.ask('lock', { ...want, n: ui.locking0 }, true); changed() }

// The live picture

let watching = false, look = 0, keep = 0, drop = 0
function watch(whole = true) {
  if (!watching) look = Math.max(look + 1, Date.now())
  watching = true
  clearTimeout(keep); clearTimeout(drop)
  const moves = ui.state?.live, dear = store.saving
  if (moves) link?.ask('live', { on: true, look, soft: true, edge: dear ? 1280 : 1600, rate: live.on ? (dear ? 40 : 130) : dear ? 60 : 200 /* the voices need room */, whole }, true)
  else if (here()) link?.ask('screen')
  keep = setTimeout(() => { if (watching) watch(!film.now) }, moves ? 20_000 : !ui.state ? 500 : dear ? 6000 : 2500)
}
function unwatch() {
  if (!watching) return
  watching = false
  clearTimeout(keep)
  if (ui.state?.live) link?.ask('live', { on: false, look }, true)
  film.rest()
  drop = setTimeout(() => { if (!watching) film.end() }, 180_000)
  ui.pictureProblem = null
}
let awake = null
async function stayAwake(yes) { try { if (yes && !awake) { awake = await navigator.wakeLock?.request('screen'); awake?.addEventListener('release', () => { awake = null }) } else if (!yes) { const w = awake; awake = null; await w?.release() } } catch { } }

function openLive() { order.cancel(); speak.drop(); ui.page = 'live'; ui.closer = false; watch(); stayAwake(true); if (store.agent && live.names.length) live.start(); changed() }
function closeLive() { live.end(); order.cancel(); ui.page = ''; unwatch(); stayAwake(false); changed() }

// The apps of the PC

const apps = list => { const seen = new Set(); return (Array.isArray(list) ? list : []).filter(a => Array.isArray(a) && /^[0-9a-f]{16}$/.test(a[0]) && a[1]?.trim() && !seen.has(a[0]) && seen.add(a[0])).map(a => [a[0], String(a[1])]) }
const keepShortcuts = now => { if (JSON.stringify(now) !== JSON.stringify(store.shortcuts)) store.shortcuts = now }
let late = 0, quietly = 0
function opened(words, ok) { ui.opening = null; clearTimeout(late); ui.said = { words, ok }; clearTimeout(quietly); if (ok) quietly = setTimeout(() => { ui.said = null; changed() }, 5000) }
function openApp(a) {
  letGo()
  if (ui.opening) return
  ui.said = ui.problem = null
  ui.opening = a[0]
  to.ask('open', { app: a[0] }, true)
  clearTimeout(late)
  late = setTimeout(() => { opened(`${ui.pc?.name ?? 'The PC'} did not say whether it is open. The live view shows it.`, false); changed() }, 27_000)
  changed()
}
function choose() {
  ui.page = 'apps'; ui.search = ''; ui.full = false
  let times = 0
  const again = () => { if (ui.page !== 'apps' || times++ > 3 || (times > 1 && ui.apps.length)) return; to.ask('apps', {}, true); setTimeout(again, 8000) }
  again()
  changed()
}
function toggle(a) { const now = store.shortcuts, on = now.some(x => x[0] === a[0]); ui.full = !on && now.length >= MOST; if (!ui.full) keepShortcuts(on ? now.filter(x => x[0] !== a[0]) : [...now, a]); changed() }

// Each picture is asked for once and then kept, so that it costs mobile data only the first time.
const wanted = new Map(), askedAt = new Map()
let asking = 0
function icon(a, edge) {
  const key = `${a[0]}-${edge}`, got = ui.icons.get(key) ?? ui.icons.get(`${a[0]}-${edge === SMALL ? LARGE : SMALL}`)
  if (got === undefined) { ui.icons.set(key, null); kept.readIcon(key).then(png => { if (png) { ui.icons.set(key, url(png)); changed() } else { wanted.set(key, { id: a[0], edge }); fetchIcons() } }) }
  return got ? h('span.icon' + (edge === SMALL ? '.small' : ''), {}, h('img', { src: got, alt: '' })) : h('span.icon.none.cut' + (edge === SMALL ? '.small' : ''), { 'aria-hidden': 'true' }, a[1][0].toUpperCase())
}
const url = png => URL.createObjectURL(new Blob([png], { type: 'image/png' }))
function fetchIcons() {
  clearTimeout(asking)
  if (!wanted.size) return
  if (here() && ui.state.apps) {
    const t = Date.now(), can = [...wanted].filter(([k]) => t - (askedAt.get(k) ?? 0) > 9000), edge = can[0]?.[1].edge, now = can.filter(([, w]) => w.edge === edge).slice(0, edge === LARGE ? 6 : 12)
    if (edge && [...askedAt].filter(([k, at]) => wanted.has(k) && t - at < 9000).length < 18) { for (const [k] of now) askedAt.set(k, t); link?.ask('icons', { of: now.map(([, w]) => w.id), edge }) }
  }
  asking = setTimeout(fetchIcons, 700)
}
function iconsCame(o) {
  for (const [id, v] of Object.entries(o.icons ?? {})) {
    const key = `${id}-${o.edge}`
    if (!/^[0-9a-f]{16}-[0-9]{2,3}$/.test(key)) continue
    wanted.delete(key)
    const png = fromBase64(String(v))
    if (png?.length) { ui.icons.set(key, url(png)); kept.keepIcon(key, png) }
  }
  fetchIcons()
}

// Connecting a PC

const mark = async code => [...new Uint8Array(await crypto.subtle.digest('SHA-256', new TextEncoder().encode(code)))].slice(0, 8).join('.')
async function join(code) {
  // Whatever goes wrong inside, a tap never ends in silence.
  try { await linkTo(code) } catch (e) { cancelJoin(); ui.joinProblem = `This browser could not link it: ${e?.message || e}`; changed() }
}
async function linkTo(code) {
  const p = readCode(code)
  if (!p) { ui.joinProblem = 'That is not the code of a PC. On the PC open Raptra, Settings, Phone, and choose “Connect a phone”.'; changed(); return }
  cancelJoin()
  const secret = await Secret.of(p.secret), used = await mark(code.replace(/^.*?(s=)/, '$1'))
  ui.joining = { name: p.name }
  ui.joinProblem = null
  const mine = pairing = new Link({ secret, relays: p.relays }, phone, {}), on = f => (...a) => { if (pairing === mine) { f(...a); changed() } }
  mine.told = {
    line: on(now => { ui.joinProblem = now === 'nonet' ? noWay() : now === 'silent' ? 'The PC does not answer. Is it online? The code may also be too old: make a new one.' : null }),
    digits: on(d => { ui.digits = d }),
    said: on(async o => {
      if (o.t === 'refused') { cancelJoin(); ui.joinProblem = 'It was refused on the PC.'; return }
      const raw = o.t === 'paired' && fromBase64(o.secret ?? '')
      if (raw?.length !== Secret.SIZE) return
      cancelJoin()
      const pc = { id: o.id, name: o.pc?.trim() || p.name, relays: p.relays, secret: await Secret.of(raw) }
      try { await kept.keepPc(pc); if (!await kept.readPc()) throw 0 } catch { ui.joinProblem = 'This browser keeps nothing, maybe because it is a private window. The PC is linked only until this page is closed.' }
      store.used = used
      // The code is worth nothing any more, and it does not have to stand in the address.
      if (location.hash) history.replaceState(null, '', location.pathname)
      navigator.storage?.persist?.()
      ui.offered = null
      ui.state = ui.word = null
      ui.pc = pc
      open()
      changed()
    }),
  }
  changed()
}
function cancelJoin() { pairing?.end(); pairing = null; ui.joining = ui.digits = null }
function leave() { link?.ask('leave'); const l = link; link = null; setTimeout(() => l?.end(), 3000); forget(null) }
function forget(why) {
  close()
  live.end(null, false)
  order.cancel()
  speak.drop()
  bells.forget()
  if (store.bells) push.off(false)
  unwatch()
  film.end()
  stayAwake(false)
  kept.forgetPc().catch(() => { })
  kept.forget()
  kept.dropCame()
  for (const p of [...ui.picked, ...ui.bundle?.all ?? []]) files.drop(p.item)
  for (const u of ui.icons.values()) if (u) URL.revokeObjectURL(u)
  ui.icons.clear()
  Object.assign(ui, { pc: null, state: null, page: '', locking: null, sending: null, problem: null, order: null, you: null, picked: [], bundle: null, filesNote: null, came: [], apps: [], said: null, joinProblem: why, sure: false })
}

// Pieces of the page

const part = (text, color = '') => h('div.part' + (color && '.' + color), {}, text)
const note = (text, color = '') => h('div.note' + (color && '.' + color), {}, text)
const title = (text, size, more = '') => h('div.title' + more, size ? { css: { 'font-size': size + 'px' } } : {}, text)
const card = (color, ...c) => h('div.card.cut' + (color && '.' + color), {}, c)
const act = (text, onclick, more = '', props = {}, icon) => h('button.act.cut' + more, { onclick, type: 'button', ...props }, icon && sign(icon, 20), text)
const say = (text, onclick, more = '') => h('button.say' + more, { onclick, type: 'button' }, text)
const key = (icon, about, onclick, more = '', props = {}) => h('button.key' + (/fill|stop|calm/.test(more) ? '.cut' : '') + more, { onclick, type: 'button', 'aria-label': about, title: about, ...props }, sign(icon, /big/.test(more) ? 28 : 24))
const choice = (name, about, on, set) => h('button.choice', { type: 'button', role: 'switch', 'aria-checked': String(on), onclick: () => { set(!on); changed() } }, h('span.grow', {}, h(about ? 'b' : 'span', {}, name), about && note(about)), h('span.latch.cut'))
const pick = (name, all, now, set) => h('div', {}, name, h('div.pick.cut', { role: 'radiogroup', 'aria-label': name }, all.map(([label, value]) => h('button', { type: 'button', role: 'radio', 'aria-checked': String(value === now), onclick: () => { set(value); changed() } }, label))))
const step = (x, large) => h('div.step' + (large ? '.large' : '') + (x.state === 'later' ? '.later' : ''), {}, diamond(x.state || 'active', 12, ['done', 'failed'].includes(x.state) ? x.state : null), h('span.grow', {}, x.text), x.time && x.time.length < 9 && note(x.time))
const stance = m => ({ DryRun: 'Scout', 'Dry run': 'Scout', Background: 'Shadow', Drive: 'Strike', Guide: 'Coach' })[m] ?? m ?? ''
const sayIt = () => `Say “${Tongue.word('now', store.tongue)}” or “${Tongue.word('no', store.tongue)}”`
const paper = (name, back, under, inner, done) => h('div.page', { key: name, role: 'dialog', 'aria-label': name }, h('div.top', {}, h('div.grow', {}, title(name, 24, '.one'), under && note(under)), done ? act('Done', back, '.main') : key('close', 'Close', back)), h('div.scroll', {}, h('div.inner', {}, inner)))

/** Enter sends; with Shift it is a new line. */
let breaks = false
function bar(hint, send) {
  const grow = e => { e.style.height = '56px'; e.style.height = Math.min(144, e.scrollHeight) + 'px' }
  return h('label.field.cut.grow', {}, h('textarea', { rows: 1, placeholder: hint, 'aria-label': hint, enterkeyhint: 'send', autocapitalize: 'sentences', value: ui.text,
    onvalue: grow, oninput: e => { ui.text = e.target.value; grow(e.target); changed() }, onpaste: e => { const f = [...e.clipboardData?.files ?? []]; if (f.length) { e.preventDefault(); add(f) } }, onkeydown: e => { breaks = e.shiftKey; if (e.key === 'Enter' && !e.shiftKey && !e.isComposing) { e.preventDefault(); send() } },
    // Some keyboards of an iPhone name no key and only say that a new line is wanted.
    onbeforeinput: e => { if (/^insert(LineBreak|Paragraph)$/.test(e.inputType) && !breaks) { e.preventDefault(); send() } } }), (ui.text.trim() || ui.picked.length > 0) && key('send', 'Send', send, '.accent'))
}
const plus = () => key('add', 'Add photos, videos or files', choosing, '.plus')
const SIGN = { photo: 'photo', film: 'film', sound: 'music', paper: 'paper' }
const progress = i => i.state === 'there' ? size(i.size) : i.state === 'failed' ? 'Tap to try again' : i.part > 0 ? `${Math.min(99, Math.floor(i.part * 100))} % of ${size(i.size)}` : size(i.size)
/** One file: what it looks like, its name, and how far it is. */
const parcel = (p, off) => h('div.parcel.cut' + (p.item.state === 'failed' ? '.b' : ''), { key: p.item.f, role: 'group', 'aria-label': p.name },
  h('button.what', { type: 'button', disabled: p.item.state !== 'failed', 'aria-label': p.item.state === 'failed' ? `Try ${p.name} again` : p.name, onclick: () => again(p) }, h('span.thumb', {}, p.thumb ? h('img', { src: p.thumb, alt: '' }) : sign(SIGN[p.kind], 24)), h('span.grow', {}, h('span.one', {}, p.name), h('span.far' + (p.item.state === 'failed' ? '.bad' : ''), {}, p.item.state === 'failed' && p.item.why ? p.item.why : progress(p.item)))),
  off && key('close', `Take ${p.name} off`, off, '.off'), ['waits', 'goes'].includes(p.item.state) && h('div.load', {}, h('div', { css: { width: `${p.item.part * 100}%` } })))
/** Above the field: what will go along. */
const picked = () => [ui.filesNote && h('div', { key: 'filesnote', css: { 'padding-bottom': '8px' } }, note(ui.filesNote, 'wait')), ui.picked.length > 0 && h('div.picked', { key: 'picked' }, ui.picked.map(p => parcel(p, () => putOff(p))))]
const hintWith = hint => !ui.picked.length ? hint : ui.state?.question || ui.state?.asks ? 'Your answer' : ui.picked.length > 1 ? 'What to do with them?' : 'What to do with it?'
/** An order whose files are still on their way. */
const travelling = () => ui.bundle && h('div.card.cut.p', { key: 'bundle' }, part(`On its way to ${ui.pc.name}`, 'accent'), ui.bundle.text && h('div', {}, ui.bundle.text), h('div.col', { css: { gap: '8px' } }, ui.bundle.all.map(p => parcel(p))), note(`${ui.pc.name} begins when all of it is there. Keep Raptra open until then.`), h('div', {}, say('Take it back', takeBack, '.soft')))
const arriving = () => { const i = files.coming; return i && h('div.card.cut.g', { key: 'coming', role: 'group', 'aria-label': `${i.name} is coming` }, part(`Coming from ${ui.pc.name}`, 'good'), h('div.one', {}, i.name), note(`${Math.min(99, Math.floor(i.into.part * 100))} % of ${size(i.size)}`), h('div.load', {}, h('div', { css: { width: `${i.into.part * 100}%` } }))) }
/** What the PC sent to this phone. */
const arrivals = () => ui.came.map(c => { const kind = kindOf(c.name, c.blob.type); c.url ??= kind === 'photo' ? URL.createObjectURL(c.blob) : null
  // A short text, such as a link that was copied on the PC, is there to be read and used at once.
  if (c.words === undefined) { c.words = null; if (/\.txt$/i.test(c.name) && c.blob.size <= 20_000) c.blob.text().then(t => { c.words = t.trim() || null; changed() }) }
  return h('div.card.cut.g', { key: c.id }, part(`From ${ui.pc.name}`, 'good'), c.url && h('img.sent', { src: c.url, alt: c.name }), h('div.row', {}, !c.url && sign(SIGN[kind], 28), h('div.grow', {}, h('div.one', {}, c.name), note(size(c.blob.size)))), c.words && h('div.text.came', {}, /^https:\/\/\S+$/i.test(c.words) ? h('a', { href: c.words, target: '_blank', rel: 'noopener noreferrer' }, c.words) : c.words), h('div.pair', {}, act('Put away', () => putAway(c)), c.words ? act(c.taken ? 'Copied' : 'Copy', () => take(c), '.main') : act(navigator.canShare ? 'Save or share' : 'Save', () => save(c), '.main'))) })
const ringing = () => bells.all.map(b => h('div.card.cut.g', { key: `bell-${b.id}` }, h('div.row', {}, h('div.grow', {}, part(b.title, 'good')), b.at > 0 && note(new Date(b.at).toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' }))),
  h('div.ask', {}, b.text), h('div', {}, say('Put it away', () => { bells.away(b); changed() }, '.soft'))))
/** Only a page on the home screen of an iPhone may send messages while it is closed. */
function closed() {
  const name = phone === 'Browser' || phone === 'Mac' ? 'browser' : phone
  if (push.on) return note(`You can close Raptra. This ${name} shows a message when it has happened.`)
  if (!ui.state.push || native) return note('Leave Raptra open here to hear it. On the PC you hear it too.')
  if (!push.can) return note(apple && !inside ? 'To hear it while Raptra is closed, put Raptra on the home screen: Share, then “Add to Home Screen”.' : 'Leave Raptra open here to hear it. On the PC you hear it too.')
  if (push.refused) return note(`Messages are switched off for Raptra in the settings of this ${name}. Until they are on, leave Raptra open here to hear it.`)
  return [push.problem && note(push.problem, 'bad'), act('Also tell me while Raptra is closed', () => push.allow(ui.state.push), '', { disabled: push.busy })]
}
function vigil() {
  const all = vigils(ui.state)
  return all.length > 0 && h('div.card.cut.p', { key: 'watch' }, part('Keeping watch'), all.map(v => h('div.row', { key: v.id }, h('div.grow', {}, h('div', {}, v.what), v.seen && note(v.seen)), act('End', () => to.ask('unwatch', { id: v.id }), '', { 'aria-label': `Stop keeping watch: ${v.what}` }))), closed())
}
function sent() { const e = document.activeElement; if (e?.tagName === 'TEXTAREA') { e.value = ''; e.style.height = '56px'; e.blur() } ui.text = ''; ui.check = false }

function question(q, tight) {
  const left = Math.max(0, (q.left ?? 0) - (performance.now() - ui.stateAt) / 1000)
  if (ui.askId !== q.id) { ui.askId = q.id; ui.askAll = Math.max(1, left) }
  const given = ui.given === q.id, buttons = [h('div.pair', {}, act('No', () => answer(q.id, false), '.high', { disabled: given }), act('Do it now', () => answer(q.id, true), '.main.high', { disabled: given })), h('div.clock', {}, h('div', { css: { width: `${Math.min(100, left / ui.askAll * 100)}%` } }))]
  const words = [h('div.ask', {}, q.ask), q.why && note(q.why)]
  return tight ? h('div.question', { key: 'question', role: 'alertdialog', 'aria-label': 'Raptra asks' }, h('div.space', {}, part('Raptra asks', 'wait'), title(`${Math.floor(left)} s`, 18, '.wait')), words, !q.hands && live.on && !live.silent && note(sayIt() + '.'), buttons)
    : h('div.card.cut.w', { key: 'question', role: 'alertdialog', 'aria-label': 'Raptra asks' }, h('div.row', {}, raptor(34, 'waiting'), h('div.grow', {}, part('Raptra asks', 'wait')), title(`${Math.floor(left)} s`, 22, '.wait')), words, buttons, note('No answer means no.'))
}
setInterval(() => { if (ui.state?.question) changed() }, 250)
setInterval(() => { if (ui.line === 'silent') changed() }, 20_000) // what it says gets older

// The pages

function joinPage() {
  if (ui.joining) return h('div.page', { key: 'joining' }, h('div.scroll', {}, h('div.join', {}, h('div.row', {}, raptor(30), wordmark(15)), h('div', { css: { height: '40px' } }), raptor(96, ui.digits ? 'waiting' : 'thinking'),
    title(ui.digits ? `Allow it on ${ui.joining.name}` : `Looking for ${ui.joining.name}`, 28),
    ui.digits ? [h('div.digits', { role: 'img', 'aria-label': `Digits ${ui.digits}` }, [...ui.digits].map(d => h('div.digit.cut', {}, d))), note('The PC must show the same four digits. Then choose “Allow” there.')] : hunt(40),
    ui.joinProblem && note(ui.joinProblem, 'bad'), h('div', {}, act('Cancel', () => { cancelJoin(); changed() })))))
  const way = (n, t) => h('div.way', {}, h('div.num', {}, n), h('div', {}, t))
  const offered = ui.offered, name = offered && (readCode(offered)?.name ?? 'your PC'), home = apple && !inside
  const paste = async () => { try { ui.code = await navigator.clipboard.readText(); join(ui.code) } catch { ui.joinProblem = 'Paste it into the field: hold a finger on it, then choose Paste.'; changed() } }
  return h('div.page', { key: 'join' }, h('div.scroll', {}, h('div.join', {},
    h('div.row', { css: { gap: '18px' } }, raptor(84), h('div', {}, wordmark(26), title('Sees. Dives. Strikes.', 17, '.accent'))),
    h('div', { css: { color: 'var(--ink2)' } }, `Give the order here, and Raptra strikes on your PC, wherever you are. Anything risky waits for your yes on this ${phone === 'Browser' || phone === 'Mac' ? 'screen' : phone}.`),
    offered && home ? [part('First, to the home screen'), h('div.ways', {}, way('1', h('span.row', { css: { gap: '6px' } }, ...tucked ? ['Tap •••, then Share', sign('share', 22)] : ['Tap Share', sign('share', 22), 'in Safari'])), way('2', 'Choose “Add to Home Screen”'), way('3', `Open Raptra there and link ${name}`)), note('Raptra then has its own icon and the whole screen, and the link to your PC stays. Safari forgets the pages you do not visit for a week.')]
      : offered ? [part('Link your PC'), note(`This is the code of ${name}. It works for five minutes.`)]
        : [part('Link your PC'), h('div.ways', {}, way('1', 'Open Raptra on the PC'), way('2', 'Settings, Phone, “Connect a phone”, then iPhone'), way('3', native ? 'Scan the code inside Raptra, or paste it here' : inside ? 'Copy the code there or with the camera, and paste it here' : 'Point the camera of the phone at the code'))],
  )), h('div.base', {}, ui.joinProblem && note(ui.joinProblem, 'bad'),
    offered && !home && act(`Link ${name}`, () => join(offered), '.main.high'),
    offered && home && [act('Link it here in Safari instead', () => join(offered), '.high'), say(ui.copied ? 'Copied. Paste it in Raptra' : 'Raptra is there already? Copy the code', async () => { try { await navigator.clipboard.writeText(offered); ui.copied = true } catch { ui.joinProblem = 'It could not be copied.' } changed() }, '.soft')],
    ui.typing ? [h('label.field.cut', {}, h('input', { placeholder: 'https://…#s=…', 'aria-label': 'Code', value: ui.code, autocapitalize: 'off', autocomplete: 'off', autocorrect: 'off', spellcheck: 'false', enterkeyhint: 'go', oninput: e => { ui.code = e.target.value; changed() }, onkeydown: e => { if (e.key === 'Enter') { e.target.blur(); join(ui.code) } } })), h('div.pair', {}, act('Paste', paste), act('Connect', () => join(ui.code), '.main', { disabled: !ui.code.trim() }))]
      : offered ? null : [native && act('Scan the code', () => webkit.messageHandlers.raptraNative.postMessage('scan'), '.main.high'), act('Paste the code', () => { ui.typing = true; changed(); if (!native) paste() }, native ? '.high' : '.main.high')]))
}

function remote() {
  const s = ui.state, on = here(), q = s?.question, busy = on && s.busy, task = s?.task, done = task?.ended, pc = ui.pc.name, asks = s?.asks || ''
  const mood = order.on ? 'listening' : !on || q || asks || s.locked || s.ready === false ? 'waiting' : busy || ui.sending || order.waits ? 'working' : done ? (task.landed ? 'done' : 'trouble') : 'ready'
  const line = ui.line === 'nonet' ? 'No connection' : ui.line === 'silent' ? 'Not there right now' : !on ? 'Finding it' : s.locked ? 'Linked. The PC is locked' : s.ready === false ? 'Linked. Raptra is starting there' : `Linked · ${stance(s.mode)}`
  const send = () => { const t = ui.text; if (ui.picked.length && !small(t) && (t.trim() || !q)) { if (failed()) return; sent(); askWith(t); return } if (!t.trim()) return; sent(); ask(t) }
  const answered = s?.answer && !asks, trouble = s?.trouble && s.trouble !== task?.problem && s.trouble
  return h('div.page.remote', { key: 'remote' },
    h('div.head', {}, raptor(42, mood), h('div.grow', {}, title(pc, 20, '.one'), note(line)), key(store.talk ? 'sound' : 'silent', store.talk ? 'Talking is on' : 'Talking is off', () => { store.talk = !store.talk; if (!store.talk) speak.drop(); changed() }), key('more', 'Settings', () => { ui.page = 'settings'; ui.sure = false; changed() })),
    h('div.scroll', {}, h('div.stage', { 'aria-live': 'polite' },
      ui.problem && card('b', note(ui.problem, 'ink')),
      away() && card('w', note(away(), 'ink'), h('div', {}, say('Try again', () => { link?.again(); ui.line = 'looking'; changed() }))),
      s?.note && card('w', note(s.note, 'ink')), ui.joinProblem && card('w', note(ui.joinProblem, 'ink')),
      q && question(q),
      ringing(),
      arriving(),
      arrivals(),
      h('div.tiles', { key: 'tiles' },
        h('div.tilebox', {}, h('button.tile.cut', { type: 'button', 'aria-label': 'Live: see the PC and talk', disabled: !on, onclick: openLive }, sign('screen'), h('div', {}, title('Live view'), note(store.agent && live.names.length ? `With ${live.name}` : 'See it and talk')))),
        seal(on)),
      (s?.apps || store.shortcuts.length > 0) && shortcuts(),
      vigil(),
      travelling(),
      s?.waits > 0 && !ui.bundle && !ui.picked.length && !ui.sending && card('w', note(`${pc} waits for files that were on their way when Raptra was closed here. Please choose them again.`, 'ink'), h('div', {}, say('Never mind', () => to.ask('stop'), '.soft'))),
      ui.sending && !ui.bundle && card('', part(`On its way to ${pc}`), h('div', {}, ui.sending.text)),
      ui.you && !task && !asks && card('', part('You said'), h('div', {}, ui.you)),
      task && h('div.card.cut' + (done ? (task.landed ? '.g' : '.b') : '.p'), { key: 'task' }, part(!done ? 'On target' : task.landed ? 'Struck' : 'Missed', !done ? 'accent' : task.landed ? 'good' : 'bad'), title(task.title, 19),
        h('div', { css: { 'font-weight': '600', 'font-size': '14px', color: !done ? 'var(--accent)' : task.landed ? 'var(--good)' : 'var(--bad)' } }, !done ? s.line : Tongue.say(task.landed ? 'Done.' : 'Not done.', s.lang).replace(/[.।]+$/, '')), done && task.problem && note(task.problem, 'bad'),
        s.plan?.length > 0 && h('div', {}, s.plan.map(x => step(x, true))), s.steps?.length > 0 && h('div', {}, s.steps.slice(s.plan?.length ? -4 : -12).map(x => step(x)))),
      asks ? card('w', part('Raptra asks', 'wait'), h('div.text', {}, asks), note('Say or type your answer.')) : answered && h('div.card.cut.g', { key: 'answer' }, h('div.row', { css: { 'align-items': 'flex-start' } }, h('div.text.grow', { css: { 'font-size': '17px', 'line-height': '25px' } }, s.answer), key('sound', 'Say it', () => speak.say(s.answer, s.lang || 'en')))),
      trouble && card('b', note(trouble, 'ink')),
      task && !busy && !q && h('div', {}, say('Clear', clear, '.soft')),
      !task && !answered && !asks && !ui.sending && !ui.bundle && !q && !ui.you && ideas(s?.left))),
    h('div.dock', {}, order.on ? [!q && picked(), listening(q, asks)] : [
      (order.problem || ui.check || speak.trouble || order.waits) && h('div', { css: { 'padding-bottom': '8px' } }, order.problem ? note(order.problem, 'bad') : order.waits ? h('div.row', {}, hunt(20), note(`${pc} is writing it down`)) : note(ui.check ? 'Is this right? Then send it.' : speak.trouble, 'wait')),
      picked(),
      h('div.bar', {}, plus(), bar(hintWith(asks ? 'Your answer' : busy ? 'Type' : 'Type an order'), send), busy && key('stop', 'Stop', stop, '.big.stop'), key('mic', 'Talk', talk, '.big.fill', { disabled: order.waits })),
      speak.speaking && h('div.space', {}, h('span'), say('Quiet', () => speak.quiet()))]))
}
function talk() {
  speak.quiet()
  ui.problem = null
  if (here() && !ui.state.hears) { order.problem = 'To talk to the PC from here, update Raptra on the PC. You can also type, or use the microphone on the keyboard.'; changed(); return }
  if (!here()) { order.problem = 'The PC is not there yet.'; changed(); return }
  ui.check = false
  order.start()
}
const listening = (q, asks) => [h('div', { css: { 'font-size': '18px', color: 'var(--ink2)', 'padding-bottom': '10px' } }, q ? `Listening. ${sayIt()}.` : asks ? 'Listening for your answer' : 'Listening'),
  h('button.wide', { type: 'button', 'aria-label': 'Done talking', onclick: () => order.done() }, h('canvas.wings', { made: e => wings(e, () => ({ level: order.level, mood: 'listening' }), 54) })), h('div.space', {}, say('Cancel', () => order.cancel(), '.soft'), say('Send it', () => order.done()))]

function ideas(left) {
  const recent = store.recent
  return h('div.col', { key: 'ideas', css: { gap: '14px' } }, title('Give it a target', 26), note('Say it in your language, and the answer comes in the same one. For example: “Open Chrome and search for trains to Madurai”.'),
    left && h('button.card.cut.p', { type: 'button', onclick: () => ask('continue the task') }, part('Still open'), left, note('Tap to go on with it')),
    recent.length ? [part('Strike again'), h('div.col', { css: { gap: '8px' } }, recent.map(t => h('button.idea.cut', { type: 'button', onclick: () => ask(t) }, h('span.grow', {}, t), sign('refresh', 18))))]
      : h('div.chips', {}, ['What is on the screen?', 'Pause the music', 'Volume 40', 'Battery', ...ui.state?.files > 0 ? ['Send me a screenshot'] : [], ...ui.state?.watch ? ['Tell me when the download is finished'] : []].map(t => h('button.chip.cut', { type: 'button', onclick: () => ask(t) }, t))))
}
function seal(on) {
  const now = locksOf(ui.state), any = now?.display || now?.input, both = now?.display && now?.input
  const words = !now ? (on ? 'Needs a newer Raptra on the PC' : 'Display and keys') : ui.locking ? 'One moment' : both ? 'Tap to open it' : now.display ? 'The display only' : now.input ? 'Keys and mouse only' : 'Display and keys'
  return h('div.tilebox', {}, h('button.tile.cut' + (any ? '.lit' : ''), { type: 'button', 'aria-label': any ? 'Unlock' : 'Lock display, keyboard and mouse', disabled: !on || !now || !!ui.locking, onclick: () => lock(any ? { display: false, input: false } : { display: true, input: true }) }, sign(any ? 'lock' : 'open'), h('div', {}, title(any ? 'Sealed' : 'Seal the PC'), note(words))),
    now && key('more', 'Only one of them', () => { ui.page = 'seal'; changed() }))
}
function sealPage(back) {
  const now = locksOf(ui.state), shown = ui.locking ?? now
  if (!now) return paper('Seal the PC', back, null, h('div.group', {}, card('', note('To lock the display, keyboard and mouse of the PC from here, update Raptra on the PC.'))))
  const any = now.display || now.input, both = now.display && now.input, words = both ? 'Display, keyboard and mouse are locked' : now.display ? 'The display is locked' : now.input ? 'Keyboard and mouse are locked' : 'Not locked'
  return paper('Seal the PC', back, null, h('div.group', {}, card(any ? 'g' : '', h('div.row', {}, sign(any ? 'lock' : 'open', 28), h('div', {}, title('At the PC', 18), note(ui.locking ? 'One moment' : words))), ui.state.lock.note && note(ui.state.lock.note, 'wait'),
    act(both ? 'Unlock both' : any ? 'Unlock' : 'Lock display, keyboard and mouse', () => lock(any ? { display: false, input: false } : { display: true, input: true }), any ? '.high' : '.main.high', { disabled: !!ui.locking }), part('Only one of them'),
    choice('Display', 'Blurred at the PC. Here you see it clearly.', shown.display, v => lock({ ...shown, display: v })), choice('Keyboard and mouse', `They do nothing at the PC. This ${apple ? phone : 'phone'} works on.`, shown.input, v => lock({ ...shown, input: v })), note('Without the phone, signing in again at the PC ends both.')), ui.problem && note(ui.problem, 'bad')))
}
// A finger that stays on an app. Kept out of the drawing: the page can be drawn anew between the finger's coming and its going.
let held = 0
const letGo = () => clearTimeout(held)
function shortcuts() {
  const chosen = store.shortcuts
  const hold = { oncontextmenu: e => { e.preventDefault(); choose() }, onpointerdown: () => { letGo(); held = setTimeout(choose, 600) }, onpointerup: letGo, onpointerleave: letGo, onpointercancel: letGo }
  return h('div', { key: 'apps' }, h('div.space', { css: { 'min-height': '44px' } }, part('Apps of the PC'), chosen.length > 0 && say('Change', choose, '.soft')),
    !chosen.length ? [note('Open them from here with one tap.'), h('div', { css: { height: '10px' } }), h('div.col', {}, act('Add apps', choose, '', {}, 'add'))]
      : [h('div.plates', {}, chosen.map(a => h('button.plate.cut' + (ui.opening === a[0] ? '.lit' : ''), { key: a[0], type: 'button', 'aria-label': `Open ${a[1]}`, disabled: !!ui.opening && ui.opening !== a[0], onclick: () => openApp(a), ...hold }, icon(a, LARGE), h('span', {}, a[1]), ui.opening === a[0] && hunt(22))), h('button.plate.cut', { key: 'add', type: 'button', 'aria-label': 'Add apps', onclick: choose }, h('span.icon.accent', {}, sign('add', 26)), h('span', {}, 'Add'))),
        h('div', { css: { 'padding-top': '8px' } }, note(ui.said?.words ?? 'One tap opens it on the PC.', ui.said ? (ui.said.ok ? 'good' : 'wait') : ''))])
}
function appsPage(back) {
  const pc = ui.pc.name, chosen = store.shortcuts, all = [...ui.apps, ...chosen.filter(c => !ui.apps.some(a => a[0] === c[0]))], words = ui.search.toLowerCase().split(' ').filter(Boolean), found = all.filter(a => words.every(w => a[1].toLowerCase().includes(w)))
  return paper(`Apps on ${pc}`, back, ui.full ? `${MOST} are the most. Take one off first.` : chosen.length ? `${chosen.length} on the first page` : 'Tick what you want on the first page.', [h('div', { css: { padding: '14px 0 10px' } }, h('label.field.cut', {}, h('input', { type: 'search', placeholder: 'Search', 'aria-label': 'Search', value: ui.search, autocomplete: 'off', oninput: e => { ui.search = e.target.value; changed() } }))),
    !ui.apps.length ? h('div.row', { css: { padding: '12px 0' } }, !ui.appsProblem && hunt(22), note(ui.appsProblem ?? `Asking ${pc} which apps it has`, ui.appsProblem ? 'wait' : '')) : !found.length && h('div', { css: { padding: '12px 0' } }, note(`No app of that name on ${pc}.`)),
    found.map(a => h('button.app', { key: a[0], type: 'button', role: 'checkbox', 'aria-checked': String(chosen.some(c => c[0] === a[0])), onclick: () => toggle(a), made: e => sights.observe(e) }, icon2(a), h('span.grow', {}, a[1]), h('span.tick.cut', {}, sign('check', 17))))], true)
}
// In a list of two hundred only the pictures in sight are asked for.
const insight = new Set()
const sights = new IntersectionObserver(all => { for (const x of all) if (x.isIntersecting) { insight.add(x.target.getAttribute('key')); sights.unobserve(x.target); changed() } }, { rootMargin: '200px' })
const icon2 = a => insight.has(a[0]) ? icon(a, SMALL) : h('span.icon.none.cut.small', { 'aria-hidden': 'true' }, a[1][0].toUpperCase())

function livePage() {
  const s = ui.state, on = here(), q = s?.question, busy = on && s.busy, agent = live.on || (store.agent && live.names.length > 0), writes = !agent || s?.writes, lit = agent ? live.on && !live.muted && !live.silent : order.on, loud = agent ? live.speaking : speak.speaking
  const mood = !on || q ? 'waiting' : loud ? 'ready' : busy ? 'working' : lit ? 'listening' : 'ready', now = locksOf(s), locked = now?.display || now?.input, picture = film.size, moving = on && film.now && !ui.pictureProblem
  const send = () => { const t = ui.text.trim(); if (!on) return
    if (ui.picked.length && !(agent && q)) { if (failed()) return; const all = ui.picked; sent(); ui.problem = null; if (agent) { hand(t); numbers(all).then(n => { if (!all.some(p => p.item.state === 'gone')) live.write(t, n) }) } else askWith(t); changed(); return }
    if (!t) return; sent(); ui.problem = null; if (agent && q) to.ask('reply', { q: q.id, text: t }); else if (agent) live.write(t); else ask(t); changed() }
  const problem = ui.problem || s?.note || (on && !s.live ? 'For a moving picture, update Raptra on the PC.' : on && !writes ? 'To write here, too, update Raptra on the PC.' : on && store.agent && !agent ? (s.talk ? 'To talk with a Live model here, add a key from Google (Gemini) or OpenAI on the PC, in Settings > Models.' : 'To talk with a Live model here, such as Gemini Live, update Raptra on the PC.') : null)
  const last = s?.steps?.at(-1), hint = agent ? (!live.on ? `Tap the microphone to talk with ${live.name}` : !on ? away() ? 'The PC is not there right now' : 'Finding the PC' : !live.live ? `Starting ${live.name}` : live.speaking ? 'Talk or tap to interrupt' : live.silent ? 'Type here. Tap the microphone to talk, too' : live.muted ? 'It does not hear you. Tap to go on' : writes ? 'Just talk, or type' : 'Just talk')
    : order.waits ? `${ui.pc.name} is writing it down` : !on ? away() ? 'The PC is not there right now' : 'Finding the PC' : speak.speaking ? 'Tap to interrupt' : 'Tap the microphone and say an order, or type'
  const mic = () => { if (agent) { if (live.speaking) live.quiet(); else if (!live.on || live.silent) live.start(); else live.mute(!live.muted) } else if (speak.speaking) speak.quiet(); else talk() }
  return h('div.page.live', { key: 'live', role: 'dialog', 'aria-label': 'Live view' },
    h('div.head', {}, h('div.grow', {}, title(ui.pc.name, 18, '.one'), h('div.row', { css: { gap: '7px' } }, diamond(moving ? 'done' : 'waiting', 9), note(!on ? 'Finding it' : !s.live ? 'Every few seconds' : moving ? 'Live' : film.old ? 'The last picture. The new one is coming' : 'Waiting for the picture'))),
      key(store.talk ? 'sound' : 'silent', store.talk ? 'Talking is on' : 'Talking is off', () => { store.talk = !store.talk; if (!store.talk) { speak.drop(); if (live.on) live.quiet() } changed() }), key(locked ? 'lock' : 'open', locked ? 'The PC is locked for others' : 'Lock the PC for others', () => { ui.over = 'seal'; changed() }, locked ? '.good' : '', { disabled: !on }), key('close', 'Close', closeLive)),
    h('div.monitor', { key: 'monitor', css: { height: tall(picture) } }, h('canvas', { role: 'img', 'aria-label': 'The screen of the PC', made: e => monitor(e, film, () => ({ busy: ui.state?.busy }), c => { ui.closer = c; changed() }) }), !film.now && !ui.pictureProblem && hunt(40), ui.pictureProblem && h('div.why', {}, ui.pictureProblem)),
    h('div.scroll', {}, h('div.words', { 'aria-live': 'polite' }, problem && note(problem, 'wait'), agent ? [
      live.you && h('div', { css: { color: 'var(--ink2)' } }, live.you), live.it && !q && h('div.text', { css: { 'font-size': '18px', 'line-height': '26px' } }, live.it), !q && s?.talk?.step && step(s.talk.step, true),
      (live.note || live.weak) && note(live.note ?? 'The connection is weak: part of what you say does not arrive. You can also type.', 'wait'),
      !live.on && !live.you && !live.it && note(`What you say goes through your PC to ${live.company}, as when you talk at the PC. ${live.name} sees the screen there and works on it.`)]
      : [ui.sending ? h('div', { css: { color: 'var(--ink2)' } }, ui.sending.text) : ui.you && h('div', { css: { color: 'var(--ink2)' } }, ui.you),
        !q && (s?.asks ? h('div', { css: { 'font-size': '18px' } }, s.asks) : busy ? (last ? step(last, true) : h('div.accent', {}, s.line)) : s?.answer ? h('div.text', {}, s.answer) : s?.task?.ended && h('div' + (s.task.landed ? '.good' : '.bad'), {}, s.task.landed ? Tongue.say('Done.', s.lang) : s.task.problem || Tongue.say('That did not work.', s.lang))),
        ui.check && note('Is this right? Then send it.', 'wait'), order.problem && note(order.problem, 'bad'), speak.trouble && note(speak.trouble, 'wait')])),
    h('div.dock.foot', {}, q ? question(q, true) : !agent && order.on ? [picked(), listening(q, s?.asks)] : [h('canvas.wings', { key: 'wings', made: e => wings(e, () => ({ level: live.on ? live.level : 0, mood: ui.mood }), 38) }), h('div', { css: { 'padding-bottom': '10px' } }, h('div.note.center', {}, hint))],
      (agent || !order.on) && [ui.bundle && h('div.picked', { key: 'bundle' }, ui.bundle.all.map(p => parcel(p))), writes && picked()],
      (agent || !order.on) && h('div.bar', {}, writes && plus(), writes ? bar(hintWith(q || s?.asks ? 'Your answer' : 'Type an order'), send) : h('div.grow'), busy && key('stop', 'Stop', stop, '.big.stop'),
        key(loud ? 'sound' : agent && live.on && (live.muted || live.silent) ? 'micoff' : 'mic', loud ? 'Interrupt' : !lit ? 'Talk' : 'Close the microphone', mic, '.big' + (lit ? '.fill' : '.calm'), { disabled: !agent && order.waits })),
      agent && live.on && !q && say('End the talk', () => live.end(), '.soft')), (ui.mood = mood, null))
}
function tall(p) { const w = root.clientWidth, H = root.clientHeight, flat = w * (p ? p.h / p.w : 0.5625); return `${Math.round(ui.closer ? Math.max(flat, H * 0.5) : Math.min(flat, H * 0.5))}px` }

function settings(back) {
  const group = (name, ...c) => h('div.group', {}, part(name), card('', c)), names = live.names
  return paper('Settings', back, `Linked to ${ui.pc.name}`, [
    group('Your voice', note(`Tap the microphone and say it. What you say goes encrypted to ${ui.pc.name} and is written down there, in the language and by the service chosen on the PC, in Settings > Voice. For short commands the speech recognition of the PC itself is enough.`)),
    group('Its voice', choice('Raptra talks to you', 'On this phone, in your language: answers, questions and what became of an order.', store.talk, v => { store.talk = v; if (!v) speak.drop() }), store.talk && [choice('Also when I type', null, store.talkTyped, v => { store.talkTyped = v }), pick('English', [['Indian', 'IN'], ['American', 'US'], ['British', 'GB']], store.accent, v => { store.accent = v }), pick('Speed', [['Slow', 0.8], ['Normal', 1], ['Fast', 1.25]], store.speed, v => { store.speed = v }), act('Try it', () => speak.say(Tongue.say('This is how I talk to you.', store.tongue), store.tongue), '', {}, 'sound'), speak.trouble && note(speak.trouble, 'bad')]),
    group('Live talk', choice('Live agent', names.length ? `In the live view ${live.name} listens, answers and works, as on the PC. Your voice goes through the PC to ${live.company}. Off: you give single orders there.` : ui.state?.talk ? 'Needs a key from Google (Gemini) or OpenAI on the PC, in Settings > Models.' : 'Gemini Live or OpenAI Realtime in the live view, with a newer Raptra on the PC.', store.agent, v => { store.agent = v }), store.agent && names.length > 1 && pick('Talk with', names.map(n => [n, n]), live.name, n => { ui.state.talk.name = n; to.ask('agent', { name: n }, true) }),
      choice('Save mobile data', 'A smaller live picture that moves less.', store.saving, v => { store.saving = v })),
    group('While Raptra is closed', ui.state?.push && !native && (push.can && !push.refused ? choice('Messages', 'What you waited for, timers, reminders, questions and results come as a message of this phone, also while Raptra is closed.', push.on, v => { if (v) push.allow(ui.state.push); else push.off() }) : note(push.refused ? 'Messages are switched off for Raptra in the settings of the phone.' : apple && !inside ? 'Put Raptra on the home screen to get messages while it is closed: Share, then “Add to Home Screen”.' : 'This browser takes no messages for a page that is closed.')), push.problem && note(push.problem, 'bad'), note(`${apple ? `An ${phone}` : 'This browser'} lets a web app listen, talk and show a question only while it is open on the screen. The PC works on without it. A question that nobody answers counts as no.`)),
    group('The link', h('b', {}, `Linked to ${ui.pc.name}`), note(`Encrypted from this phone to the PC. The relay in between (${relays(ui.pc.relays).map(r => r.host).join(', ')}) sees that something is sent, never what.`), act(ui.sure ? 'Really cut the link?' : 'Cut the link', () => { if (!ui.sure) ui.sure = true; else leave(); changed() }, '.warn')),
    group('About', h('div.row', {}, raptor(44), h('div', {}, wordmark(16), note('For iPhone'))), note(native ? 'This companion is packaged with Raptra for iOS. Update it by installing the next app build.' : 'The newest version comes by itself when you open Raptra with the internet. Nothing about you is sent for that.'), note('Raptra is free and open source, under the MIT License. The part on the PC that plans the steps comes from the open-source project Freefall.'))])
}

function draw() {
  if (!ui.ready) return
  const back = () => { ui.page = ''; changed() }
  const pages = !ui.pc ? [joinPage()] : [remote()]
  if (ui.pc && ui.page === 'live') pages.push(livePage())
  if (ui.pc && ui.page === 'settings') pages.push(settings(back))
  if (ui.pc && ui.page === 'apps') pages.push(appsPage(back))
  if (ui.pc && (ui.page === 'seal' || ui.over === 'seal')) pages.push(sealPage(() => { if (ui.over) { ui.over = null; changed() } else back() }))
  // What lies under another page is neither read aloud nor reached.
  pages.forEach((p, i) => { if (i < pages.length - 1) p.setAttribute('inert', '') })
  show(root, pages)
}

// The phone around it

document.addEventListener('pointerup', () => { ui.touched = true; speak.free(); if (live.on) wake() }, true)
let gone = 0
document.addEventListener('visibilitychange', () => {
  clearTimeout(gone)
  if (document.visibilityState === 'hidden') {
    live.end(`Ended, because Raptra was no longer on the screen.`)
    order.cancel()
    speak.quiet()
    unwatch()
    if (push.on) link?.ask('away', { on: true }, true)
    // A file goes on as long as the phone lets it.
    const rest = () => { if (files.busy) gone = setTimeout(rest, 15_000); else close() }
    gone = setTimeout(rest, 15_000)
  } else {
    if (link) link.again(); else open()
    if (push.on) link?.ask('away', { on: false }, true)
    if (ui.page === 'live') { watch(); stayAwake(true) }
    changed()
  }
})
addEventListener('pagehide', () => { live.end(); close() })
addEventListener('pageshow', e => { if (e.persisted) { open(); changed() } })
addEventListener('online', () => { link?.again(); pairing?.again() })
addEventListener('hashchange', () => offer().then(changed))
addEventListener('resize', changed)
// With the keyboard open, an iPhone leaves the page as high as it was and moves it away. This keeps it in what is left.
const seen = globalThis.visualViewport
function fit() { root.style.height = `${seen.height}px`; root.style.transform = seen.offsetTop ? `translateY(${seen.offsetTop}px)` : ''; root.classList.toggle('keys', innerHeight - seen.height > 120); changed() }
if (seen) { seen.addEventListener('resize', fit); seen.addEventListener('scroll', fit) }

async function offer() {
  const code = location.href, p = readCode(code)
  ui.offered = p && store.used !== await mark(code.replace(/^.*?(s=)/, '$1')) ? code : null
}
async function begin() {
  const words = fetch('tongues.txt').then(r => r.text()).then(t => Tongue.load(t)).catch(() => { })
  const pc = await kept.readPc()
  if (pc) ui.came = await kept.readCame()
  await Promise.all([words, offer()])
  ui.pc = pc
  // A new code, although a PC is linked: the user wants another one, or the same again.
  if (pc && ui.offered && pc.name !== readCode(ui.offered).name) ui.pc = null
  ui.ready = true
  open()
  draw()
  if ('serviceWorker' in navigator && location.protocol === 'https:') navigator.serviceWorker.register('sw.js').catch(() => { })
}
// Native QR scanner: verify the format, then display the same explicit Link confirmation.
if (native) globalThis.raptraNativeOffer = code => {
  if (ui.pc || ui.joining) return
  ui.joinProblem = null
  if (typeof code !== 'string' || !readCode(code)) {
    ui.joinProblem = 'That is not the code of a PC. Scan the code shown in Raptra Settings.'
    changed(); return
  }
  ui.offered = code; ui.typing = false; changed()
}
begin()
// For the tests
if (location.hostname === 'localhost') Object.assign(globalThis, { raptra: { ui, live, order, speak, film, store, files, add, get link() { return link } } })
