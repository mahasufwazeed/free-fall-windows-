// Puts what visitors need into out/, and writes the full address into the page: WhatsApp, LinkedIn and search engines want one.
// Vercel runs it by itself (vercel.json). By hand: node website/publish.mjs raptra.vercel.app
import { cpSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
const root = import.meta.dirname, out = join(root, 'out'), host = process.argv[2] ?? process.env.VERCEL_PROJECT_PRODUCTION_URL ?? ''
if (host && !/^[a-z0-9-]+(\.[a-z0-9-]+)+(\/[\w/-]*)?$/i.test(host)) throw new Error(`Not an address: ${host}`)

rmSync(out, { recursive: true, force: true }); mkdirSync(out)
for (const f of ['404.html', 'LICENSE', 'robots.txt', 'site.css', 'manual.css', 'films', 'fonts', 'js', 'pictures']) cpSync(join(root, f), join(out, f), { recursive: true })
const at = `https://${host.replace(/\/$/, '')}`
for (const [name, path] of [['index.html', '/'], ['manual.html', '/manual']]) {
  let page = readFileSync(join(root, name), 'utf8')
  if (host) {
    const picture = '<meta property="og:image" content="pictures/share.jpg">'
    if (!page.includes(picture)) throw new Error(`The line with og:image is not in ${name}`)
    page = page.replace(picture, `<link rel="canonical" href="${at}${path}">\n<meta property="og:url" content="${at}${path}">\n<meta property="og:image" content="${at}/pictures/share.jpg">\n<meta property="og:image:width" content="1200">\n<meta property="og:image:height" content="630">`)
  }
  writeFileSync(join(out, name), page)
}
if (host) { // what search engines look for
  writeFileSync(join(out, 'sitemap.xml'), `<?xml version="1.0" encoding="UTF-8"?>\n<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9"><url><loc>${at}/</loc></url><url><loc>${at}/manual</loc></url></urlset>\n`)
  writeFileSync(join(out, 'robots.txt'), `${readFileSync(join(root, 'robots.txt'), 'utf8').trim()}\nSitemap: ${at}/sitemap.xml\n`)
}
console.log(host ? `Ready in out/ for https://${host}` : 'Ready in out/. No address was given, so shared links show no picture.')
