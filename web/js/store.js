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

const usual = { talk: true, talkTyped: false, agent: true, speed: 1, accent: 'IN', saving: false, tongue: 'en', recent: [], shortcuts: [], used: '' }
let now = {}
try { now = JSON.parse(localStorage.getItem('raptra') ?? '{}') } catch { }
/** The settings: read and written like the fields of an object. */
export const store = new Proxy({}, {
  get: (_, k) => now[k] ?? usual[k],
  set: (_, k, v) => { now[k] = v; try { localStorage.setItem('raptra', JSON.stringify(now)) } catch { } return true },
})
export const forget = () => { store.recent = []; store.shortcuts = [] }
