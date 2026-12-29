// Which device this is, and what the newest version on GitHub is.
export async function mine(n = navigator) {
  const a = n.userAgent, touch = n.maxTouchPoints > 1
  if (/iPhone|iPad|iPod/.test(a) || /Macintosh/.test(a) && touch) return { os: 'ios' }
  if (/Android/.test(a)) return { os: 'android' }
  if (/Windows/.test(a)) return { os: 'windows' }
  if (/Macintosh/.test(a)) { let intel = false; try { intel = (await n.userAgentData.getHighEntropyValues(['architecture'])).architecture === 'x86' } catch { /* Safari does not say. Most Macs in use have an Apple chip, and the other file is right below. */ } return { os: 'mac', intel } }
  return { os: 'other' }
}

/// The page already has the facts of the version it was made with. This only brings newer ones, so nothing depends on it.
export async function newest(get = globalThis.fetch) {
  try {
    const r = await get('https://api.github.com/repos/mahasufwazeed/raptra/releases/latest', { headers: { accept: 'application/vnd.github+json' }, signal: AbortSignal.timeout?.(6000) }); if (!r.ok) return null
    const j = await r.json(), version = /^v(\d+\.\d+\.\d+)$/.exec(j.tag_name)?.[1]; if (!version) return null
    return { version, files: j.assets.map(a => ({ name: a.name, size: `${Math.round(a.size / 1e6)} MB`, sum: /^sha256:([0-9a-f]{64})$/.exec(a.digest ?? '')?.[1] })) }
  } catch { return null }
}
