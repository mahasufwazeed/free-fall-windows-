// A relay and a PC to talk with: the real PhoneHost of Raptra, in its test program. RAPTRA_TESTS says where that is.
import { spawn } from 'node:child_process'
import { mkdtempSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'

export async function pc(port, { picture, relay = `tcp://127.0.0.1:${port}`, env = {} } = {}) {
  const exe = process.env.RAPTRA_TESTS, cwd = mkdtempSync(join(tmpdir(), 'raptra-web-')), all = [], waits = []
  const run = (...args) => {
    const p = spawn(exe, args, { cwd, env: { ...process.env, RAPTRA_VAULT: 'RaptraWebTest', RAPTRA_DATA: cwd, ...env } })
    let rest = ''
    p.stdout.setEncoding('utf8').on('data', d => { const l = (rest + d).split(/\r?\n/); rest = l.pop(); for (const x of l) { all.push(x); if (process.env.SHOW) console.log(`   pc: ${x.slice(0, 200)}`); for (const w of [...waits]) if (x.match(w.what)) { waits.splice(waits.indexOf(w), 1); w.done(x) } } })
    return p
  }
  const says = (what, ms = 15_000) => new Promise((done, no) => {
    const had = all.find(x => x.match(what))
    if (had) return done(had)
    const w = { what, done: x => { clearTimeout(t); done(x) } }, t = setTimeout(() => no(new Error(`the PC never said ${what}. It said:\n${all.slice(-12).join('\n')}`)), ms)
    waits.push(w)
  })
  let office = relay.includes('127.0.0.1') ? run('relay', String(port)) : null
  if (office) await says(/^relay /)
  const host = run('host', relay, ...(picture ? [picture] : []))
  const code = (await says(/^CODE /, 30_000)).slice(5)
  async function interruptRelay() {
    if (!office || office.exitCode !== null) throw Error('Local relay unavailable')
    const stopped = new Promise(resolve => office.once('exit', resolve))
    office.kill()
    await stopped
    await new Promise(resolve => setTimeout(resolve, 6000))
    office = run('relay', String(port))
  }
  return { code, says, all, cwd, interruptRelay, forget: () => { all.length = 0 }, end: () => { host.kill(); office?.kill() } }
}
