// The manual: where you are, finding words, printing, and the newest version's facts.
import { newest } from './downloads.js'
const $ = (s, at = document) => at.querySelector(s), $$ = (s, at = document) => [...at.querySelectorAll(s)]

const nav = $('#nav'), menu = $('.burger')
menu.onclick = () => { const open = nav.classList.toggle('open'); menu.setAttribute('aria-expanded', open) }

/* ---------- where you are ---------- */
const links = $$('#toc a'), marks = links.map(a => $(a.getAttribute('href')))
function here() {
  let at = 0; marks.forEach((m, i) => { if (m.offsetParent && m.getBoundingClientRect().top < innerHeight * .34) at = i })
  if (innerHeight + scrollY > document.documentElement.scrollHeight - 4) at = links.length - 1
  links.forEach((a, i) => { a.classList.toggle('here', i === at); a.toggleAttribute('aria-current', i === at) })
  const a = links[at], box = $('#toc'); if (box.scrollHeight > box.clientHeight && (a.offsetTop < box.scrollTop + 40 || a.offsetTop > box.scrollTop + box.clientHeight - 60)) box.scrollTop = a.offsetTop - box.clientHeight / 2
}
addEventListener('scroll', here, { passive: true }); here()

/* ---------- finding: the chapters are cut into pieces at their small headings, and only pieces with all the words stay ---------- */
const field = $('#find'), found = $('#found'), pieces = $$('main > section').flatMap(s => {
  const all = []; let part = null
  for (const e of s.children) { if (!part || e.tagName === 'H3') all.push(part = { s, parts: [], text: '' }); part.parts.push(e); part.text += ` ${e.textContent.toLowerCase()}` }
  return all
})
const clear = () => { $$('mark').forEach(m => m.replaceWith(m.textContent)); $$('main > section').forEach(s => s.normalize()) }
function paint(root, words) {
  const walk = document.createTreeWalker(root, NodeFilter.SHOW_TEXT), texts = []; while (walk.nextNode()) texts.push(walk.currentNode)
  for (let t of texts) for (;;) {
    const low = t.data.toLowerCase(), hits = words.map(w => [low.indexOf(w), w.length]).filter(h => h[0] >= 0).sort((a, b) => a[0] - b[0]); if (!hits.length) break
    const hit = t.splitText(hits[0][0]), rest = hit.splitText(hits[0][1]), m = document.createElement('mark'); hit.replaceWith(m); m.append(hit); t = rest
  }
}
function find() {
  clear(); const words = field.value.trim().toLowerCase().split(/\s+/).filter(w => w.length > 1); let n = 0
  $$('main > section').forEach(s => s.classList.toggle('away', words.length > 0))
  for (const p of pieces) { const ok = words.every(w => p.text.includes(w)); p.parts.forEach(e => e.classList.toggle('away', !ok)); if (ok) { n++; p.s.classList.remove('away'); if (words.length) p.parts.forEach(e => paint(e, words)) } }
  // The big heading stays above its pieces.
  for (const s of $$('main > section:not(.away)')) s.firstElementChild.classList.remove('away')
  if (words.length) $$('.faq details').forEach(d => { const ok = words.every(w => d.textContent.toLowerCase().includes(w)); d.open = ok }); else $$('.faq details').forEach(d => { d.open = false })
  found.textContent = !words.length ? '' : n ? `${n} ${n === 1 ? 'place' : 'places'} with these words` : 'Nothing found. Try another word, or one word only.'; here()
}
let wait; field.oninput = () => { clearTimeout(wait); wait = setTimeout(find, 140) }
field.onkeydown = e => { if (e.key === 'Escape') { field.value = ''; find() } if (e.key === 'Enter') $('mark')?.scrollIntoView({ block: 'center' }) }
// A link to a chapter that is hidden now brings all of it back.
$$('#toc a').forEach(a => { a.onclick = () => { if (field.value) { field.value = ''; find() } } })

/* ---------- on paper ---------- */
$('#print').onclick = () => print()
let were = []; addEventListener('beforeprint', () => { were = $$('details').filter(d => !d.open); were.forEach(d => { d.open = true }) }); addEventListener('afterprint', () => { were.forEach(d => { d.open = false }) })

newest().then(r => {
  if (!r) return
  $$('[data-version]').forEach(e => { e.textContent = r.version })
  for (const f of r.files) { $$(`[data-size="${f.name}"]`).forEach(e => { e.textContent = f.size }); if (f.sum) $$(`[data-sum="${f.name}"]`).forEach(e => { e.textContent = f.sum }) }
})
