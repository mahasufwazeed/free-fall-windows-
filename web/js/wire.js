// The line between this phone and the PC. The same packets as Core/PhoneCrypto.cs on the PC and Crypto.kt on Android,
// where they are described. The relay in the middle sees who posts how much and when, never what.

const text = new TextEncoder(), read = new TextDecoder(), sub = globalThis.crypto.subtle
export const utf8 = s => text.encode(s)
export const cat = (...parts) => {
  const o = new Uint8Array(parts.reduce((n, p) => n + p.length, 0))
  let at = 0
  for (const p of parts) { o.set(p, at); at += p.length }
  return o
}
export const hex = b => [...b].map(x => x.toString(16).padStart(2, '0')).join('')
const same = (a, b) => a.length === b.length && a.every((x, i) => x === b[i])
const random = n => crypto.getRandomValues(new Uint8Array(n))
export const id = () => hex(random(16))

export function fromBase64(s) {
  try { return Uint8Array.from(atob(s.replaceAll('-', '+').replaceAll('_', '/')), c => c.charCodeAt(0)) } catch { return null }
}

const signs = raw => sub.importKey('raw', raw, { name: 'HMAC', hash: 'SHA-256' }, false, ['sign'])
const hmac = async (key, data) => new Uint8Array(await sub.sign('HMAC', key, data))
const sha = async b => new Uint8Array(await sub.digest('SHA-256', b))

/** The second half of HKDF. `prk` is a key that only signs. */
async function expand(prk, info, length) {
  let out = new Uint8Array(0), last = out
  for (let i = 1; out.length < length; i++) { last = await hmac(prk, cat(last, info, [i])); out = cat(out, last) }
  return out.slice(0, length)
}
export const derive = async (ikm, salt, info, length) => expand(await signs(await hmac(await signs(salt.length ? salt : new Uint8Array(32)), ikm)), info, length)

const gcm = raw => sub.importKey('raw', raw, 'AES-GCM', false, ['encrypt', 'decrypt'])
const seal = async (key, iv, plain, bound) => new Uint8Array(await sub.encrypt({ name: 'AES-GCM', iv, additionalData: bound }, key, plain))
const open = async (key, iv, box, bound) => { try { return new Uint8Array(await sub.decrypt({ name: 'AES-GCM', iv, additionalData: bound }, key, box)) } catch { return null } }

/**
 * What this phone and the PC both know, as two keys the browser uses but never hands out: not to this page, and not to
 * whoever might get something into it.
 */
export class Secret {
  static SIZE = 32
  constructor(mac, prk) { this.mac = mac; this.prk = prk }
  static async of(raw) { return new Secret(await signs(raw), await signs(await hmac(await signs(new Uint8Array(32)), raw))) }
  async topic(side) { return 'freefall/' + hex((await hmac(this.mac, utf8(`freefall topic ${side}`))).slice(0, 16)) }
  async key(name) { return gcm(await expand(this.prk, utf8(name), 32)) }
  /** The keys of one conversation: the secret and both one-time keys go into them. */
  async session(shared, phone, pc) { return expand(await signs(await hmac(this.mac, shared)), cat(utf8('freefall session'), phone, pc), 64) }
}

const HELLO = 1, WELCOME = 2, DATA = 3, NOTE = 4, KEY = 65
const P256 = { name: 'ECDH', namedCurve: 'P-256' }

export async function sayHello(secret, about) {
  const pair = await sub.generateKey(P256, false, ['deriveBits'])
  const mine = new Uint8Array(await sub.exportKey('raw', pair.publicKey))
  const head = cat([HELLO], mine), nonce = random(12)
  return { packet: cat(head, nonce, await seal(await secret.key('freefall hello'), nonce, utf8(JSON.stringify(about)), head)), pair, mine }
}

export const isWelcome = p => p[0] === WELCOME

/** What the PC left at the relays for whoever comes while it is not there: that it is there, or why not, and since when. */
export async function readNote(secret, p) {
  const plain = p.length < 1 + 12 + 16 || p[0] !== NOTE ? null : await open(await secret.key('freefall note'), p.slice(1, 13), p.slice(13), Uint8Array.of(NOTE))
  try { const o = plain && JSON.parse(read.decode(plain)); return typeof o?.why === 'string' && Number.isFinite(o.at) ? o : null } catch { return null }
}

const NOTHING = 'The PC does not answer. Is it on and awake, and is Raptra open there?'
/** Why nobody answers, and what to do. The same as Word.kt in the Android app. */
export function says(word, now = Date.now()) {
  if (!word) return NOTHING
  const { why, at, starts, hotspot, mac } = word, it = mac ? 'Your Mac' : 'Your PC'
  const two = n => `${n}`.padStart(2, '0'), d = new Date(at), clock = `${two(d.getHours())}:${two(d.getMinutes())}`, before = new Date(now)
  before.setDate(before.getDate() - 1)
  const then = d.toDateString() === new Date(now).toDateString() ? `at ${clock}` : d.toDateString() === before.toDateString() ? `yesterday at ${clock}` : `on ${d.getDate()} ${d.toLocaleString('en', { month: 'long' })} at ${clock}`
  const back = starts ? 'Sign in there, and it links by itself.' : 'Sign in and open Raptra there, and it links by itself.'
  const since = `${it} has been out of reach since about ${then.replace(/^at /, '')}`
  switch (why) {
    case 'sleep': return `${it} went to sleep ${then}. Wake it up, and it links by itself.`
    case 'off': return `${it} was shut down or restarted ${then}. ${back}`
    case 'out': return `Somebody signed out there ${then}. ${back}`
    case 'quit': return `Raptra was closed there ${then}. Open it again, and it links by itself.`
    case 'update': return now - at < 10 * 60_000 ? 'Raptra is being updated there. That takes a minute or two.' : `Raptra was updated there ${then} and has not come back. Open it there.`
    case 'end': return `Raptra ended there ${then}. Open it again, and it links by itself.`
    case 'no': return 'Phones are switched off there. Switch them on in Raptra, Settings, Phone.'
    // It says so again every two and a half minutes.
    case 'on': return now - at < 6 * 60_000 ? `${it} is on, but its answer does not come through. Raptra keeps trying.` : hotspot ? `${since}. It was on a phone's hotspot, which may be gone.` : `${since}: asleep, switched off or without internet.`
    default: return NOTHING
  }
}

/** The PC's answer: null when it is not one to this hello, or not from this PC. */
export async function welcomed(secret, hello, p) {
  const at = 1 + 8 + KEY
  if (p.length < at + 28 || !isWelcome(p)) return null
  const pc = p.slice(9, at)
  if (!await open(await secret.key('freefall welcome'), p.slice(at, at + 12), p.slice(at + 12), cat(p.slice(0, at), hello.mine))) return null
  try {
    const theirs = await sub.importKey('raw', pc, P256, false, [])
    const shared = new Uint8Array(await sub.deriveBits({ name: 'ECDH', public: theirs }, hello.pair.privateKey, 256))
    const keys = await secret.session(shared, hello.mine, pc)
    const name = (await sha(cat(hello.mine, pc))).slice(0, 8)
    return same(name, p.slice(1, 9)) ? Session.of(name, keys.slice(0, 32), keys.slice(32)) : null
  } catch { return null }
}

/** Two relays deliver out of order, and a piece of a file lets hundreds of pieces of sound go first. */
const WINDOW = 1024
/** One conversation. Each packet has a number that is used once: a copy that somebody sends again does not open. */
export class Session {
  #next = 0
  #highest = 0
  #seen = new Set()
  static async of(name, send, receive) { const s = new Session(); [s.id, s.send, s.receive] = [name, await gcm(send), await gcm(receive)]; return s }

  static #head(name, n) { const h = new Uint8Array(17); h[0] = DATA; h.set(name, 1); new DataView(h.buffer).setBigUint64(9, BigInt(n)); return h }
  static #nonce(n) { const b = new Uint8Array(12); new DataView(b.buffer).setBigUint64(4, BigInt(n)); return b }

  async pack(plain) { const n = ++this.#next, head = Session.#head(this.id, n); return cat(head, await seal(this.send, Session.#nonce(n), plain, head)) }
  async unpack(p) {
    if (p.length < 33 || p[0] !== DATA || !same(p.slice(1, 9), this.id)) return null
    const n = Number(new DataView(p.buffer, p.byteOffset).getBigUint64(9))
    if (this.#known(n)) return null
    const plain = await open(this.receive, Session.#nonce(n), p.slice(17), p.slice(0, 17))
    if (!plain || this.#known(n)) return null // the other relay brought it meanwhile
    this.#highest = Math.max(this.#highest, n)
    this.#seen.add(n)
    if (this.#seen.size > 2 * WINDOW) for (const x of this.#seen) if (x <= this.#highest - WINDOW) this.#seen.delete(x)
    return plain
  }
  #known(n) { return !(n > 0) || n <= this.#highest - WINDOW || this.#seen.has(n) }

  /** The PC shows the same four digits. */
  async digits() { const h = await sha(cat(utf8('freefall digits'), this.id)); return String(new DataView(h.buffer).getUint32(0) % 10000).padStart(4, '0') }
}

/** What the code of a PC says: the end of a web address, or the code itself. Null: that is none. */
export function readCode(s) {
  const q = /(?:pair\?|#)(s=.*)$/.exec(s.trim())
  if (!q) return null
  const all = Object.fromEntries(q[1].split('&').map(p => { const i = p.indexOf('='); try { return [p.slice(0, i), decodeURIComponent(p.slice(i + 1))] } catch { return [p.slice(0, i), ''] } }))
  const secret = fromBase64(all.s ?? '')
  return secret?.length === Secret.SIZE ? { secret, name: (all.n ?? '').trim().slice(0, 40) || 'Your PC', relays: all.r ?? '' } : null
}

// The relays

/** A page may only use web sockets. The two free relays have a door for them; of somebody's own the usual ones are tried. */
const DOORS = { 'broker.emqx.io': ['wss://broker.emqx.io:8084/mqtt'], 'broker.hivemq.com': ['wss://broker.hivemq.com:8884/mqtt'] }
const USUAL = 'broker.emqx.io:8883, broker.hivemq.com:8883'
/**
 * Many guest, company and mobile networks let nothing through but web pages, which is port 443. These two free relays can be
 * reached there. The PC listens at them, too; the phone goes there only when it does not find the PC at the usual ones.
 */
const SPARE = 'wss://public:public@public.cloud.shiftr.io/mqtt, wss://demo@demo.tbmq.io/mqtt'
/** Never beside a relay of the user's own. */
export const spare = list => list?.trim() ? [] : relays(SPARE)
export const everyRelay = list => [...relays(list), ...spare(list)]

export function relays(list) {
  const out = []
  for (const one of (list?.trim() ? list : USUAL).split(/[\s,]+/).filter(Boolean)) {
    const m = /^(?:([a-z]+):\/\/)?(?:(.*)@)?([\w.-]+)(?::(\d+))?(\/.*)?$/i.exec(one)
    if (!m || out.some(r => r.host === m[3])) continue
    const [, scheme, who, host, port, path] = m
    const [user, password] = who ? who.split(/:(.*)/s).map(x => decodeURIComponent(x)) : []
    const doors = /^tcp$/i.test(scheme ?? '') ? [`ws://${host}:${port ?? 1883}/mqtt`] : /^wss?$/i.test(scheme ?? '') ? [`${scheme}://${host}${port ? ':' + port : ''}${path ?? '/mqtt'}`]
      : DOORS[host.toLowerCase()] ?? [`wss://${host}:8084/mqtt`, `wss://${host}:8884/mqtt`, `wss://${host}/mqtt`, `wss://${host}:9001/`]
    out.push({ host, doors, user, password })
  }
  return out
}

/**
 * What waits to go out over one relay. The free one of EMQX takes ten messages a second and throws the rest away without a
 * word, so nothing goes out faster than that: sound first, the pieces of a file last, and of what only says how things are
 * now, the newest.
 */
export class Outbox {
  #first = []
  #rest = []
  #last = []
  #went = []
  constructor(perSecond) { this.perSecond = perSecond }
  static takes = host => host.toLowerCase().endsWith('emqx.io') ? 8 : 60
  add(packet, now, first = false, key = null, last = false) {
    const to = first ? this.#first : last ? this.#last : this.#rest, old = key === null ? -1 : to.findIndex(x => x.key === key)
    if (old >= 0) { to[old] = { packet, at: now, key }; return }
    to.push({ packet, at: now, key })
    if (to.length > 64) to.shift()
  }
  /** The next one, or how long to wait until there can be one. -1: nothing waits. `full`: the line still has enough to do, so a file waits. */
  next(now, full = false) {
    for (const l of [this.#first, this.#rest, this.#last]) while (l.length && now - l[0].at > 15_000) l.shift()
    if (!this.#first.length && !this.#rest.length && !this.#last.length) return { wait: -1 }
    while (this.#went.length && now - this.#went[0] >= 1000) this.#went.shift()
    const from = this.#first.length ? this.#first : this.#rest.length ? this.#rest : this.#last
    if (from === this.#last && full) return { wait: 40 }
    if (this.#went.length >= Math.max(1, this.perSecond - (from === this.#first ? 0 : from === this.#rest ? 1 : 2))) return { wait: Math.max(1, 1000 - (now - this.#went[0])) }
    this.#went.push(now)
    return { packet: from.shift().packet, wait: 0 }
  }
  clear() { this.#first = []; this.#rest = []; this.#last = [] }
}

const word = s => { const b = typeof s === 'string' ? utf8(s) : s; return cat([b.length >> 8, b.length & 255], b) }
function packet(kind, body) {
  const head = [kind]
  let n = body.length
  do { const d = n % 128; n = Math.floor(n / 128); head.push(n ? d | 128 : d) } while (n)
  return cat(head, body)
}

/** One line to a relay: the few packets of MQTT 3.1.1 that are needed. Comes back by itself after a break. */
export class Relay {
  static ALIVE = 40
  up = false
  /** When it last brought something. */
  brought = 0
  #over = false
  #tries = 0
  #door = 0
  #left = new Uint8Array(0)
  constructor(address, topic, got, changed) {
    Object.assign(this, { address, host: address.host, topic, got, changed, out: new Outbox(Outbox.takes(address.host)) })
    this.#open()
  }
  #open() {
    if (this.#over) return
    let ws
    try { ws = new WebSocket(this.address.doors[this.#door % this.address.doors.length], 'mqtt') } catch { this.#again(); return }
    this.ws = ws
    ws.binaryType = 'arraybuffer'
    this.#left = new Uint8Array(0)
    const mine = f => (...a) => { if (this.ws === ws) f(...a) }
    // Some computers of the free relays take the call and never say a word: then soon another try, which often gets another one.
    this.late = setTimeout(mine(() => this.#broken()), this.#tries < 3 ? 7000 : 15_000)
    ws.onopen = mine(() => {
      const { user, password } = this.address
      ws.send(packet(0x10, cat(word('MQTT'), [4, 2 | (user != null ? 0x80 : 0) | (password != null ? 0x40 : 0), 0, Relay.ALIVE], word('f' + hex(random(10))), user != null ? word(user) : [], password != null ? word(password) : [])))
    })
    ws.onmessage = mine(e => { try { this.#came(new Uint8Array(e.data)) } catch { this.#broken() } })
    ws.onerror = ws.onclose = mine(() => this.#broken())
  }
  #came(b) {
    this.heard = Date.now()
    b = this.#left.length ? cat(this.#left, b) : b
    while (true) {
      let n = 0, at = 1, more = true
      for (; more && at < b.length && at <= 4; at++) { n |= (b[at] & 127) << 7 * (at - 1); more = b[at] > 127 }
      if (n > 512 * 1024 || (more && at > 4)) throw new Error('unreadable')
      if (more || b.length < at + n) break
      this.#packet(b[0], b.slice(at, at + n))
      b = b.subarray(at + n)
    }
    this.#left = b.slice()
  }
  #packet(kind, body) {
    if (kind === 0x20) { if (body[1] !== 0) throw new Error('refused'); this.ws.send(packet(0x82, cat([0, 1], word(this.topic), [0]))) }
    else if (kind === 0x90) { // only now nothing gets lost
      clearTimeout(this.late)
      this.out.clear()
      this.#tries = 0
      this.up = true
      this.beat = setInterval(() => { if (Date.now() - this.heard > Relay.ALIVE * 1000) this.#broken(); else this.ws.send(packet(0xC0, [])) }, Relay.ALIVE * 400)
      this.changed()
    } else if (kind >> 4 === 3) {
      const n = body[0] << 8 | body[1], skip = kind & 6 ? 2 : 0
      this.brought = Date.now()
      if (body.length >= 2 + n + skip) this.got(body.slice(2 + n + skip))
    }
  }
  #broken() {
    if (!this.ws) return
    const { ws, up } = this
    this.ws = null
    this.up = false
    clearTimeout(this.late); clearInterval(this.beat); clearTimeout(this.soon)
    this.soon = null
    try { ws.close() } catch { }
    if (!up) this.#door++
    if (up) this.changed()
    this.#again()
  }
  #again() {
    if (this.#over) return
    clearTimeout(this.wait)
    this.wait = setTimeout(() => this.#open(), Math.min(10, 2 ** Math.min(this.#tries++, 5)) * 1000 * (0.5 + Math.random() / 2))
  }
  send(topic, body, first = false, key = null, last = false) {
    if (!this.up) return
    this.out.add(packet(0x30, cat(word(topic), body)), Date.now(), first, key, last)
    // A file may be waiting for the line. Whatever else there is does not.
    if (!this.soon || !last) { clearTimeout(this.soon); this.#pump() }
  }
  #pump() {
    this.soon = null
    while (this.up) {
      const { packet: p, wait } = this.out.next(Date.now(), this.ws.bufferedAmount > 100_000)
      if (!p) { if (wait > 0) this.soon = setTimeout(() => this.#pump(), wait); return }
      this.ws.send(p)
    }
  }
  /** After sleep or on another network the old line is dead, and waiting would only take longer. */
  again() { this.#tries = 0; if (this.ws) this.#broken(); clearTimeout(this.wait); if (!this.#over) this.#open() }
  end() { this.#over = true; clearTimeout(this.wait); this.#broken() }
}

// The conversation

const GONE = 20_000

/**
 * Says hello, keeps in touch, sends again what did not arrive, and never does anything twice. `told` hears of it:
 * line('nonet'|'looking'|'silent'|'here'), word(object), said(object), film(bytes), picture(jpeg), sound(bytes), piece(bytes), digits(four), lost(what), arrived(id).
 */
export class Link {
  #hellos = []
  #session = null
  #began = Date.now()
  #helloAt = 0
  #pingAt = 0
  #heard = 0
  /** The PC said something since the welcome. Until then the first question may have been lost. */
  #spoke = false
  #waiting = new Map()
  #line = null
  #over = false
  #greets = 0
  #order = Promise.resolve()
  #sending = Promise.resolve()
  #spares = false
  /** The phone came into another network, or back to this page. */
  #moved = 0
  /** The newest word of the PC, and when it was read. */
  #word = null
  #wordAt = 0

  constructor(pc, phone, told) { Object.assign(this, { pc, phone, told, relays: [] }); this.ready = this.#begin() }
  async #begin() {
    this.to = await this.pc.secret.topic('pc')
    this.mine = await this.pc.secret.topic('phone')
    if (this.#over) return
    this.relays = relays(this.pc.relays).map(a => this.#relay(a))
    this.clock = setInterval(() => this.#look(), 500)
  }
  #relay(a) { return new Relay(a, this.mine, p => this.#got(p), () => { if (this.#up()) { this.#helloAt = 0; this.#pingAt = 0 } this.#look() }) }
  #up() { return this.relays.some(r => r.up) }

  /** Something for the PC to do. Returns the id under which `arrived` or `lost` tells what became of it. `instead`: what was asked before of this kind no longer counts. */
  ask(kind, more = {}, instead = false) {
    const what = { t: kind, id: id(), ...more }
    if (instead) for (const [k, w] of this.#waiting) if (w.what.t === kind) this.#waiting.delete(k)
    this.#waiting.set(what.id, { what, since: Date.now(), sent: 0, times: 0 })
    this.#look()
    return what.id
  }
  /** This piece of the live view is on the screen. Sent once: the next one says it again. */
  seen(n, missing) { if (this.#session) this.#post({ t: 'seen', n, ...(missing ? { whole: true } : {}) }, missing ? null : 'seen') }
  /** What the microphone hears. Over two relays: the PC takes each piece once. */
  sound(bytes) { if (this.#session) this.#out(bytes, true) }
  /** Something that needs no answer, such as what has come of a file. `key`: only the newest of this name goes out. */
  post(o, key = null) { if (this.#session) this.#post(o, key) }
  /** A piece of a file: over one relay, the quicker one, and behind everything else. `other`: another one, because that one swallows them. */
  piece(bytes, other = 0) {
    if (!this.#session) return
    const packed = this.#session.pack(bytes)
    this.#sending = this.#sending.then(async () => { const p = await packed, ways = this.relays.filter(r => r.up).sort((a, b) => b.brought - a.brought); ways[other % ways.length]?.send(this.to, p, false, null, true) }).catch(() => { })
  }
  again() { this.#moved = Date.now(); for (const r of this.relays) r.again() }
  async end() {
    if (this.#over) return
    if (this.#session) this.#post({ t: 'bye' })
    this.#over = true
    clearInterval(this.clock)
    await this.#sending
    setTimeout(() => this.relays.forEach(r => r.end()), 300)
  }

  /** Sound: two ways are enough, those over which the PC answered last. */
  #ways(sound) { return sound ? this.relays.filter(r => r.up).sort((a, b) => b.brought - a.brought).slice(0, 2) : this.relays }
  #post(o, key = null) { this.#out(cat([0], utf8(JSON.stringify(o))), false, key) }
  #out(plain, soon = false, key = null) {
    // Packed at once, and sent in this order.
    const packed = this.#session.pack(plain)
    this.#sending = this.#sending.then(async () => { const p = await packed; for (const r of this.#ways(soon)) r.send(this.to, p, soon, key) }).catch(() => { })
  }

  async #hello() {
    const h = await sayHello(this.pc.secret, { name: this.phone, v: 1 })
    this.#hellos.push(h)
    if (this.#hellos.length > 4) this.#hellos.shift()
    for (const r of this.relays) r.send(this.to, h.packet)
  }
  #look() {
    if (this.#over) return
    const t = Date.now(), since = Math.max(this.#began, this.#moved)
    // Not found at the usual relays: this network or the PC's lets only web pages through. Then the two meet at the others.
    if (this.mine && !this.#spares && (this.#heard < since ? t - since > 4000 : t - this.#heard > 15_000)) {
      this.#spares = true
      this.relays = [...this.relays, ...spare(this.pc.relays).map(a => this.#relay(a))]
    }
    if (this.#up()) {
      if ((!this.#session || t - this.#heard > GONE) && t - this.#helloAt > 3500) { this.#helloAt = t; this.#hello() }
      if (this.#session) {
        // One that was not answered is repeated soon; otherwise now and then.
        if (t - this.#pingAt > (!this.#spoke ? 1500 : this.#heard >= this.#pingAt && this.#pingAt ? 12_000 : 3000)) { this.#pingAt = t; this.#post({ t: 'ping', over: this.relays.filter(r => r.up).map(r => r.host).join(' ') }, 'ping') }
        for (const w of this.#waiting.values()) if (!w.sent || t - w.sent > (w.times < 3 ? 1500 : 3000)) { w.sent = t; w.times++; this.#post(w.what) }
      }
    }
    for (const [k, w] of this.#waiting) if (t - w.since > 25_000) { this.#waiting.delete(k); this.told.lost?.(w.what) }
    const line = this.#session && t - this.#heard < GONE && this.#up() ? 'here' : !this.#up() ? (t - since > 12_000 ? 'nonet' : 'looking') : t - Math.max(this.#heard, since) > 14_000 ? 'silent'
      // It said itself that it is not there. A moment, in case that is from before it came back.
      : this.#word && this.#word.why !== 'on' && t - Math.max(since, this.#wordAt) > 2500 ? 'silent' : 'looking'
    if (line !== this.#line) { this.#line = line; this.told.line?.(line) }
  }

  /** Opened as they come, side by side; heard in the order they came. */
  #got(p) {
    if (this.#over || !p.length) return
    if (p[0] === NOTE) { readNote(this.pc.secret, p).then(w => { if (w && !this.#over) this.#read(w) }); return }
    if (isWelcome(p)) { this.#greets++; this.#order = this.#order.then(() => this.#welcome(p)).catch(() => { }).then(() => { this.#greets-- }); return }
    // The keys are still being worked out, and what comes right behind the welcome needs them.
    if (this.#greets) { this.#order = this.#order.then(async () => { const plain = await this.#session?.unpack(p); if (plain && !this.#over) this.#said(plain) }).catch(e => console.warn('link', e)); return }
    const from = this.#session
    if (!from) return
    const opened = from.unpack(p)
    this.#order = this.#order.then(async () => { const plain = await opened; if (plain && !this.#over && from === this.#session) this.#said(plain) }).catch(e => console.warn('link', e))
  }
  /** Each relay keeps one, and not every relay got the newest. */
  #read(w) {
    const old = this.#word
    if (old && w.at <= old.at) return
    this.#word = w
    this.#wordAt = Date.now()
    this.told.word?.(w)
    // It is there again, or just went away: nobody waits for the next round.
    if (w.why === 'on' && old?.why !== 'on') this.#helloAt = 0
    if (w.why !== 'on' && this.#session && (old?.why === 'on' || Math.abs(Date.now() - w.at) < 60_000)) { this.#heard = Math.min(this.#heard, Date.now() - GONE); this.#helloAt = this.#pingAt = Date.now() } // not at once: it may still answer while it leaves
    this.#look()
  }
  async #welcome(p) {
    if (this.#session && Date.now() - this.#heard < GONE) return // an answer to an older hello, or a second copy
    for (const h of this.#hellos) {
      const s = await welcomed(this.pc.secret, h, p)
      if (!s) continue
      this.#session = s
      this.#hellos = []
      this.#heard = Date.now()
      this.#spoke = false
      this.#pingAt = 0
      for (const w of this.#waiting.values()) w.sent = 0
      this.told.digits?.(await s.digits())
      this.#look()
      return
    }
  }
  #said(plain) {
    this.#heard = Date.now()
    this.#spoke = true
    const kind = plain[0]
    if (kind === 1) this.told.picture?.(plain.subarray(1))
    else if (kind === 2) this.told.film?.(plain)
    else if (kind === 3) this.told.sound?.(plain)
    else if (kind === 4) this.told.piece?.(plain)
    else if (kind === 0) {
      let o
      try { o = JSON.parse(read.decode(plain.subarray(1))) } catch { return }
      if (o?.t === 'got') { if (this.#waiting.delete(o.id)) this.told.arrived?.(o.id) } else if (o) this.told.said?.(o)
      this.#look()
    }
  }
}
