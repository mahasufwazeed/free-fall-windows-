// An order that is spoken into this phone. An iPhone lets no page write down what is said, so its sound goes to the PC,
// encrypted like everything else, and is written down there.
import { microphone } from './audio.js'
import { FINE, Gate, fine, loudness, piece } from './sound.js'

const PACK = 3200, MOST = 60 * 5, FRAMES = 50
export class Order {
  on = false
  level = 0
  /** Said and sent; the PC is writing it down. */
  waits = false
  problem = null
  #round = 0
  #end = null
  #n = 0
  #ready = null
  #held = []
  #opened = ''
  #clock = 0
  /** `ask(kind, more)` and `sound(bytes)`: to the PC. */
  constructor(to, changed) { this.to = to; this.changed = changed }

  async start() {
    if (this.on) return
    const round = this.#round = Math.max(this.#round + 1, Date.now()), gate = new Gate()
    Object.assign(this, { on: true, waits: false, problem: null, level: 0 })
    this.#n = 0
    this.#ready = false
    this.#held = []
    this.changed()
    this.#opened = this.to.ask('voice', { on: true, round })
    let pack = [], talked = 0, still = 0, all = 0
    const put = () => { const p = piece(round & 255, FINE, ++this.#n, fineOf(pack)); pack = []; if (this.#ready) this.to.sound(p); else this.#held.push(p) }
    this.flush = () => { if (pack.length) put() }
    try {
      const end = await microphone(p => {
        if (!this.on || this.#round !== round) return
        const open = gate.hear(loudness(p), 0)
        this.level = gate.level
        for (const x of p) pack.push(x)
        if (pack.length >= PACK) put()
        all++
        if (open) { talked++; still = 0 } else still++
        if (talked > 10 && still > 0.5 * FRAMES || this.#n >= MOST) this.done()
        else if (!talked && all > 8 * FRAMES) this.cancel('I could not hear anything. Tap the microphone and say it again.')
      }, () => this.cancel('The microphone was taken away. Is another app using it?'))
      if (this.on && this.#round === round) this.#end = end; else end()
    } catch (e) { if (this.#round === round) this.cancel(e.message) }
  }
  /** The PC knows that something comes: until then nothing is sent, so that the beginning is not lost. */
  arrived(id) { if (id !== this.#opened) return; this.#ready = true; for (const p of this.#held.splice(0)) this.to.sound(p) }
  #close() { this.on = false; this.level = 0; this.#end?.(); this.#end = null }
  /** That was all. */
  async done() {
    if (!this.on) return
    this.flush()
    this.#close()
    this.waits = true
    this.changed()
    const round = this.#round
    for (let i = 0; !this.#ready && i < 60 && this.waits; i++) await new Promise(r => setTimeout(r, 100))
    if (this.#round !== round || !this.waits) return
    // With files: they go along, and the PC begins when all of them are there.
    const files = await this.to.along()
    if (this.#round !== round || !this.waits) return
    this.took = files.length > 0
    this.to.ask('voice', { on: false, round, n: this.#n, ...(files.length ? { files } : {}) })
    clearTimeout(this.#clock)
    this.#clock = setTimeout(() => { if (this.waits && this.#round === round) { this.waits = false; this.problem = 'The PC did not write that down. Please say it again.'; this.changed() } }, 30_000)
  }
  cancel(why = null) {
    if (!this.on && !this.waits) { this.problem = why; return }
    this.#close()
    this.waits = false
    this.problem = why
    this.to.ask('voice', { on: false, round: this.#round, n: 0, drop: true })
    this.changed()
  }
  /** What the PC heard is here, or it says why not. */
  over() { this.waits = false; clearTimeout(this.#clock) }
}
const fineOf = a => fine(Int16Array.from(a))
