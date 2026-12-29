// What stays on this phone. The secret of the PC is kept as keys that the browser uses but never shows, not even to this page.
import { Secret } from './wire.js'

const db = () => new Promise((ok, no) => {
  const r = indexedDB.open('raptra', 1)
  r.onupgradeneeded = () => { r.result.createObjectStore('pc'); r.result.createObjectStore('icons') }
  r.onsuccess = () => ok(r.result); r.onerror = () => no(r.error)
})
async function kept(name, mode, f) {
  const d = await db()
  try { return await new Promise((ok, no) => { const t = d.transaction(name, mode), r = f(t.objectStore(name)); t.oncomplete = () => ok(r?.result); t.onerror = t.onabort = () => no(t.error) }) } finally { d.close() }
}

export const keepPc = pc => kept('pc', 'readwrite', s => s.put({ id: pc.id, name: pc.name, relays: pc.relays, mac: pc.secret.mac, prk: pc.secret.prk }, 'pc'))
export async function readPc() { try { const p = await kept('pc', 'readonly', s => s.get('pc')); return p?.mac ? { id: p.id, name: p.name, relays: p.relays, secret: new Secret(p.mac, p.prk) } : null } catch { return null } }
export const forgetPc = async () => { await kept('pc', 'readwrite', s => s.clear()); await kept('icons', 'readwrite', s => s.clear()) }
export const keepIcon = (key, png) => kept('icons', 'readwrite', s => s.put(png, key)).catch(() => { })
export const readIcon = key => kept('icons', 'readonly', s => s.get(key)).catch(() => null)

// Files from the PC, until they are put away here. The browser's cache takes large ones, too.
const CAME = 'from-pc', DAYS = 3 * 86_400_000
export async function keepCame(id, blob, name) { try { await (await caches.open(CAME)).put(`came/${id}?${new URLSearchParams({ name, at: Date.now() })}`, new Response(blob, { headers: { 'content-type': blob.type || 'application/octet-stream' } })) } catch { } }
export async function dropCame(id) { try { const c = await caches.open(CAME); for (const r of await c.keys()) if (!id || new URL(r.url).pathname.endsWith(`/came/${id}`)) await c.delete(r) } catch { } }
export async function readCame() {
  const all = []
  try {
    const c = await caches.open(CAME)
    for (const r of await c.keys()) {
      const u = new URL(r.url), at = +u.searchParams.get('at')
      if (Date.now() - at > DAYS) await c.delete(r); else all.push({ id: u.pathname.split('/').pop(), name: u.searchParams.get('name'), at, blob: await (await c.match(r)).blob() })
    }
  } catch { }
  return all.sort((a, b) => b.at - a.at)
}

const usual = { talk: true, talkTyped: false, agent: true, speed: 1, accent: 'IN', saving: false, tongue: 'en', recent: [], shortcuts: [], used: '', bells: false }
let now = {}
try { now = JSON.parse(localStorage.getItem('raptra') ?? '{}') } catch { }
/** The settings: read and written like the fields of an object. */
export const store = new Proxy({}, {
  get: (_, k) => now[k] ?? usual[k],
  set: (_, k, v) => { now[k] = v; try { localStorage.setItem('raptra', JSON.stringify(now)) } catch { } return true },
})
export const forget = () => { store.recent = []; store.shortcuts = [] }
