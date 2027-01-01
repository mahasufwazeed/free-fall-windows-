// The four scenes of "New in 1.4". Two play when they come into view, two are for trying out. All names and numbers in them are invented.
const $ = (s, at = document) => at.querySelector(s), $$ = (s, at = document) => [...at.querySelectorAll(s)]
const calm = matchMedia('(prefers-reduced-motion: reduce)'), nap = ms => calm.matches ? Promise.resolve() : new Promise(r => setTimeout(r, ms))
const make = (tag, props = {}, ...inside) => { const e = Object.assign(document.createElement(tag), props); e.append(...inside); return e }

/// Plays when half of it can be seen, and again with its button. A new start ends the one before.
function play(scene, act) {
  let run = 0
  const go = () => { const my = ++run; act(() => my === run) }
  $('.again', scene).onclick = go
  new IntersectionObserver(([e], me) => { if (e.isIntersecting) { me.disconnect(); go() } }, { threshold: .5 }).observe($('.stage', scene))
}
const cue = (scene, text, eye) => { const c = $('.cue', scene); $('span', c).textContent = text; c.style.setProperty('--eye', eye) }
const EYE = { hears: '#4fc3ff', works: '#c8ff2e', waits: '#ffb224', done: '#3ef0a0' }

/* ---------- show it once ---------- */
const PEOPLE = [['Anna Berg', 'Berlin', 'March 2024'], ['Ravi Kumar', 'Chennai', 'June 2024'], ['Mia Novak', 'Prague', 'July 2024'], ['Omar Haddad', 'Amman', 'May 2025'], ['Priya Raman', 'Madurai', 'August 2025'], ['Luis Vega', 'Sevilla', 'January 2026']]
function learn() {
  const scene = $('#learn'), body = $('tbody', scene), fields = $$('.form div', scene), save = $('.save', scene)
  body.replaceChildren(...PEOPLE.map(p => make('tr', {}, ...p.map(t => make('td', { textContent: t }))))); const rows = [...body.children]
  const press = async () => { save.classList.add('hit'); await nap(260); save.classList.remove('hit'); fields.forEach(f => { f.lastElementChild.textContent = ''; f.className = '' }) }
  play(scene, async live => {
    rows.forEach(r => { r.className = '' }); fields.forEach(f => { f.lastElementChild.textContent = ''; f.className = '' })
    cue(scene, '“Watch me”', EYE.hears); await nap(900); if (!live()) return
    rows[0].className = 'at'
    for (const [i, f] of fields.entries()) { f.className = 'on'; for (let n = 1; n <= PEOPLE[0][i].length; n++) { f.lastElementChild.textContent = PEOPLE[0][i].slice(0, n); await nap(42); if (!live()) return } f.className = '' }
    await nap(250); await press(); if (!live()) return
    rows[0].className = 'done'; cue(scene, 'Fill in Name and City, click “Save”', EYE.hears); await nap(1700); if (!live()) return
    cue(scene, '“Do that for every row in contacts”', EYE.works); await nap(1300); if (!live()) return
    for (let r = 1; r < rows.length; r++) { rows[r].className = 'at'; fields.forEach((f, i) => { f.lastElementChild.textContent = PEOPLE[r][i]; f.className = 'on' }); await nap(430); if (!live()) return; await press(); if (!live()) return; rows[r].className = 'done' }
    cue(scene, 'Six members, all saved', EYE.done)
  })
}

/* ---------- the pack ---------- */
const BILLS = [['Harbour Print', '3 Nov', '218.40'], ['Lumen Supplies', '7 Nov', '49.00'], ['North Rail', '9 Nov', '86.50'], ['Blue Fig Café', '14 Nov', '31.20'], ['Keller Tools', '18 Nov', '402.00'], ['Sunday Studio', '21 Nov', '150.00'], ['Marina Hotel', '26 Nov', '389.90']]
const MANY = 40, AT_ONCE = 16
function pack() {
  const scene = $('#pack'), files = $('.files', scene), body = $('tbody', scene)
  files.innerHTML = '<i><svg><use href="#eyes"/></svg></i>'.repeat(MANY); const all = [...files.children]
  play(scene, async live => {
    all.forEach(f => { f.className = '' }); body.replaceChildren(); let next = 0, done = 0
    cue(scene, `Read ${MANY} invoices?`, EYE.waits); await nap(1200); if (!live()) return
    cue(scene, 'Do it now', EYE.works); await nap(500)
    const helper = async () => {
      while (next < MANY && live()) {
        const f = all[next++]; f.className = 'reads'; await nap(700 + Math.random() * 900); if (!live()) return
        f.className = 'done'; done++; cue(scene, `${done} of ${MANY}`, EYE.works)
        const row = Math.floor(done / MANY * BILLS.length); while (body.children.length < row) body.append(make('tr', {}, ...BILLS[body.children.length].map(t => make('td', { textContent: t }))))
      }
    }
    await Promise.all(Array.from({ length: AT_ONCE }, helper)); if (live()) cue(scene, `${MANY} rows in one table`, EYE.done)
  })
}

/* ---------- numbers ---------- */
const TOOLS = [['M4 9a8 8 0 1 1-1.5 5M4 3v6h6', 'Turned'], ['M12 3v18M9 7 3 17h6ZM15 7l6 10h-6Z', 'Mirrored'], ['M12 3a9 9 0 1 0 0 18ZM12 3a9 9 0 0 1 0 18', 'Grey now'], ['M12 8a4 4 0 1 0 0 8 4 4 0 0 0 0-8ZM12 2v3M12 19v3M2 12h3M19 12h3M5 5l2 2M17 17l2 2M19 5l-2 2M7 17l-2 2', 'Brighter'], ['M10 4a6 6 0 1 0 0 12 6 6 0 0 0 0-12ZM14.5 14.5 21 21M7 10h6M10 7v6', 'Closer'], ['M10 4a6 6 0 1 0 0 12 6 6 0 0 0 0-12ZM14.5 14.5 21 21M7 10h6', 'Further away'], ['M8 5 4 9l4 4M4 9h10a6 6 0 0 1 0 12h-3', 'As it was'], ['M4 6h16M9 6V3h6v3M6 6l1 15h10l1-15M10 10v7M14 10v7', 'Deleted']]
function numbers(ask) {
  const scene = $('#numbers'), box = $('.tools', scene), pic = $('.canvas svg', scene), said = $('#picked'), field = $('#pick-one'), fresh = () => ({ turn: 0, flip: 1, grey: 0, light: 1, size: 1, gone: 0 }); let now = fresh()
  const show = () => { pic.style.transform = `rotate(${now.turn}deg) scale(${now.size * now.flip}, ${now.size})`; pic.style.filter = `grayscale(${now.grey}) brightness(${now.light})`; pic.style.opacity = now.gone ? 0 : 1 }
  const buttons = TOOLS.map(([d, what], i) => { const b = make('button', { type: 'button' }); b.innerHTML = `<svg viewBox="0 0 24 24"><path d="${d}"/></svg><b>${i + 1}</b>`; b.setAttribute('aria-label', `${i + 1}`); b.onclick = () => strike(i + 1); return b }); box.append(...buttons)
  async function strike(n) {
    const b = buttons[n - 1]; if (!b) { said.textContent = `There is no ${n || 'such number'}. They go from 1 to ${TOOLS.length}.`; return }
    buttons.forEach(x => x.classList.remove('hit')); void b.offsetWidth; b.classList.add('hit')
    if (n === 8 && !now.gone && !await ask(b, 'Press “Delete”?', 'Only this drawing.')) { said.textContent = 'Not deleted. The number is no way around the question.'; return }
    if (n === 1) now.turn += 90; if (n === 2) now.flip *= -1; if (n === 3) now.grey = 1 - now.grey; if (n === 4) now.light = now.light > 1.4 ? 1 : now.light + .2; if (n === 5) now.size = Math.min(1.6, now.size + .2); if (n === 6) now.size = Math.max(.4, now.size - .2); if (n === 7) now = fresh(); if (n === 8) now.gone = 1
    show(); said.textContent = `${n}: ${n === 3 && !now.grey ? 'In colour again' : TOOLS[n - 1][1]}.${n === 8 ? ' 7 brings it back.' : ''}`
  }
  const WORD = ['one', 'two', 'three', 'four', 'five', 'six', 'seven', 'eight']
  $('#pick').onsubmit = e => { e.preventDefault(); const t = field.value.trim().toLowerCase().replace(/^(click|press|number)\s+/, ''); field.value = ''; if (t) strike(WORD.indexOf(t) + 1 || parseInt(t, 10)); else field.focus() }
}

/* ---------- habits ---------- */
function habits() {
  const scene = $('#habits'), week = $('.week', scene), said = $('#habit-said'), offer = $('.offer', scene), DAYS = [['Mon', '8:54'], ['Tue', '8:57'], ['Wed', '8:55'], ['Thu', ''], ['Fri', '']]
  week.replaceChildren(...DAYS.map(([d, at]) => { const c = make('div', { className: at ? 'you' : '' }); c.innerHTML = `<b>${d}</b><i><svg class="mark"><use href="#raptor"/></svg></i><span>${at || '–'}</span>`; return c })); const later = [...week.children].slice(3)
  $('#habit-yes').onclick = async () => { offer.classList.add('said'); said.textContent = 'It is a workflow now. You can change or delete it in Settings > Workflows.'; for (const c of later) { c.className = 'raptra'; c.lastElementChild.textContent = '8:55'; await nap(350) } }
  $('#habit-no').onclick = () => { offer.classList.add('said'); said.textContent = 'It never asks about that again.'; later.forEach(c => { c.className = ''; c.lastElementChild.textContent = '–' }) }
}

/// `ask` is the question of the page's order bar.
export function news(ask) { learn(); pack(); numbers(ask); habits() }
