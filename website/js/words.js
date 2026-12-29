// What an order to this page means. No page is needed here, so the tests can ask it, too.
// understand(text, what) -> { do: 'go' | 'press' | 'ask' | 'scroll' | 'say' | 'eyes' | 'text' | 'read' | 'seal' | 'stop' | 'cheer' | 'faq' | 'lost', ... , ta: true when it was said in Tamil }
// `what` lists what the page has: [{ kind: 'part' | 'button' | 'question', names: [...], id }]

const DEVICES = [['mac-intel', /\bintel\b|இன்டெல்/], ['ios', /\b(iphone|ipad|ios|apple phone)\b|ஐ\s?போன்|ஐ\s?ஃபோன்|ஐ\s?பேட்|ஐ\s?ஓ\s?எஸ்/], ['mac', /\b(mac|macos|macbook|imac)\b|மேக்/], ['android', /\b(android|apk|phone|mobile)\b|ஆண்ட்ரா?ய்டு?|மொபைல்|ஃ?போன்/], ['windows', /\b(windows|pc|laptop|computer|exe)\b|விண்டோஸ்?|லேப்டாப்|கம்ப்யூட்டர்/]]
const COLOURS = { red: '#ff5263', blue: '#4fc3ff', green: '#3ef0a0', violet: '#b18cff', purple: '#b18cff', yellow: '#ffe14a', orange: '#ff9a3c', amber: '#ffb224', pink: '#ff7ac8', white: '#f2f5ec', volt: '#c8ff2e', normal: '#c8ff2e', 'சிவப்பு': '#ff5263', 'நீல': '#4fc3ff', 'பச்சை': '#3ef0a0', 'மஞ்சள்': '#ffe14a', 'ஊதா': '#b18cff' }
const SMALL = new Set('a an the to of for me my please raptra hey can could you i want would like now just this that it is and in on at with what how does do are was be where which there page section part button link'.split(' '))
const plain = s => s.toLowerCase().normalize('NFC').replace(/[“”"'’‘.,!?;:()]/g, ' ').replace(/\s+/g, ' ').trim()
const parts = s => plain(s).split(' ').filter(w => w && !SMALL.has(w)).map(w => /^[a-z]{4,}s$/.test(w) && !/ss$/.test(w) ? w.slice(0, -1) : w)

/// How well a name fits what was said: 0 to 1.
export function fits(said, name) {
  const a = parts(said), b = parts(name); if (!a.length || !b.length) return 0
  if (plain(said) === plain(name)) return 1
  const near = (x, y) => x === y ? 1 : x.length > 4 && y.length > 4 && (x.startsWith(y.slice(0, 5)) || y.startsWith(x.slice(0, 5))) ? .8 : 0
  let hit = 0; for (const x of a) hit += Math.max(...b.map(y => near(x, y)))
  return hit / a.length * .72 + hit / Math.max(b.length, a.length) * .26
}
const best = (said, list) => { let top = null; for (const w of list) for (const n of w.names) { const f = fits(said, n); if (f > (top?.f ?? 0)) top = { f, w } } return top }

/// Sums as in the app: "15 percent of 240", "200 plus 10 percent", "12 times 7".
export function sum(text) {
  let s = plain(text.replace(/(\d)[.,](\d)/g, '$1§$2')).replace(/§/g, '.').replace(/^(what is|what s|how much is|calculate|raptra)\s+/, '').replace(/\s*(evvalavu|எவ்வளவு|என்ன)$/, '')
  s = s.replace(/percent|per cent|சதவீதம்|சதவிகிதம்/g, '%').replace(/\b(times|x|multiplied by)\b|×/g, '*').replace(/\b(plus|and)\b/g, '+').replace(/\bminus\b|−/g, '-').replace(/\b(divided by|over)\b|÷/g, '/').replace(/\s+/g, ' ')
  const n = '(-?\\d+(?:\\.\\d+)?)', show = v => String(Math.round(v * 1e6) / 1e6)
  let m = s.match(new RegExp(`^${n} ?% (?:of|\\*) ${n}$`)); if (m) return `${m[1]}% of ${m[2]} = ${show(m[1] * m[2] / 100)}`
  m = s.match(new RegExp(`^${n} ?([-+]) ?${n} ?%$`)); if (m) return `${m[1]} ${m[2] === '-' ? '−' : '+'} ${m[3]}% = ${show(m[1] * (1 + (m[2] === '-' ? -1 : 1) * m[3] / 100))}`
  m = s.match(new RegExp(`^${n} ?([-+*/]) ?${n}$`)); if (!m || m[2] === '/' && +m[3] === 0) return null
  const [a, b] = [+m[1], +m[3]]; return `${m[1]} ${{ '*': '×', '/': '÷', '-': '−', '+': '+' }[m[2]]} ${m[3]} = ${show({ '*': a * b, '/': a / b, '-': a - b, '+': a + b }[m[2]])}`
}

export function understand(text, what) {
  const s = plain(text), ta = /[\u0b80-\u0bff]/.test(text), r = (kind, more = {}) => ({ do: kind, ta, ...more }); if (!s) return r('lost')
  const pick = kind => what.filter(w => w.kind === kind)
  if (/^(stop|cancel|never mind|nevermind|thanks|thank you|quiet|நிறுத்து|வேண்டாம்|நன்றி)$/.test(s)) return r('stop')
  const same = sum(text); if (same) return r('say', { text: same, big: true })
  if (/happy new year|புத்தாண்டு/.test(s)) return r('cheer')
  if (/\bwhat( is)? time\b|\bwhat s the time\b|^time$|மணி என்ன/.test(s)) return r('say', { time: true, big: true })
  if (/\bseal\b|\block (the|this) (page|pc|screen)\b|சீல்/.test(s) && !/\bwhat\b|\bhow\b/.test(s)) return r('seal')
  if (/\b(eyes?|colou?r)\b|கண்/.test(s)) for (const [name, value] of Object.entries(COLOURS)) if (s.includes(name)) return r('eyes', { colour: value })
  if (/\b(text|letters|font|page|zoom)\b|எழுத்து/.test(s) && /\b(bigger|larger|big|large|in)\b|பெரி/.test(s) && !/\bhow\b/.test(s)) return r('text', { by: 1 })
  if (/\b(text|letters|font|page|zoom)\b|எழுத்து/.test(s) && /\b(smaller|small|out|normal)\b|சிறி|சின்ன/.test(s)) return r('text', { by: -1 })
  if (/^(read|read (it|this|that)( to me| aloud| out)?|read (me )?(this|the) (part|section|page)|படி|வாசி|இதை (படி|வாசி).*)$/.test(s)) return r('read')
  if (/^(go |scroll |back )*(to )?(the )?(top|beginning|start)( of the page)?$|^மேலே( போ| செல்)?$/.test(s)) return r('scroll', { to: 'top' })
  if (/^(go |scroll )*(to )?(the )?(bottom|end)( of the page)?$/.test(s)) return r('scroll', { to: 'end' })
  if (/^(scroll|go|page) (down|on)( .*)?$|^(down|further|next)$|^கீழே( போ| செல்)?$/.test(s)) return r('scroll', { to: 'down' })
  if (/^(scroll|go|page) (up|back)( .*)?$|^up$/.test(s)) return r('scroll', { to: 'up' })
  if (/^(what can (you|i|this page) (do|say)|help|உதவி)$/.test(s)) return r('lost', { help: true })

  // A device next to "download", "get" or "install": that file. "Do it now" goes ahead without the question.
  const now = /\bdo it now\b|\bright now\b|இப்போதே/.test(s), load = /\b(download|get|install|setup|give me)\b|பதிவிறக்|டவுன்லோட்|இன்ஸ்டால்/.test(s), asks = /^(is|are|does|do|can|why|how|what|which|will|when)\b/.test(s)
  if (load && !asks) for (const [id, like] of DEVICES) if (like.test(s)) return r('ask', { id: `get-${id}`, now })
  if (load && !asks && !/\bshow|take me|where|காட்டு/.test(s) && /^(download|install|get)( it| raptra)?( now)?$|^(டவுன்லோட்|பதிவிறக்கம்?)( செய்| பண்ணு)?$/.test(s)) return r('ask', { id: 'get-mine', now })

  const press = s.match(/^(?:press|click|tap|hit|push)(?: on)? (.+)$/) ?? s.match(/^(.+?)(?: பட்டனை| பட்டன்| ஐ)?[- ]*(?:அழுத்து|கிளிக் (?:பண்ணு|செய்)|click pannu|press pannu)$/)
  if (press) { const hit = best(press[1].replace(/\bdo it now\b/, ''), pick('button')); if (hit?.f > .5) return r('press', { id: hit.w.id, now }) }
  const go = s.match(/^(?:go|jump|scroll|take me|bring me|show me|show|open|find|where is|where are|see)(?: to| me)* (.+)$/) ?? s.match(/^(.+?)[- ]*(?:காட்டு|காமி|எங்கே|போ|kaattu|kaami|open pannu)(?: .*)?$/)
  if (go || !asks) { const hit = best(go?.[1] ?? s, pick('part')); if (hit && hit.f > (go ? .4 : .55)) return r('go', { id: hit.w.id }) }
  if (load && !asks) return r('go', { id: 'download' })
  const sure = best(s, pick('part')); if (sure?.f > .9) return r('go', { id: sure.w.id })
  const faq = best(s, pick('question')); if (faq && faq.f > (asks ? .34 : .5)) return r('faq', { id: faq.w.id })
  if (asks) { const hit = best(s, pick('part')); if (hit?.f > .5) return r('go', { id: hit.w.id }) }
  const any = best(s, pick('button')); if (any?.f > .62) return r('press', { id: any.w.id, now })
  return r('lost')
}
