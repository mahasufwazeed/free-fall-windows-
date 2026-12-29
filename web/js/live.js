// Talks with the Live model of the PC, Gemini Live or OpenAI Realtime, as one would at the PC: it hears, sees the screen
// there, answers and works. The conversation and its key stay on the PC; this phone is the microphone and the loudspeaker.
import { chime, loudspeaker, microphone } from './audio.js'
import { Gate, HUSH, InOrder, Packer, QUIET, SOUND, loudness, piece, readPiece, unpack } from './sound.js'
import { store } from './store.js'

/** 200 ms: five messages a second, so that a relay that takes only a few has room for the rest. */
const PACK = 3200, IDLE = 600_000
export class Live {
  on = false
  live = false
  you = ''
  it = ''
  note = null
  level = 0
  weak = false
  speaking = false
  muted = false
  /** Without the microphone. What is written works all the same. */
  silent = false
  #round = 0
  #order = new InOrder()
  #sent = 0
  #gate = new Gate()
  #mic = null
  #opening = false
  #speaker = null
  #loud = 0
  #under = false
  #skip = 0
  #written = []
  #question = ''
  #newsAt = 0
  #hereAt = 0
  #beatAt = 0
  #clock = 0

  /** `app`: { state, here, pc } as they are now. `to`: ask and sound, to the PC. */
  constructor(app, to, changed) { Object.assign(this, { app, to, changed }) }
  get #talk() { return this.app().state?.talk }
  get names() { return this.#talk?.agents ?? [] }
  get name() { return this.#talk?.name || 'Live' }
  get company() { return this.#talk?.company || 'the company of the model' }

  mute(yes) { this.muted = yes; this.level = 0; this.changed() }
  /** Has to come from a tap. `writing`: without the microphone. */
  async start(writing = false) {
    if (this.on) { if (this.silent && !writing) { this.silent = false; this.#turn() } return }
    const round = this.#round = Math.max(this.#round + 1, Date.now())
    Object.assign(this, { on: true, live: false, you: '', it: '', note: null, muted: false, silent: writing, weak: false })
    this.#order = new InOrder()
    this.#gate = new Gate()
    this.#sent = 0
    this.#written = []
    this.#question = ''
    this.#newsAt = this.#hereAt = Date.now()
    this.changed()
    // The microphone first: once the phone allows it, the loudspeaker may begin as well.
    if (!writing) await this.#listen()
    if (!this.on || this.#round !== round) return
    try { const s = await loudspeaker(t => { this.#loud = t.talks ? t.loud : 0; if (t.talks !== this.speaking) { this.speaking = t.talks; this.changed() } }); if (this.on && this.#round === round) this.#speaker = s; else { s.end(); return } } catch { this.note = 'This browser cannot play its voice.' }
    this.to.talk(true, round)
    this.#turn()
  }
  async #listen() {
    if (this.#mic || this.#opening) return
    this.#opening = true
    const round = this.#round, packer = new Packer(), before = []
    let pack = [], was = false, saidAt = 0
    const put = p => { for (const x of p) pack.push(x); if (pack.length >= PACK) { this.#send(SOUND, packer.pack(Int16Array.from(pack.splice(0, PACK)))) } }
    try {
      const end = await microphone(p => {
        if (!this.on || this.#round !== round) return
        const loud = this.#loud, open = this.#gate.hear(loudness(p), loud) && !this.muted
        this.level = this.muted ? 0 : this.#gate.level
        const under = open && this.#gate.over
        if (under !== this.#under) { this.#under = under; this.#speaker?.volume(under ? 0.25 : 1) }
        if (!this.live) return
        if (open) {
          // The beginning of a word is softer than the rest of it.
          if (!was) { for (const b of before.slice(loud > 40 ? -8 : -14)) put(b); before.length = 0 }
          put(p)
        } else {
          if (was && pack.length) { while (pack.length < PACK) pack.push(0); this.#send(SOUND, packer.pack(Int16Array.from(pack))); pack = [] }
          before.push(p)
          if (before.length > 14) before.shift()
          if (was || Date.now() - saidAt > 1000) { saidAt = Date.now(); this.#send(QUIET) }
        }
        was = open
      }, () => this.end('Ended, because the microphone was taken away. Is another app using it?'))
      if (this.on && this.#round === round) this.#mic = end; else end()
    } catch (e) { if (this.on && this.#round === round) { this.silent = true; this.note = e.message } }
    this.#opening = false
  }
  /** Written instead of said, in the same conversation. If there is none yet, it begins now. */
  write(text, files = []) {
    if (!this.on) this.start(true)
    Object.assign(this, { you: text || (files.length > 1 ? `${files.length} files` : 'A file'), it: '', note: null })
    this.#newsAt = Date.now()
    this.#written.push({ text, ...(files.length ? { files } : {}) })
    this.#post()
    this.changed()
  }
  #post() { while (this.on && this.live && this.#written.length) this.to.ask('say', { ...this.#written.shift(), round: this.#round }) }
  lost() { if (this.on) { this.note = `That did not reach ${this.app().pc}. Please send it again.`; this.changed() } }

  end(why = null, tell = true) {
    if (!this.on) return
    // What was written has not gone out: its files stay with the user.
    if (this.#written.some(w => w.files)) this.to.unsent()
    this.#written = []
    if (tell) this.to.talk(false, this.#round)
    clearTimeout(this.#clock)
    this.#mic?.()
    this.#speaker?.end()
    this.#mic = this.#speaker = null
    this.#loud = 0
    Object.assign(this, { on: false, live: false, weak: false, speaking: false, level: 0, note: why })
    this.changed()
  }

  /** With every state of the PC. */
  look() {
    const t = this.#talk
    if (!this.on || !t) return
    if (t.on && t.round === this.#round) { if (!this.live) { this.live = true; this.note = this.silent ? this.note : null; this.#newsAt = Date.now(); this.#post() } }
    else if (!(t.starting && t.round === this.#round) && (this.live || (t.last ?? 0) >= this.#round)) this.end(t.why || (this.live ? 'Ended on the PC.' : 'It did not start.'), false)
    this.weak = this.on && !!t.weak
    if (this.on) this.#turn()
  }
  words(o) {
    if (!this.on || o.round !== this.#round) return
    const you = o.you ?? '', it = o.it ?? ''
    if (!you && !it && this.#written.length) return // it has not got there yet
    if (you !== this.you || it !== this.it) this.#newsAt = Date.now()
    this.you = you
    this.it = it
  }
  sound(b) {
    const p = readPiece(b)
    if (!p || !this.on || p.round !== (this.#round & 255)) return
    for (const q of this.#order.take(p, Date.now())) {
      if (q.kind === SOUND) { if (store.talk && Date.now() > this.#skip) this.#speaker?.add(unpack(q.body)) }
      else if (q.kind === HUSH) { this.#skip = 0; this.#speaker?.hush() }
    }
  }
  /** The user wants silence, now. What is on its way at that moment is not to be heard either. */
  quiet() { this.#speaker?.hush(); this.#skip = Date.now() + 1500; this.#send(HUSH) }
  #send(kind, body) { this.to.sound(piece(this.#round & 255, kind, ++this.#sent, body)) }

  #turn() {
    clearTimeout(this.#clock)
    if (!this.on) return
    const t = Date.now(), { state, here, pc } = this.app(), q = state?.question
    if ((q?.id ?? '') !== this.#question) { this.#question = q?.id ?? ''; this.#newsAt = t; if (q) { this.#speaker?.hush(); if (store.talk) chime().catch(() => { }) } }
    // The microphone stays open for the answer: the PC knows whether it was a yes.
    if (this.live && !this.#mic && !this.silent) this.#listen()
    if (here) this.#hereAt = t; else if (t - this.#hereAt > 30_000) { this.end(`${pc} is no longer there.`); return }
    // The PC must not think that the phone is gone.
    if (!this.#mic && t - this.#beatAt > 1000) { this.#beatAt = t; this.#send(QUIET) }
    if (t - this.#newsAt > IDLE && !q && !state?.busy) { this.end('Ended, because it was quiet for ten minutes.'); return }
    this.#clock = setTimeout(() => this.#turn(), 150)
  }
}
