// Languages: which one somebody writes, and Raptra's own sentences in it. The words come from tongues.txt, which the PC and
// the Android app use, too.

const low = s => s.normalize('NFC').toLowerCase().replaceAll('’', "'").replace(/[\u200c\u200d]/g, '')
const split = s => low(s).match(/[\p{L}\p{M}]+(?:'[\p{L}\p{M}]+)*/gu) ?? []
const LATIN = ['es', 'fr', 'de', 'it', 'pt', 'nl', 'tr', 'id', 'vi', 'pl']
const SCRIPTS = [['ta', /[\u0B80-\u0BFF]/], ['hi', /[\u0900-\u097F]/], ['te', /[\u0C00-\u0C7F]/], ['ml', /[\u0D00-\u0D7F]/], ['kn', /[\u0C80-\u0CFF]/], ['bn', /[\u0980-\u09FF]/], ['gu', /[\u0A80-\u0AFF]/], ['pa', /[\u0A00-\u0A7F]/],
  ['si', /[\u0D80-\u0DFF]/], ['th', /[\u0E00-\u0E7F]/], ['ar', /[\u0600-\u06FF\u0750-\u077F\uFB50-\uFEFC]/], ['ru', /[\u0400-\u04FF]/], ['he', /[\u0590-\u05FF]/], ['el', /[\u0370-\u03FF]/], ['ja', /[\u3040-\u30FF]/], ['ko', /[\uAC00-\uD7AF\u1100-\u11FF]/], ['zh', /[\u4E00-\u9FFF]/]]
const script = w => SCRIPTS.find(([, r]) => r.test(w))?.[0]
/** Languages that are written like another one. */
const like = c => ({ mr: 'hi', ur: 'ar', fa: 'ar', uk: 'ru' })[c] ?? c

export const Tongue = {
  names: [], words: {}, latin: {}, answers: {}, said: {}, first: {},

  load(text) {
    let of = {}
    this.first = { nowta: 'இப்பவே பண்ணு', nota: 'வேண்டாம்', nowen: 'do it now', noen: 'no' }
    for (const line of text.split(/\r?\n/)) {
      if (!line.trim() || line[0] === '#') continue
      if (line.startsWith('= ')) { of = this.said[line.slice(2)] ??= {}; continue }
      const p = line.split(' ').filter(Boolean)
      if (p[0] === 'name') this.names.push({ code: p[1], english: p[2], own: p[3].replaceAll('_', ' '), tag: p[4] })
      else if (p[0] === 'words') { const to = this.words[p[1]] ??= { whole: new Set(), begins: [] }; for (const x of p.slice(2)) x.endsWith('*') ? to.begins.push(low(x.slice(0, -1))) : to.whole.add(low(x)) }
      else if (p[0] === 'latin') this.latin[p[1]] = new Set(p.slice(2))
      else if (p[0] === 'answer') p.slice(3).join(' ').split('|').forEach((x, i) => { this.answers[low(x)] ??= p[1]; if (!i) this.first[p[1] + p[2]] = x })
      else of[p[0]] = line.slice(p[0].length + 1)
    }
  },
  has(code, w) { const l = this.words[code]; return !!l && (l.whole.has(w) || l.begins.some(b => w.startsWith(b))) },
  name(code) { return this.names.find(n => n.code === code) },
  tag(code) { return this.name(code)?.tag ?? code },
  /** One of Raptra's own sentences. `rest` stands for {1} and {2}. */
  say(sentence, code, ...rest) { return rest.reduce((t, x, i) => t.replaceAll(`{${i + 1}}`, x), this.said[sentence]?.[code] ?? sentence) },
  /** "हाँ", "nein": yes, no, now or stop. */
  answer(said) { return this.answers[low(said).replace(/[\s,.!¡?¿।]+/g, ' ').trim()] },
  /** What to say for "now" or "no". */
  word(answer, code) { return this.first[answer + code] ?? this.first[answer + 'en'] },

  /** The language of a text, as the PC sees it, too. `before`: the language until now, for a word that could be any. */
  of(text, before = 'en') {
    const s = low(text).replace(/[“"«][^”"»]*[”"»]|https?:\/\/\S+/g, ' '), all = split(s)
    if (!all.length) return before
    const count = {}
    for (const w of all) { const c = script(w); if (c) count[c] = (count[c] ?? 0) + 1 }
    const native = Object.entries(count).sort((a, b) => b[1] - a[1])[0]?.[0], plain = all.filter(w => !script(w)), english = plain.filter(w => this.has('en', w)).length
    if (native) {
      const own = all.filter(w => SCRIPTS.find(([c]) => c === native)[1].test(w)), n = c => own.filter(w => this.has(c, w)).length
      const code = all.some(w => /[\u3040-\u30FF]/.test(w)) ? 'ja' : native === like(before) ? before : native === 'hi' && n('mr') > n('hi') ? 'mr'
        : native === 'ar' ? (/[ٹڈڑںےہھ]/.test(s) ? 'ur' : /[پچژگک]/.test(s) ? 'fa' : 'ar') : native === 'ru' && /[іїєґ]/.test(s) ? 'uk' : native
      return n(code) > 0 || english < own.length ? code : 'en'
    }
    for (const [code, list] of Object.entries(this.latin)) { const n = plain.filter(w => list.has(w)).length; if (n > 0 && n >= plain.filter(w => this.has('en', w) && !list.has(w)).length) return code }
    let best = ['', 0]
    for (const c of LATIN) { const n = plain.filter(w => this.has(c, w)).length; if (n > best[1]) best = [c, n] }
    if (best[1] > english || (best[1] > 0 && best[1] === english && /[^\x00-\x7F]/.test(s.replace(/[^\p{L}]/gu, '')))) return best[0]
    return english > 0 || plain.length > 2 ? 'en' : before
  },
}
