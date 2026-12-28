// What the phone says to a request that was made on it, in the language of the request. Only decides the words: speak.js
// says them. The same as Replies.kt on Android.
import { Tongue } from './tongue.js'

/** The names of a state, not something that was done. */
const NOTHING_NEW = new Set(['', 'Done', 'Ready', 'Live', 'Live on your phone', 'Live, from your phone', 'Starting', 'Not connected', 'Off', 'Listening', 'Thinking', 'Working', 'Waiting for you', 'Paused', 'Needs a look'])
const LONG = 420
const ended = t => { t = (t ?? '').trim(); return !t || '.?!…:।؟。？！'.includes(t.at(-1)) ? t : t + '.' }
const seen = s => s ? [s.task?.id, s.answer, s.asks, s.trouble, s.note].map(x => x ?? '').join('\0') : ''

export class Replies {
  /** Something was asked for, and its result was not said yet. */
  open = false
  spoken = false
  #old = ''
  #at = 0
  #question = ''
  #again = 0
  #part = ''
  #taken = false
  #quiet = 0

  asked(state, spoken, now) {
    this.spoken = spoken
    // An answer to a question, or a new wish in the middle: what is old stays old.
    if (this.open && state?.question) return
    if (!this.open) { this.#old = seen(state); this.#question = state?.question?.id ?? ''; this.#again = state?.question?.again ?? 0 }
    this.open = true
    this.#at = now
    this.#part = ''
    this.#taken = false
    this.#quiet = 0
  }
  drop() { this.open = false }

  /** Called with every news from the PC, and a few times a second while something is open. Returns { words, kind }. */
  look(s, delivered, now) {
    if (!this.open || !s) return null
    const lang = s.lang || 'en', my = (x, ...r) => Tongue.say(x, lang, ...r), q = s.question
    if (q) {
      this.#quiet = 0
      if (q.id === this.#question) {
        // The PC heard no clear answer: the question is still open.
        if ((q.again ?? 0) <= this.#again) return null
        this.#again = q.again
        return { words: my('I did not get that. Please say it again.'), kind: 'asks' }
      }
      this.#question = q.id
      this.#again = q.again ?? 0
      return { words: asks(q, lang), kind: 'asks' }
    }
    if (s.busy) {
      this.#quiet = 0
      const plan = s.plan ?? [], i = plan.findIndex(x => x.state === 'active')
      if (plan.length > 1 && i >= 0 && plan[i].text !== this.#part) {
        this.#part = plan[i].text
        this.#taken = true
        return { words: `${my('Part {1} of {2}.', i + 1, plan.length)} ${ended(this.#part)}`, kind: 'part' }
      }
      if (!this.#taken && this.spoken && delivered && now - this.#at > 1500) { this.#taken = true; return { words: my('I am on it.'), kind: 'taken' } }
      return null
    }
    if (!delivered) return null
    const late = now - this.#at > 4000
    // Not begun yet, or in between.
    if ((seen(s) === this.#old && !late) || (s.task && !s.task.ended && !late)) { this.#quiet = 0; return null }
    // The last words may come a moment after the end.
    if (!this.#quiet) { this.#quiet = now; return null }
    if (now - this.#quiet < 300) return null
    this.open = false
    const words = result(s, my)
    return words ? { words, kind: 'result' } : null
  }
}

function result(s, my) {
  if (s.asks) return ended(s.asks)
  const t = s.task
  if (!t?.ended) return s.answer || s.trouble || s.note || null
  if (t.landed) return s.answer || ((s.news ?? !NOTHING_NEW.has(s.line)) && s.line) || my('Done.')
  const why = s.trouble || t.problem || '', no = my('That did not work.')
  if (!why) return no
  const end = t.end || (why.startsWith('Stopped') ? 'stopped' : why.startsWith('You took over') ? 'taken' : '')
  return end === 'stopped' ? my('Stopped.') : end === 'taken' ? my('I stopped, because someone used the PC.') : why.startsWith(no.replace(/[.।]+$/, '')) ? ended(why) : `${no} ${ended(why)}`
}

/** A question of the PC, read out. The voice never says "yes" or "do it now" by itself: the PC may be in the same room. */
export function asks(q, lang) {
  const my = x => Tongue.say(x, lang), why = q.why ? ' ' + ended(q.why) : ''
  return `${my('I need your answer.')} ${ended(q.ask)}${why} ${my(q.hands ? 'Please tap it on the phone.' : 'Should I?')}`
}

/** As a person would read it out: no signs, no addresses, and not five minutes long. */
export function speakable(text, lang = 'en') {
  const en = lang === 'en'
  let t = text.replace(/\[([^\]]*)]\([^)]*\)/g, '$1').replace(/\b(?:https?:\/\/|www\.)\S+/g, Tongue.say('a link', lang)).replace(/^\s*(?:#+|[-*•]|\d+[.)])\s+/gm, '').replace(/[*`_#|“”"«»]+/g, '')
    .replaceAll('→', en ? ' to ' : ', ').replaceAll('&', en ? ' and ' : ', ').replace(/\braptra\b/gi, en ? 'the app' : 'app').replace(/([^.?!:,;\s])\s*\n+\s*/g, '$1. ').replace(/\s+/g, ' ').trim()
  if (t.length <= LONG) return t
  const end = [...t.slice(0, LONG).matchAll(/[.?!।](?=\s)/g)].at(-1)?.index
  t = end > LONG / 4 ? t.slice(0, end + 1) : t.slice(0, LONG).replace(/ [^ ]*$/, '') + '.'
  return `${t} ${Tongue.say('The rest is on the screen.', lang)}`
}
