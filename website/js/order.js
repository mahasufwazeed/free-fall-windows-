// The page obeys: the bar at the bottom takes an order, typed or spoken, and the raptor flies to the spot and strikes.
import { EYES } from './crest.js'
import { understand } from './words.js'

const $ = s => document.querySelector(s), nap = ms => new Promise(r => setTimeout(r, ms)), calm = matchMedia('(prefers-reduced-motion: reduce)')
const SAY = {
  en: { here: 'Here it is.', done: 'Done.', no: 'Left alone.', lost: 'That is an order for the real Raptra. This page knows these:', help: 'Try one of these:', listen: 'I am listening', deaf: 'I could not hear anything. Type it instead?', blocked: 'Your browser does not let this page use the microphone.', read: 'Listen.', mute: 'Your browser has no voice.', bye: 'Stopped.', load: 'The download starts.', scan: 'Point the camera of your iPhone at it.', cheer: 'Happy New Year! May your PC do the boring part.', ask: n => `Press “${n}”?`, yes: 'Do it now', nope: 'No' },
  ta: { here: 'இதோ.', done: 'முடிந்தது.', no: 'அப்படியே விட்டுவிட்டேன்.', lost: 'இந்த ஆணை உண்மையான Raptra-வுக்கு. இந்தப் பக்கத்துக்கு இவை தெரியும்:', help: 'இவற்றில் ஒன்றைச் சொல்லிப் பாருங்கள்:', listen: 'கேட்கிறேன்', deaf: 'எதுவும் கேட்கவில்லை. தட்டச்சு செய்கிறீர்களா?', blocked: 'இந்தப் பக்கம் மைக்கைப் பயன்படுத்த உங்கள் உலாவி அனுமதிக்கவில்லை.', read: 'கேளுங்கள்.', mute: 'உங்கள் உலாவியில் குரல் இல்லை.', bye: 'நிறுத்திவிட்டேன்.', load: 'பதிவிறக்கம் தொடங்குகிறது.', scan: 'உங்கள் iPhone கேமராவை இதன் மேல் காட்டுங்கள்.', cheer: 'இனிய புத்தாண்டு நல்வாழ்த்துகள்!', ask: n => `“${n}” அழுத்தவா?`, yes: 'இப்போதே செய்', nope: 'வேண்டாம்' },
}
const day = new Date(), party = day.getMonth() === 11 && day.getDate() > 27 || day.getMonth() === 0 && day.getDate() < 8
const HINTS = ['Take me to the downloads', 'Show the workflows', 'Press Send', 'What is 15 percent of 240?', party ? 'Happy New Year' : 'Make the eyes blue', 'டவுன்லோட் காட்டு']

export function obey(bird, { mine }) {
  const dock = $('#dock'), form = $('#order'), field = $('#say'), box = $('#answer'), line = $('#answer p'), row = $('#answer .row'), yes = $('#yes'), no = $('#no'), left = $('#answer .left'), hints = $('#hints'), mic = $('#mic'), lang = $('#lang')
  let turn = 0, settle = null, tuck = false, hush = 0, open = false, colour = null, keep = false // keep: the examples stay although the field was left
  const state = what => { const c = EYES[what] ?? what; bird.eyes(c); dock.style.setProperty('--eye', what === 'ready' && colour ? colour : c); if (what === 'ready' && colour) bird.eyes(colour) }
  const rest = (long = 6500) => { clearTimeout(hush); hush = setTimeout(() => { state('ready'); box.hidden = true; if (keep && document.activeElement !== field) { keep = open = false; hints.hidden = true } if (tuck && document.activeElement !== field) dock.classList.add('tucked') }, long) }
  function tell(text, how = 'done', big = false) { clearTimeout(hush); line.textContent = text; box.classList.toggle('big', big); row.hidden = true; left.style.transform = 'scaleX(0)'; box.hidden = false; state(how); rest(big || text.length > 40 ? 7000 : 2800) }
  function offer(on) { hints.hidden = !on || tuck && !open; if (on && !hints.children.length) hints.replaceChildren(...HINTS.map(h => { const b = document.createElement('button'); b.type = 'button'; b.textContent = h; b.onclick = () => { field.value = h; run(h) }; return b })) }

  /* ---------- what is on this page ---------- */
  const name = e => e.dataset?.say || e.getAttribute('aria-label') || e.innerText?.replace(/\s+/g, ' ').trim() || ''
  const shown = e => e.offsetParent !== null || e.closest('.top')
  function things() {
    const all = new Map(), list = [], add = (kind, e, names, id) => { all.set(id, e); list.push({ kind, names: names.filter(Boolean), id }) }
    document.querySelectorAll('[data-names]').forEach(e => add('part', e, [e.dataset.names, ...e.dataset.names.split(' '), e.querySelector('h1, h2, h3')?.innerText], e.id || e.className.split(' ')[0]))
    document.querySelectorAll('.faq details').forEach((e, i) => add('question', e, [e.querySelector('summary').innerText, e.innerText], `faq-${i}`))
    document.querySelectorAll('main a, main button, main summary, .top a, footer a').forEach((e, i) => { const n = name(e); if (n && shown(e) && !e.closest('.faq')) add('button', e, [n], `b-${i}`) })
    const file = f => $(`a[data-file="${f}"]`)
    all.set('get-mine', mine); all.set('get-windows', file('RaptraSetup.exe')); all.set('get-android', file('Raptra-Android.apk')); all.set('get-mac', file('Raptra-Mac-Apple.zip')); all.set('get-mac-intel', file('Raptra-Mac-Intel.zip')); all.set('get-ios', $('#ios-get').hidden ? $('#ios-code') : $('#ios-get'))
    return { all, list }
  }

  /* ---------- the flight ---------- */
  async function still(e, where) {
    e.scrollIntoView({ behavior: calm.matches ? 'instant' : 'smooth', block: where }); let y = -1, same = 0
    for (let i = 0; i < 90 && same < 4; i++) { await nap(35); same = scrollY === y ? same + 1 : 0; y = scrollY }
  }
  const birdSvg = '<svg id="flyer" class="mark" aria-hidden="true"><use href="#raptor"/></svg>'
  async function fly(e, tone) {
    // Of a heading, the words count and not the whole line. On the green field only ink can be seen.
    const b = (() => { if (!/^H\d$/.test(e.tagName)) return e.getBoundingClientRect(); const w = document.createRange(); w.selectNodeContents(e); return w.getBoundingClientRect() })(), start = form.getBoundingClientRect(), m = 9, frame = document.createElement('div'); frame.className = 'aim'; frame.style.setProperty('--g', e.closest('.download') && !e.closest('.yours') ? '#0a0c0f' : e.closest('.bone') ? '#4a6800' : tone)
    const L = Math.max(4, b.left - m), T = Math.max(4, b.top - m), Wd = Math.min(innerWidth - 8 - L, b.width + 2 * m), Hd = Math.min(innerHeight - 8 - T, b.height + 2 * m); frame.style.cssText += `;left:${L}px;top:${T}px;width:${Wd}px;height:${Hd}px`
    if (calm.matches) { document.body.append(frame); return () => frame.remove() }
    document.getElementById('flyer')?.remove(); document.body.insertAdjacentHTML('beforeend', birdSvg); const f = document.getElementById('flyer'); f.style.setProperty('--eye', tone)
    const A = { x: start.left + 36, y: start.top + 32 }, Z = { x: Math.min(innerWidth - 40, b.right + 10), y: Math.max(40, b.top - 4) }, high = Math.max(20, Math.min(A.y, Z.y) - innerHeight * .34), side = Z.x < A.x ? -1 : 1
    const C1 = { x: A.x - side * 60, y: high }, C2 = { x: Z.x + (Z.x - A.x) * .12 - side * 90, y: high - 30 }, at = k => { const q = 1 - k, w = [q ** 3, 3 * q * q * k, 3 * q * k * k, k ** 3]; return { x: w[0] * A.x + w[1] * C1.x + w[2] * C2.x + w[3] * Z.x, y: w[0] * A.y + w[1] * C1.y + w[2] * C2.y + w[3] * Z.y } }
    // Slowly up, then the dive: it gets faster until it hits.
    const steps = 44, ease = k => k < .45 ? .5 * (1 - (1 - k / .45) ** 2) : .5 + .5 * ((k - .45) / .55) ** 2.4, way = []
    for (let i = 0; i <= steps; i++) { const k = ease(i / steps), p = at(k), n = at(Math.min(1, k + .02)), dx = n.x - p.x, lean = Math.max(-46, Math.min(46, dx * 2.2)), size = .55 + .75 * Math.sin(Math.PI * Math.min(1, k * .9)) + .1; way.push({ ...p, transform: `translate(${p.x - 39}px, ${p.y - 34}px) rotate(${i === steps ? 0 : lean}deg) scale(${i === steps ? .8 : size.toFixed(3)})` }) }
    const long = 980; f.animate(way.map(w => ({ transform: w.transform })), { duration: long, fill: 'forwards' })
    for (let i = 20; i < steps; i += 3) setTimeout(() => { const g = document.createElement('i'), p = way[i], n = way[Math.min(steps, i + 2)], turnBy = Math.atan2(n.y - p.y, n.x - p.x) * 57.3; g.className = 'ghost'; g.style.setProperty('--g', tone); document.body.append(g); const base = `translate(${p.x - 30}px, ${p.y - 8}px) rotate(${turnBy}deg)`; g.animate([{ transform: `${base} scale(1.2, 1)`, opacity: .75 }, { transform: `${base} scale(.4, .5)`, opacity: 0 }], { duration: 520, easing: 'ease-out' }).onfinish = () => g.remove() }, long * i / steps)
    setTimeout(() => { document.body.append(frame); frame.animate([{ transform: 'scale(1.5, 1.9)', opacity: 0 }, { transform: 'none', opacity: 1 }], { duration: 260, easing: 'cubic-bezier(.2,.8,.2,1)' }) }, long * .74)
    await nap(long); burst(Z.x, Z.y, tone, 9)
    return () => { frame.animate([{ opacity: 1 }, { opacity: 0 }], { duration: 300, fill: 'forwards' }).onfinish = () => frame.remove(); f.animate([{ opacity: 1 }, { opacity: 0, transform: `translate(${Z.x - 39}px, ${Z.y - 150}px) scale(.5)` }], { duration: 420, easing: 'ease-in', fill: 'forwards' }).onfinish = () => f.remove() }
  }
  function burst(x, y, tone, many, wide = 1) {
    if (calm.matches) return
    for (let i = 0; i < many; i++) { const a = Math.PI * 2 * i / many + Math.random() * .4, r = (46 + Math.random() * 60) * wide, g = document.createElement('i'); g.className = 'ghost'; g.style.setProperty('--g', tone); document.body.append(g); const t = k => `translate(${x - 30 + Math.cos(a) * r * k}px, ${y - 8 + Math.sin(a) * r * k}px) rotate(${a * 57.3}deg)`; g.animate([{ transform: `${t(.35)} scale(.8, .7)`, opacity: 1 }, { transform: `${t(1)} scale(.25, .3)`, opacity: 0 }], { duration: 420 + 420 * wide * Math.random(), easing: 'cubic-bezier(.1,.7,.3,1)' }).onfinish = () => g.remove() }
  }

  /* ---------- the question ---------- */
  let words = SAY.en
  function ask(e, question, note) {
    settle?.(false); clearTimeout(hush); state('waiting'); if (tuck) dock.classList.remove('tucked')
    line.textContent = note ? `${question} ${note}` : question; box.classList.remove('big'); row.hidden = false; box.hidden = false; hints.hidden = true; yes.textContent = words.yes; no.textContent = words.nope
    const run = calm.matches ? null : left.animate([{ transform: 'scaleX(1)' }, { transform: 'scaleX(0)' }], { duration: 12000 }), back = document.activeElement; yes.focus({ preventScroll: true })
    return new Promise(ok => { const end = v => { if (settle !== end) return; settle = null; clearTimeout(clock); run?.cancel(); row.hidden = true; tell(v ? words.done : words.no, v ? 'done' : 'ready'); if (back?.isConnected) back.focus({ preventScroll: true }); ok(v) }, clock = setTimeout(() => end(false), 12000); settle = end; yes.onclick = () => end(true); no.onclick = () => end(false) })
  }
  async function strike(e, how, now) {
    const my = ++turn; words = how.ta ? SAY.ta : SAY.en; state('working'); await still(e, e.offsetHeight > innerHeight * .7 ? 'start' : 'center'); if (my !== turn) return
    const target = how.look ?? e, away = await fly(target, how.risky && !now ? EYES.waiting : colour ?? EYES.working); if (my !== turn) return away()
    if (how.risky && !now) { const v = await ask(e, words.ask(name(e))); away(); if (!v || my !== turn) return; how.done?.(); if (how.say) tell(how.say); return }
    how.done?.(); tell(how.say ?? words.done); await nap(700); away()
  }

  /* ---------- an order ---------- */
  async function run(text) {
    text = text.trim(); if (!text) return field.focus()
    if (settle && /^(yes|do it now|do it|ok|okay|sure|ஆம்|ஆமா|சரி|செய்|இப்போதே செய்)$/i.test(text)) { settle(true); field.value = ''; return }
    if (settle && /^(no|cancel|stop|வேண்டாம்|இல்லை)$/i.test(text)) { settle(false); field.value = ''; return }
    settle?.(false); hints.hidden = true; field.value = ''; field.blur(); open = keep = false; speechSynthesis?.cancel()
    const { all, list } = things(), o = understand(text, list), w = words = o.ta ? SAY.ta : SAY.en, e = all.get(o.id); state('thinking')
    if (o.do === 'go') { const head = e.querySelector('h1, h2, h3'); return strike(e, { ta: o.ta, look: head, say: w.here }) }
    if (o.do === 'faq') return strike(e, { ta: o.ta, look: e.querySelector('summary'), say: w.here, done: () => { e.open = true } })
    if (o.do === 'ask' || o.do === 'press') {
      const out = e.tagName === 'A' && /^https?:/.test(e.getAttribute('href')), file = !!e.dataset.file || e === mine && /download\//.test(e.href)
      if (e.id === 'send') { return strike(e, { ta: o.ta, risky: !o.now, done: () => { $('#sent').textContent = 'Sent. Well, almost: this mail is only drawn.' } }, o.now) }
      return strike(e, { ta: o.ta, risky: out && e.id !== 'ios-get' || file, say: file ? w.load : e.id === 'ios-code' ? w.scan : w.done, done: () => e.click() }, o.now)
    }
    if (o.do === 'say') return tell(o.time ? new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' }) : o.text, 'done', true)
    if (o.do === 'eyes') { colour = o.colour === EYES.ready ? null : o.colour; bird.beat(); return tell(w.done, colour ?? 'ready') }
    if (o.do === 'text') { const root = document.documentElement, now = parseFloat(getComputedStyle(root).fontSize); root.style.fontSize = `${Math.min(24, Math.max(13, now + o.by * 2))}px`; return tell(w.done) }
    if (o.do === 'scroll') { const y = { top: 0, end: document.documentElement.scrollHeight, down: scrollY + innerHeight * .85, up: scrollY - innerHeight * .85 }[o.to]; scrollTo({ top: y, behavior: calm.matches ? 'instant' : 'smooth' }); return tell(w.done) }
    if (o.do === 'seal') { const s = $('#sealed'), b = s.querySelector('button'); s.hidden = false; document.body.style.overflow = 'hidden'; b.focus(); b.onclick = () => { s.hidden = true; document.body.style.overflow = ''; tell(w.done) }; s.onkeydown = k => { if (k.key === 'Escape') b.click(); if (k.key === 'Tab') k.preventDefault() }; return }
    if (o.do === 'cheer') { bird.beat(); tell(w.cheer, 'done', true); const tones = Object.values(EYES); for (let i = 0; i < 7; i++) setTimeout(() => burst(innerWidth * (.15 + .7 * Math.random()), innerHeight * (.15 + .4 * Math.random()), tones[i % tones.length], 18, 2.2), i * 260); return }
    if (o.do === 'read') {
      if (!globalThis.speechSynthesis) return tell(w.mute, 'trouble')
      const mid = innerHeight / 2, sec = [...document.querySelectorAll('main > section')].find(s => { const b = s.getBoundingClientRect(); return b.top <= mid && b.bottom >= mid }), u = new SpeechSynthesisUtterance([...sec.querySelectorAll('h1, h2, h3, p, li > button')].filter(x => x.offsetParent && x.offsetHeight > 4).map(x => x.innerText).join('. ').slice(0, 900)); u.lang = 'en'; u.onend = () => bird.loud(0); bird.loud(.5); speechSynthesis.speak(u); return tell(w.read, 'listening')
    }
    if (o.do === 'stop') { ++turn; globalThis.speechSynthesis?.cancel(); document.querySelectorAll('video').forEach(v => v.pause()); bird.loud(0); return tell(w.bye, 'ready') }
    tell(o.help ? w.help : w.lost, o.help ? 'ready' : 'waiting'); rest(12000); open = keep = true; dock.classList.remove('tucked'); offer(true)
  }

  form.onsubmit = e => { e.preventDefault(); run(field.value) }
  field.onfocus = () => { open = true; state('listening'); offer(true) }
  field.onblur = () => setTimeout(() => { if (keep || form.contains(document.activeElement) || hints.contains(document.activeElement) || dock.contains(document.activeElement)) return; hints.hidden = true; open = false; if (box.hidden) { state('ready'); if (tuck) dock.classList.add('tucked') } }, 180)
  $('#order .open').onclick = () => { dock.classList.remove('tucked'); open = true; field.focus() }
  addEventListener('keydown', e => { if (e.key === '/' && !/INPUT|TEXTAREA/.test(document.activeElement.tagName)) { e.preventDefault(); $('#order .open').click() } if (e.key === 'Escape') { ++turn; settle?.(false); globalThis.speechSynthesis?.cancel(); bird.loud(0); keep = false; hints.hidden = true; field.blur() } })

  /* ---------- the ear: the browser's own, only after a press ---------- */
  const Ear = globalThis.SpeechRecognition ?? globalThis.webkitSpeechRecognition
  if (Ear) {
    let ear = null, tongue = /^ta/i.test(navigator.language) ? 'ta-IN' : 'en-US'; mic.hidden = lang.hidden = false; mic.title = 'Your browser writes down what you say. Chrome and Safari may send the sound to Google or Apple for that.'
    const flag = () => { lang.textContent = tongue === 'ta-IN' ? 'தமிழ்' : 'EN'; lang.setAttribute('aria-label', `Language you speak: ${tongue === 'ta-IN' ? 'Tamil' : 'English'}`) }; flag(); lang.onclick = () => { tongue = tongue === 'ta-IN' ? 'en-US' : 'ta-IN'; flag() }
    mic.onclick = () => {
      if (ear) return ear.stop()
      words = tongue === 'ta-IN' ? SAY.ta : SAY.en; ear = new Ear(); ear.lang = tongue; ear.interimResults = true; let got = '', bad = ''
      ear.onstart = () => { mic.classList.add('on'); hints.hidden = true; clearTimeout(hush); line.textContent = words.listen; row.hidden = true; box.classList.remove('big'); box.hidden = false; state('listening'); bird.loud(.8) }
      ear.onresult = e => { got = [...e.results].map(r => r[0].transcript).join(' '); field.value = got }
      ear.onerror = e => { bad = e.error }
      ear.onend = () => { ear = null; mic.classList.remove('on'); bird.loud(0); if (got) run(got); else tell(bad === 'not-allowed' || bad === 'service-not-allowed' ? words.blocked : words.deaf, 'trouble') }
      ear.start()
    }
  }
  return {
    ask, run,
    scrolled(low) { if (low === tuck) return; tuck = low; dock.classList.toggle('tucked', low && !open && box.hidden); if (low && !open) hints.hidden = true },
  }
}
