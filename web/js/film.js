// The screen of the PC, put together from what changes there. The packets come from Native/LiveView.cs.

/** One packet: the pieces of the screen that changed. Null: that cannot be read. */
export function pieces(p) {
  const v = new DataView(p.buffer, p.byteOffset, p.length)
  let at = 1
  const two = () => { at += 2; return v.getUint16(at - 2) }, four = () => { at += 4; return v.getUint32(at - 4) }
  try {
    const n = four(), w = two(), h = two(), x = two(), y = two(), whole = v.getUint8(at++) === 1, parts = []
    for (let i = two(); i > 0; i--) {
      const q = { x: two(), y: two(), w: two(), h: two() }, size = four()
      if (!q.w || !q.h || q.x + q.w > w || q.y + q.h > h || at + size > p.length) return null
      parts.push({ ...q, jpeg: p.subarray(at, at += size) })
    }
    return at === p.length && w > 0 && h > 0 && w <= 4096 && h <= 4096 ? { n, w, h, x, y, whole, parts } : null
  } catch (e) { if (e instanceof RangeError) return null; throw e }
}

/** Keeps the picture on a canvas of its own. `changed` is called with every piece. */
export class Film {
  now = false
  old = false
  pointer = null
  /** Counts up with every change of the picture. */
  count = 0
  #turn = 0
  #last = -1
  #missedAt = -Infinity
  #order = Promise.resolve()
  constructor(changed) { this.changed = () => { this.count++; changed() }; this.canvas = document.createElement('canvas'); this.canvas.width = this.canvas.height = 0 }
  get size() { return this.canvas.width ? { w: this.canvas.width, h: this.canvas.height } : null }

  /** `seen(n, missing)` tells the PC that this one is on the screen, or that one was missing before it. */
  show(p, seen) {
    const f = pieces(p), turn = this.#turn
    if (!f) return
    const pictures = Promise.all(f.parts.map(q => createImageBitmap(new Blob([q.jpeg], { type: 'image/jpeg' })).catch(() => null)))
    this.#order = this.#order.then(async () => {
      const all = await pictures
      if (turn === this.#turn) this.#draw(f, all, seen)
      for (const b of all) b?.close()
    })
  }
  #draw(f, all, seen) {
    const c = this.canvas, fits = c.width === f.w && c.height === f.h
    if ((!f.whole && (f.n !== this.#last + 1 || !fits)) || all.some(b => !b)) {
      // Once is enough: what is still on its way is missing something, too.
      const again = performance.now() - this.#missedAt > 1500
      this.#last = -1
      if (again) this.#missedAt = performance.now()
      seen(f.n, again)
      return
    }
    this.#last = f.n
    if (f.whole) { this.#missedAt = -Infinity; if (!fits) { c.width = f.w; c.height = f.h } this.old = false; this.now = true }
    const g = c.getContext('2d')
    // On a slow line the PC sends some of them smaller, and in full size a moment later.
    f.parts.forEach((q, i) => g.drawImage(all[i], q.x, q.y, q.w, q.h))
    this.pointer = f.x === 0xFFFF || f.y === 0xFFFF ? null : { x: f.x, y: f.y }
    this.changed()
    seen(f.n, false)
  }
  /** The user looks away. The last picture stays, in case they come back, but it says that it is old. */
  rest() { this.#turn++; this.#last = -1; this.#missedAt = -Infinity; this.pointer = null; this.old = !!this.size; this.now = false; this.changed() }
  end() { this.rest(); this.canvas.width = this.canvas.height = 0; this.old = false; this.changed() }
}
