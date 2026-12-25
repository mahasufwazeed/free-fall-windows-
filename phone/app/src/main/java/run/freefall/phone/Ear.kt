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
import java.util.Locale
import java.util.concurrent.LinkedBlockingQueue
import kotlin.concurrent.thread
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

/**
 * Listens for as long as the user wants. Only when somebody talks does that sentence go to the phone's speech service,
 * from the word before it began. Silence stays here, and there is no beep every few seconds.
 */
@RequiresApi(33)
class Ear(private val context: Context, private val told: Told) {
    interface Told {
        fun words(now: String)
        fun said(text: String, sure: Boolean)
        /** Somebody talked, and it could not be written down. `fatal`: this phone cannot do it this way. */
        fun not(why: Int, fatal: Boolean)
    }
    private val main = Handler(Looper.getMainLooper())
    @Volatile private var run = 0
    private var speech: SpeechRecognizer? = null
    private var worked = false
    private var failed = 0
    private var turns = 0
    var on by mutableStateOf(false)
        private set
    var level by mutableFloatStateOf(0f)
        private set
    /** A sentence is being said or written down. */
    var busy by mutableStateOf(false)
        private set

    @SuppressLint("MissingPermission")
    fun start(language: String) {
        if (on) return
        on = true
        val mine = ++run
        val pieces = LinkedBlockingQueue<ShortArray>()
        thread(name = "ear", isDaemon = true) {
            val rec = try { AudioRecord(MediaRecorder.AudioSource.VOICE_RECOGNITION, RATE, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT, RATE) } catch (_: RuntimeException) { null }
            if (rec?.state != AudioRecord.STATE_INITIALIZED) { rec?.release(); main.post { if (run == mine) { stop(); told.not(SpeechRecognizer.ERROR_AUDIO, false) } }; return@thread }
            try {
                rec.startRecording()
                val s = Sentence()
                val before = ArrayDeque<ShortArray>()
                var to: LinkedBlockingQueue<ShortArray>? = null
                while (run == mine) {
                    val piece = ShortArray(RATE / 50)
                    val n = rec.read(piece, 0, piece.size)
                    if (n <= 0) { main.post { if (run == mine) { stop(); told.not(SpeechRecognizer.ERROR_AUDIO, false) } }; break }
                    val now = s.hear(piece, n)
                    val l = s.level
                    main.post { if (run == mine) level = l }
                    if (to == null) { before.addLast(piece); if (before.size > 40) before.removeFirst() } else to.put(piece)
                    if (now == Sentence.Now.Begins) { val q = LinkedBlockingQueue<ShortArray>(before); before.clear(); to = q; main.post { if (run == mine) write(q, language, mine) } }
                    if (now == Sentence.Now.Ends) { to?.put(END); to = null }
                }
                to?.put(END)
            } catch (e: RuntimeException) { Log.w("Freefall", "ear", e) } finally { try { rec.stop() } catch (_: RuntimeException) { }; rec.release() }
        }
    }
    fun stop() { run++; on = false; level = 0f; busy = false; speech?.destroy(); speech = null }

    private fun write(from: LinkedBlockingQueue<ShortArray>, language: String, mine: Int) {
        if (busy) { speech?.destroy(); told.words("") } // the sentence before is not written down yet, and the newer one counts
        val turn = ++turns
        busy = true
        val (read, out) = ParcelFileDescriptor.createPipe()
        thread(name = "ear out", isDaemon = true) {
            try {
                ParcelFileDescriptor.AutoCloseOutputStream(out).use { o ->
                    while (run == mine) {
                        val p = from.take()
                        if (p === END) break
                        val b = ByteArray(p.size * 2)
                        for (i in p.indices) { b[2 * i] = p[i].toByte(); b[2 * i + 1] = (p[i].toInt() shr 8).toByte() }
                        o.write(b)
                    }
                }
            } catch (_: IOException) { } // the service heard enough
        }
        speech?.destroy()
        speech = SpeechRecognizer.createSpeechRecognizer(context).also {
            it.setRecognitionListener(Written(mine, turn))
            it.startListening(Voice.wish(language).apply {
                putExtra(RecognizerIntent.EXTRA_AUDIO_SOURCE, read)
                putExtra(RecognizerIntent.EXTRA_AUDIO_SOURCE_CHANNEL_COUNT, 1)
                putExtra(RecognizerIntent.EXTRA_AUDIO_SOURCE_ENCODING, AudioFormat.ENCODING_PCM_16BIT)
                putExtra(RecognizerIntent.EXTRA_AUDIO_SOURCE_SAMPLING_RATE, RATE)
            })
        }
        main.postDelayed({ try { read.close() } catch (_: IOException) { } }, 2000) // the service has its own copy
        main.postDelayed({ if (run == mine && busy && turn == turns) { busy = false; speech?.destroy(); speech = null; miss(SpeechRecognizer.ERROR_SPEECH_TIMEOUT) } }, 28_000)
    }
    private fun miss(e: Int) { if (!worked) failed++; told.not(e, !worked && failed >= 3) }

    private inner class Written(val mine: Int, val turn: Int) : RecognitionListener {
        private val now get() = run == mine && turn == turns
        private var had = ""
        private fun first(b: Bundle?) = b?.getStringArrayList(SpeechRecognizer.RESULTS_RECOGNITION)?.firstOrNull().orEmpty()
        override fun onPartialResults(b: Bundle?) { if (now) first(b).takeIf { it.isNotBlank() }?.let { had = it; told.words(it) } }
        override fun onResults(b: Bundle?) {
            if (!now) return
            busy = false
            val text = first(b).ifBlank { had }
            val sure = b?.getFloatArray(SpeechRecognizer.CONFIDENCE_SCORES)?.firstOrNull() ?: -1f
            if (text.isBlank()) { miss(SpeechRecognizer.ERROR_NO_MATCH); return }
            worked = true
            told.said(Replies.heard(text), sure <= 0f || sure >= 0.4f)
        }
        override fun onError(e: Int) {
            if (!now) return
            busy = false
            Log.i("Freefall", "ear: $e")
            if (had.isNotBlank()) { worked = true; told.said(Replies.heard(had), false) } else miss(e)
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
        private val END = ShortArray(0)
    }
}
