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
import androidx.annotation.RequiresApi
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue

/**
 * Writes down one sentence, with the phone's own speech service. Several languages at once need Android 13 (Ear.kt); before
 * that, and where the service wants the microphone for itself, it is one at a time: the first in the list.
 */
class Voice(private val context: Context, 
    /** It opened by itself and closed without a word: null when nobody spoke, else what went wrong. */
    private val none: (String?) -> Unit = {}, private val done: (text: String, sure: Boolean, lang: String) -> Unit) : RecognitionListener {
    private var ear: Ear? = null
    private var tag = "en-IN"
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
    private var level0 by mutableFloatStateOf(0f)
    val level get() = ear?.level?.takeIf { it > 0f } ?: level0
    var problem by mutableStateOf<String?>(null)
    /** Opened after a question, not by a finger. Then silence is no problem. */
    var auto by mutableStateOf(false)
        private set

    private var again: (() -> Unit)? = null

    var brief = false
        private set
    /** `brief`: only a moment, for somebody who may want to go on. `open`: the microphone, since the name was heard. */
    fun start(languages: List<String>, auto: Boolean = false, brief: Boolean = false, open: Open? = null) { this.brief = brief; start(languages, auto, brief, open, auto && !brief && Hey.called) }
    private fun start(languages: List<String>, auto: Boolean, second: Boolean, open: Open? = null, tone: Boolean = false) {
        this.auto = auto
        // The service gives up after some five seconds. Who was asked something may want to think a little longer.
        again = if (auto && !second) ({ start(languages, true, true) }) else null
        problem = null
        words = ""
        if (!SpeechRecognizer.isRecognitionAvailable(context)) { if (!auto) problem = "This phone has no speech service. Install or switch on “Speech Services by Google”, or type instead."; Hey.shut(open); return }
        speech?.destroy()
        speech = null
        stopped = false
        tag = languages.first()
        on = true
        began = now()
        newsAt = began
        stoppedAt = 0
        if (many && Build.VERSION.SDK_INT >= 33) (ear ?: Ear(context, told(languages)).also { ear = it }).let { it.stop(); it.start(languages, true, open, if (tone) ({ Chime.go() }) else null) }
        else if (open != null) { // the service opens the microphone itself, so this one has to go first
            Hey.shut(open)
            Chime.go()
            main.postDelayed({ if (on && speech == null) speech = SpeechRecognizer.createSpeechRecognizer(context).also { it.setRecognitionListener(this); it.startListening(wish(tag)) } }, Chime.MS + 80L)
        }
        else speech = SpeechRecognizer.createSpeechRecognizer(context).also {
            it.setRecognitionListener(this)
            it.startListening(wish(tag))
        }
        main.removeCallbacks(tick)
        main.postDelayed(tick, 500)
        Talk.quiet()
        Talk.hearing = true
    }

    private fun now() = SystemClock.elapsedRealtime()

    @RequiresApi(33)
    private fun told(languages: List<String>) = object : Ear.Told {
        override fun words(now: String) { if (on) { if (now != words) newsAt = now(); words = now } }
        override fun said(text: String, sure: Boolean, lang: String) { if (on) { cancel(); done(text, sure, lang) } }
        override fun lacks(tag: String) { problem = lacking(tag) }
        override fun not(why: Int, fatal: Boolean) {
            if (!on) return
            val auto = auto
            // This phone's speech service wants the microphone for itself.
            if (fatal) { many = false; ear?.close(); ear = null; start(languages, auto) } else onError(why)
        }
    }

    /** The service should notice the end of a sentence itself. In a loud place some never do, and some never answer. */
    private val tick = object : Runnable {
        override fun run() {
            if (!on) return
            val t = now()
            if (stoppedAt > 0) { if (t - stoppedAt > 6000) { val had = words; cancel(); if (had.isBlank()) nothing() else done(had, false, Tongue.of(had, Tongue.code(tag))); return } }
            // The ear knows itself where a sentence ends. Only when nobody says anything it does not wait for ever.
            else if (ear?.busy == true) newsAt = t
            else if (t - began > 60_000 || t - newsAt > (if (words.isNotEmpty()) 3500 else if (auto && brief) 6000 else if (auto) 9000 else 12_000)) stop()
            main.postDelayed(this, 500)
        }
    }

    /** The user is done talking. */
    fun stop() { stopped = true; if (stoppedAt == 0L) stoppedAt = now(); level0 = 0f; ear?.finish(); speech?.stopListening() }
    fun cancel() { on = false; Talk.hearing = false; level0 = 0f; main.removeCallbacks(tick); ear?.stop(); speech?.destroy(); speech = null }
    /** For good. */
    fun close() { cancel(); ear?.close(); ear = null }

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
        if (text.isBlank()) nothing() else done(Replies.heard(text), sure <= 0f || sure >= 0.4f, Tongue.spoken(Heard(tag, text, sure)))
    }
    override fun onError(e: Int) {
        val had = words
        cancel()
        if (had.isNotBlank() && e in listOf(SpeechRecognizer.ERROR_NO_MATCH, SpeechRecognizer.ERROR_SPEECH_TIMEOUT, SpeechRecognizer.ERROR_CLIENT)) { done(had, false, Tongue.spoken(Heard(tag, had, 0f))); return }
        if (auto && (e == SpeechRecognizer.ERROR_NO_MATCH || e == SpeechRecognizer.ERROR_SPEECH_TIMEOUT)) { again?.invoke() ?: none(null); return }
        // Nobody called it. Whoever did call wants to know why nothing happens.
        if (auto && !Hey.called) return
        problem = when (e) {
            SpeechRecognizer.ERROR_NO_MATCH, SpeechRecognizer.ERROR_SPEECH_TIMEOUT -> NOTHING
            SpeechRecognizer.ERROR_NETWORK, SpeechRecognizer.ERROR_NETWORK_TIMEOUT, SpeechRecognizer.ERROR_SERVER, 11 -> "The phone's speech service needs the internet for this language."
            SpeechRecognizer.ERROR_INSUFFICIENT_PERMISSIONS -> "The phone's speech service may not use the microphone. Allow it in the settings of Android."
            12, 13 -> lacking(tag)
            SpeechRecognizer.ERROR_RECOGNIZER_BUSY, 10 -> "The speech service is busy. Try again in a moment."
            else -> if (stopped) NOTHING else "The microphone could not be used."
        }
        if (auto) none(problem)
    }
    private fun nothing() { if (auto) none(null) else problem = NOTHING }
    override fun onRmsChanged(db: Float) { level0 = ((db + 2) / 12).coerceIn(0f, 1f) }
    override fun onReadyForSpeech(b: Bundle?) {}
    override fun onBeginningOfSpeech() {}
    override fun onBufferReceived(b: ByteArray?) {}
    override fun onEndOfSpeech() { level0 = 0f }
    override fun onEvent(t: Int, b: Bundle?) {}

    companion object {
        /** Several languages at the same time. */
        var many by mutableStateOf(Build.VERSION.SDK_INT >= 33)
        fun lacking(tag: String) = "The phone's speech service does not have ${Tongue.name(Tongue.code(tag))?.english ?: "this language"} yet. Download it in the settings of Android, or choose another language."
        fun wish(language: String) = Intent(RecognizerIntent.ACTION_RECOGNIZE_SPEECH).apply {
            putExtra(RecognizerIntent.EXTRA_LANGUAGE_MODEL, RecognizerIntent.LANGUAGE_MODEL_FREE_FORM)
            putExtra(RecognizerIntent.EXTRA_PARTIAL_RESULTS, true)
            putExtra(RecognizerIntent.EXTRA_MAX_RESULTS, 1)
            putExtra(RecognizerIntent.EXTRA_LANGUAGE, language)
            putExtra(RecognizerIntent.EXTRA_LANGUAGE_PREFERENCE, language)
            // What is often said to Freefall. The service then prefers "click save" to "big safe".
            if (Build.VERSION.SDK_INT >= 33 && language.startsWith("en")) putStringArrayListExtra(RecognizerIntent.EXTRA_BIASING_STRINGS, ArrayList(OFTEN))
        }
        private val OFTEN = listOf("click save", "click", "click OK", "click cancel", "click send", "double click", "press enter", "press escape", "type", "scroll down", "scroll up", "open Chrome", "open Notepad", "open YouTube",
            "switch to", "close this window", "minimise this window", "new tab", "next tab", "close tab", "go back", "refresh", "select all", "copy", "paste", "undo", "volume", "mute", "pause", "next song", "brightness",
            "take a screenshot", "lock the screen", "do it now", "yes", "no", "stop", "Freefall", "WhatsApp", "Outlook", "Excel")
        const val NOTHING = "I could not hear that. Try again."
    }
}
