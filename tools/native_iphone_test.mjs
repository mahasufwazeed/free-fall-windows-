import { pc } from '../web/tests/pc.mjs'
import { spawn } from 'node:child_process'
import { resolve } from 'node:path'
const host = await pc(18790 + process.pid % 90, {picture: resolve('assets/deck.png')})
try {
  const runner = spawn('xcodebuild', ['-quiet', '-project', 'iphone/Raptra.xcodeproj', '-scheme', 'Raptra',
    '-destination', 'platform=iOS Simulator,id=' + process.env.IPHONE_ID, '-derivedDataPath', 'out/sim',
    '-parallel-testing-enabled', 'NO', 'test-without-building'], {
    stdio: 'inherit', env: {...process.env, TEST_RUNNER_RAPTRA_CODE: host.code, TEST_RUNNER_RAPTRA_DROP_RELAY: "1"}
  })
  const outage = host.says(/live is over/, 180_000).then(() => host.interruptRelay())
  const [exit] = await Promise.all([new Promise((resolve, reject) => { runner.on('error', reject); runner.on('exit', resolve) }), outage])
  if (exit !== 0) throw Error('Native iPhone test failed')
  for (const text of [/scroll down/, /press tab/, /live is over/, /answered False/, /"t":"leave"/]) {
    try { await host.says(text) } catch { throw Error('Missing host event ' + text) }
  }
  console.log('Passed native pairing, persistent relaunch, automatic relay recovery, refusal and unlink')
} finally { host.end() }
