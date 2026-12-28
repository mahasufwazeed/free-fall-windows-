// The voice of Raptra on this phone. It is the one of the phone itself, so nothing has to be sent for it.
import { Replies, speakable } from './replies.js'
import { Tongue } from './tongue.js'
import { store } from './store.js'

const S = globalThis.speechSynthesis
export class Speak {
  replies = new Replies()
  speaking = false
  trouble = null
  #now = null
  #kind = ''
  #free = false
  #clock = 0
  /** `app`: { state, here, delivered, hearing } as they are now. */
  constructor(app, changed) { this.app = app; this.changed = changed }

  /** With a tap: an iPhone speaks only when the first word came from a finger. */
  free() { if (this.#free || !S || !store.talk) return; this.#free = true; S.getVoices(); const u = new SpeechSynthesisUtterance(' '); u.volume = 0; S.speak(u) }
  asked(spoken) {
    this.quiet()
    this.trouble = null
    if (!store.talk) return
    this.replies.asked(this.app().state, spoken, Date.now())
    this.look()
  }
  look() {
    clearTimeout(this.#clock)
    const { state, here, delivered, hearing } = this.app()
    if (here && !hearing) { const r = this.replies.look(state, delivered, Date.now()); if (r && this.#may()) this.say(r.words, state?.lang || 'en', r.kind) }
    if (this.replies.open) this.#clock = setTimeout(() => this.look(), 350)
  }
  #may() { return store.talk && (this.replies.spoken || store.talkTyped) && document.visibilityState === 'visible' }
  lost(words) { if (!this.replies.open) return; const may = this.#may(); this.replies.drop(); if (may) this.say(Tongue.say(words, store.tongue), store.tongue) }
  drop() { this.replies.drop(); this.quiet() }
  quiet() { this.#now = null; if (this.speaking) { this.speaking = false; S?.cancel(); this.changed() } }

  say(text, lang = 'en', kind = 'result') {
    if (!S) { this.trouble = 'This browser has no voice.'; this.changed(); return }
    if (this.app().hearing) return
    // Read in the language it is written in: an English voice makes noise of Tamil.
    let tongue = Tongue.of(text, lang), words = speakable(text, tongue), voice = best(tongue)
    const known = S.getVoices().length > 0
    this.trouble = null
    if (!voice && known && tongue !== 'en') { this.trouble = `This phone has no ${Tongue.name(tongue)?.english ?? 'such'} voice yet. Add one in the settings of the phone, under Accessibility, Spoken Content, Voices.`; words = 'The answer is on the screen.'; tongue = 'en'; voice = best('en') }
    const u = new SpeechSynthesisUtterance(words)
    if (voice) u.voice = voice
    u.lang = voice?.lang ?? (tongue === 'en' ? `en-${store.accent}` : Tongue.tag(tongue))
    u.rate = store.speed
    // "I am on it" may end before the result. Everything else gives way to what is newer.
    if (this.speaking && this.#kind !== 'taken') S.cancel()
    this.#now = u
    this.#kind = kind
    this.speaking = true
    u.onend = u.onerror = e => { if (this.#now !== u) return; this.#now = null; this.speaking = false; if (e.type === 'error' && e.error === 'not-allowed') this.trouble = 'Tap somewhere once, then this phone lets Raptra talk.'; this.changed() }
    S.speak(u)
    this.changed()
  }
}
const code = v => v.lang.replace('_', '-')
function best(tongue) {
  const all = S.getVoices(), want = (tongue === 'en' ? [`en-${store.accent}`, 'en-US', 'en-GB', 'en-IN'] : [Tongue.tag(tongue)]).map(x => x.toLowerCase())
  // On the phone itself, when there is one: no word has to leave it for this.
  const of = f => all.filter(f).sort((a, b) => (b.localService - a.localService) || (/premium|enhanced/i.test(b.name) - /premium|enhanced/i.test(a.name)) || (b.default - a.default))[0]
  for (const w of want) { const v = of(v => code(v).toLowerCase() === w); if (v) return v }
  return of(v => code(v).toLowerCase().split('-')[0] === tongue) ?? null
}
