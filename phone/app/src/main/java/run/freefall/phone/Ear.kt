package run.freefall.phone

import android.annotation.SuppressLint
import android.content.Context
import android.content.Intent
import android.media.AudioFormat
import android.media.AudioRecord
import android.media.MediaRecorder
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.os.ParcelFileDescriptor
import android.speech.RecognitionListener
import android.speech.RecognizerIntent
import android.speech.SpeechRecognizer
import android.util.Log
import androidx.annotation.RequiresApi
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import java.io.IOException
import java.util.concurrent.locks.ReentrantLock
import kotlin.concurrent.thread
import kotlin.concurrent.withLock
import kotlin.math.sqrt

/** Where a sentence begins and ends in 20 ms pieces of sound. Knows nothing of words. */
class Sentence {
    private var floor = 150.0
    private val loud = BooleanArray(12)
    private var at = 0
    private var quiet = 0
    private var length = 0
    private var least = Double.MAX_VALUE // of the last two seconds
    private var since = 0
    var on = false
        private set
    /** 0 to 1, for the ring around the microphone. */
    var level = 0f
        private set

    enum class Now { Silence, Begins, Goes, Ends }

    fun hear(piece: ShortArray, n: Int = piece.size): Now {
        var sum = 0.0
        for (i in 0 until n) sum += piece[i].toDouble() * piece[i]
        val strong = sqrt(sum / maxOf(1, n))
        // The room: falls at once, rises slowly, and hardly at all while somebody talks.
        floor = if (strong < floor) floor * 0.9 + strong * 0.1 else floor * (if (on) 1.0005 else 1.006)
        // Speech has a gap at least every second. What has none for two is a fan or a motor: it belongs to the room.
        least = minOf(least, strong)
        if (++since >= 100) { if (least > floor * 1.8) floor = least; least = Double.MAX_VALUE; since = 0 }
        floor = floor.coerceIn(20.0, 2500.0)
        val talks = strong > maxOf(floor * (if (on) 2.0 else 3.0), if (on) 150.0 else 220.0)
        level = if (talks) (strong / 6000).toFloat().coerceIn(0.1f, 1f) else 0f
        loud[at] = talks
        at = (at + 1) % loud.size
        if (!on) {
            if (loud.count { it } < 6) return Now.Silence
            on = true; quiet = 0; length = 0
            return Now.Begins
        }
        length++
        quiet = if (talks) 0 else quiet + 1
        if (quiet < 45 && length < 1000) return Now.Goes // 0.9 s of silence, or 20 s of talk
        reset()
        return Now.Ends
    }
    fun reset() { on = false; loud.fill(false); quiet = 0; length = 0; level = 0f }
}

/** One sentence while it is being said. It can be read again from the beginning: the speech service does not always answer the first time. */
class Said(before: Collection<ShortArray>) {
    private val pieces = ArrayList(before)
    private var over = false
    private val lock = ReentrantLock()
    private val more = lock.newCondition()
    fun add(p: ShortArray) = lock.withLock { pieces.add(p); more.signalAll() }
    fun end() = lock.withLock { over = true; more.signalAll() }
    /** Waits for piece `i`. Null: the sentence is over. */
    val whole get() = lock.withLock { over }
    fun piece(i: Int): ShortArray? = lock.withLock { while (i >= pieces.size && !over) more.await(); pieces.getOrNull(i) }
}

/**
 * Listens for as long as the user wants. Only when somebody talks does that sentence go to the phone's speech service,
 * from the word before it began. Silence stays here, and there is no beep every few seconds.
 *
 * Who speaks two languages is listened to in both at the same time: the one that makes sense counts (Tongue.pick). The
 * service takes two at once; a third gets the recording afterwards, unless one of the two surely fits.
 */
@RequiresApi(33)
class Ear(private val context: Context, private val told: Told) {
    interface Told {
        fun words(now: String)
        fun said(text: String, sure: Boolean, lang: String)
        /** Somebody talked, and it could not be written down. `fatal`: this phone cannot do it this way. */
        fun not(why: Int, fatal: Boolean)
        /** The speech service does not have this language. */
        fun lacks(tag: String)
    }
    private val main = Handler(Looper.getMainLooper())
    @Volatile private var run = 0
    @Volatile private var wrap = false
    /** One for each language, and used again: right after one is thrown away the service refuses the next one. */
    private val services = mutableMapOf<String, SpeechRecognizer>()
    @Volatile private var turn: Turn? = null
    private var worked = false
    private var failed = 0
    var on by mutableStateOf(false)
        private set
    var level by mutableFloatStateOf(0f)
        private set
    /** A sentence is being said or written down. */
    var busy by mutableStateOf(false)
        private set

    /**
     * `once`: one sentence, then the microphone closes. `open`: it is open already, since the name was heard, and what was
     * said after the name belongs to the sentence. `tone`: called when nothing followed the name, so the user waits for a sign.
     */
    @SuppressLint("MissingPermission")
    fun start(languages: List<String>, once: Boolean = false, open: Open? = null, tone: (() -> Unit)? = null) {
        if (on) return
        on = true
        wrap = false
        val mine = ++run
        thread(name = "ear", isDaemon = true) {
            val rec = open?.rec ?: try { AudioRecord(MediaRecorder.AudioSource.VOICE_RECOGNITION, RATE, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT, RATE) } catch (_: RuntimeException) { null }
            if (rec?.state != AudioRecord.STATE_INITIALIZED) { rec?.release(); main.post { if (run == mine) { stop(); told.not(SpeechRecognizer.ERROR_AUDIO, false) } }; return@thread }
            var to: Said? = null
            var began = false
            try {
                if (open == null) rec.startRecording()
                val s = Sentence()
                val before = ArrayDeque<ShortArray>()
                val had = ArrayDeque(open?.since.orEmpty())
                var count = 0
                var deaf = 0
                var sign = tone
                while (run == mine && !wrap) {
                    val piece = had.removeFirstOrNull() ?: ShortArray(RATE / 50)
                    val n = if (count++ < (open?.since?.size ?: 0)) piece.size else rec.read(piece, 0, piece.size)
                    if (n <= 0) { main.post { if (run == mine) { stop(); told.not(SpeechRecognizer.ERROR_AUDIO, false) } }; break }
                    // Half a second of silence after the name: the tone. The phone hears it too, and it is nobody's voice.
                    if (sign != null && !began && had.isEmpty() && count > 25 && s.level == 0f) { val t = sign; sign = null; deaf = 25; main.post { if (run == mine) t() } }
                    val now = if (deaf > 0) { deaf--; s.hear(SILENCE) } else s.hear(piece, n)
                    val l = s.level
                    main.post { if (run == mine) level = l }
                    val saying = to
                    if (saying == null) { before.addLast(piece); if (before.size > 40) before.removeFirst() } else saying.add(piece)
                    // Right after the name: 0.7 s of silence first, or the speech service often swallows the first word.
                    if (now == Sentence.Now.Begins) { val q = Said(if (open == null) before else List(35) { SILENCE } + before); before.clear(); to = q; began = true; main.post { if (run == mine) write(q, languages) } }
                    if (now == Sentence.Now.Ends) { to?.end(); to = null; if (once) break }
                }
            } catch (e: RuntimeException) { Log.w("Freefall", "ear", e) } finally { to?.end(); try { rec.stop() } catch (_: RuntimeException) { }; rec.release() }
            main.post { if (run == mine) { level = 0f; if (wrap && !began) { stop(); told.not(SpeechRecognizer.ERROR_SPEECH_TIMEOUT, false) } } }
        }
    }
    /** The user is done talking: what was said until now is the sentence. */
    fun finish() { wrap = true }
    fun stop() {
        run++; on = false; level = 0f; busy = false
        if (turn != null) { turn = null; services.values.forEach { it.cancel() } }
    }
    /** For good. */
    fun close() { stop(); services.values.forEach { it.destroy() }; services.clear() }

    private fun write(from: Said, languages: List<String>) {
        if (turn != null) { services.values.forEach { it.cancel() }; told.words("") } // the sentence before is not written down yet, and the newer one counts
        busy = true
        val t = Turn(from, languages)
        turn = t // first this: the threads that carry the sound look whether it is still their turn
        t.begin()
    }
    private fun miss(e: Int) { if (!worked) failed++; told.not(e, !worked && failed >= 3) }

    /** One sentence, and what each language makes of it. */
    private inner class Turn(val from: Said, languages: List<String>) {
        private val all = languages.take(2).map { One(this, it) }.toMutableList()
        private val rest = ArrayDeque(languages.drop(2))
        private var firstAt = 0L
        val now get() = turn === this
        fun begin() { all.toList().forEach { it.begin() }; main.postDelayed({ if (now) decide() }, 28_000) }
        private fun heard() = all.map { Heard(it.tag, it.had, it.sure) }
        fun words() { Tongue.pick(heard())?.let { told.words(it.best.text) } }
        fun ended() {
            if (all.all { it.over }) decide()
            else if (firstAt == 0L) { firstAt = 1; wait(0) }
        }
        /** One language is ready. The other gets a moment more, counted from the end of the sentence. */
        private fun wait(ms: Int) { if (now && all.any { !it.over }) if (ms >= 1500 && all.any { it.over && it.had.isNotBlank() }) decide() else main.postDelayed({ wait(if (from.whole) ms + 100 else 0) }, 100) }
        private fun decide() {
            if (!now) return
            val it = Tongue.pick(heard())
            if (rest.isNotEmpty() && it?.settled != true) { all.forEach { x -> x.over = true }; firstAt = 0; all += One(this, rest.removeFirst()).also { x -> x.begin() }; return }
            if (all.any { x -> !x.over }) services.values.forEach { x -> x.cancel() }
            turn = null
            busy = false
            if (it == null) {
                val errors = all.map { x -> x.error }
                miss(errors.firstOrNull { e -> e in PASSING } ?: errors.firstOrNull { e -> e !in LACKS && e != 0 } ?: errors.firstOrNull { e -> e != 0 } ?: SpeechRecognizer.ERROR_NO_MATCH)
                return
            }
            worked = true
            told.said(Replies.heard(it.best.text), it.sure, Tongue.spoken(it.best))
        }
    }

    /** One language listens to one sentence. */
    private inner class One(val turn: Turn, val tag: String) : RecognitionListener {
        var had = ""
        var sure = -1f
        var error = 0
        @Volatile var over = false
        private var again = false
        private val now get() = turn.now && !over

        fun begin() {
            val (read, out) = ParcelFileDescriptor.createPipe()
            thread(name = "ear out", isDaemon = true) {
                try {
                    ParcelFileDescriptor.AutoCloseOutputStream(out).use { o ->
                        var i = 0
                        while (now) {
                            val p = turn.from.piece(i++) ?: break
                            val b = ByteArray(p.size * 2)
                            for (k in p.indices) { b[2 * k] = p[k].toByte(); b[2 * k + 1] = (p[k].toInt() shr 8).toByte() }
                            o.write(b)
                        }
                    }
                } catch (_: IOException) { } // the service heard enough
            }
            services.getOrPut(tag) { SpeechRecognizer.createSpeechRecognizer(context) }.let {
                it.setRecognitionListener(this)
                it.startListening(Voice.wish(tag).apply {
                    putExtra(RecognizerIntent.EXTRA_AUDIO_SOURCE, read)
                    putExtra(RecognizerIntent.EXTRA_AUDIO_SOURCE_CHANNEL_COUNT, 1)
                    putExtra(RecognizerIntent.EXTRA_AUDIO_SOURCE_ENCODING, AudioFormat.ENCODING_PCM_16BIT)
                    putExtra(RecognizerIntent.EXTRA_AUDIO_SOURCE_SAMPLING_RATE, RATE)
                })
            }
            main.postDelayed({ try { read.close() } catch (_: IOException) { } }, 2000) // the service has its own copy
        }
        /** How sure the service is often stands only beside the last words on the way, not beside the result. */
        private fun take(b: Bundle?) {
            b?.getStringArrayList(SpeechRecognizer.RESULTS_RECOGNITION)?.firstOrNull()?.takeIf { it.isNotBlank() }?.let { had = it } ?: return
            b.getFloatArray(SpeechRecognizer.CONFIDENCE_SCORES)?.firstOrNull()?.takeIf { it > 0f }?.let { sure = it }
        }
        override fun onPartialResults(b: Bundle?) { if (now) { take(b); turn.words() } }
        override fun onResults(b: Bundle?) { if (now) { take(b); over = true; if (had.isBlank()) error = SpeechRecognizer.ERROR_NO_MATCH; turn.ended() } }
        override fun onError(e: Int) {
            if (!now) return
            Log.i("Freefall", "ear: $tag $e")
            if (had.isBlank() && !again && (e in PASSING || e in LACKS)) {
                again = true
                services.remove(tag)?.destroy()
                main.postDelayed({ if (now) begin() }, 350)
                return
            }
            over = true
            error = e
            if (e in LACKS) told.lacks(tag)
            // What was heard until then may be only half of it.
            if (had.isNotBlank() && e in PASSING) sure = 0.1f
            turn.ended()
        }
        override fun onRmsChanged(db: Float) {}
        override fun onReadyForSpeech(b: Bundle?) {}
        override fun onBeginningOfSpeech() {}
        override fun onBufferReceived(b: ByteArray?) {}
        override fun onEndOfSpeech() {}
        override fun onEvent(t: Int, b: Bundle?) {}
    }

    companion object {
        private const val RATE = 16_000
        private val SILENCE = ShortArray(RATE / 50)
        /** The service was not ready, or its line broke. The sentence itself is fine. */
        val PASSING = listOf(SpeechRecognizer.ERROR_NETWORK_TIMEOUT, SpeechRecognizer.ERROR_NETWORK, SpeechRecognizer.ERROR_SERVER, SpeechRecognizer.ERROR_CLIENT, SpeechRecognizer.ERROR_RECOGNIZER_BUSY, 10, 11)
        /** Not this language. Sometimes it says so by mistake, so it is asked twice. */
        val LACKS = listOf(12, 13)
    }
}
