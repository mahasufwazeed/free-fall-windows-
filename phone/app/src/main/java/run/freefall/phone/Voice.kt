package run.freefall.phone

import android.content.Context
import android.content.Intent
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import android.speech.RecognitionListener
import android.speech.RecognizerIntent
import android.speech.SpeechRecognizer
import android.speech.tts.TextToSpeech
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import java.util.Locale
import kotlinx.serialization.json.JsonObject

/** Writes down what is said, with the phone's own speech service. */
class Voice(private val context: Context, private val done: (text: String, sure: Boolean) -> Unit) : RecognitionListener {
    private var speech: SpeechRecognizer? = null
    private var stopped = false
    private val main = Handler(Looper.getMainLooper())
    private var began = 0L
    private var newsAt = 0L
    private var stoppedAt = 0L
    var on by mutableStateOf(false)
        private set
    var words by mutableStateOf("")
        private set
    var level by mutableFloatStateOf(0f)
        private set
    var problem by mutableStateOf<String?>(null)

    fun start(language: String) {
        problem = null
        words = ""
        if (!SpeechRecognizer.isRecognitionAvailable(context)) { problem = "This phone has no speech service. Install or switch on “Speech Services by Google”, or type instead."; return }
        speech?.destroy()
        stopped = false
        speech = SpeechRecognizer.createSpeechRecognizer(context).also {
            it.setRecognitionListener(this)
            it.startListening(Intent(RecognizerIntent.ACTION_RECOGNIZE_SPEECH).apply {
                putExtra(RecognizerIntent.EXTRA_LANGUAGE_MODEL, RecognizerIntent.LANGUAGE_MODEL_FREE_FORM)
                putExtra(RecognizerIntent.EXTRA_PARTIAL_RESULTS, true)
                putExtra(RecognizerIntent.EXTRA_MAX_RESULTS, 1)
                val tag = language.ifEmpty { Locale.getDefault().toLanguageTag() }
                putExtra(RecognizerIntent.EXTRA_LANGUAGE, tag)
                putExtra(RecognizerIntent.EXTRA_LANGUAGE_PREFERENCE, tag)
                // What is often said to Freefall. The service then prefers "click save" to "big safe".
                if (Build.VERSION.SDK_INT >= 33 && tag.startsWith("en")) putStringArrayListExtra(RecognizerIntent.EXTRA_BIASING_STRINGS, ArrayList(OFTEN))
            })
        }
        on = true
        began = now()
        newsAt = began
        stoppedAt = 0
        main.removeCallbacks(tick)
        main.postDelayed(tick, 500)
        Aloud.quiet()
    }

    private fun now() = SystemClock.elapsedRealtime()

    /** The service should notice the end of a sentence itself. In a loud place some never do, and some never answer. */
    private val tick = object : Runnable {
        override fun run() {
            if (!on) return
            val t = now()
            if (stoppedAt > 0) { if (t - stoppedAt > 6000) { val had = words; cancel(); if (had.isBlank()) problem = NOTHING else done(had, false); return } }
            else if (t - began > 60_000 || t - newsAt > (if (words.isEmpty()) 12_000 else 3500)) stop()
            main.postDelayed(this, 500)
        }
    }

    /** The user is done talking. */
    fun stop() { stopped = true; if (stoppedAt == 0L) stoppedAt = now(); level = 0f; speech?.stopListening() }
    fun cancel() { on = false; level = 0f; main.removeCallbacks(tick); speech?.destroy(); speech = null }

    override fun onPartialResults(b: Bundle?) {
        val now = b?.getStringArrayList(SpeechRecognizer.RESULTS_RECOGNITION)?.firstOrNull()?.takeIf { it.isNotBlank() } ?: return
        if (now != words) newsAt = now()
        words = now
    }
    override fun onResults(b: Bundle?) {
        val text = b?.getStringArrayList(SpeechRecognizer.RESULTS_RECOGNITION)?.firstOrNull().orEmpty()
        val sure = b?.getFloatArray(SpeechRecognizer.CONFIDENCE_SCORES)?.firstOrNull() ?: -1f
        cancel()
        // 0 and less mean "not known" here.
        if (text.isBlank()) problem = NOTHING else done(text, sure <= 0f || sure >= 0.4f)
    }
    override fun onError(e: Int) {
        val had = words
        cancel()
        if (had.isNotBlank() && e in listOf(SpeechRecognizer.ERROR_NO_MATCH, SpeechRecognizer.ERROR_SPEECH_TIMEOUT, SpeechRecognizer.ERROR_CLIENT)) { done(had, false); return }
        problem = when (e) {
            SpeechRecognizer.ERROR_NO_MATCH, SpeechRecognizer.ERROR_SPEECH_TIMEOUT -> NOTHING
            SpeechRecognizer.ERROR_NETWORK, SpeechRecognizer.ERROR_NETWORK_TIMEOUT, SpeechRecognizer.ERROR_SERVER, 11 -> "The phone's speech service needs the internet for this language."
            SpeechRecognizer.ERROR_INSUFFICIENT_PERMISSIONS -> "The phone's speech service may not use the microphone. Allow it in the settings of Android."
            12, 13 -> "The phone's speech service does not have this language yet. Download it in the settings of Android, or choose another one."
            SpeechRecognizer.ERROR_RECOGNIZER_BUSY, 10 -> "The speech service is busy. Try again in a moment."
            else -> if (stopped) NOTHING else "The microphone could not be used."
        }
    }
    override fun onRmsChanged(db: Float) { level = ((db + 2) / 12).coerceIn(0f, 1f) }
    override fun onReadyForSpeech(b: Bundle?) {}
    override fun onBeginningOfSpeech() {}
    override fun onBufferReceived(b: ByteArray?) {}
    override fun onEndOfSpeech() { level = 0f }
    override fun onEvent(t: Int, b: Bundle?) {}

    private companion object {
        val OFTEN = listOf("click save", "click", "click OK", "click cancel", "click send", "double click", "press enter", "press escape", "type", "scroll down", "scroll up", "open Chrome", "open Notepad", "open YouTube",
            "switch to", "close this window", "minimise this window", "new tab", "next tab", "close tab", "go back", "refresh", "select all", "copy", "paste", "undo", "volume", "mute", "pause", "next song", "brightness",
            "take a screenshot", "lock the screen", "do it now", "yes", "no", "stop", "Freefall", "WhatsApp", "Outlook", "Excel")
        const val NOTHING = "I could not hear that. Try again."
    }
}

/** Reads the answer aloud, in English, when the user wants that. */
object Aloud {
    private var tts: TextToSpeech? = null
    private var said = ""
    private var ready = false

    fun look(app: App, state: JsonObject) {
        val words = state.part("question")?.text("ask") ?: if (state.on("busy")) return else state.text("asks").ifEmpty { state.text("answer") }
        val key = (state.part("task")?.text("id") ?: "") + words
        if (words.isEmpty() || key == said) return
        val first = said.isEmpty()
        said = key
        // What was there before the app was opened is old news.
        if (first && !Watch.on || !app.store.aloud) return
        val t = tts
        if (t != null && ready) { say(words); return }
        tts = TextToSpeech(app) { ok -> ready = ok == TextToSpeech.SUCCESS; if (ready) { tts?.language = Locale.US; say(words) } }
    }
    private fun say(words: String) { tts?.speak(words.take(TextToSpeech.getMaxSpeechInputLength() - 1), TextToSpeech.QUEUE_FLUSH, null, "answer") }
    fun quiet() { if (ready) tts?.stop() }
}
