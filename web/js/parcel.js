// Files between this phone and the PC. The same rules as in Core/Parcels.cs on the PC and Parcel.kt on Android:
//
//   {"t":"file","f":16 hex digits,"name","size","type"}   the one that has it offers it, again after every break
//   [4][f, 8 bytes][number, 4 bytes][up to 128 KB]        its pieces, over one relay, sealed like everything else
//   {"t":"filegot","f","to":n,"more":[...],"done"}        the other one has all pieces before n, and these beyond it
//   {"t":"fileno","f","why"}, {"t":"filestop","f"}        it is not wanted; it is not sent any more

export const PIECE = 128 * 1024, HEAD = 13, MARK = 4
export const count = size => Math.max(1, Math.ceil(size / PIECE))
export const lengthOf = (size, n) => Math.min(PIECE, size - n * PIECE)
const named = f => typeof f === 'string' && /^[0-9a-f]{16}$/.test(f)
const newId = () => [...crypto.getRandomValues(new Uint8Array(8))].map(b => b.toString(16).padStart(2, '0')).join('')

export function pack(f, n, data) {
  const b = new Uint8Array(HEAD + data.length)
  b[0] = MARK
  for (let i = 0; i < 8; i++) b[1 + i] = parseInt(f.substr(i * 2, 2), 16)
  new DataView(b.buffer).setInt32(9, n)
  b.set(data, HEAD)
  return b
}
export const read = b => b.length > HEAD && b[0] === MARK ? { f: [...b.subarray(1, 9)].map(x => x.toString(16).padStart(2, '0')).join(''), n: new DataView(b.buffer, b.byteOffset).getInt32(9) } : null

const MOST = 24, LEAST = 2
/** What goes out: which piece next, and when one has to go again. How much is on the way at once follows the delay. */
export class Sending {
  #away = new Map() // number: [when, again, how many later ones came before it]
  #again = new Set()
  #patience = 0
  #next = 0
  #have = 0
  #window = 2
  #rtt = 0
  #quick = Infinity
  #calm = false
  #calmed = 0
  done = false
  lost = 0
  /** Several in a row did not arrive: another relay may be better. */
  silent = 0
  constructor(size) { this.count = count(size); this.there = new Uint8Array(this.count) }
  get part() { return this.done ? 1 : this.#have / this.count }
  /** Every piece is there, and only the word that it is whole is missing. */
  get all() { return !this.done && this.#have === this.count }
  get window() { return Math.floor(this.#window) }

  next(now) {
    if (this.done) return null
    if (this.#away.size && now - Math.max(...[...this.#away.values()].map(a => a[0])) > (this.#rtt ? Math.max(5000, this.#rtt * 4) : 20_000) * 2 ** this.#patience) {
      for (const n of this.#away.keys()) this.#again.add(n)
      this.lost += this.#away.size
      this.#away.clear()
      this.#window = LEAST
      this.#calm = true
      this.silent++
      // On a slow line they are only late. Without more patience the same pieces would fill it again and again.
      this.#patience = Math.min(this.#rtt ? 1 : 3, this.#patience + 1)
    }
    if (this.#away.size >= this.window) return null
    let go
    const again = this.#again.size > 0
    if (again) { go = Math.min(...this.#again); this.#again.delete(go) }
    else { while (this.#next < this.count && this.there[this.#next]) this.#next++; if (this.#next >= this.count) return null; go = this.#next++ }
    this.#away.set(go, [now, again, 0])
    return go
  }

  got(to, more, done, now) {
    if (done) { this.done = true; return }
    let news = 0
    const has = n => {
      if (!(n >= 0 && n < this.count) || this.there[n]) return
      this.there[n] = 1
      this.#have++
      this.#again.delete(n)
      const a = this.#away.get(n)
      if (!a) return
      this.#away.delete(n)
      news++
      if (a[1]) return // of which of the two is this the answer?
      const took = now - a[0]
      this.#patience = 0
      this.#rtt = this.#rtt ? this.#rtt * 0.8 + took * 0.2 : took
      this.#quick = Math.min(this.#quick, took)
    }
    for (let n = 0; n < Math.min(to, this.count); n++) has(n)
    for (const n of more) has(n)
    if (!news) return
    this.silent = 0
    const last = more.length ? Math.max(...more) : to - 1
    for (const [n, a] of [...this.#away]) {
      if (n >= last) continue
      a[2] += news
      if (a[2] < 3) continue
      this.#away.delete(n)
      this.#again.add(n)
      this.lost++
      this.#slower(now, 0.7)
    }
    if (this.#rtt > this.#quick * 2 + 700) this.#slower(now, 0.8)
    else this.#window = Math.min(MOST, this.#window + (this.#calm ? news / this.#window : news))
  }
  #slower(now, by) {
    this.#calm = true
    if (now - this.#calmed < Math.max(500, this.#rtt)) return
    this.#calmed = now
    this.#window = Math.max(LEAST, this.#window * by)
  }
  /** A new line: what was on the way is gone. */
  anew() { for (const n of this.#away.keys()) this.#again.add(n); this.#away.clear(); this.#window = 2; this.#rtt = 0; this.#quick = Infinity; this.#calm = false }
  /** The PC knows nothing of it any more. */
  fromStart() { this.there.fill(0); this.#again.clear(); this.#away.clear(); this.#next = this.#have = 0; this.done = false; this.anew() }
}

/** What comes in: pieces that become a file. Each is a Blob at once, so the browser may put it on the disk. */
export class Receiving {
  #first = 0
  #have = 0
  constructor(size) { this.size = size; this.count = count(size); this.parts = new Array(this.count).fill(null); if (!size) { this.parts[0] = new Blob([]); this.#first = this.#have = 1 } }
  get done() { return this.#have === this.count }
  get part() { return this.#have / this.count }
  put(n, data) {
    if (!(n >= 0 && n < this.count) || this.parts[n] || data.length !== lengthOf(this.size, n)) return false
    this.parts[n] = new Blob([data])
    this.#have++
    while (this.#first < this.count && this.parts[this.#first]) this.#first++
    return true
  }
  has() { const more = []; for (let n = this.#first + 1, seen = this.#first; n < this.count && seen < this.#have && more.length < 40; n++) if (this.parts[n]) { more.push(n); seen++ } return { to: this.#first, more } }
  blob(type) { return new Blob(this.parts, { type }) }
}

const FORGOTTEN = 15 * 60_000, SPARE = 300_000_000
/**
 * The files on their way, in both directions. `post(object, key)` and `piece(bytes, other)`: to the PC. `here()`: is it there?
 * An item that goes out: { f, name, size, type, state: 'waits' | 'goes' | 'there' | 'failed', part, why }.
 */
export class Files {
  out = []
  comes = new Map()
  #done = new Set()
  #clock = 0
  constructor({ post, piece, here, changed, came }) { Object.assign(this, { post, piece, here, changed, came }) }

  send(blob, name, type = blob.type, of = null) {
    const item = { f: newId(), name, size: blob.size, type, blob, of, state: 'waits', way: new Sending(blob.size), offered: 0, heard: Date.now(), reads: 0, get part() { return this.way.part } }
    // The small picture of a film goes before the film.
    if (of) this.out.splice(Math.max(0, this.out.findIndex(o => o.f === of)), 0, item); else this.out.push(item)
    this.#wake()
    return item
  }
  /** Taken back: the PC throws away what it has of it. */
  drop(item) {
    for (const o of this.out.filter(o => o === item || o.of === item.f)) this.post({ t: 'filestop', f: o.f })
    this.out = this.out.filter(o => o !== item && o.of !== item.f)
    item.state = 'gone'
    this.changed()
  }
  /** Those it is done with: they belong to an order now. */
  forget(items) { this.out = this.out.filter(o => !(items.includes(o) && o.state !== 'waits' && o.state !== 'goes')) }
  /** The line is new. What the PC has of a file it says when it is offered again. */
  anew() { for (const o of this.out) if (o.state === 'goes') { o.state = 'waits'; o.offered = 0 } this.#wake() }
  /** What comes from the PC right now, once it takes longer than a moment. */
  get coming() { return [...this.comes.values()].find(i => Date.now() - i.began > 1000 && Date.now() - i.heard < 10_000) }
  get busy() { return this.out.some(o => o.state === 'waits' || o.state === 'goes') || this.comes.size > 0 }

  said(o) {
    if (!named(o.f)) return
    const item = this.out.find(x => x.f === o.f)
    if (o.t === 'filegot' && item && item.state !== 'failed') {
      item.heard = Date.now()
      if (item.state === 'waits') item.state = 'goes'
      if (o.new === true && item.way.part > 0) item.way.fromStart()
      item.way.got(Number.isInteger(o.to) ? o.to : 0, Array.isArray(o.more) ? o.more.slice(0, 64).filter(Number.isInteger) : [], o.done === true, Date.now())
      if (item.way.done) { item.state = 'there'; item.blob = null; if (item.of) this.out = this.out.filter(x => x !== item) }
      this.changed()
      this.#tick()
    } else if (o.t === 'fileno' && item) { item.state = 'failed'; item.why = String(o.why || 'The PC did not take it.'); item.blob = null; if (item.of) this.out = this.out.filter(x => x !== item); this.changed() }
    else if (o.t === 'filestop') { if (this.comes.delete(o.f)) this.changed() }
    else if (o.t === 'file') this.#offered(o)
  }
  #offered(o) {
    if (this.#done.has(o.f)) { this.post({ t: 'filegot', f: o.f, done: true }); return }
    let i = this.comes.get(o.f)
    if (!i) {
      if (!Number.isInteger(o.size) || o.size < 0) return
      if (o.size > SPARE) { this.post({ t: 'fileno', f: o.f, why: `This phone takes at most ${size(SPARE)} at once.` }); return }
      i = { f: o.f, name: clean(o.name), type: String(o.type ?? '').slice(0, 100), size: o.size, into: new Receiving(o.size), news: false, told: Date.now(), began: Date.now(), fresh: true }
      this.comes.set(o.f, i)
      this.changed()
    }
    i.heard = Date.now()
    this.#tell(i)
    this.#over(i)
    this.#wake()
  }
  got(bytes) {
    const p = read(bytes)
    if (!p) return
    const i = this.comes.get(p.f)
    if (!i) { if (this.#done.has(p.f)) this.post({ t: 'filegot', f: p.f, done: true }, 'filegot ' + p.f); return }
    i.heard = Date.now()
    i.news = true
    i.into.put(p.n, bytes.subarray(HEAD))
    this.#over(i)
    this.#wake()
  }
  #tell(i) { const { to, more } = i.into.has(); this.post({ t: 'filegot', f: i.f, to, more, ...(i.fresh ? { new: true } : {}) }, i.fresh ? null : 'filegot ' + i.f); i.fresh = i.news = false; i.told = Date.now() }
  #over(i) {
    if (!i.into.done) return
    this.comes.delete(i.f)
    this.#done.add(i.f)
    this.post({ t: 'filegot', f: i.f, done: true })
    this.came(i.into.blob(i.type || typeOf(i.name)), i.name)
    this.changed()
  }

  #wake() { this.#clock ||= setInterval(() => this.#tick(), 100); this.#tick() }
  #tick() {
    const now = Date.now()
    for (const [f, i] of this.comes) { if (i.news && now - i.told > 200) this.#tell(i); if (now - i.heard > FORGOTTEN) this.comes.delete(f) }
    // One after the other: two at once would only take from each other.
    const o = this.out.find(x => x.state === 'waits' || x.state === 'goes')
    if (o && this.here()) {
      const waits = o.state === 'waits'
      // Offered until it is taken. Offered again, it is a small question: how far are you? An answer that got lost comes back at once that way.
      if (now - (waits ? o.offered : Math.max(o.offered, o.heard)) > (o.way.all ? 1000 : 3000)) { o.offered = now; if (waits) o.way.anew(); this.post({ t: 'file', f: o.f, name: o.name, size: o.size, type: o.type, ...(o.of ? { of: o.of } : {}) }, 'file ' + o.f) }
      if (!waits) this.#go(o)
    }
    if (!this.busy) { clearInterval(this.#clock); this.#clock = 0 }
    else if (now - (this.shown ?? 0) > 300) { this.shown = now; this.changed() }
  }
  #go(o) {
    // Not more than a few in the memory at a time.
    while (o.reads < 4) {
      const n = o.way.next(Date.now())
      if (n === null) return
      o.reads++
      const at = n * PIECE
      o.blob.slice(at, at + lengthOf(o.size, n)).arrayBuffer().then(b => { o.reads--; if (b.byteLength !== lengthOf(o.size, n)) throw 0; if (o.state === 'goes') { this.piece(pack(o.f, n, new Uint8Array(b)), o.way.silent); this.#go(o) } })
        .catch(() => { if (o.state !== 'goes') return; o.state = 'failed'; o.why = 'This phone could not read it any more. Choose it again.'; this.post({ t: 'filestop', f: o.f }); this.changed() })
    }
  }
}

export const size = b => b < 1000 ? `${b} bytes` : b < 1e6 ? `${Math.round(b / 1000)} KB` : b < 1e9 ? `${+(b / 1e6).toFixed(1)} MB` : `${+(b / 1e9).toFixed(2)} GB`
/** A name without a folder in it, and without signs that turn it around. */
export const clean = s => (String(s ?? '').split(/[\\/]/).pop().replace(/[\u0000-\u001f\u007f-\u009f\u200e\u200f\u061c\u202a-\u202e\u2066-\u2069\ufeff]/g, '').trim() || 'file').slice(0, 150)
const TYPES = { jpg: 'image/jpeg', jpeg: 'image/jpeg', png: 'image/png', gif: 'image/gif', webp: 'image/webp', heic: 'image/heic', pdf: 'application/pdf', txt: 'text/plain', csv: 'text/csv', mp4: 'video/mp4', mov: 'video/quicktime', mp3: 'audio/mpeg', m4a: 'audio/mp4', wav: 'audio/wav', zip: 'application/zip',
  docx: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document', xlsx: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet', pptx: 'application/vnd.openxmlformats-officedocument.presentationml.presentation' }
const ending = name => /\.([a-z0-9]+)$/i.exec(name)?.[1].toLowerCase() ?? ''
export const typeOf = name => TYPES[ending(name)] ?? 'application/octet-stream'
export const kindOf = (name, type = '') => { const t = type || typeOf(name); return /^image\//.test(t) ? 'photo' : /^video\//.test(t) ? 'film' : /^audio\//.test(t) ? 'sound' : 'paper' }

// What the PC cannot always open itself: a film, and the photos of an iPhone. The phone makes a small picture of them for the model.

const EDGE = 1568
const canvas = (w, h) => { const c = document.createElement('canvas'); c.width = w; c.height = h; return c }
const jpeg = c => new Promise(done => c.toBlob(done, 'image/jpeg', 0.82))
const until = (e, what, ms) => new Promise((yes, no) => { const t = setTimeout(() => no(new Error('late')), ms); e.addEventListener(what, () => { clearTimeout(t); yes() }, { once: true }); e.addEventListener('error', () => { clearTimeout(t); no(new Error('unreadable')) }, { once: true }) })

/** { look: for the model, small: to show here }. Null: the PC opens it itself, or nobody can. */
export async function lookAt(blob, name, type = blob.type) {
  const kind = kindOf(name, type)
  if (kind === 'photo' && /^image\/(jpeg|png|gif|webp|bmp)$/.test(type || typeOf(name))) return null
  if (kind !== 'photo' && kind !== 'film') return null
  const url = URL.createObjectURL(blob)
  try { return await (kind === 'photo' ? photo(url) : film(url)) } catch { return null } finally { URL.revokeObjectURL(url) }
}
async function photo(url) {
  const img = new Image()
  img.src = url
  await img.decode()
  const by = Math.min(1, EDGE / Math.max(img.naturalWidth, img.naturalHeight)), c = canvas(Math.max(1, Math.round(img.naturalWidth * by)), Math.max(1, Math.round(img.naturalHeight * by)))
  c.getContext('2d').drawImage(img, 0, 0, c.width, c.height)
  return { look: await jpeg(c), small: null }
}
/** Nine moments from start to end on one sheet, each with its time. */
async function film(url) {
  const v = document.createElement('video')
  Object.assign(v, { muted: true, playsInline: true, preload: 'auto', src: url })
  v.load()
  await until(v, 'loadeddata', 8000)
  const long = Number.isFinite(v.duration) && v.duration > 0 ? v.duration : 1, all = long < 2 ? 1 : long < 6 ? 4 : 9, side = Math.sqrt(all)
  const by = Math.min(1, EDGE / side / Math.max(v.videoWidth, v.videoHeight)), w = Math.max(1, Math.round(v.videoWidth * by)), hh = Math.max(1, Math.round(v.videoHeight * by)), c = canvas(w * side, hh * side), g = c.getContext('2d')
  let small = null
  for (let i = 0; i < all; i++) {
    const at = long * (i + 0.5) / all, came = until(v, 'seeked', 4000)
    v.currentTime = at
    await came
    const x = i % side * w, y = Math.floor(i / side) * hh, t = `${Math.floor(at / 60)}:${String(Math.floor(at % 60)).padStart(2, '0')}`
    g.drawImage(v, x, y, w, hh)
    if (i === all >> 1) { const s = canvas(144, 144), by = 144 / Math.min(v.videoWidth, v.videoHeight), a = v.videoWidth * by, b = v.videoHeight * by; s.getContext('2d').drawImage(v, (144 - a) / 2, (144 - b) / 2, a, b); small = await jpeg(s) }
    g.font = 'bold 20px sans-serif'
    g.fillStyle = '#000a'; g.fillRect(x, y, g.measureText(t).width + 12, 28)
    g.fillStyle = '#fff'; g.fillText(t, x + 6, y + 21)
  }
  v.removeAttribute('src'); v.load()
  return { look: await jpeg(c), small }
}
