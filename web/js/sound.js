// Sound between this phone and the PC. The same as Core/Sound.cs on the PC and Sound.kt on Android.

const STEPS = [7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97, 107, 118, 130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371, 408, 449,
  494, 544, 598, 658, 724, 796, 876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358, 5894, 6484, 7132, 7845, 8630, 9493,
  10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767]
const MOVES = [-1, -1, -1, -1, 2, 4, 6, 8]
const hold = (x, a, b) => Math.min(b, Math.max(a, x))

function go(at, step, code) {
  const s = STEPS[step], d = (s >> 3) + (code & 4 ? s : 0) + (code & 2 ? s >> 1 : 0) + (code & 1 ? s >> 2 : 0)
  return [hold(code & 8 ? at - d : at + d, -32768, 32767), hold(step + MOVES[code & 7], 0, STEPS.length - 1)]
}

/** Four bits a sample. Goes on from piece to piece, so that there is no click between them. */
export class Packer {
  at = 0
  step = 0
  pack(pcm) {
    const n = pcm.length >> 1 << 1, o = new Uint8Array(3 + n / 2)
    o[0] = this.at >> 8 & 255; o[1] = this.at & 255; o[2] = this.step
    for (let i = 0; i < n; i++) {
      let d = pcm[i] - this.at, code = 0
      const s = STEPS[this.step]
      if (d < 0) { code = 8; d = -d }
      if (d >= s) { code |= 4; d -= s }
      if (d >= s >> 1) { code |= 2; d -= s >> 1 }
      if (d >= s >> 2) code |= 1;
      [this.at, this.step] = go(this.at, this.step, code)
      o[3 + (i >> 1)] |= i % 2 ? code << 4 : code
    }
    return o
  }
}
export function unpack(b) {
  if (b.length <= 3) return new Int16Array(0)
  let at = b[0] << 24 >> 16 | b[1], step = Math.min(b[2], STEPS.length - 1)
  const o = new Int16Array((b.length - 3) * 2)
  for (let i = 0; i < o.length; i++) { [at, step] = go(at, step, i % 2 ? b[3 + (i >> 1)] >> 4 : b[3 + (i >> 1)] & 15); o[i] = at }
  return o
}

/** Eight bits a sample (G.711). For an order that has to be written down: with four, the PC hears commands nobody gave. */
export function fine(pcm) {
  const o = new Uint8Array(pcm.length)
  for (let i = 0; i < pcm.length; i++) {
    const sign = pcm[i] < 0 ? 128 : 0, x = Math.min(Math.abs(pcm[i]), 32635) + 132, e = 31 - Math.clz32(x) - 7
    o[i] = ~(sign | e << 4 | x >> e + 3 & 15)
  }
  return o
}

export const SOUND = 0, QUIET = 1, HUSH = 2, FINE = 3
/** One piece on its way: `round` says which conversation it belongs to, `n` counts from 1 in each direction. */
export function piece(round, kind, n, body = new Uint8Array(0)) {
  const o = new Uint8Array(7 + body.length)
  o[0] = 3; o[1] = Number(BigInt(round) & 255n); o[2] = kind
  new DataView(o.buffer).setUint32(3, n)
  o.set(body, 7)
  return o
}
export const readPiece = b => b.length < 7 || b[0] !== 3 || b[2] > FINE ? null : { round: b[1], kind: b[2], n: new DataView(b.buffer, b.byteOffset).getUint32(3), body: b.subarray(7) }

/** Each piece comes over both relays. Here they come out once and in their order; one that neither brought is waited for a moment. */
export class InOrder {
  static WAIT = 350
  #early = new Map()
  #next = 1
  #since = -1
  lost = 0
  came = 0
  take(p, now) {
    const o = []
    if (p.n < this.#next || this.#early.has(p.n)) return o
    this.#early.set(p.n, p)
    while (true) {
      while (this.#early.has(this.#next)) { o.push(this.#early.get(this.#next)); this.#early.delete(this.#next++); this.came++; this.#since = -1 }
      if (!this.#early.size) return o
      if (this.#since < 0) this.#since = now
      if (now - this.#since < InOrder.WAIT && this.#early.size < 12) return o
      const first = Math.min(...this.#early.keys())
      this.lost += first - this.#next
      this.#next = first
    }
  }
}

export function loudness(p) { let s = 0; for (const x of p) s += x * x; return Math.sqrt(s / Math.max(1, p.length)) }

/**
 * Which of what the microphone hears goes to the PC, in pieces of 20 ms. Silence does not have to travel. And while the
 * phone itself talks out loud, it hears itself: only what is clearly louder than that is the user, who interrupts.
 */
export class Gate {
  open = false
  over = false
  level = 0
  #floor = 80
  #least = Infinity
  #since = 0
  #recent = new Array(8).fill(false)
  #at = 0
  #hang = 0
  #played = new Array(45).fill(0)
  #pat = 0
  #own = 0.6
  #owns = []
  #most = 0
  #talked = 0

  /** `playing`: how loud the phone is right now, 0 when it is silent or only in the ears of the user. */
  hear(strong, playing) {
    const P = this.#played
    P[this.#pat] = playing
    this.#pat = (this.#pat + 1) % P.length
    let loud = 0, talks, need
    for (let i = 1; i <= (this.over ? 18 : P.length); i++) loud = Math.max(loud, P[(this.#pat - i + P.length) % P.length])
    if (loud > 40) {
      talks = strong > Math.max(this.#own * loud * (this.over ? 1.3 : 1.7) + this.#floor * 2, this.over ? 250 : 350)
      need = this.over ? 2 : 5
      // The answer began before the pause after the user's sentence was over. It is not a part of that sentence.
      if (this.open && !this.over) this.#hang = Math.min(this.#hang, 4)
      if (loud > 300) this.#learn(strong / loud, !talks || this.over)
    } else {
      // The room: falls at once, rises slowly. What has no gap for two seconds is a fan or a motor.
      this.#floor = strong < this.#floor ? this.#floor * 0.85 + strong * 0.15 : this.#floor * (this.open ? 1.0008 : 1.01)
      this.#least = Math.min(this.#least, strong)
      if (++this.#since >= 100) { if (this.#least > this.#floor * 1.5) this.#floor = this.#least * 1.2; this.#least = Infinity; this.#since = 0 }
      this.#floor = hold(this.#floor, 8, 2500)
      talks = strong > Math.max(this.#floor * 1.9, 70)
      need = 2
    }
    this.level = talks ? hold(strong / 6000, 0.1, 1) : 0
    this.#recent[this.#at] = talks
    this.#at = (this.#at + 1) % this.#recent.length
    if (this.#recent.filter(Boolean).length >= need) { this.over = loud > 40; this.open = true; this.#hang = 50 }
    else if (this.open && --this.#hang <= 0) this.open = this.over = false
    return this.open
  }
  #learn(part, counts) {
    if (counts) this.#most = Math.max(this.#most, part)
    if (++this.#talked < 25) return
    if (this.#most > 0) {
      this.#owns.push(Math.max(0.01, Math.min(this.#most, this.#own * 1.15)))
      if (this.#owns.length > 6) this.#owns.shift()
      if (this.#owns.length >= 3) this.#own = Math.max(...this.#owns)
    }
    this.#most = this.#talked = 0
  }
}
