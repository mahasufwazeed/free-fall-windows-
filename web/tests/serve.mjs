// A web server for this folder, and with a second word a PC to talk with. Run: node web/tests/serve.mjs 8123 pc
import { createServer } from 'node:http'
import { readFile } from 'node:fs/promises'
import { appendFileSync, writeFileSync } from 'node:fs'
import { extname, join, normalize, resolve } from 'node:path'
import { pc } from './pc.mjs'

const root = resolve(import.meta.dirname, '..'), TYPES = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.css': 'text/css', '.png': 'image/png', '.txt': 'text/plain; charset=utf-8', '.webmanifest': 'application/manifest+json' }
export function serve(port, host) {
  const s = createServer(async (q, a) => {
    const u = new URL(q.url, 'http://localhost')
    // What the test wants the PC to do or to hear
    if (host && u.pathname === '/pc/code') return a.end(host.code)
    if (host && u.pathname === '/pc/said') return a.end(host.all.join('\n'))
    if (host && u.pathname === '/pc/do') { appendFileSync(join(host.cwd, 'host.cmd'), decodeURIComponent(u.search.slice(1)) + '\n'); return a.end('ok') }
    if (host && u.pathname === '/pc/hears') { writeFileSync(join(host.cwd, 'host.heard'), decodeURIComponent(u.search.slice(1))); return a.end('ok') }
    const file = join(root, normalize(decodeURIComponent(u.pathname)))
    try { if (!file.startsWith(root)) throw 0; const b = await readFile(u.pathname.endsWith('/') ? join(file, 'index.html') : file); a.writeHead(200, { 'content-type': TYPES[extname(file)] ?? 'text/html; charset=utf-8', 'cache-control': 'no-store' }).end(b) } catch { a.writeHead(404).end() }
  })
  return new Promise(ok => s.listen(port, '127.0.0.1', () => ok(s)))
}
if (process.argv[1] === import.meta.filename) {
  const port = Number(process.argv[2] ?? 8123), host = process.argv[3] ? await pc(port + 1, { picture: resolve('assets/deck.png') }) : null
  await serve(port, host)
  console.log(`http://localhost:${port}/${host ? new URL(host.code.replace(/^raptra:\/\/pair\?/, 'http://x/#')).hash : ''}`)
  for (const s of ['SIGINT', 'SIGTERM']) process.on(s, () => { host?.end(); process.exit() })
}
