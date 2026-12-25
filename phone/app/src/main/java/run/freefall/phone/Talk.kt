package run.freefall.phone

import android.media.AudioAttributes
import android.media.AudioDeviceInfo
import android.media.AudioFocusRequest
import android.media.AudioManager
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import android.speech.tts.TextToSpeech
import android.speech.tts.UtteranceProgressListener
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import java.util.Locale

/** Says on the phone what became of a request, with the phone's own voice. */
object Talk {
    private val main = Handler(Looper.getMainLooper())
    private val replies = Replies()
    private var tts: TextToSpeech? = null
    private var ready = false
    private var next: (() -> Unit)? = null
    private var focus: AudioFocusRequest? = null
    private var count = 0
    private var now = ""
    private var kind: Replies.Kind? = null
    private var after: (() -> Unit)? = null

    var speaking by mutableStateOf(false)
        private set
    /** Why nothing can be heard. */
    var trouble by mutableStateOf<String?>(null)
        private set
    /** Opens the microphone for an answer. Set while the page with the microphone is on the screen. */
    var listen: (() -> Unit)? = null
    /** The last thing that was said, and when it ended. */
    var last = ""
        private set
    var endedAt = 0L
        private set
    /** There will be something to say about the last request. */
    val waiting get() = replies.open || speaking
    /** The user is talking. What there is to say waits. */
    var hearing = false

    /** The voice needs some seconds the first time after the phone started. */
    fun warm(app: App) { if (app.store.talk && app.pc != null) voice(app) {} }

    fun asked(app: App, spoken: Boolean) {
        quiet()
        trouble = null
        if (!app.store.talk) return
        replies.asked(app.state, spoken, SystemClock.elapsedRealtime())
        voice(app) {} // it needs a moment to start
        tick(app)
    }
    /** That did not arrive, or the PC is gone. */
    fun lost(app: App, words: String) { if (replies.open) { replies.drop(); if (may(app)) say(app, words, Replies.Kind.Result) } }
    fun drop() { replies.drop(); quiet() }

    private fun tick(app: App) { main.removeCallbacksAndMessages(TICK); if (replies.open) main.postAtTime({ look(app) }, TICK, SystemClock.uptimeMillis() + 350) }
    fun look(app: App) {
        if (app.line == Link.Line.Here && !hearing) replies.look(app.state, app.sending == null, SystemClock.elapsedRealtime())?.let {
            if (may(app)) say(app, it.words, it.kind, it.listen && replies.spoken && app.store.listens)
        }
        tick(app)
    }

    /** In a pocket only with headphones, unless the user wants it anyway: not everybody around should hear it. */
    private fun may(app: App) = app.store.talk && (replies.spoken || app.store.talkTyped) && (app.visible || app.store.talkAway || headphones(app))
    private fun headphones(app: App) = app.getSystemService(AudioManager::class.java).getDevices(AudioManager.GET_DEVICES_OUTPUTS).any {
        it.type in listOf(AudioDeviceInfo.TYPE_WIRED_HEADPHONES, AudioDeviceInfo.TYPE_WIRED_HEADSET, AudioDeviceInfo.TYPE_USB_HEADSET, AudioDeviceInfo.TYPE_BLUETOOTH_A2DP, AudioDeviceInfo.TYPE_BLE_HEADSET, AudioDeviceInfo.TYPE_HEARING_AID)
    }

    /** Something of the app itself, such as "I could not hear that". */
    fun note(app: App, words: String) { if (app.store.talk && app.visible && !hearing) say(app, words, Replies.Kind.Result) }

    fun say(app: App, text: String, kind: Replies.Kind = Replies.Kind.Result, listens: Boolean = false) {
        val sound = app.getSystemService(AudioManager::class.java)
        if (hearing) return
        if (sound.mode != AudioManager.MODE_NORMAL) return // a call
        voice(app) {
            val t = tts ?: return@voice
            var words = Replies.speakable(text)
            var tongue = Replies.language(words)
            if (tongue != "en" && (tongue == null || t.isLanguageAvailable(Locale(tongue, "IN")) < TextToSpeech.LANG_AVAILABLE)) { words = "The answer is on the screen."; tongue = "en" }
            if (tongue == "en") { if (!english(t, app.store.accent)) { trouble = "This phone has no English voice yet. Install one in the settings of Android, under text-to-speech."; return@voice } }
            else t.language = Locale(tongue, "IN")
            t.setSpeechRate(app.store.speed)
            trouble = if (sound.getStreamVolume(AudioManager.STREAM_MUSIC) == 0) "The media volume of this phone is at 0, so you cannot hear me." else null
            // "I am on it" may end before the result. Everything else gives way to what is newer.
            val behind = speaking && this.kind == Replies.Kind.Taken
            val id = "f${++count}"
            now = id
            this.kind = kind
            after = if (listens) ({ if (app.visible) listen?.invoke() }) else null
            if (focus == null) focus = AudioFocusRequest.Builder(AudioManager.AUDIOFOCUS_GAIN_TRANSIENT_MAY_DUCK).setAudioAttributes(HOW).build().also { sound.requestAudioFocus(it) }
            speaking = true
            last = words
            if (t.speak(words, if (behind) TextToSpeech.QUEUE_ADD else TextToSpeech.QUEUE_FLUSH, null, id) != TextToSpeech.SUCCESS) over(app, id, false)
        }
    }

    /** Silence, now. */
    fun quiet() { after = null; next = null; if (ready && speaking) tts?.stop() }

    private fun over(app: App, id: String, whole: Boolean) = main.post {
        if (id != now) return@post
        speaking = false
        endedAt = SystemClock.elapsedRealtime()
        kind = null
        focus?.let { app.getSystemService(AudioManager::class.java).abandonAudioFocusRequest(it) }
        focus = null
        val then = after
        after = null
        // Not before the last word has left the room: the microphone must not hear the phone itself.
        if (whole && then != null) main.postDelayed({ if (!speaking) then() }, 400)
    }

    private fun voice(app: App, then: () -> Unit) {
        if (ready) { then(); return }
        next = then
        if (tts != null) return
        tts = TextToSpeech(app) { ok ->
            main.post {
                if (ok != TextToSpeech.SUCCESS) { tts = null; next = null; trouble = "This phone has no voice. Install or switch on “Speech Services by Google”."; return@post }
                ready = true
                tts?.setAudioAttributes(HOW)
                tts?.setOnUtteranceProgressListener(object : UtteranceProgressListener() {
                    override fun onStart(id: String) {}
                    override fun onDone(id: String) { over(app, id, true) }
                    override fun onStop(id: String, i: Boolean) { over(app, id, false) }
                    @Deprecated("Android still wants it") override fun onError(id: String) { over(app, id, false) }
                    override fun onError(id: String, e: Int) { over(app, id, false) }
                })
                next?.also { next = null }?.invoke()
            }
        }
    }

    /** The voice chosen in Android for this English, or a better one on the phone itself: no word has to leave it for this. */
    private fun english(t: TextToSpeech, accent: String): Boolean {
        val place = listOf(accent, "US", "GB", "IN").firstOrNull { t.isLanguageAvailable(Locale("en", it)) >= TextToSpeech.LANG_COUNTRY_AVAILABLE }
        if (place == null && t.isLanguageAvailable(Locale.ENGLISH) < TextToSpeech.LANG_AVAILABLE) return false
        val want = if (place == null) Locale.ENGLISH else Locale("en", place)
        t.language = want
        if (t.voice?.isNetworkConnectionRequired == true) try {
            t.voices.orEmpty().filter { it.locale.language == want.language && it.locale.country == want.country && !it.isNetworkConnectionRequired && TextToSpeech.Engine.KEY_FEATURE_NOT_INSTALLED !in it.features.orEmpty() }.maxByOrNull { it.quality }?.let { t.voice = it }
        } catch (_: RuntimeException) { } // some engines fail at this list
        return true
    }

    private val TICK = Any()
    private val HOW: AudioAttributes = AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA).setContentType(AudioAttributes.CONTENT_TYPE_SPEECH).build()
}
