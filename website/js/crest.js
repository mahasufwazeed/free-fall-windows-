// The raptor in three dimensions, and its wings of light. Plain WebGL 2 and one 2D canvas, no library.
// The outline is the one of tools/brand/brand.js; the depth of each corner is set here.
export const EYES = { ready: '#c8ff2e', listening: '#4fc3ff', thinking: '#b18cff', working: '#c8ff2e', waiting: '#ffb224', trouble: '#ff5263', done: '#3ef0a0' }
const calm = matchMedia('(prefers-reduced-motion: reduce)')
const rgb = hex => [1, 3, 5].map(i => parseInt(hex.slice(i, i + 2), 16) / 255)

/* ---------- the shape: one half, x from the middle outwards, y down as in the logo, z towards you ---------- */
const V = {
  tip: [50, 15, -15], brow: [20, 22, 3], notch: [5, 35, 13], top: [0, 32.5, 15], end: [0, 98, 3], low: [6, 80, 4], jaw: [9, 62, 7], hook: [4.5, 50.5, 14], under: [20, 42, 5], edge: [38, 36, -7],
  ridge: [23, 31.5, 15], nose: [3.4, 45, 23], beak: [0, 60, 27],
  c1: [33, 49.5, -7], c2: [25, 60, 0], c3: [12.5, 63, 6], c4: [10, 79, 2], c5: [23, 68, -4], c0: [18.5, 64.5, 8],
  e1: [35.5, 40, -7], e2: [20, 46, 1], e3: [8.5, 52, 9], e4: [12, 58.5, 7], e5: [24.5, 56, 0], e0: [19, 51.5, 4],
}
const HEAD = [['tip', 'brow', 'ridge'], ['brow', 'notch', 'ridge'], ['notch', 'nose', 'ridge'], ['notch', 'top', 'nose'], ['tip', 'ridge', 'edge'], ['edge', 'ridge', 'under'], ['under', 'ridge', 'nose'], ['under', 'nose', 'hook'], ['nose', 'beak', 'hook'], ['hook', 'beak', 'jaw'], ['jaw', 'beak', 'low'], ['low', 'beak', 'end'], ['top', 'beak', 'nose']]
const CHEEK = ['c1', 'c2', 'c3', 'c4', 'c5'].map((a, i, l) => [a, l[(i + 1) % 5], 'c0'])
const EYE = ['e1', 'e2', 'e3', 'e4', 'e5'].map((a, i, l) => [a, l[(i + 1) % 5], 'e0'])
const RIMS = [[['tip', 'brow', 'notch', 'top'], 0], [['end', 'low', 'jaw', 'hook', 'under', 'edge', 'tip'], 0], [['c1', 'c2', 'c3', 'c4', 'c5', 'c1'], 0], [['e1', 'e2', 'e3', 'e4', 'e5', 'e1'], 2]]

const sub = (a, b) => a.map((x, i) => x - b[i]), cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]]
const norm = a => { const l = Math.hypot(...a) || 1; return a.map(x => x / l) }

function mesh() {
  const tris = []
  for (const side of [-1, 1]) {
    const at = (n, back = 0) => { const [x, y, z] = V[n]; return [x * side * (back ? .97 : 1), 56.5 - y + (back ? -.6 : 0), z - back] }
    const front = (list, kind) => { for (const t of list) { const p = t.map(n => at(n)); let n = norm(cross(sub(p[1], p[0]), sub(p[2], p[0]))); if (n[2] < 0) n = n.map(x => -x); tris.push({ p, n, kind, hide: [0, 0, 0] }) } }
    front(HEAD, 0); front(CHEEK, 0); front(EYE, 1)
    for (const [line, kind] of RIMS) for (let i = 0; i + 1 < line.length; i++) {
      const a = at(line[i]), b = at(line[i + 1]), c = at(line[i + 1], 11), d = at(line[i], 11), n = norm(cross(sub(b, a), sub(d, a)))
      tris.push({ p: [a, b, c], n, kind: 2, hide: [0, 1, 0] }, { p: [a, c, d], n, kind: 2, hide: [0, 0, 1] })
    }
  }
  // A little of the neighbours in every corner, so that light runs over a facet instead of filling it.
  const near = new Map(), key = p => p.map(x => x.toFixed(2)).join()
  for (const t of tris) if (t.kind < 2) for (const p of t.p) { const s = near.get(key(p)) ?? [0, 0, 0]; near.set(key(p), s.map((x, i) => x + t.n[i])) }
  const out = []
  for (const t of tris) t.p.forEach((p, i) => {
    const soft = t.kind < 2 ? norm(near.get(key(p))) : t.n, n = norm(t.n.map((x, k) => x * .76 + soft[k] * .24)), b = [0, 1, 2].map(k => (k === i ? 1 : 0) + t.hide[k])
    out.push(...p, ...n, ...b, t.kind)
  })
  return new Float32Array(out)
}

const VERT = `#version 300 es
in vec3 p, n, b; in float k; uniform mat3 R; uniform vec3 T; uniform vec2 F; uniform float flap;
out vec3 P, N, B, L; flat out float K;
void main() { vec3 q = p; float a = abs(p.x) / 50.; q.y += flap * a * a * 13.; q.z -= abs(flap) * a * 5.;
  vec3 w = R * q + T; P = w; N = R * n; B = b; L = p; K = k; float d = 260. - w.z; gl_Position = vec4(w.xy * F, (d - 60.) / 400. * 2. * d - d, d); }`
const FRAG = `#version 300 es
precision highp float; in vec3 P, N, B, L; flat in float K; uniform vec3 eye, E1, E2; uniform vec2 look; uniform float power; out vec4 o;
float lamp(vec3 r, vec3 d, float a, float b) { return smoothstep(a, b, dot(r, normalize(d))); }
vec3 room(vec3 r) {
  vec3 c = mix(vec3(.030, .036, .040), vec3(.16, .18, .19), pow(r.y * .5 + .5, 1.6));
  c += vec3(1., 1.02, .96) * 2.3 * lamp(r, vec3(-.55 + look.x * .5, .75, .55), .60, .96);
  c += vec3(.66, .78, .84) * 1.0 * lamp(r, vec3(.95, .2, .35), .66, .97);
  c += vec3(.72, .80, .78) * .55 * lamp(r, vec3(-.9, -.25, .45), .74, .98);
  c += vec3(.8, .86, .82) * .30 * smoothstep(.22, .0, abs(r.y + .06)) * smoothstep(-.1, .8, r.z);
  return c + eye * .16 * lamp(r, vec3(0., -1., .35), .35, 1.); }
vec3 glow(vec3 n, vec3 E) { vec3 d = E - P; float l = length(d); return eye * power * 1.05 / pow(1. + l * l / 74., 1.7) * clamp(.42 + .6 * dot(n, d / l), 0., 1.); }
void main() {
  vec3 n = normalize(N), v = normalize(vec3(0., 0., 260.) - P), c; if (dot(n, v) < 0.) n = -n;
  vec3 e = fwidth(B); float line = 1. - min(min(smoothstep(0., e.x * 1.25, B.x), smoothstep(0., e.y * 1.25, B.y)), smoothstep(0., e.z * 1.25, B.z));
  if (K > .5 && K < 1.5) {
    vec2 q = vec2(abs(L.x), L.y) - vec2(20. + look.x * 6. * sign(L.x), 5.4 + look.y * 2.5); q = mat2(.88, .47, -.47, .88) * q;
    float core = exp(-dot(q * vec2(.13, .30), q * vec2(.13, .30)));
    c = mix(eye * (.84 + .16 * max(n.y, 0.)), eye, core); c = mix(c, vec3(1.), core * core * .62) * power; c = mix(c, eye * .55, line * .30); o = vec4(clamp(c, 0., 1.), 1.); return; }
  float f = pow(1. - max(dot(n, v), 0.), 4.);
  vec3 r = reflect(-v, n), steel = K > 1.5 ? vec3(.16, .175, .18) : vec3(.70, .73, .70);
  c = steel * (room(r) * .90 + room(n) * .46) + f * .30 * room(r) + glow(n, E1) * .55 + glow(n, E2) * .55;
  c += line * (K > 1.5 ? .05 : .20) * (room(normalize(n + vec3(0., .5, .3))) + .10);
  c = 1. - exp(-c * 1.55); o = vec4(pow(c, vec3(.84)), 1.); }`
const HALO_V = `#version 300 es
in vec2 p; uniform vec3 C; uniform vec2 F, S; uniform float turn; out vec2 q;
void main() { q = p; vec2 s = p * S; s = mat2(cos(turn), sin(turn), -sin(turn), cos(turn)) * s; vec3 w = C + vec3(s, 6.); float d = 260. - w.z; gl_Position = vec4(w.xy * F, 0., d); }`
const HALO_F = `#version 300 es
precision highp float; in vec2 q; uniform vec3 eye; uniform float power; out vec4 o;
void main() { float r = dot(q, q); float a = exp(-r * 5.5) * .34 + exp(-r * 26.) * .30; a *= smoothstep(1., .55, r); o = vec4(eye * a * power, 0.); }`

export function crest(canvas, feathers) {
  let gl = null
  const pen = feathers?.getContext('2d')
  const now = { yaw: 0, pitch: 0, x: 0, y: 0, eye: rgb(EYES.ready), power: 1, flap: 0, loud: 0, fold: 0 }, want = { yaw: 0, pitch: 0, x: 0, y: 0, eye: rgb(EYES.ready), power: 1, flap: 0, loud: 0 }
  let W = 0, H = 0, seen = true, last = 0, t = 0, dive = 0, asked = 0, dead = true
  let draw3 = () => { }
  // The text is painted first. The graphics card then gets its programs ready beside the page, which can take a second.
  async function wake() {
    gl = canvas.getContext('webgl2', { antialias: true, alpha: true, premultipliedAlpha: true, powerPreference: 'low-power' }); if (!gl) throw new Error('no WebGL 2')
    const beside = gl.getExtension('KHR_parallel_shader_compile'), begin = (v, f) => { const p = gl.createProgram(); for (const [type, src] of [[gl.VERTEX_SHADER, v], [gl.FRAGMENT_SHADER, f]]) { const s = gl.createShader(type); gl.shaderSource(s, src); gl.compileShader(s); gl.attachShader(p, s) } gl.linkProgram(p); return p }
    const solid = begin(VERT, FRAG), halo = begin(HALO_V, HALO_F)
    if (beside) while (![solid, halo].every(p => gl.getProgramParameter(p, beside.COMPLETION_STATUS_KHR))) await new Promise(r => setTimeout(r, 16))
    for (const p of [solid, halo]) if (!gl.getProgramParameter(p, gl.LINK_STATUS)) throw new Error(gl.getProgramInfoLog(p) || 'the graphics card refused')
    const uniforms = (p, ...names) => Object.fromEntries(names.map(n => [n, gl.getUniformLocation(p, n)]))
    const data = mesh(), u = uniforms(solid, 'R', 'T', 'F', 'flap', 'eye', 'E1', 'E2', 'look', 'power'), h = uniforms(halo, 'C', 'F', 'S', 'turn', 'eye', 'power')
    const body = gl.createVertexArray(); gl.bindVertexArray(body); gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer()); gl.bufferData(gl.ARRAY_BUFFER, data, gl.STATIC_DRAW)
    let off = 0; for (const [name, size] of [['p', 3], ['n', 3], ['b', 3], ['k', 1]]) { const a = gl.getAttribLocation(solid, name); gl.enableVertexAttribArray(a); gl.vertexAttribPointer(a, size, gl.FLOAT, false, 40, off * 4); off += size }
    const flat = gl.createVertexArray(); gl.bindVertexArray(flat); gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer()); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 1, -1, -1, 1, 1, 1]), gl.STATIC_DRAW)
    const a = gl.getAttribLocation(halo, 'p'); gl.enableVertexAttribArray(a); gl.vertexAttribPointer(a, 2, gl.FLOAT, false, 0, 0)
    canvas.addEventListener('webglcontextlost', e => { e.preventDefault(); dead = true; canvas.classList.remove('awake') })
    draw3 = (yaw, pitch, roll, T, size) => {
      const [cy, sy, cp, sp, cr, sr] = [Math.cos(yaw), Math.sin(yaw), Math.cos(pitch), Math.sin(pitch), Math.cos(roll), Math.sin(roll)]
      // Columns of yaw * pitch * roll.
      const R = [cy * cr + sy * sp * sr, cp * sr, -sy * cr + cy * sp * sr, -cy * sr + sy * sp * cr, cp * cr, sy * sr + cy * sp * cr, sy * cp, -sp, cy * cp]
      const put = ([x, y, z]) => [0, 1, 2].map(i => R[i] * x + R[i + 3] * y + R[i + 6] * z + T[i])
      const fx = 2 * 260 * size / W / 100, F = [fx, fx * W / H], lift = side => { const a = .4; return put([21 * side, 5.5 + now.flap * a * a * 13, 9]) }, E1 = lift(-1), E2 = lift(1)
      gl.viewport(0, 0, canvas.width, canvas.height); gl.clearColor(0, 0, 0, 0); gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT)
      gl.enable(gl.DEPTH_TEST); gl.disable(gl.BLEND); gl.useProgram(solid); gl.bindVertexArray(body)
      gl.uniformMatrix3fv(u.R, false, R); gl.uniform3fv(u.T, T); gl.uniform2fv(u.F, F); gl.uniform1f(u.flap, now.flap); gl.uniform3fv(u.eye, now.eye); gl.uniform3fv(u.E1, E1); gl.uniform3fv(u.E2, E2); gl.uniform2f(u.look, now.yaw * 1.4, -now.pitch * 1.4); gl.uniform1f(u.power, now.power)
      gl.drawArrays(gl.TRIANGLES, 0, data.length / 10)
      gl.disable(gl.DEPTH_TEST); gl.enable(gl.BLEND); gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_COLOR); gl.useProgram(halo); gl.bindVertexArray(flat)
      gl.uniform2fv(h.F, F); gl.uniform2f(h.S, 34, 20); gl.uniform3fv(h.eye, now.eye); gl.uniform1f(h.power, now.power)
      for (const [E, s] of [[E1, 1], [E2, -1]]) { gl.uniform3fv(h.C, E); gl.uniform1f(h.turn, -s * .42 + roll); gl.drawArrays(gl.TRIANGLE_STRIP, 0, 4) }
    }
    dead = false; canvas.classList.add('awake'); ask()
  }
  /// Two wings of slats that lean outwards, longest a little away from the head, as at the bottom of the screen when it listens.
  function wings(cx, cy, size) {
    const w = feathers.width, h = feathers.height, k = w / W; pen.setTransform(k, 0, 0, k, 0, 0); pen.clearRect(0, 0, W, h / k)
    const step = Math.max(13, size * .036), many = Math.min(70, Math.ceil(Math.max(cx, W - cx) / step) + 6), [r, g, b] = now.eye.map(x => Math.round(x * 255)), open = 1 - now.fold
    for (const side of [-1, 1]) for (let i = 0; i < many; i++) {
      const f = i / many, wave = .5 + .5 * Math.sin(t * 1.1 - i * .34), loud = now.loud * (.5 + .5 * Math.sin(t * 9 - i * .8 + side)) * Math.exp(-f * 2.4)
      const long = size * (.10 + .56 * Math.exp(-(((f - .12) / .27) ** 2)) + .10 * Math.exp(-f * 3)) * (.86 + .14 * wave + .55 * loud) * open
      if (long < 2) continue
      const x = cx + side * (size * .23 + i * step), foot = cy + size * (.30 + .10 * f), lean = side * long * (.36 + .30 * f), top = foot - long, wide = step * .52
      const a = (.95 * Math.exp(-f * 3.1) + .05) * (.62 + .38 * wave + loud) * open
      const paint = pen.createLinearGradient(x, foot, x + lean, top); paint.addColorStop(0, `rgba(${r},${g},${b},0)`); paint.addColorStop(.55, `rgba(${r},${g},${b},${(a * .22).toFixed(3)})`); paint.addColorStop(1, `rgba(${r},${g},${b},${Math.min(1, a * .74).toFixed(3)})`)
      pen.fillStyle = paint; pen.beginPath(); pen.moveTo(x, foot); pen.lineTo(x + lean, top); pen.lineTo(x + lean + side * wide, top + wide * 1.1); pen.lineTo(x + side * wide, foot); pen.closePath(); pen.fill()
    }
  }
  function size() {
    W = canvas.clientWidth || 1; H = canvas.clientHeight || 1
    const d = Math.min(devicePixelRatio || 1, W * H > 1.6e6 ? 1.5 : 2); canvas.width = Math.round(W * d); canvas.height = Math.round(H * d)
    if (feathers) { const q = Math.min(d, 1.5); feathers.width = Math.round(W * q); feathers.height = Math.round(H * q) }
    ask()
  }
  function draw() {
    const small = W < 760, big = Math.min(W * (small ? .80 : .5), H * (small ? .42 : .60)), cx = W * .5, cy = H * (small ? .285 : .39), s = Math.min(1, dive)
    now.fold = Math.min(1, s * 1.5)
    if (pen) wings(cx, cy, big)
    const idle = calm.matches ? 0 : 1, yaw = now.yaw + idle * .10 * Math.sin(t * .55), pitch = now.pitch + idle * .035 * Math.sin(t * .8) + s * .95, roll = idle * .02 * Math.sin(t * .43)
    const unit = 100 / big, T = [(cx - W / 2) * unit + now.x, (H / 2 - cy) * unit + idle * 1.1 * Math.sin(t * 1.15) - s * 46, s * 70]
    if (!dead) draw3(yaw, pitch, roll, T, big)
  }
  const ask = () => { if (!asked && seen) asked = requestAnimationFrame(frame) }
  function frame(ms) {
    asked = 0; const dt = Math.min(.05, (ms - last) / 1000 || 0); last = ms; if (!calm.matches) t += dt
    const k = calm.matches ? 1 : 1 - Math.exp(-dt * 5); let moving = false
    for (const n of ['yaw', 'pitch', 'x', 'y', 'power', 'flap', 'loud']) { now[n] += (want[n] - now[n]) * k; moving ||= Math.abs(want[n] - now[n]) > .001 }
    now.eye = now.eye.map((c, i) => c + (want.eye[i] - c) * k); draw()
    if (seen && (!calm.matches || moving)) ask()
  }
  new ResizeObserver(size).observe(canvas)
  new IntersectionObserver(([e]) => { seen = e.isIntersecting; ask() }).observe(canvas)
  document.addEventListener('visibilitychange', () => { last = performance.now(); ask() })
  addEventListener('pointermove', e => { if (!seen) return; want.yaw = (e.clientX / innerWidth - .5) * 1.05; want.pitch = (e.clientY / innerHeight - .42) * .62; ask() }, { passive: true })
  document.documentElement.addEventListener('pointerleave', () => { want.yaw = want.pitch = 0; ask() })
  size()
  requestAnimationFrame(() => setTimeout(() => wake().catch(e => { console.warn('No 3D here:', e.message); dead = true }), 0))
  return {
    /// The colour of the eyes is what it does: one of EYES, or any #rrggbb.
    eyes(what) { want.eye = rgb(EYES[what] ?? what); ask() },
    look(x, y) { want.yaw = x; want.pitch = y; ask() },
    dive(how) { dive = how; ask() },
    loud(how) { want.loud = how; ask() },
    beat() { want.flap = 1; setTimeout(() => { want.flap = -.35; setTimeout(() => { want.flap = 0; ask() }, 170); ask() }, 190); ask() },
  }
}
