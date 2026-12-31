// Shows this website on this computer: node website/serve.mjs [port], then http://localhost:8080. Nobody else can reach it.
import { createServer } from 'node:http'
import { readFile } from 'node:fs/promises'
import { extname, join, normalize, sep } from 'node:path'
const root = import.meta.dirname, port = +(process.argv[2] ?? process.env.PORT ?? 8080)
const KIND = { '.html': 'text/html; charset=utf-8', '.css': 'text/css; charset=utf-8', '.js': 'text/javascript; charset=utf-8', '.svg': 'image/svg+xml', '.png': 'image/png', '.jpg': 'image/jpeg', '.webp': 'image/webp', '.mp4': 'video/mp4', '.woff2': 'font/woff2', '.txt': 'text/plain; charset=utf-8' }
createServer(async (q, a) => {
  let path; try { path = decodeURIComponent(new URL(q.url, 'http://x').pathname) } catch { path = '/404' }
  const file = normalize(join(root, path.endsWith('/') ? `${path}index.html` : extname(path) ? path : `${path}.html`)), kind = KIND[extname(file)]
  try { if (!file.startsWith(root + sep) || !kind) throw 0; const body = await readFile(file), head = { 'content-type': kind, 'cache-control': 'no-cache', 'accept-ranges': 'bytes' }, part = /^bytes=(\d+)-(\d*)$/.exec(q.headers.range ?? '')
    // A video is asked for in parts, so that one can jump in it.
    if (part && +part[1] < body.length) { const from = +part[1], to = Math.min(part[2] ? +part[2] : Infinity, body.length - 1); a.writeHead(206, { ...head, 'content-range': `bytes ${from}-${to}/${body.length}` }); return a.end(body.subarray(from, to + 1)) }
    a.writeHead(200, head); a.end(body) }
  catch { a.writeHead(404, { 'content-type': KIND['.html'] }); a.end(await readFile(join(root, '404.html')).catch(() => 'Not here')) }
}).listen(port, '127.0.0.1', () => console.log(`Raptra's website: http://localhost:${port}`))
