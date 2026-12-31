import { crest } from './crest.js'
import { obey } from './order.js'
import { mine, newest } from './downloads.js'
import { flows, tabs } from './flows.js'
import { news } from './new.js'

const $ = (s, at = document) => at.querySelector(s), $$ = (s, at = document) => [...at.querySelectorAll(s)]
const calm = matchMedia('(prefers-reduced-motion: reduce)'), clamp = (x, a = 0, b = 1) => Math.min(b, Math.max(a, x))

/* ---------- the raptor ---------- */
// Until it is awake, and where it cannot be, a still picture of it is there: .still
const bird = crest($('#crest'), $('#feathers'))

/// The page obeys orders: order.js.
const page = obey(bird, { mine: $('#main-get') })

/* ---------- head ---------- */
const top = $('.top'), menu = $('.burger'), nav = $('nav')
menu.onclick = () => { const open = nav.classList.toggle('open'); menu.setAttribute('aria-expanded', open) }
nav.onclick = () => { nav.classList.remove('open'); menu.setAttribute('aria-expanded', false) }
let was = 0

/* ---------- sees, dives, strikes: moved by scrolling ---------- */
const strike = $('.strike'), desk = $('.desk'), acts = $$('.acts li'), scan = $('.scan'), hunter = $('.hunter'), typed = $('#typed'), heard = $('.heard span'), frames = $('.frames')
const ORDER = '“Write the price of the table lamp into the note”', PRICE = '49 €', NOW = ['#4fc3ff', '#c8ff2e', '#3ef0a0']
let spots = [], W = 0, H = 0, price, to, at0 = -1
const write = (e, text) => { if (e.textContent !== text) e.textContent = text }
function measure() {
  // Where the things on the drawn screen are, without its tilt.
  const box = W = desk.offsetWidth, tall = H = desk.offsetHeight; at0 = -1; if (!box) return
  const at = el => { let x = 0, y = 0, e = el; while (e && e !== desk) { x += e.offsetLeft; y += e.offsetTop; e = e.offsetParent } return { x: x / box, y: y / tall, w: el.offsetWidth / box, h: el.offsetHeight / tall } }
  spots = [...$$('.lamps b').map(e => [at(e), `Text “${e.textContent}”`]), [at($('.note pre')), 'Field “Note”']]
  price = { x: spots[0][0].x + spots[0][0].w * 1.7, y: spots[0][0].y - .045 }; const end = at(typed); to = { x: end.x + .085, y: end.y - .06 }
  if (frames.children.length !== spots.length) frames.replaceChildren(...spots.map(([, l]) => { const i = document.createElement('i'); i.dataset.l = l; return i }))
  spots.forEach(([b], i) => { const s = frames.children[i].style, m = i === 3 ? 0 : .006; s.left = `${(b.x - m) * 100}%`; s.top = `${(b.y - m) * 100}%`; s.width = `${(b.w + 2 * m) * 100}%`; s.height = `${(b.h + 2 * m) * 100}%` })
}
const part = (p, a, b) => clamp((p - a) / (b - a)), soft = x => x * x * (3 - 2 * x)
function act(p) {
  if (!spots.length || p === at0) return
  at0 = p
  const n = p < .40 ? 0 : p < .66 ? 1 : 2; acts.forEach((li, i) => { li.classList.toggle('on', i === n); if (i === n) li.style.setProperty('--now', NOW[i]) })
  desk.style.setProperty('--tilt', (1 - soft(part(p, 0, .22))).toFixed(3))
  write(heard, ORDER.slice(0, Math.round(part(p, .02, .13) * ORDER.length)) || '…')
  const see = part(p, .15, .36); scan.style.opacity = see > 0 && see < 1 ? 1 : 0; scan.style.transform = `translateX(${(-100 + see * 490).toFixed(1)}%)`
  const edge = -.26 + see * 1.27 + .26
  spots.forEach(([b], i) => { const f = frames.children[i], seen = edge > b.x + b.w * .5; f.classList.toggle('in', seen && (p < .46 || i === 0 && p < .70 || i === 3 && p > .62 && p < .93)); f.classList.toggle('lock', i === 0 && p > .57 && p < .70) })
  // Its way: from above in a wide bow to the price, then over to the note.
  const bow = (a, c, b, k) => ({ x: (1 - k) ** 2 * a.x + 2 * k * (1 - k) * c.x + k * k * b.x, y: (1 - k) ** 2 * a.y + 2 * k * (1 - k) * c.y + k * k * b.y })
  const d1 = part(p, .40, .58) ** 1.7, d2 = soft(part(p, .68, .76)), a = { x: .92, y: -.16 }
  const pos = d2 > 0 ? bow(price, { x: .42, y: .34 }, to, d2) : bow(a, { x: .60, y: .02 }, price, d1), lean = d2 > 0 ? Math.sin(d2 * Math.PI) * -28 : (1 - d1) * 34 * (d1 > 0 ? 1 : 0)
  hunter.style.opacity = p > .40 ? 1 : 0; hunter.style.transform = `translate(${(pos.x * W).toFixed(1)}px, ${(pos.y * H).toFixed(1)}px) translate(-50%, -50%) rotate(${lean.toFixed(1)}deg) scale(${(1.9 - .9 * (d1 || 0)).toFixed(2)})`
  hunter.style.setProperty('--eye', p > .86 ? NOW[2] : 'var(--volt)')
  write(typed, PRICE.slice(0, Math.round(part(p, .77, .85) * PRICE.length)))
}
function scrolled() {
  const y = scrollY, h = innerHeight
  top.classList.toggle('off', y > h * .6); if (Math.abs(y - was) > 6) { top.classList.toggle('gone', y > was && y > h && !nav.classList.contains('open') && !top.contains(document.activeElement)); was = y }
  bird.dive(clamp(y / h))
  if (!calm.matches) act(clamp((y - strike.offsetTop) / (strike.offsetHeight - h)))
  page.scrolled(y > h * .55 || h < 480)
}
new ResizeObserver(() => { measure(); calm.matches ? act(1) : scrolled() }).observe(desk)
calm.addEventListener('change', () => location.reload())

/* ---------- the two videos ---------- */
// Nothing is loaded before the first press. From then on the browser's own controls are there. One plays at a time.
const films = $$('.film video')
films.forEach(v => {
  const b = v.nextElementSibling, begin = () => { b.hidden = true; v.controls = true; v.focus({ preventScroll: true }); v.play().catch(() => {}) }
  v.controls = false; b.hidden = false; b.onclick = begin; v.addEventListener('click', e => { if (!b.hidden) { e.preventDefault(); begin() } })
  v.addEventListener('play', () => films.forEach(o => { if (o !== v) o.pause() })); for (const e of ['play', 'pause', 'ended']) v.addEventListener(e, aside)
})
// The button of the order bar never lies on the controls of a video that plays.
const seen = new Set(), sight = new IntersectionObserver(l => { l.forEach(e => seen[e.isIntersecting ? 'add' : 'delete'](e.target)); aside() }, { threshold: .3 }); films.forEach(v => sight.observe(v))
function aside() { $('#dock').classList.toggle('aside', films.some(v => !v.paused && seen.has(v))) }

/* ---------- what you can send it after ---------- */
const orders = $$('.orders ul > li')
const choose = li => orders.forEach(o => { o.classList.toggle('on', o === li); $('button', o).setAttribute('aria-expanded', o === li) })
orders.forEach(li => { $('button', li).onclick = () => choose(li) })

/* ---------- what is new, and the workflows ---------- */
news(page.ask); flows(page.ask)

/* ---------- beside the others: a phone shows one of them at a time ---------- */
$$('input[name=versus]').forEach(i => { i.onchange = () => { $('.compare table').dataset.show = i.value } })

/* ---------- the phones ---------- */
const picks = $$('.picks button'), phones = $$('.fan figure'), fan = $('.fan'); let front = 0
const show = tabs($('.picks'), i => {
  front = i
  phones.forEach((f, k) => { let d = k - front; const n = phones.length; if (d > n / 2) d -= n; if (d < -n / 2) d += n; const a = Math.abs(d); f.style.setProperty('--d', d); f.style.setProperty('--a', a); f.style.zIndex = 10 - a; f.style.opacity = a > 2 ? 0 : 1; f.style.pointerEvents = a > 2 ? 'none' : ''; f.setAttribute('aria-hidden', k !== front) })
  $('.pick-text').textContent = picks[front].dataset.text
})
phones.forEach((f, i) => { f.onclick = () => show(i) })
let from = null
fan.addEventListener('touchstart', e => { from = e.touches[0] }, { passive: true })
fan.addEventListener('touchend', e => { const t = e.changedTouches[0], dx = t.clientX - from.clientX; if (Math.abs(dx) > 44 && Math.abs(dx) > Math.abs(t.clientY - from.clientY) * 1.4) show(front - Math.sign(dx)) }, { passive: true })

/* ---------- what leaves the PC ---------- */
const leaves = () => { const brain = $('input[name=brain]:checked').value; $$('.privacy td').forEach(td => { td.textContent = td.dataset.both ?? td.dataset[brain] }) }
$$('input[name=brain]').forEach(i => { i.onchange = leaves }); leaves()

/* ---------- open source ---------- */
$('#copy').onclick = async e => { const b = e.currentTarget; try { await navigator.clipboard.writeText($('#clone').textContent); b.textContent = 'Copied' } catch { getSelection().selectAllChildren($('#clone')); b.textContent = 'Press Ctrl C' } setTimeout(() => { b.textContent = 'Copy' }, 2500) }

/* ---------- downloads ---------- */
const you = await mine(), list = $('#list'), get = $('#main-get'), iosGet = $('#ios-get')
const yours = $(`article[data-os="${you.os}"]`); if (yours) { yours.classList.add('yours'); list.prepend(yours) }
if (you.os === 'mac' && you.intel) { const [a, b] = $$('.btn', yours); a.classList.add('line'); b.classList.remove('line') }
const mainFile = { windows: 'RaptraSetup.exe', android: 'Raptra-Android.apk', mac: you.intel ? 'Raptra-Mac-Intel.zip' : 'Raptra-Mac-Apple.zip' }[you.os], label = { windows: 'Download for Windows', android: 'Download for Android', mac: 'Download for Mac', ios: 'Get it on this iPhone' }[you.os]
if (mainFile) get.href = $(`a[data-file="${mainFile}"]`).href; else if (you.os === 'ios') { get.href = iosGet.href; $('use', get).setAttribute('href', '#i-phone') } else get.href = '#download'
$('span', get).textContent = label ?? 'See all downloads'
// An iPhone cannot scan itself: it gets a button. Everything else shows the code.
iosGet.hidden = you.os !== 'ios'
newest().then(r => {
  if (!r) return
  $$('[data-version]').forEach(e => { e.textContent = r.version })
  for (const f of r.files) { $$(`[data-size="${f.name}"]`).forEach(e => { e.textContent = f.size }); if (f.sum) $$(`[data-sum="${f.name}"]`).forEach(e => { e.textContent = f.sum }) }
})

/* ---------- the question that is real ---------- */
$('#send').onclick = async e => { const yes = await page.ask(e.currentTarget, 'Press “Send”?', $('#send').dataset.risky); $('#sent').textContent = yes ? 'Sent. Well, almost: this mail is only drawn.' : 'Not sent.' }
addEventListener('scroll', scrolled, { passive: true }); measure(); scrolled(); document.fonts?.ready.then(() => { measure(); scrolled() })
