// Run on a Mac with the simulator booted and the repository's test host built.
// RAPTRA_TESTS=... IPHONE_ID=... node tools/ios_test.mjs
import { pc } from '../web/tests/pc.mjs'
import { spawn } from 'node:child_process'
import { readFile, writeFile, mkdir } from 'node:fs/promises'
import { resolve } from 'node:path'

const id = process.env.IPHONE_ID
if (process.platform !== 'darwin' || !id || !process.env.RAPTRA_TESTS) throw Error('Requires macOS, IPHONE_ID and RAPTRA_TESTS')
const fixture = resolve('ios/RaptraUITests/Fixture.json'), old = await readFile(fixture)
const out = resolve('out/ios-native')
await mkdir(out, { recursive: true })
const host = await pc(18790 + process.pid % 90, { picture: resolve('assets/deck.png') })
try {
  await writeFile(fixture, JSON.stringify({ code: host.code }))
  const test = spawn('xcodebuild', [
    '-project', 'ios/Raptra.xcodeproj', '-scheme', 'Raptra',
    '-destination', 'platform=iOS Simulator,id=' + id,
    '-derivedDataPath', out, '-resultBundlePath', resolve('out/ios-native-tests.xcresult'),
    '-parallel-testing-enabled', 'NO', 'test'
  ], { stdio: 'inherit' })
  const exit = await new Promise((ok, no) => { test.on('error', no); test.on('exit', ok) })
  if (exit !== 0) throw Error('Xcode simulator test failed')
  // A passing UI test must have sent a real encrypted refusal back to the test host.
  await host.says(/answered False/, 10_000)
  console.log('Native iOS: paired, received the risk prompt, and refused it.')
} finally {
  host.end()
  await writeFile(fixture, old)
}
