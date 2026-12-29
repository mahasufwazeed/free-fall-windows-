import {pc} from '../../web/tests/pc.mjs'
import {spawn} from 'node:child_process'
const host = await pc(18790 + process.pid % 90)
try {
  const cli = spawn('out/check-phone', [], {stdio:['pipe','inherit','inherit']})
  cli.stdin.end(host.code + '\n')
  const status = await new Promise((resolve, reject) => {cli.on('exit',resolve); cli.on('error',reject)})
  if (status !== 0) throw Error('Swift client failed')
  for (const event of [/answered False/, /"t":"leave"/]) {
    try {await host.says(event)} catch {throw Error('Missing host event ' + event)}
  }
  console.log('Mac host received the refusal and unlink. Integration passed.')
} finally {host.end()}
