// Raptra opens at once, also on a bad line. What is new is fetched first; only when that takes too long, the kept copy is used.
const SHELL = 'raptra-1', FILES = ['./', 'app.css', 'app.webmanifest', 'tongues.txt', 'icons/64.png', 'icons/180.png', ...['app', 'audio', 'bells', 'dom', 'draw', 'film', 'live', 'order', 'parcel', 'replies', 'sound', 'speak', 'store', 'tongue', 'wire', 'worklet'].map(f => `js/${f}.js`)]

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

// What the PC tells while Raptra is closed on the phone. An iPhone wants to see every message, so each is shown.
addEventListener('push', e => {
  let b = {}
  try { b = e.data?.json() ?? {} } catch { }
  const text = v => typeof v === 'string' ? v.slice(0, 400) : ''
  e.waitUntil(registration.showNotification(text(b.title) || 'Raptra', { body: text(b.text) || 'Your PC has something for you.', tag: text(b.id) || 'raptra', icon: 'icons/180.png', badge: 'icons/64.png', timestamp: +b.at || Date.now() }))
})
addEventListener('notificationclick', e => {
  e.notification.close()
  e.waitUntil(clients.matchAll({ type: 'window', includeUncontrolled: true }).then(all => all.length ? all[0].focus() : clients.openWindow('./')))
})
