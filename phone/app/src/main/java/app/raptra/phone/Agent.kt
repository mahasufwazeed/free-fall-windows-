package app.raptra.phone

import android.Manifest
import android.annotation.SuppressLint
import android.app.Notification
import android.app.PendingIntent
import android.app.Service
import android.content.Intent
import android.content.pm.PackageManager
import android.content.pm.ServiceInfo
import android.media.AudioAttributes
import android.media.AudioDeviceCallback
import android.media.AudioDeviceInfo
import android.media.AudioFocusRequest
import android.media.AudioFormat
import android.media.AudioManager
import android.media.AudioRecord
import android.media.AudioTrack
import android.media.MediaRecorder
import android.media.audiofx.AcousticEchoCanceler
import android.media.audiofx.NoiseSuppressor
import android.os.Build
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import android.os.PowerManager
import android.os.Process
import android.os.SystemClock
import android.speech.SpeechRecognizer
import android.util.Log
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.core.app.ServiceCompat
import androidx.core.content.ContextCompat
import kotlin.concurrent.thread
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.contentOrNull

/**
 * Talks with the Live model of the PC, Gemini Live or OpenAI Realtime, as one would at the PC: it hears, sees the screen
 * there, answers and works. The conversation and its key stay on the PC; this phone is the microphone and the loudspeaker.
 *
 * Before something risky the PC asks. That question the phone reads out itself, and its own speech service listens to the
 * answer. The model hears nothing of it: to many, a word in between means that they should stop what they are doing.
 *
 * It goes on when the app is no longer on the screen, like a call. All of it on the main thread, except the sound.
 */
class Agent(private val app: App) {
    private val main by lazy { Handler(Looper.getMainLooper()) }
    private val audio get() = app.getSystemService(AudioManager::class.java)

    /** The user wants to talk. */
    var on by mutableStateOf(false)
        private set
    /** The model is there. */
    var live by mutableStateOf(false)
        private set
    /** What the model heard, and what it says. */
    var you by mutableStateOf("")
        private set
    var it by mutableStateOf("")
        private set
    /** Why it ended, or what is in the way. */
    var note by mutableStateOf<String?>(null)
        private set
    var level by mutableFloatStateOf(0f)
        private set
    /** Much of what is said here does not reach the PC. */
    var weak by mutableStateOf(false)
        private set
    /** Its voice can be heard. */
    var speaking by mutableStateOf(false)
        private set
    /** The microphone is closed for a while, the conversation goes on. */
    var muted by mutableStateOf(false)
        private set
    @Volatile private var deaf = false
    /** Counts up with every conversation, so that nothing late gets into a new one. */
    @Volatile private var round = 0L
    private var order = InOrder()
    private var sent = 0L
    private var mic: Mic? = null
    private var speaker: Speaker? = null
    private var gate = Gate()
    /** Only the user hears the phone: it cannot hear itself. */
    @Volatile private var inEars = false
    private var focus: AudioFocusRequest? = null
    private var newsAt = 0L
    private var hereAt = 0L
    private var beatAt = 0L

    /** Without the microphone, because the user does not allow it. What is written works all the same. */
    var silent by mutableStateOf(false)
        private set
    /** Written before the model was there. */
    private val written = ArrayDeque<Pair<String, List<String>>>()
    private fun allowed() = ContextCompat.checkSelfPermission(app, Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED

    fun mute(yes: Boolean) { muted = yes; deaf = yes }
    private fun now() = SystemClock.elapsedRealtime()

    /** `writing`: also when the microphone may not be used. */
    fun start(writing: Boolean = false) {
        if (on) { if (silent && allowed()) { silent = false; Air.begin(app); turn() }; return }
        if (!allowed() && !writing) return
        if (audio.mode != AudioManager.MODE_NORMAL) { note = "The phone is in a call."; return }
        Talk.drop()
        Talk.warm(app) // so that the first question is read out at once
        silent = !allowed()
        written.clear()
        round = maxOf(round + 1, System.currentTimeMillis())
        order = InOrder()
        sent = 0
        gate = Gate()
        you = ""; it = ""; note = null
        live = false
        mute(false)
        hereAt = now()
        on = true
        newsAt = now()
        focus = AudioFocusRequest.Builder(AudioManager.AUDIOFOCUS_GAIN_TRANSIENT).setAudioAttributes(VOICE).setOnAudioFocusChangeListener({ f ->
            // The speech service takes it for a moment, too, when it listens to an answer.
            if ((f == AudioManager.AUDIOFOCUS_LOSS || f == AudioManager.AUDIOFOCUS_LOSS_TRANSIENT) && !asking) end("Ended, because another app needs the sound.")
        }, main).build().also { audio.requestAudioFocus(it) }
        // Only this way Android takes the phone's own voice out of what the microphone hears.
        audio.mode = AudioManager.MODE_IN_COMMUNICATION
        route()
        audio.registerAudioDeviceCallback(devices, main)
        speaker = Speaker()
        app.talk(true, round)
        // For Android it is a call only with the microphone. Without it the conversation ends with the page.
        if (!silent) Air.begin(app)
        turn()
    }

    /** Written instead of said, in the same conversation. If there is none yet, it begins now. */
    fun write(text: String, files: List<String> = emptyList()) {
        val t = text.trim()
        if (t.isEmpty() && files.isEmpty()) return
        if (!on) start(true)
        if (!on) return // the note says why
        you = t.ifEmpty { if (files.size > 1) "${files.size} files" else "A file" }
        it = ""
        note = null
        newsAt = now()
        written.addLast(t to files)
        post()
    }
    private fun post() { while (on && live) { val (t, files) = written.removeFirstOrNull() ?: return; app.write(t, round, files) } }
    fun lost() { if (on) note = "That did not reach ${app.pc?.name ?: "the PC"}. Please send it again." }
    /** The page is no longer on the screen. */
    fun away() { if (on && silent) end() }

    /** `why` stands on the screen. The PC is told, unless it ended there. */
    fun end(why: String? = null, tell: Boolean = true) {
        if (!on) return
        // What was written has not gone out: its files stay with the user.
        if (written.any { it.second.isNotEmpty() }) app.luggage.lost()?.let { if (it.isNotEmpty()) app.draft = it }
        android.util.Log.i("Raptra", "agent: over, ${order.came} pieces of sound came, ${order.lost} were lost")
        if (tell) app.talk(false, round)
        on = false
        live = false
        weak = false
        note = why
        main.removeCallbacks(tick)
        mic?.end(); mic = null
        speaker?.end(); speaker = null
        speaking = false
        level = 0f
        deaf()
        question = ""
        asking = false
        audio.unregisterAudioDeviceCallback(devices)
        if (Build.VERSION.SDK_INT >= 31) audio.clearCommunicationDevice() else old(false, false)
        audio.mode = AudioManager.MODE_NORMAL
        focus?.let { audio.abandonAudioFocusRequest(it) }
        focus = null
        Air.end(app)
        Watch.asked(app, null)
        if (!app.visible) app.closeSoon()
    }

    // Where the sound goes

    private val devices = object : AudioDeviceCallback() {
        override fun onAudioDevicesAdded(d: Array<AudioDeviceInfo>) { if (on) route() }
        override fun onAudioDevicesRemoved(d: Array<AudioDeviceInfo>) { if (on) route() }
    }
    private fun route() {
        if (Build.VERSION.SDK_INT >= 31) {
            val all = audio.availableCommunicationDevices
            val to = EARS.firstNotNullOfOrNull { t -> all.firstOrNull { it.type == t } } ?: all.firstOrNull { it.type == AudioDeviceInfo.TYPE_BUILTIN_SPEAKER } ?: return
            if (audio.communicationDevice?.id != to.id) audio.setCommunicationDevice(to)
            inEars = to.type in EARS
        } else {
            val all = audio.getDevices(AudioManager.GET_DEVICES_OUTPUTS).map { it.type }
            inEars = all.any { it in EARS }
            old(!inEars, AudioDeviceInfo.TYPE_BLUETOOTH_SCO in all)
        }
    }
    @Suppress("DEPRECATION")
    private fun old(loud: Boolean, sco: Boolean) {
        audio.isSpeakerphoneOn = loud
        if (sco) audio.startBluetoothSco() else audio.stopBluetoothSco()
        audio.isBluetoothScoOn = sco
    }

    // What the PC says

    /** The Live models the PC has a key for. */
    val names get() = (app.state?.part("talk")?.get("agents") as? JsonArray).orEmpty().mapNotNull { (it as? JsonPrimitive)?.contentOrNull }
    /** The one that will answer, or does. */
    val name get() = app.state?.part("talk")?.text("name").orEmpty().ifEmpty { "Live" }
    /** Whose it is: there the voice goes to. */
    val company get() = app.state?.part("talk")?.text("company").orEmpty()

    /** With every state of the PC. */
    fun look() {
        if (!on) return
        val t = app.state?.part("talk") ?: return
        fun number(name: String) = t.number(name)?.toLong() ?: 0L
        when {
            t.on("on") && number("round") == round -> if (!live) { live = true; note = null; newsAt = now(); post(); turn() }
            t.on("starting") && number("round") == round -> {}
            live || number("last") >= round -> end(t.text("why").ifEmpty { if (live) "Ended on the PC." else "It did not start." }, tell = false)
        }
        weak = on && t.on("weak")
        if (on) turn()
    }
    fun words(o: JsonObject) {
        if (!on || o.number("round")?.toLong() != round) return
        if (o.text("you").isEmpty() && o.text("it").isEmpty() && written.isNotEmpty()) return // it has not got there yet
        if (o.text("you") != you || o.text("it") != it) newsAt = now()
        you = o.text("you")
        it = o.text("it")
    }
    /** Runs on the thread of the link. */
    fun sound(p: Piece) {
        if (p.round != round.toByte()) return
        val s = speaker ?: return
        for (q in order.take(p, now())) when (q.kind) {
            Piece.SOUND -> if (app.store.talk) s.add(Adpcm.unpack(q.body))
            Piece.HUSH -> s.hush()
        }
    }
    /** The user wants silence, now. The conversation goes on. */
    fun quiet() { speaker?.hush(true); send(round, Piece.HUSH) }

    private fun send(of: Long, kind: Int, body: ByteArray = ByteArray(0)) = synchronized(this) { if (of == round) app.sound(Piece(of.toByte(), kind, ++sent, body)) }

    // Who has the word?

    private var question = ""
    private var again = 0
    private var readAt = 0L
    /** A question of the PC is open, and this phone listens to the answer. */
    var asking by mutableStateOf(false)
        private set
    private var ear: Ear? = null
    private var voice: Voice? = null
    private val listening get() = ear?.on == true || voice?.on == true

    private val tick = Runnable { turn() }
    private fun turn() {
        main.removeCallbacks(tick)
        if (!on) return
        val t = now()
        val q = app.state?.part("question")
        if (q == null) {
            if (question.isNotEmpty()) { question = ""; asking = false; deaf(); Talk.quiet(); Watch.asked(app, null); newsAt = t }
            if (live && mic == null && !silent) mic = Mic(round)
        } else ask(q, t)
        if (app.line == Link.Line.Here) hereAt = t else if (t - hereAt > 30_000) { end("${app.pc?.name ?: "The PC"} is no longer there."); return }
        // As long as somebody has to answer a question the microphone is closed. The PC must not think that the phone is gone.
        if (mic == null && t - beatAt > 1000) { beatAt = t; send(round, Piece.QUIET) }
        if (t - newsAt > IDLE && q == null && app.state?.on("busy") != true) { end("Ended, because it was quiet for ten minutes."); return }
        main.postDelayed(tick, 150)
    }

    private fun ask(q: JsonObject, t: Long) {
        // Without a speech service of its own the phone sends the answer to the PC, which understands English.
        if (silent || !SpeechRecognizer.isRecognitionAvailable(app)) { if (live && mic == null && !silent) mic = Mic(round); if (question != q.text("id")) { question = q.text("id"); Watch.asked(app, q) }; return }
        val lang = app.state?.text("lang").orEmpty().ifEmpty { "en" }
        val now = q.number("again")?.toInt() ?: 0
        if (question != q.text("id") || now > again) {
            val fresh = question != q.text("id")
            question = q.text("id")
            again = now
            asking = true
            mic?.end(); mic = null
            level = 0f
            speaker?.hush()
            deaf()
            if (fresh) Watch.asked(app, q)
            readAt = t
            if (app.store.talk) Talk.say(app, if (fresh) Replies.asks(q, lang).words else Tongue.say("I did not get that. Please say it again.", lang), Replies.Kind.Asks, lang = lang) else readAt = 0
        }
        // Who answers before the voice was ready to read the question needs no reading any more, and is not cut off by it.
        if (readAt != 0L && Talk.endedAt <= readAt && !Talk.speaking && ear?.on == true && ear?.busy == true) { Talk.quiet(); readAt = 0 }
        // The phone's voice may need a moment to begin. It must have left the room before the microphone opens.
        val read = readAt == 0L || (!Talk.speaking && (Talk.endedAt > readAt || t - readAt > 3000) && t - Talk.endedAt > 350)
        if (!read) { if (listening) deaf() }
        else if (!listening && !q.on("hands")) {
            if (ear == null && voice == null) if (Voice.many && Build.VERSION.SDK_INT >= 33) ear = Ear(app, told) else voice = Voice(app) { text, sure, _ -> heard(text, sure) }
            if (Build.VERSION.SDK_INT >= 33) ear?.start(app.store.tags)
            voice?.start(app.store.tags, true)
        }
        level = ear?.level ?: voice?.level ?: 0f
    }
    private fun deaf() {
        if (Build.VERSION.SDK_INT >= 33) ear?.stop()
        voice?.cancel()
        // Services that stay open keep others from the microphone.
        if (question.isEmpty() || !on) { if (Build.VERSION.SDK_INT >= 33) ear?.close(); ear = null; voice?.close(); voice = null }
    }
    private val told = object : Ear.Told {
        override fun words(now: String) { if (now.isNotEmpty()) you = now }
        override fun said(text: String, sure: Boolean, lang: String) = heard(text, sure)
        override fun lacks(tag: String) { note = Voice.lacking(tag) }
        override fun not(why: Int, fatal: Boolean) {
            if (fatal) { if (Build.VERSION.SDK_INT >= 33) ear?.close(); ear = null; Voice.many = false }
            else if (why in Ear.PASSING) note = "The phone's speech service did not answer. Please say it again."
        }
    }
    private fun heard(text: String, sure: Boolean) {
        if (!on || question.isEmpty() || Sort.echo(text, Talk.last) && now() - Talk.endedAt < 4000) return
        you = text
        if (!sure && Tongue.answer(text) == null) { note = "Not sure: “$text”"; return }
        note = null
        app.reply(question, text)
    }

    // The microphone

    private inner class Mic(private val of: Long) {
        @Volatile private var over = false
        private val me = thread(name = "agent mic", isDaemon = true) { run() }
        fun end() { over = true; if (Thread.currentThread() !== me) try { me.join(400) } catch (_: InterruptedException) { } }

        @SuppressLint("MissingPermission")
        private fun run() {
            Process.setThreadPriority(Process.THREAD_PRIORITY_URGENT_AUDIO)
            val room = maxOf(AudioRecord.getMinBufferSize(RATE, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT) * 2, RATE / 2)
            val rec = try { AudioRecord(MediaRecorder.AudioSource.VOICE_COMMUNICATION, RATE, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT, room) } catch (_: RuntimeException) { null }
            if (rec?.state != AudioRecord.STATE_INITIALIZED) { rec?.release(); broken(); return }
            val echo = if (AcousticEchoCanceler.isAvailable()) AcousticEchoCanceler.create(rec.audioSessionId)?.apply { enabled = true } else null
            val noise = if (NoiseSuppressor.isAvailable()) NoiseSuppressor.create(rec.audioSessionId)?.apply { enabled = true } else null
            try {
                rec.startRecording()
                val gate = gate
                val packer = Adpcm.Packer()
                val before = ArrayDeque<ShortArray>()
                val pack = ShortArray(PACK)
                var have = 0
                var was = false
                var saidAt = 0L
                fun put(p: ShortArray) { p.copyInto(pack, have); have += p.size; if (have == PACK) { send(of, Piece.SOUND, packer.pack(pack)); have = 0 } }
                while (!over) {
                    val p = ShortArray(RATE / 50)
                    var n = 0
                    while (n < p.size && !over) { val k = rec.read(p, n, p.size - n); if (k <= 0) break; n += k }
                    if (n < p.size) { if (!over) broken(); break }
                    val loud = if (inEars) 0.0 else speaker?.loud ?: 0.0
                    val open = gate.hear(loudness(p), loud) && !deaf
                    val l = if (deaf) 0f else gate.level
                    speaker?.under = open && gate.over
                    main.post { if (mic === this) level = l }
                    if (open) {
                        // The beginning of a word is softer than the rest of it.
                        if (!was) { while (before.size > (if (loud > 40) 8 else 14)) before.removeFirst(); before.forEach { put(it) }; before.clear() }
                        put(p)
                    } else {
                        if (was && have > 0) { pack.fill(0, have); send(of, Piece.SOUND, packer.pack(pack)); have = 0 }
                        before.addLast(p)
                        if (before.size > 14) before.removeFirst()
                        val t = now()
                        if (was || t - saidAt > 1000) { saidAt = t; send(of, Piece.QUIET) }
                    }
                    was = open
                }
            } catch (e: RuntimeException) { Log.w("Raptra", "agent mic", e); broken() }
            finally { send(of, Piece.QUIET); echo?.release(); noise?.release(); try { rec.stop() } catch (_: RuntimeException) { }; rec.release() }
        }
        private fun broken() = main.post { if (mic === this) this@Agent.end("The microphone could not be used. Is another app using it?") }
    }

    // The loudspeaker

    private inner class Speaker {
        private val lock = Object()
        private val waiting = ArrayDeque<ShortArray>()
        private var have = 0
        private var since = 0L
        private var hushed = false
        private var over = false
        /** The user talks at the same time: it gives way at once, before the model has noticed. */
        @Volatile var under = false
        private var skipTill = 0L
        /** How loud the phone is right now. */
        @Volatile var loud = 0.0
            private set
        init { thread(name = "agent voice", isDaemon = true) { try { run() } catch (e: RuntimeException) { Log.w("Raptra", "agent voice", e) } } }

        fun add(p: ShortArray) = synchronized(lock) { if (now() < skipTill) return; if (waiting.isEmpty()) since = now(); waiting.addLast(p); have += p.size; lock.notifyAll() }
        /** `here`: a finger wants it. What is on its way at that moment is not to be heard either, until the PC says so. */
        fun hush(here: Boolean = false) = synchronized(lock) { waiting.clear(); have = 0; hushed = true; skipTill = if (here) now() + 1500 else 0; lock.notifyAll() }
        fun end() = synchronized(lock) { over = true; lock.notifyAll() }

        private fun run() {
            Process.setThreadPriority(Process.THREAD_PRIORITY_AUDIO)
            val room = maxOf(AudioTrack.getMinBufferSize(OUT, AudioFormat.CHANNEL_OUT_MONO, AudioFormat.ENCODING_PCM_16BIT), OUT * 2 / 8)
            val track = AudioTrack.Builder().setAudioAttributes(VOICE).setTransferMode(AudioTrack.MODE_STREAM).setBufferSizeInBytes(room)
                .setAudioFormat(AudioFormat.Builder().setEncoding(AudioFormat.ENCODING_PCM_16BIT).setSampleRate(OUT).setChannelMask(AudioFormat.CHANNEL_OUT_MONO).build()).build()
            try {
                track.play()
                var ready = false
                var talks = false
                var strong = 1f
                fun tell(now: Boolean) { if (now != talks) { talks = now; main.post { if (speaker === this) speaking = now } } }
                while (true) {
                    var next: ShortArray? = null
                    synchronized(lock) {
                        if (over) return
                        if (hushed) { hushed = false; ready = false; track.pause(); track.flush(); track.play(); loud = 0.0 }
                        // A fifth of a second in advance: the pieces do not come as evenly as they are heard.
                        if (!ready && have > 0 && (have >= OUT / 5 || now() - since > 250)) ready = true
                        if (ready) { next = waiting.removeFirstOrNull(); have -= next?.size ?: 0; if (next == null) { ready = false; loud = 0.0 } }
                        if (next == null) { if (have == 0) tell(false); lock.wait(if (have > 0) 40 else 200) }
                    }
                    val p = next ?: continue
                    tell(true)
                    var i = 0
                    while (i < p.size) {
                        val n = minOf(OUT / 50, p.size - i)
                        if (synchronized(lock) { hushed || over }) break
                        (if (under) 0.25f else 1f).let { if (it != strong) { strong = it; track.setVolume(it) } }
                        loud = loudness(p, n, i) * strong
                        track.write(p, i, n)
                        i += n
                    }
                }
            } finally { track.release() }
        }
    }

    companion object {
        private const val RATE = 16_000
        private const val OUT = 24_000
        /** 200 ms: five messages a second, so that a relay that takes only a few has room for the rest. */
        private const val PACK = RATE / 5
        private const val IDLE = 600_000L
        val VOICE: AudioAttributes = AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_VOICE_COMMUNICATION).setContentType(AudioAttributes.CONTENT_TYPE_SPEECH).build()
        /** What the user wears, the best one first. */
        private val EARS = listOf(AudioDeviceInfo.TYPE_BLE_HEADSET, AudioDeviceInfo.TYPE_BLUETOOTH_SCO, AudioDeviceInfo.TYPE_WIRED_HEADSET, AudioDeviceInfo.TYPE_USB_HEADSET, AudioDeviceInfo.TYPE_WIRED_HEADPHONES, AudioDeviceInfo.TYPE_HEARING_AID)
    }
}

/** While the conversation goes on, also with the screen off. Android shows a notification for that, and it ends there, too. */
class Air : Service() {
    private var awake: PowerManager.WakeLock? = null
    override fun onBind(i: Intent?): IBinder? = null
    override fun onStartCommand(i: Intent?, flags: Int, id: Int): Int {
        val app = application as App
        if (i?.action == "end") { app.agent.end(); stopSelf(); return START_NOT_STICKY }
        try { ServiceCompat.startForeground(this, HERE, shown(app), if (Build.VERSION.SDK_INT >= 30) ServiceInfo.FOREGROUND_SERVICE_TYPE_MICROPHONE else 0) }
        catch (e: RuntimeException) { Log.w("Raptra", "air", e); stopSelf(); return START_NOT_STICKY }
        if (awake == null) awake = getSystemService(PowerManager::class.java).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "raptra:live").apply { acquire(3 * 60 * 60 * 1000L) }
        up = true
        if (!app.agent.on) stopSelf()
        return START_NOT_STICKY
    }
    /** Swept away: that means the conversation, too. */
    override fun onTaskRemoved(i: Intent?) { (application as App).agent.end() }
    override fun onDestroy() { up = false; awake?.let { if (it.isHeld) it.release() }; super.onDestroy() }

    private fun shown(app: App): Notification = Watch.base(app, "runs").setOngoing(true).setSilent(true).setContentTitle("Live with ${app.pc?.name ?: "your PC"}").setContentText("${app.agent.name} listens. Just talk.")
        .addAction(0, "End", PendingIntent.getService(this, 3, Intent(this, Air::class.java).setAction("end"), PendingIntent.FLAG_IMMUTABLE)).build()

    companion object {
        private const val HERE = 4
        /** The app is on the screen at that moment, so Android allows the microphone. */
        fun begin(app: App) { try { ContextCompat.startForegroundService(app, Intent(app, Air::class.java)) } catch (_: IllegalStateException) { } }
        private var up = false
        /** One that is only just coming sees itself that it is not needed. Android does not forgive if it is stopped before that. */
        fun end(app: App) { if (up) app.stopService(Intent(app, Air::class.java)) }
    }
}
