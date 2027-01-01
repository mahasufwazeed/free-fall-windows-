// The workflows of the page. Their steps stand in index.html; the tests of the app read them there and check who really does each.
const $ = (s, at = document) => at.querySelector(s), $$ = (s, at = document) => [...at.querySelectorAll(s)]
const calm = matchMedia('(prefers-reduced-motion: reduce)'), nap = ms => new Promise(r => setTimeout(r, calm.matches ? 60 : ms))

/// Tabs that arrow keys move through.
export function tabs(list, picked) {
  const all = $$('[role=tab]', list)
  const show = (i, focus) => { i = (i + all.length) % all.length; all.forEach((b, k) => { b.setAttribute('aria-selected', k === i); b.tabIndex = k === i ? 0 : -1 }); picked(i); if (focus) all[i].focus({ preventScroll: true }) }
  all.forEach((b, i) => { b.onclick = () => show(i) })
  list.addEventListener('keydown', e => { const by = { ArrowDown: 1, ArrowRight: 1, ArrowUp: -1, ArrowLeft: -1 }[e.key]; if (by) { e.preventDefault(); show(all.findIndex(b => b.getAttribute('aria-selected') === 'true') + by, true) } })
  show(0); return show
}

/// `ask` is the question of the page's order bar.
export function flows(ask) {
  const day = $('.day'), panels = $$('.flow'), flier = $('.flier', day), said = $('#flow-said'); let run = 0, front = 0
  const clean = p => $$('li', p).forEach(li => { li.className = '' })
  const place = () => { const b = $$('[role=tab]', day)[front]; flier.style.transform = `translate(${b.offsetLeft}px, ${b.offsetTop}px)` }
  tabs(day, i => { ++run; front = i; panels.forEach((p, k) => { p.classList.toggle('on', k === i); clean(p) }); place() })
  new ResizeObserver(place).observe(day)
  panels.forEach(p => {
    $('.run', p).onclick = async () => {
      const my = ++run; clean(p); const steps = $$('li', p), name = $('h3', p).textContent
      for (const li of steps) {
        li.className = 'now'; const by = li.dataset.by
        if (by === 'asks') { said.textContent = `${name} waits for you.`; const yes = await ask(li, li.dataset.ask, ''); if (my !== run) return; if (!yes) { li.className = 'no'; said.textContent = `${name} stopped there. Nothing was sent.`; return } }
        else { said.textContent = by === 'pc' ? 'On your PC, at once, without a model.' : 'With the model you chose.'; await nap(by === 'pc' ? 650 : 1500); if (my !== run) return }
        li.className = 'done'
      }
      said.textContent = `${name} is done. On your PC, not on this page.`
    }
  })
}
