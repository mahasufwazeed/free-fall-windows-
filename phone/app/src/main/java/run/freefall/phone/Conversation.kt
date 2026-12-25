package run.freefall.phone

import android.Manifest
import android.content.Context
import android.content.pm.PackageManager
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import android.speech.SpeechRecognizer
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.core.content.ContextCompat

/** What to do with a sentence that was said while the microphone stays open. */
object Sort {
    enum class What { Send, Stop, Next, Sleep, Nothing }
    private val SLEEP = Regex("""(?i)^(please )?(stop listening|stop talking to me|go to sleep|that'?s all|that is all|good ?bye|bye( bye)?|end( the)? conversation|hang up)( now| please)?$""")
    private val STOP = Regex("""(?i)^(please )?(stop|stop it|stop that|stop now|cancel|cancel that|cancel it|abort|no|no no|wait|hold on|enough)( please)?$|^(நிறுத்து|நிறுத்துங்க|ஸ்டாப்|போதும்|வேண்டாம்|वेட்|रुको|बस|स्टॉप)$""")
    private val YES = Regex("""(?i)^(yes|yes please|yeah|yep|ok|okay|sure|do it|do it now|go ahead|please|thanks|thank you|hm+|uh|um|ah|oh)( please)?$""")
    private val OTHER = Regex("""(?i)^(no|wait|stop|actually|instead|sorry|not that|i meant?|rather)\b.*\s\S+|^(இல்ல|இல்லை|வேண்டாம்)\s.+""")

    /** "Yes" or "stop": nothing to offer again later. */
    fun small(said: String) = said.trim().trimEnd('.', '!').let { YES.matches(it) || STOP.matches(it) || SLEEP.matches(it) }

    fun of(said: String, busy: Boolean, asked: Boolean): What {
        val t = said.trim().trimEnd('.', '!', '?', ',').replace(",", "")
        return when {
            t.isEmpty() -> What.Nothing
            SLEEP.matches(t) -> What.Sleep
            asked -> What.Send // the PC knows what is a yes and what is a no
            STOP.matches(t) -> if (busy) What.Stop else What.Nothing
            YES.matches(t) -> What.Nothing // nobody asked
            busy && !OTHER.matches(t) -> What.Next
            else -> What.Send
        }
    }

    /** The microphone caught the phone's own voice: most of the words are what it just said. */
    fun echo(said: String, own: String): Boolean {
        fun words(s: String) = s.lowercase().split(Regex("""[^\p{L}\p{M}\p{N}]+""")).filter { it.isNotEmpty() }
        val a = words(said)
        val b = words(own).toSet()
        return a.size >= 3 && a.count { it in b } >= a.size * 0.8
    }
}

/**
 * Talking with the PC like on the phone: the microphone stays ready, what is said is done, the answer is spoken,
 * and it listens again. While the phone talks, it does not listen.
 */
class Conversation(private val app: App) {
    private val main = Handler(Looper.getMainLooper())
    private val own = app.applicationContext as Context
    private var ear: Ear? = null
    private var voice: Voice? = null
    private var over = false
    private var saidAt = 0L
    private var next = listOf<String>()

    /** The user wants to talk. */
    var on by mutableStateOf(false)
        private set
    /** What is being said right now, and what was said last. */
    var words by mutableStateOf("")
        private set
    var you by mutableStateOf("")
        private set
    var note by mutableStateOf<String?>(null)
        private set
    val waiting get() = next.size
    val listening get() = ear?.on == true || voice?.on == true
    val level get() = ear?.level ?: voice?.level ?: 0f

    private val told = object : Ear.Told {
        override fun words(now: String) { words = now }
        override fun said(text: String, sure: Boolean) = heard(text, sure)
        override fun not(why: Int, fatal: Boolean) {
            words = ""
            when {
                fatal && voice == null -> { ear?.stop(); ear = null; old() } // this phone's speech service wants the microphone for itself
                why == SpeechRecognizer.ERROR_AUDIO -> { note = "The microphone is used by another app."; pause(null) }
                why in listOf(SpeechRecognizer.ERROR_NETWORK, SpeechRecognizer.ERROR_NETWORK_TIMEOUT, SpeechRecognizer.ERROR_SERVER, 11) -> note = "The phone's speech service needs the internet for this language."
                why in listOf(12, 13) -> { note = "The phone's speech service does not have this language yet. Download it in the settings of Android, or choose another one."; pause(null) }
                why == SpeechRecognizer.ERROR_INSUFFICIENT_PERMISSIONS -> { note = "The phone's speech service may not use the microphone. Allow it in the settings of Android."; pause(null) }
            }
        }
    }
    private fun old() { voice = Voice(own) { text, sure -> heard(text, sure) } }

    fun start() {
        if (on || over) return
        if (ContextCompat.checkSelfPermission(own, Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) return
        if (!SpeechRecognizer.isRecognitionAvailable(own)) { note = "This phone has no speech service. Install or switch on “Speech Services by Google”."; return }
        on = true
        note = null
        saidAt = now()
        if (ear == null && voice == null) { if (Build.VERSION.SDK_INT >= 33) ear = Ear(own, told) else old() }
        look()
    }
    fun pause(why: String?) { on = false; if (why != null) note = why; words = ""; next = emptyList(); quiet() }
    fun end() { over = true; pause(null); main.removeCallbacksAndMessages(null) }
    /** The user touched the microphone: whatever is being said, now it is their turn. */
    fun touch() { if (Talk.speaking) { Talk.quiet(); if (!on) start() } else if (on) pause("Paused. Tap the microphone to go on.") else start() }

    private fun now() = SystemClock.elapsedRealtime()
    private fun quiet() { if (Build.VERSION.SDK_INT >= 33) ear?.stop(); voice?.cancel(); Talk.hearing = false }

    /** Several times a second: who has the word? */
    private val turn = Runnable { look() }
    private fun look() {
        main.removeCallbacks(turn)
        if (over || !on) return
        val t = now()
        val free = app.visible && app.line == Link.Line.Here && !Talk.speaking && t - Talk.endedAt > 350
        if (!free) { if (listening) quiet() }
        else if (!listening) {
            words = ""
            if (Build.VERSION.SDK_INT >= 33) ear?.start(app.store.language)
            voice?.start(app.store.language, true)
        }
        // An answer waits while the user is in the middle of a sentence, but not for a television in the background.
        if (Build.VERSION.SDK_INT >= 33 && ear != null) Talk.hearing = ear?.busy == true && words.isNotEmpty() && t - wordsAt < 8000
        if (words.isEmpty()) wordsAt = t
        val s = app.state
        if (next.isNotEmpty() && free && s?.on("busy") != true && !asked() && app.sending == null && !Talk.waiting && words.isEmpty()) { val n = next.first(); next = next.drop(1); note = null; you = n; app.ask(n, true) }
        // Without the newer way every try beeps, and nobody wants to hear that for long.
        if (t - saidAt > (if (voice != null) 60_000 else 300_000) && s?.on("busy") != true && s?.part("question") == null) { pause("Paused, because it was quiet for a while. Tap the microphone to go on."); return }
        main.postDelayed(turn, 150)
    }
    private var wordsAt = 0L
    private fun asked(): Boolean { val s = app.state; return s?.part("question") != null || s?.text("asks").orEmpty().isNotEmpty() }

    private fun heard(text: String, sure: Boolean) {
        words = ""
        if (Sort.echo(text, Talk.last) && now() - Talk.endedAt < 4000) return
        val what = Sort.of(text, app.state?.on("busy") == true || app.sending != null, asked())
        if (what == Sort.What.Nothing) return
        saidAt = now()
        note = null
        Talk.hearing = false
        if (!sure && what != Sort.What.Stop) { note = "Not sure: “$text”"; Talk.note(app, "I did not get that. Please say it again."); return }
        you = text
        when (what) {
            Sort.What.Send -> { next = emptyList(); app.ask(text, true) }
            Sort.What.Stop -> { next = emptyList(); app.stop() }
            Sort.What.Next -> { next = (next + text).takeLast(3); note = "After this: $text"; Talk.note(app, "I will do that next.") }
            Sort.What.Sleep -> { pause("Paused. Tap the microphone to go on."); Talk.note(app, "I stopped listening.") }
            else -> {}
        }
    }
}
