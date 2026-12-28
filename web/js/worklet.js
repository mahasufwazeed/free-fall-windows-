// Runs beside the page, in the thread of the sound: the microphone in pieces of 20 ms at 16 000 a second, and the
// loudspeaker, fed with 24 000 a second.

/** From one rate to another, piece after piece. */
class Rate {
  constructor(from, to) {
    const cut = Math.min(1, to / from) * 0.94
    Object.assign(this, { step: from / to, half: Math.ceil(10 / Math.min(1, to / from)), at: 0, past: new Float32Array(0) })
    this.table = Float32Array.from({ length: this.half * 64 + 2 }, (_, i) => { const x = i / 64; return x >= this.half ? 0 : (x === 0 ? cut : Math.sin(Math.PI * cut * x) / (Math.PI * x)) * (0.5 + 0.5 * Math.cos(Math.PI * x / this.half)) })
    this.at = this.half
    this.past = new Float32Array(this.half)
  }
  go(more) {
    const x = new Float32Array(this.past.length + more.length)
    x.set(this.past); x.set(more, this.past.length)
    const out = []
    for (; this.at + this.half < x.length; this.at += this.step) {
      let y = 0
      for (let k = Math.ceil(this.at - this.half); k <= this.at + this.half; k++) {
        const d = Math.abs(k - this.at) * 64, i = d | 0
        y += x[k] * (this.table[i] + (this.table[i + 1] - this.table[i]) * (d - i))
      }
      out.push(y)
    }
    const drop = Math.max(0, Math.floor(this.at) - this.half)
    this.past = x.slice(drop)
    this.at -= drop
    return out
  }
}

registerProcessor('mic', class extends AudioWorkletProcessor {
  rate = new Rate(sampleRate, 16000)
  have = []
  process([input]) {
    const x = input[0]
    if (!x) return true
    for (const y of this.rate.go(x)) this.have.push(y)
    while (this.have.length >= 320) this.port.postMessage(Int16Array.from(this.have.splice(0, 320), y => Math.max(-32768, Math.min(32767, y * 32768))))
    return true
  }
})

registerProcessor('voice', class extends AudioWorkletProcessor {
  rate = new Rate(24000, sampleRate)
  waiting = []
  at = 0
  have = 0
  since = 0
  ready = false
  strong = 1
  want = 1
  sum = 0
  count = 0
  constructor() {
    super()
    this.port.onmessage = ({ data }) => {
      if (data === 'hush') { this.waiting = []; this.at = this.have = 0; this.ready = false }
      else if (typeof data === 'number') this.want = data
      else { if (!this.have) this.since = currentTime; const p = Float32Array.from(this.rate.go(Float32Array.from(data, y => y / 32768))); this.waiting.push(p); this.have += p.length }
    }
  }
  process(_, [output]) {
    const o = output[0]
    // A fifth of a second in advance: the pieces do not come as evenly as they are heard.
    if (!this.ready && this.have > 0 && (this.have >= sampleRate / 5 || currentTime - this.since > 0.25)) this.ready = true
    for (let i = 0; i < o.length; i++) {
      this.strong += (this.want - this.strong) * 0.004
      let y = 0
      if (this.ready) {
        const p = this.waiting[0]
        if (p) { y = p[this.at++] * this.strong; this.have--; if (this.at >= p.length) { this.waiting.shift(); this.at = 0 } }
        else this.ready = false
      }
      o[i] = y
      this.sum += y * y
    }
    for (const c of output.slice(1)) c.set(o)
    if ((this.count += o.length) >= sampleRate / 50) { this.port.postMessage({ loud: Math.sqrt(this.sum / this.count) * 32768, talks: this.ready }); this.sum = this.count = 0 }
    return true
  }
})
