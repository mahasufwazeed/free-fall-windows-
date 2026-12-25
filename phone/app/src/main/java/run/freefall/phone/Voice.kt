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
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import java.util.Locale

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
    /** Opened after a question, not by a finger. Then silence is no problem. */
    var auto by mutableStateOf(false)
        private set

    private var again: (() -> Unit)? = null

    fun start(language: String, auto: Boolean = false) = start(language, auto, false)
    private fun start(language: String, auto: Boolean, second: Boolean) {
        this.auto = auto
        // The service gives up after some five seconds. Who was asked something may want to think a little longer.
        again = if (auto && !second) ({ start(language, true, true) }) else null
        problem = null
        words = ""
        if (!SpeechRecognizer.isRecognitionAvailable(context)) { if (!auto) problem = "This phone has no speech service. Install or switch on “Speech Services by Google”, or type instead."; return }
        speech?.destroy()
        stopped = false
        speech = SpeechRecognizer.createSpeechRecognizer(context).also {
            it.setRecognitionListener(this)
            it.startListening(wish(language))
        }
        on = true
        began = now()
        newsAt = began
        stoppedAt = 0
        main.removeCallbacks(tick)
        main.postDelayed(tick, 500)
        Talk.quiet()
        Talk.hearing = true
    }

    private fun now() = SystemClock.elapsedRealtime()

    /** The service should notice the end of a sentence itself. In a loud place some never do, and some never answer. */
    private val tick = object : Runnable {
        override fun run() {
            if (!on) return
            val t = now()
            if (stoppedAt > 0) { if (t - stoppedAt > 6000) { val had = words; cancel(); if (had.isBlank()) nothing() else done(had, false); return } }
            else if (t - began > 60_000 || t - newsAt > (if (words.isNotEmpty()) 3500 else if (auto) 7000 else 12_000)) stop()
            main.postDelayed(this, 500)
        }
    }

    /** The user is done talking. */
    fun stop() { stopped = true; if (stoppedAt == 0L) stoppedAt = now(); level = 0f; speech?.stopListening() }
    fun cancel() { on = false; Talk.hearing = false; level = 0f; main.removeCallbacks(tick); speech?.destroy(); speech = null }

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
        if (text.isBlank()) nothing() else done(Replies.heard(text), sure <= 0f || sure >= 0.4f)
    }
    override fun onError(e: Int) {
        val had = words
        cancel()
        if (had.isNotBlank() && e in listOf(SpeechRecognizer.ERROR_NO_MATCH, SpeechRecognizer.ERROR_SPEECH_TIMEOUT, SpeechRecognizer.ERROR_CLIENT)) { done(had, false); return }
        if (auto) { if (e == SpeechRecognizer.ERROR_NO_MATCH || e == SpeechRecognizer.ERROR_SPEECH_TIMEOUT) again?.invoke(); return }
        problem = when (e) {
            SpeechRecognizer.ERROR_NO_MATCH, SpeechRecognizer.ERROR_SPEECH_TIMEOUT -> NOTHING
            SpeechRecognizer.ERROR_NETWORK, SpeechRecognizer.ERROR_NETWORK_TIMEOUT, SpeechRecognizer.ERROR_SERVER, 11 -> "The phone's speech service needs the internet for this language."
            SpeechRecognizer.ERROR_INSUFFICIENT_PERMISSIONS -> "The phone's speech service may not use the microphone. Allow it in the settings of Android."
            12, 13 -> "The phone's speech service does not have this language yet. Download it in the settings of Android, or choose another one."
            SpeechRecognizer.ERROR_RECOGNIZER_BUSY, 10 -> "The speech service is busy. Try again in a moment."
            else -> if (stopped) NOTHING else "The microphone could not be used."
        }
    }
    private fun nothing() { if (!auto) problem = NOTHING }
    override fun onRmsChanged(db: Float) { level = ((db + 2) / 12).coerceIn(0f, 1f) }
    override fun onReadyForSpeech(b: Bundle?) {}
    override fun onBeginningOfSpeech() {}
    override fun onBufferReceived(b: ByteArray?) {}
    override fun onEndOfSpeech() { level = 0f }
    override fun onEvent(t: Int, b: Bundle?) {}

    companion object {
        fun wish(language: String) = Intent(RecognizerIntent.ACTION_RECOGNIZE_SPEECH).apply {
            putExtra(RecognizerIntent.EXTRA_LANGUAGE_MODEL, RecognizerIntent.LANGUAGE_MODEL_FREE_FORM)
            putExtra(RecognizerIntent.EXTRA_PARTIAL_RESULTS, true)
            putExtra(RecognizerIntent.EXTRA_MAX_RESULTS, 1)
            val tag = language.ifEmpty { Locale.getDefault().toLanguageTag() }
            putExtra(RecognizerIntent.EXTRA_LANGUAGE, tag)
            putExtra(RecognizerIntent.EXTRA_LANGUAGE_PREFERENCE, tag)
            // What is often said to Freefall. The service then prefers "click save" to "big safe".
            if (Build.VERSION.SDK_INT >= 33 && tag.startsWith("en")) putStringArrayListExtra(RecognizerIntent.EXTRA_BIASING_STRINGS, ArrayList(OFTEN))
        }
        private val OFTEN = listOf("click save", "click", "click OK", "click cancel", "click send", "double click", "press enter", "press escape", "type", "scroll down", "scroll up", "open Chrome", "open Notepad", "open YouTube",
            "switch to", "close this window", "minimise this window", "new tab", "next tab", "close tab", "go back", "refresh", "select all", "copy", "paste", "undo", "volume", "mute", "pause", "next song", "brightness",
            "take a screenshot", "lock the screen", "do it now", "yes", "no", "stop", "Freefall", "WhatsApp", "Outlook", "Excel")
        const val NOTHING = "I could not hear that. Try again."
    }
}
