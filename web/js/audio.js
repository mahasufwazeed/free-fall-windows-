// The microphone and the loudspeaker of this phone.

let context = null, idle = 0

/** Has to begin with a tap: only then an iPhone lets a page make a sound. */
async function open() {
  clearTimeout(idle)
  if (!context || context.state === 'closed') {
    // Without this an iPhone with its switch on silent plays nothing.
    if (navigator.audioSession) navigator.audioSession.type = 'play-and-record'
    context = new AudioContext({ latencyHint: 'interactive' })
    context.ready = context.audioWorklet.addModule(new URL('./worklet.js', import.meta.url))
  }
  const c = context
  c.resume()
  await c.ready
  return c
}
/** Nothing needs it any more: the phone gets its sound back. */
function rest() {
  clearTimeout(idle)
  idle = setTimeout(() => { context?.close(); context = null; if (navigator.audioSession) navigator.audioSession.type = 'auto' }, 1500)
}
export const wake = () => context?.resume()

const heard = e => e?.name === 'NotAllowedError' ? 'Raptra may not use the microphone. Allow it when the phone asks, or in its settings under Safari, Microphone.' : e?.name === 'NotFoundError' ? 'This device has no microphone.' : 'The microphone could not be used. Is another app using it?'

/** `piece(Int16Array)` with every 20 ms. Returns what ends it. Throws words for the user. */
export async function microphone(piece, gone) {
  const ready = open()
  let stream
  try { stream = await navigator.mediaDevices.getUserMedia({ audio: { echoCancellation: true, noiseSuppression: true, autoGainControl: true, channelCount: 1 } }) }
  catch (e) { ready.then(rest, rest); throw new Error(heard(e)) }
  const c = await ready
  await c.resume()
  const from = c.createMediaStreamSource(stream), node = new AudioWorkletNode(c, 'mic', { channelCount: 1, channelCountMode: 'explicit' }), mute = c.createGain()
  mute.gain.value = 0
  // Safari only runs what leads to the loudspeaker.
  from.connect(node).connect(mute).connect(c.destination)
  let over = false
  node.port.onmessage = e => { if (!over) piece(e.data) }
  for (const t of stream.getTracks()) t.onended = () => { if (!over) gone?.(heard()) }
  return () => { if (over) return; over = true; node.port.onmessage = null; from.disconnect(); node.disconnect(); for (const t of stream.getTracks()) t.stop(); if (!speakers) rest() }
}

let speakers = 0
/** The voice of the Live model. `tell({loud, talks})` fifty times a second. */
export async function loudspeaker(tell) {
  speakers++
  const c = await open(), node = new AudioWorkletNode(c, 'voice', { numberOfInputs: 0, outputChannelCount: [1] })
  node.connect(c.destination)
  node.port.onmessage = e => tell(e.data)
  return {
    add: pcm => node.port.postMessage(pcm), hush: () => node.port.postMessage('hush'), volume: x => node.port.postMessage(x),
    end: () => { node.port.onmessage = null; node.disconnect(); if (!--speakers) rest() },
  }
}

/** Two short tones: somebody has to answer. */
export async function chime() {
  const c = await open(), t = c.currentTime
  for (const [at, f] of [[0, 660], [0.16, 990]]) {
    const o = c.createOscillator(), g = c.createGain()
    o.frequency.value = f
    g.gain.setValueAtTime(0, t + at); g.gain.linearRampToValueAtTime(0.18, t + at + 0.02); g.gain.exponentialRampToValueAtTime(0.001, t + at + 0.22)
    o.connect(g).connect(c.destination); o.start(t + at); o.stop(t + at + 0.24)
  }
  if (!speakers) rest()
}
