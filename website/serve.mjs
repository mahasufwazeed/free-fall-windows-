// Shows this website on this computer: node website/serve.mjs [port], then http://localhost:8080. Nobody else can reach it.
import { createServer } from 'node:http'
import { readFile } from 'node:fs/promises'
import { extname, join, normalize, sep } from 'node:path'
const root = import.meta.dirname, port = +(process.argv[2] ?? process.env.PORT ?? 8080)
const KIND = { '.html': 'text/html; charset=utf-8', '.css': 'text/css; charset=utf-8', '.js': 'text/javascript; charset=utf-8', '.svg': 'image/svg+xml', '.png': 'image/png', '.jpg': 'image/jpeg', '.webp': 'image/webp', '.woff2': 'font/woff2', '.txt': 'text/plain; charset=utf-8' }
createServer(async (q, a) => {
  let path; try { path = decodeURIComponent(new URL(q.url, 'http://x').pathname) } catch { path = '/404' }
  const file = normalize(join(root, path.endsWith('/') ? `${path}index.html` : extname(path) ? path : `${path}.html`)), kind = KIND[extname(file)]
  try { if (!file.startsWith(root + sep) || !kind) throw 0; const body = await readFile(file); a.writeHead(200, { 'content-type': kind, 'cache-control': 'no-cache' }); a.end(body) }
  catch { a.writeHead(404, { 'content-type': KIND['.html'] }); a.end(await readFile(join(root, '404.html')).catch(() => 'Not here')) }
}).listen(port, '127.0.0.1', () => console.log(`Raptra's website: http://localhost:${port}`))
