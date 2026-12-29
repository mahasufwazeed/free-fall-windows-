// The raptor, the signs and everything else that is drawn. The same shapes as on the PC and on Android.
import { h } from './dom.js'

const WING = 'M0 15 L30 22 L45 35 L50 32.5 L55 35 L70 22 L100 15 L88 36 L70 42 L54.5 50.5 L59 62 L56 80 L50 98 L44 80 L41 62 L45.5 50.5 L30 42 L12 36 Z M17 49.5 L25 60 L37.5 63 L40 79 L27 68 Z M83 49.5 L75 60 L62.5 63 L60 79 L73 68 Z'
const EYES = 'M14.5 40 L30 46 L41.5 52 L38 58.5 L25.5 56 Z M85.5 40 L70 46 L58.5 52 L62 58.5 L74.5 56 Z'
const SHADE = 'M50 32.5 L55 35 L70 22 L100 15 L88 36 L70 42 L54.5 50.5 L59 62 L56 80 L50 98 Z M83 49.5 L75 60 L62.5 63 L60 79 L73 68 Z'
const WHOLE = 'M0 15 L30 22 L45 35 L50 32.5 L55 35 L70 22 L100 15 L88 36 L83 49 L73 68 L60 79 L56 80 L50 98 L44 80 L40 79 L27 68 L17 49 L12 36 Z'
const R = 'M0 0 H60 L78 18 V44 L64 58.5 L80 100 H55.5 L41.5 64 H31 L22 73 V100 H0 Z M22 20 V44 H50 L56 38 V26 L50 20 Z', A = 'M32 0 H56 L88 100 H64.5 L44 33 L23.5 100 H0 Z'
const NAME = [[0, R], [85, A], [184, 'M0 0 H60 L78 18 V46 L60 64 H31 L22 73 V100 H0 Z M22 20 V44 H50 L56 38 V26 L50 20 Z'], [269, 'M0 0 H82 L75 20 H52 V91 L41 100 L30 91 V20 H7 Z'], [360, R], [445, A]]

const SIGNS = {
  screen: 'M21,2H3C1.9,2 1,2.9 1,4v12c0,1.1 0.9,2 2,2h7v2H8v2h8v-2h-2v-2h7c1.1,0 2,-0.9 2,-2V4C23,2.9 22.1,2 21,2zM21,16H3V4h18V16z',
  lock: 'M18,8h-1V6c0,-2.76 -2.24,-5 -5,-5S7,3.24 7,6v2H6c-1.1,0 -2,0.9 -2,2v10c0,1.1 0.9,2 2,2h12c1.1,0 2,-0.9 2,-2V10c0,-1.1 -0.9,-2 -2,-2zM9,6c0,-1.66 1.34,-3 3,-3s3,1.34 3,3v2H9V6zM12,17c-1.1,0 -2,-0.9 -2,-2s0.9,-2 2,-2 2,0.9 2,2 -0.9,2 -2,2z',
  open: 'M12,17c1.1,0 2,-0.9 2,-2s-0.9,-2 -2,-2 -2,0.9 -2,2 0.9,2 2,2zM18,8h-1V6c0,-2.76 -2.24,-5 -5,-5S7,3.24 7,6h2c0,-1.66 1.34,-3 3,-3s3,1.34 3,3v2H6c-1.1,0 -2,0.9 -2,2v10c0,1.1 0.9,2 2,2h12c1.1,0 2,-0.9 2,-2V10c0,-1.1 -0.9,-2 -2,-2zM18,20H6V10h12v10z',
  more: 'M12,8c1.1,0 2,-0.9 2,-2s-0.9,-2 -2,-2 -2,0.9 -2,2 0.9,2 2,2zM12,10c-1.1,0 -2,0.9 -2,2s0.9,2 2,2 2,-0.9 2,-2 -0.9,-2 -2,-2zM12,16c-1.1,0 -2,0.9 -2,2s0.9,2 2,2 2,-0.9 2,-2 -0.9,-2 -2,-2z',
  sound: 'M3,9v6h4l5,5V4L7,9H3zM16.5,12c0,-1.77 -1.02,-3.29 -2.5,-4.03v8.05C15.48,15.29 16.5,13.77 16.5,12zM14,3.23v2.06c2.89,0.86 5,3.54 5,6.71s-2.11,5.85 -5,6.71v2.06c4.01,-0.91 7,-4.49 7,-8.77S18.01,4.14 14,3.23z',
  silent: 'M3,9v6h4l5,5V4L7,9H3zM16.6,8.2L15.2,9.6L17.6,12L15.2,14.4L16.6,15.8L19,13.4L21.4,15.8L22.8,14.4L20.4,12L22.8,9.6L21.4,8.2L19,10.6z',
  mic: 'M12,14c1.66,0 3,-1.34 3,-3V5c0,-1.66 -1.34,-3 -3,-3S9,3.34 9,5v6C9,12.66 10.34,14 12,14zM17,11c0,2.76 -2.24,5 -5,5s-5,-2.24 -5,-5H5c0,3.53 2.61,6.43 6,6.92V21h2v-3.08c3.39,-0.49 6,-3.39 6,-6.92H17z',
  micoff: 'M19,11h-1.7c0,0.74 -0.16,1.43 -0.43,2.05l1.23,1.23c0.56,-0.98 0.9,-2.09 0.9,-3.28zM14.98,11.17c0,-0.06 0.02,-0.11 0.02,-0.17V5c0,-1.66 -1.34,-3 -3,-3S9,3.34 9,5v0.18l5.98,5.99zM4.27,3L3,4.27l6.01,6.01V11c0,1.66 1.33,3 2.99,3 0.22,0 0.44,-0.03 0.65,-0.08l1.66,1.66c-0.71,0.33 -1.5,0.52 -2.31,0.52 -2.76,0 -5.3,-2.1 -5.3,-5.1H5c0,3.41 2.72,6.23 6,6.72V21h2v-3.28c0.91,-0.13 1.77,-0.45 2.54,-0.9L19.73,21 21,19.73 4.27,3z',
  stop: 'M6,6h12v12H6z', close: 'M19,6.41L17.59,5 12,10.59 6.41,5 5,6.41 10.59,12 5,17.59 6.41,19 12,13.41 17.59,19 19,17.59 13.41,12z', send: 'M2.01,21L23,12 2.01,3 2,10l15,2 -15,2z',
  add: 'M19,13h-6v6h-2v-6H5v-2h6V5h2v6h6v2z', check: 'M9,16.17L4.83,12l-1.42,1.41L9,19 21,7l-1.41,-1.41z',
  photo: 'M21,19V5c0,-1.1 -0.9,-2 -2,-2H5C3.9,3 3,3.9 3,5v14c0,1.1 0.9,2 2,2h14c1.1,0 2,-0.9 2,-2zM8.5,13.5l2.5,3.01L14.5,12l4.5,6H5l3.5,-4.5z',
  film: 'M18,4l2,4h-3l-2,-4h-2l2,4h-3l-2,-4H8l2,4H7L5,4H4c-1.1,0 -1.99,0.9 -1.99,2L2,18c0,1.1 0.9,2 2,2h16c1.1,0 2,-0.9 2,-2V4h-4z',
  paper: 'M14,2H6c-1.1,0 -1.99,0.9 -1.99,2L4,20c0,1.1 0.89,2 1.99,2H18c1.1,0 2,-0.9 2,-2V8l-6,-6zM16,18H8v-2h8v2zM16,14H8v-2h8v2zM13,9V3.5L18.5,9H13z',
  music: 'M12,3v10.55c-0.59,-0.34 -1.27,-0.55 -2,-0.55 -2.21,0 -4,1.79 -4,4s1.79,4 4,4 4,-1.79 4,-4V7h4V3h-6z',
  refresh: 'M17.65,6.35C16.2,4.9 14.21,4 12,4c-4.42,0 -7.99,3.58 -7.99,8s3.57,8 7.99,8c3.73,0 6.84,-2.55 7.73,-6h-2.08c-0.82,2.33 -3.04,4 -5.65,4 -3.31,0 -6,-2.69 -6,-6s2.69,-6 6,-6c1.66,0 3.14,0.69 4.22,1.78L13,11h7V4L17.65,6.35z',
  share: 'M12,2 L16.5,6.5 L15.1,7.9 L13,5.8 V15 H11 V5.8 L8.9,7.9 L7.5,6.5 Z M5,10 H9 V12 H7 V20 H17 V12 H15 V10 H19 V22 H5 Z',
}
export const sign = (name, size = 24) => h('svg.sign', { viewBox: '0 0 24 24', width: size, height: size, 'aria-hidden': 'true' }, h('path', { d: SIGNS[name] }))
/** What the eyes say: ready, listening, thinking, working, waiting, trouble, done */
export const raptor = (size, mood = 'ready') => h(`svg.raptor.${mood}`, { viewBox: '-4 11 108 91', width: size, height: size * 91 / 108, 'aria-hidden': 'true' }, h('path.wing', { d: WING }), h('path.shade', { d: SHADE }), h('path.glow', { d: EYES }), h('path.eyes', { d: EYES }))
export const wordmark = height => h('svg.wordmark', { viewBox: '0 0 533 100', width: height * 5.33, height, role: 'img', 'aria-label': 'Raptra' }, NAME.map(([x, d]) => h('path', { d, transform: `translate(${x} 0)` })))
export const hunt = size => h('svg.hunt', { viewBox: '0 0 100 100', width: size, height: size, role: 'img', 'aria-label': 'One moment' }, [12, 38, 64].map(y => h('path', { d: `M12 ${y} L50 ${y + 24} L88 ${y}` })))
export const diamond = (state, size = 12, name) => h(`svg.diamond.${state}`, { viewBox: '0 0 12 12', width: size, height: size, ...(name ? { role: 'img', 'aria-label': name } : { 'aria-hidden': 'true' }) }, h('path', { d: 'M6 .8 L11.2 6 L6 11.2 L.8 6 Z' }))

const EYE = { listening: '#4FD8FF', thinking: '#A98BFF', waiting: '#FFC233', trouble: '#FF4D5E', done: '#3EF0A0' }
const eye = m => EYE[m] ?? '#C8FF2E'
const paths = Object.fromEntries(Object.entries({ WING, EYES, SHADE, WHOLE }).map(([k, d]) => [k, new Path2D(d)]))

/** The bird on a canvas, `size` wide. `outlined`: seen on any background. */
export function bird(g, x, y, size, mood, light = false, glow = 0.3, outlined = false) {
  g.save(); g.translate(x, y); g.scale(size / 100, size / 100)
  if (outlined) { g.fillStyle = g.strokeStyle = '#0A0C0F'; g.lineWidth = 9; g.fill(paths.WHOLE); g.stroke(paths.WHOLE) }
  g.fillStyle = light ? '#0A0C0F' : '#F2F5EC'; g.fill(paths.WING)
  g.fillStyle = light ? '#2C333A' : '#B9C0B2'; g.fill(paths.SHADE)
  g.strokeStyle = eye(mood); g.globalAlpha = glow * 0.36; g.lineJoin = 'round'
  for (const w of [15, 10, 5]) { g.lineWidth = w; g.stroke(paths.EYES) }
  g.globalAlpha = 1; g.fillStyle = light && (mood === 'ready' || mood === 'working') ? '#7DB300' : eye(mood); g.fill(paths.EYES)
  g.restore()
}

const dark = matchMedia('(prefers-color-scheme: dark)'), still = matchMedia('(prefers-reduced-motion: reduce)')
function canvas(e, draw) {
  const g = e.getContext('2d')
  const frame = t => {
    if (!e.isConnected) return
    requestAnimationFrame(frame)
    const k = devicePixelRatio, w = e.clientWidth, h = e.clientHeight
    if (!w || !h) return
    if (e.width !== Math.round(w * k) || e.height !== Math.round(h * k)) { e.width = Math.round(w * k); e.height = Math.round(h * k); draw.again?.() }
    g.setTransform(k, 0, 0, k, 0, 0)
    draw(g, w, h, t)
  }
  requestAnimationFrame(frame)
}

/** Two wings that open with the voice, the raptor between them. `look()` tells { level, mood }. */
export function wings(e, look, head) {
  let loud = 0
  canvas(e, (g, w, H, t) => {
    const { level, mood } = look(), light = !dark.matches, phase = still.matches ? 1 : t / 1500 * 2 * Math.PI, count = Math.max(4, Math.min(18, Math.floor((w / 2 - head * 0.62) / 9)))
    loud += (level - loud) * 0.25
    g.clearRect(0, 0, w, H)
    for (let i = 0; i < count; i++) {
      const u = i / (count - 1), beat = mood === 'listening' ? 0.2 + loud * 0.8 * (0.7 + 0.3 * Math.sin(phase * 2 - i * 0.75)) : mood === 'thinking' || mood === 'working' ? 0.2 + 0.36 * Math.max(0, Math.sin(phase - i * 0.42)) ** 3 : mood === 'ready' ? 0.42 + 0.2 * Math.sin(phase - i * 0.6) : 0.2
      const tall = H * 0.92 * beat * (1 - u) ** 0.62 + 2, x = head * 0.62 + i * 9, lean = 3 + tall * 0.42, wide = 9 * (0.6 - 0.2 * u), c = blend(eye(mood), '#C8FF2E', Math.min(1, u * 1.15), light), f = g.createLinearGradient(0, H - tall, 0, H)
      f.addColorStop(0, `rgba(${c},${0.95 * (1 - 0.72 * u)})`); f.addColorStop(1, `rgba(${c},${0.2 * (1 - 0.72 * u)})`)
      g.fillStyle = f
      for (const s of [-1, 1]) { g.beginPath(); g.moveTo(w / 2 + s * x, H); g.lineTo(w / 2 + s * (x + wide), H); g.lineTo(w / 2 + s * (x + wide + lean), H - tall); g.lineTo(w / 2 + s * (x + lean * 0.86), H - tall * 0.8); g.fill() }
    }
    bird(g, w / 2 - head / 2, H - head * 0.99, head, mood, light, 0.5 + loud * 0.5)
  })
}
const rgb = x => [1, 3, 5].map(i => parseInt(x.slice(i, i + 2), 16))
const mix = (a, b, k) => a.map((x, i) => Math.round(x + (b[i] - x) * k))
const blend = (a, b, k, light) => { const c = mix(rgb(a), rgb(b), k); return (light ? mix(c, [26, 31, 36], 0.35) : c).join(',') }

/** The screen of the PC. Two fingers or a double tap bring it closer; then it follows the pointer while the PC works. */
export function monitor(e, film, look, closer) {
  let zoom = 1, at = { x: 0, y: 0 }, touched = -1e9, tapped = 0, tappedAt = null, moved = 0, was = '', fresh = true
  const fingers = new Map(), room = () => [e.clientWidth, e.clientHeight]
  const fit = () => { const [w, H] = room(), s = film.size; return s ? Math.min(w / s.w, H / s.h) : 1 }
  const hold = (o, z) => { const [w, H] = room(), s = film.size ?? { w: 0, h: 0 }, mx = Math.max(0, (s.w * fit() * z - w) / 2), my = Math.max(0, (s.h * fit() * z - H) / 2); return { x: Math.max(-mx, Math.min(mx, o.x)), y: Math.max(-my, Math.min(my, o.y)) } }
  const set = z => { const c = zoom > 1.2; zoom = Math.max(1, Math.min(8, z)); if (zoom > 1.2 !== c) closer(zoom > 1.2) }
  const place = p => { const r = e.getBoundingClientRect(); return { x: p.clientX - r.left - r.width / 2, y: p.clientY - r.top - r.height / 2 } }
  const around = (from, z, to = from) => { const before = zoom; set(z); at = hold({ x: (at.x - from.x) * (zoom / before) + to.x, y: (at.y - from.y) * (zoom / before) + to.y }, zoom); touched = performance.now(); fresh = true }
  const middle = () => { const f = [...fingers.values()], c = { x: f.reduce((s, p) => s + p.x, 0) / f.length, y: f.reduce((s, p) => s + p.y, 0) / f.length }; return { c, far: f.length > 1 ? Math.hypot(f[0].x - f[1].x, f[0].y - f[1].y) : 0 } }
  e.onpointerdown = p => { e.setPointerCapture(p.pointerId); fingers.set(p.pointerId, place(p)); if (fingers.size === 1) moved = 0; else moved = 99 }
  e.onpointermove = p => {
    if (!fingers.has(p.pointerId)) return
    const a = middle()
    fingers.set(p.pointerId, place(p))
    const b = middle()
    moved += Math.hypot(b.c.x - a.c.x, b.c.y - a.c.y)
    around(a.c, a.far > 10 ? zoom * b.far / a.far : zoom, b.c)
  }
  e.onpointerup = e.onpointercancel = p => {
    const where = fingers.get(p.pointerId)
    fingers.delete(p.pointerId)
    if (p.type !== 'pointerup' || !where || fingers.size || moved > 12) return
    if (performance.now() - tapped < 320 && Math.hypot(where.x - tappedAt.x, where.y - tappedAt.y) < 40) { tapped = 0; around(where, zoom > 1.2 ? 1 : 3) } else { tapped = performance.now(); tappedAt = where }
  }
  e.onwheel = p => { p.preventDefault(); around(place(p), zoom * Math.exp(-p.deltaY / 300)) }
  const draw = (g, w, H) => {
    const s = film.size, { busy } = look(), p = film.pointer
    if (s && busy && zoom > 1.2 && p && performance.now() - touched > 3000) { const k = fit() * zoom, to = hold({ x: (s.w / 2 - p.x) * k, y: (s.h / 2 - p.y) * k }, zoom); if (Math.abs(to.x - at.x) + Math.abs(to.y - at.y) > 0.5) { at = { x: at.x + (to.x - at.x) * 0.15, y: at.y + (to.y - at.y) * 0.15 }; fresh = true } }
    const now = `${film.count}${busy}${film.old}${s?.w}`
    if (!fresh && now === was) return
    was = now; fresh = false; at = hold(at, zoom)
    g.fillStyle = '#07090B'; g.fillRect(0, 0, w, H)
    if (!s) { g.strokeStyle = 'rgba(200,255,46,.7)'; g.lineWidth = 2; for (const [x, y, a, b] of [[18, 18, 1, 1], [w - 18, 18, -1, 1], [18, H - 18, 1, -1], [w - 18, H - 18, -1, -1]]) { g.beginPath(); g.moveTo(x + a * 22, y); g.lineTo(x, y); g.lineTo(x, y + b * 22); g.stroke() } return }
    const k = fit() * zoom, x = (w - s.w * k) / 2 + at.x, y = (H - s.h * k) / 2 + at.y
    g.globalAlpha = film.old ? 0.45 : 1
    g.imageSmoothingQuality = 'high'
    g.drawImage(film.canvas, x, y, s.w * k, s.h * k)
    g.globalAlpha = 1
    // The raptor, with its beak on the place where the PC works.
    if (p) bird(g, x + p.x * k - 13, y + p.y * k - 25.5, 26, busy ? 'working' : 'ready', false, 0.6, true)
  }
  draw.again = () => { fresh = true }
  canvas(e, draw)
}
