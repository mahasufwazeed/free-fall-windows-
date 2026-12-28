// Browser coverage of the bundled companion UI. The camera bridge is simulated.
// This does not cover Swift or the permission prompts on a real device.
import { chromium, webkit, devices } from 'playwright'
import { test } from 'node:test'
import assert from 'node:assert/strict'
import { serve } from './serve.mjs'

for (const engine of [chromium, webkit]) {
  test(engine.name() + ': iPhone pairing controls and storage', { timeout: 90_000 }, async t => {
    const server = await serve(0)
    t.after(() => server.close())
    const base = 'http://127.0.0.1:' + server.address().port + '/'
    const browser = await engine.launch()
    t.after(() => browser.close())
    const context = await browser.newContext({ ...devices['iPhone 13'] })
    const errors = []
    const code = 'raptra://pair?s=' + Buffer.alloc(32, 1).toString('base64url') + '&n=TEST-MAC&r=tcp%3A%2F%2F127.0.0.1%3A1'
    const page = await context.newPage()
    page.on('pageerror', e => errors.push(e.message))
    let connections = 0
    page.on('websocket', () => { connections++ })
    await page.addInitScript(() => {
      window.scans = 0
      Object.defineProperty(window, 'webkit', { value: { messageHandlers: {
        raptraNative: { postMessage(m) { if (m === 'scan') window.scans++ } }
      } } })
    })
    await page.goto(base)
    const button = name => page.getByRole('button', { name, exact: true })
    await button('Scan the code').tap()
    assert.equal(await page.evaluate(() => window.scans), 1)
    await page.evaluate(() => window.raptraNativeOffer('garbage'))
    await page.getByText('That is not the code of a PC.', { exact: false }).waitFor()
    await page.evaluate(value => window.raptraNativeOffer(value), code)
    await button('Link TEST-MAC').waitFor()
    assert.equal(connections, 0, 'must wait for Link before contacting the relay')
    assert.equal(await page.evaluate(() => window.isSecureContext && !!crypto.subtle), true)
    assert.equal(await page.getByText(/to the home screen/i).count(), 0)
    await page.reload()
    await button('Paste the code').tap()
    await page.getByRole('textbox', { name: 'Code' }).fill('not a pairing code')
    await button('Connect').tap()
    await page.getByText('That is not the code of a PC.', { exact: false }).waitFor()
    assert.equal(connections, 0)
    // Exercise the same IndexedDB round-trip that the two clients use after pairing.
    await page.evaluate(async () => {
      const db = await import('/js/store.js'), { Secret } = await import('/js/wire.js')
      await db.keepPc({ id: 'test', name: 'TEST-MAC', relays: 'tcp://127.0.0.1:1', secret: await Secret.of(new Uint8Array(32)) })
    })
    const stored = await page.evaluate(async () => {
      const db = await import('/js/store.js'), saved = await db.readPc()
      await db.forgetPc()
      return [saved?.name, saved?.secret.mac.extractable, saved?.secret.prk.extractable, await db.readPc()]
    })
    assert.deepEqual(stored, ['TEST-MAC', false, false, null])
    const safari = await context.newPage()
    safari.on('pageerror', e => errors.push(e.message))
    await safari.goto(base + '#' + code.split('?')[1])
    await safari.getByRole('button', { name: 'Link it here in Safari instead' }).waitFor()
    assert.equal(await safari.getByRole('button', { name: 'Scan the code' }).count(), 0)
    assert.deepEqual(errors, [])
  })
}
