// The page is described anew each time something changes, and only what is different is touched: what has the focus, what is
// scrolled and what is being pressed stays as it is.

const SVG = 'http://www.w3.org/2000/svg'

/** h('button.act.main', { onclick, disabled }, 'Text', other, [more]) */
export function h(what, props, ...children) {
  const [name, ...classes] = what.split('.'), e = /^(svg|path|g)$/.test(name) ? document.createElementNS(SVG, name) : document.createElement(name || 'div')
  if (classes.length) e.setAttribute('class', classes.join(' '))
  e.own = {}
  for (const [k, v] of Object.entries(props ?? {})) {
    if (v == null || v === false) continue
    if (k.startsWith('on') || k === 'value' || k === 'made') e.own[k] = v
    else if (k === 'css') e.own.css = v
    else e.setAttribute(k, v === true ? '' : v)
  }
  e.append(...children.flat(3).filter(c => c != null && c !== false && c !== ''))
  return e
}

function own(e, now) {
  const was = e.has ?? {}
  for (const k of new Set([...Object.keys(was), ...Object.keys(now)])) {
    if (k === 'value') { if (now.value != null && e.value !== now.value) { e.value = now.value; now.onvalue?.(e) } }
    else if (k === 'css') { for (const p of Object.keys(was.css ?? {})) if (!(p in (now.css ?? {}))) e.style.removeProperty(p); for (const [p, v] of Object.entries(now.css ?? {})) e.style.setProperty(p, v) }
    else if (k !== 'made') e[k] = now[k] ?? null
  }
  const fresh = !e.has
  e.has = now
  if (fresh) now.made?.(e)
}
function settle(e) { if (e.nodeType !== 1) return; for (const c of e.childNodes) settle(c); own(e, e.own ?? {}) }

/** Makes the children of `at` like `want`. Those with a key are found again by it. */
export function show(at, want) {
  const keyed = new Map()
  for (const c of at.childNodes) if (c.nodeType === 1 && c.getAttribute('key')) keyed.set(c.getAttribute('key'), c)
  let here = at.firstChild
  for (let w of want) {
    if (typeof w === 'string') w = document.createTextNode(w)
    const key = w.nodeType === 1 ? w.getAttribute('key') : null
    let old = key ? keyed.get(key) : here
    if (!key && old?.nodeType === 1 && old.getAttribute('key')) old = null
    if (old && old.nodeType === w.nodeType && old.nodeName === w.nodeName) {
      if (old !== here) at.insertBefore(old, here); else here = here.nextSibling
      if (w.nodeType === 3) { if (old.data !== w.data) old.data = w.data; continue }
      for (const a of [...old.attributes]) if (!w.hasAttribute(a.name) && a.name !== 'style') old.removeAttribute(a.name)
      for (const a of w.attributes) if (old.getAttribute(a.name) !== a.value) old.setAttribute(a.name, a.value)
      own(old, w.own ?? {})
      if (old.nodeName !== 'CANVAS') show(old, [...w.childNodes])
    } else { at.insertBefore(w, here); settle(w) }
  }
  while (here) { const next = here.nextSibling; here.remove(); here = next }
}
