// The iPhone app of ios/, and the page in Safari, on a simulated iPhone: real taps, the iPhone's own keyboard, and the
// PC's own code on the other side. On a Mac with the simulator booted and the test program built (docs/build.md).
// Run: RAPTRA_TESTS=<Raptra.Mac.Tests> IPHONE_ID=<udid> [SHOTS=<folder>] node tools/ios_test.mjs [CompanionTests] [SafariTests] [HomeTests] [PlusTests]
import { pc } from '../web/tests/pc.mjs'
import { serve } from '../web/tests/serve.mjs'
import { spawn, execFileSync } from 'node:child_process'
import { mkdir, readFile, rm } from 'node:fs/promises'
import { join, resolve } from 'node:path'

const id = process.env.IPHONE_ID
if (process.platform !== 'darwin' || !id || !process.env.RAPTRA_TESTS) throw Error('Requires macOS, IPHONE_ID and RAPTRA_TESTS')
const shots = resolve(process.env.SHOTS ?? 'out/seen'), wanted = process.argv.slice(2)
await mkdir(shots, { recursive: true })

function xcode(minutes, env, ...args) {
  const p = spawn('xcodebuild', ['-project', 'ios/Raptra.xcodeproj', '-scheme', 'Raptra', '-destination', `platform=iOS Simulator,id=${id}`, '-derivedDataPath', resolve('out/ios-native'), '-parallel-testing-enabled', 'NO', ...args], { stdio: 'inherit', env: { ...process.env, ...env } })
  return new Promise((ok, no) => {
    const late = setTimeout(() => { p.kill('SIGINT'); no(Error(`not done after ${minutes} minutes`)) }, minutes * 60_000)
    p.on('error', no); p.on('exit', code => { clearTimeout(late); code === 0 ? ok() : no(Error(`xcodebuild ended with ${code}`)) })
  })
}
const all = {
  CompanionTests: async host => { await host.says(/answered False/) },
  SafariTests: async host => { await host.says(/answered True/); await host.says(/would open (?!nothing)/) },
  PlusTests: async host => { await host.says(/file .+ \| \d{4,} \| /); await host.says(/what is in this photo/) },
  HomeTests: async host => { await host.says(/tell me when the download/i) }
}
// Built first: the code of the PC is good for five minutes only.
await xcode(15, {}, 'build-for-testing')
let failed = 0, port = 18790 + process.pid % 90 * 2
const list = Object.entries(all).filter(([n]) => !wanted.length || wanted.includes(n)), again = new Set()
for (const [name, reached] of list) {
  port += 2
  const server = await serve(port + 1), page = `http://localhost:${port + 1}/`, said = join(shots, `${name}.txt`)
  await rm(said, { force: true })
  // The first start of Safari takes long, so that happens before the code runs. It has to know that its controls will be read.
  if (/Safari|Home/.test(name)) {
    const sim = (...a) => { try { execFileSync('xcrun', ['simctl', ...a], { timeout: 180_000 }) } catch (e) { console.log(`simctl ${a[0]}: ${e.message}`) } }
    for (const key of ['AccessibilityEnabled', 'ApplicationAccessibilityEnabled']) sim('spawn', id, 'defaults', 'write', 'com.apple.Accessibility', key, '-bool', 'true')
    sim('openurl', id, page + 'tests/plain.html')
    await new Promise(r => setTimeout(r, 25_000))
  }
  const host = await pc(port, { picture: resolve('assets/deck.png') })
  try {
    await xcode(14, { TEST_RUNNER_RAPTRA_CODE: host.code, TEST_RUNNER_RAPTRA_PAGE: page, TEST_RUNNER_RAPTRA_SHOTS: shots }, `-only-testing:RaptraUITests/${name}`, '-resultBundlePath', resolve(`out/${name}${again.has(name) ? "-again" : ""}.xcresult`), 'test-without-building')
    // What the iPhone shows has to be what arrived at the PC.
    await reached(host)
    await host.says(/"t":"leave"/)
    const there = /DIGITS (\d{4})/.exec(await readFile(said, 'utf8'))?.[1], here = /(\d{4})/.exec((await host.says(/Asking .* \d{4}/)).replace(/^.*Asking/, ''))?.[1]
    if (!there || there !== here) throw Error(`the iPhone showed the digits ${there}, the PC ${here}`)
    console.log(`ok ${name}: linked, the same digits on both, everything reached the PC, and the link is cut`)
  } catch (e) {
    // The first start of a simulated iPhone can take longer than the five minutes a code is good for. Once more then, with a new one.
    if (host.all.some(l => / Late /.test(l)) && !again.has(name)) { again.add(name); list.push([name, reached]); console.log(`${name}: the code was too old before it was used; again at the end`); continue }
    failed++
    console.log(`FAIL ${name}: ${e.message}\nThe PC said last:\n${host.all.filter(l => !l.startsWith('CODE ')).slice(-12).map(l => l.slice(0, 220)).join('\n')}`)
  } finally { host.end(); server.close() }
}
process.exit(failed ? 1 : 0)
