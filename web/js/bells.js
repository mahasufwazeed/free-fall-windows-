// What the PC has to tell without being asked: what the user waited for has happened, or a reminder is due. And the messages
// that reach the phone while Raptra is closed there. They come through the push service of the phone's maker, and only this
// phone can read them.
import { fromBase64 } from './wire.js'

export class Bells {
  all = []
  #heard = []
  /** `post` answers the PC, `rang` is told of each new one. */
  constructor(post, rang) { this.post = post; this.rang = rang }
  /** The PC sends a bell until it knows that it arrived, so the same one can come twice. */
  heard(o) {
    if (!o.id) return
    this.post({ t: 'bellgot', id: o.id })
    if (this.#heard.includes(o.id)) return
    this.#heard = [...this.#heard, o.id].slice(-100)
    const b = { id: o.id, kind: o.kind, title: o.title ?? '', text: o.text ?? '', at: +o.at || 0 }
    this.all = [b, ...this.all].slice(0, 8)
    this.rang(b)
  }
  away(b) { this.all = this.all.filter(x => x !== b) }
  forget() { this.all = []; this.#heard = [] }
}

/** What Raptra keeps watch for on the PC. */
export const vigils = state => (Array.isArray(state?.watch) ? state.watch : []).filter(v => v?.id)

const B64 = s => fromBase64(s.replace(/-/g, '+').replace(/_/g, '/')), URL64 = b => btoa(String.fromCharCode(...new Uint8Array(b))).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '')
export class Push {
  problem = null
  busy = false
  #told = null
  /** `tell` gives the PC the place where this phone takes messages, or null for none. */
  constructor(store, tell, changed) { this.store = store; this.tell = tell; this.changed = changed }
  /** An iPhone offers this only to a page on the home screen. */
  get can() { return 'serviceWorker' in navigator && 'PushManager' in globalThis && 'Notification' in globalThis }
  get refused() { return this.can && Notification.permission === 'denied' }
  get on() { return this.can && this.store.bells && Notification.permission === 'granted' }

  /** Only straight from a tap: the phone asks the user then. */
  async allow(key) {
    if (this.busy) return
    this.busy = true
    this.problem = null
    this.changed()
    try {
      if (await Notification.requestPermission() !== 'granted') { this.problem = 'Messages are switched off for Raptra in the settings of the phone.'; return }
      this.store.bells = true
      await this.#place(key)
    } catch (e) { this.store.bells = false; this.problem = `The phone did not allow messages (${e?.name ?? 'unknown'}).` }
    finally { this.busy = false; this.changed() }
  }
  async #place(key) {
    const there = await Promise.race([navigator.serviceWorker.ready, new Promise((_, no) => setTimeout(() => no(new DOMException('', 'TimeoutError')), 10_000))])
    let sub = await there.pushManager.getSubscription()
    // Another PC has another key, and the place of the one before would take nothing from it.
    if (sub?.options?.applicationServerKey && URL64(sub.options.applicationServerKey) !== key) { await sub.unsubscribe(); sub = null }
    sub ??= await there.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: B64(key) })
    this.#told = key
    this.tell({ endpoint: sub.endpoint, p256dh: URL64(sub.getKey('p256dh')), auth: URL64(sub.getKey('auth')) })
  }
  /** The PC is there. Once each time the page opens it hears where the messages go, because a phone may change the place. */
  look(key) {
    if (!key || !this.on || this.#told === key || this.busy) return
    this.#told = key
    this.#place(key).catch(() => { })
  }
  async off(tell = true) {
    this.store.bells = false
    this.#told = null
    if (tell) this.tell(null)
    this.changed()
    if (this.can) try { await (await (await navigator.serviceWorker.getRegistration())?.pushManager.getSubscription())?.unsubscribe() } catch { }
  }
}
