// Raptra opens at once, also on a bad line. What is new is fetched first; only when that takes too long, the kept copy is used.
const SHELL = 'raptra-1', FILES = ['./', 'app.css', 'tongues.txt', 'icons/64.png', 'icons/180.png', ...['app', 'audio', 'dom', 'draw', 'film', 'live', 'order', 'parcel', 'replies', 'sound', 'speak', 'store', 'tongue', 'wire', 'worklet'].map(f => `js/${f}.js`)]

addEventListener('install', e => { skipWaiting(); e.waitUntil(caches.open(SHELL).then(c => c.addAll(FILES))) })
addEventListener('activate', e => e.waitUntil(caches.keys().then(all => Promise.all(all.filter(k => k.startsWith('raptra-') && k !== SHELL).map(k => caches.delete(k)))).then(() => clients.claim())))
addEventListener('fetch', e => {
  const u = new URL(e.request.url)
  if (e.request.method !== 'GET' || u.origin !== location.origin || !u.href.startsWith(registration.scope)) return
  e.respondWith((async () => {
    const shell = await caches.open(SHELL), page = e.request.mode === 'navigate', name = page ? './' : e.request
    const fresh = fetch(e.request, { cache: 'no-cache' }).then(r => { if (r.ok) shell.put(name, r.clone()); return r })
    const kept = await shell.match(name, { ignoreSearch: true })
    if (!kept) return fresh
    fresh.catch(() => { })
    return Promise.race([fresh.then(r => r.ok ? r : kept, () => kept), new Promise(r => setTimeout(() => r(kept), 2500))])
  })())
})
