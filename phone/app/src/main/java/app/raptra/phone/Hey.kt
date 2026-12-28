package app.raptra.phone

import android.Manifest
import android.annotation.SuppressLint
import android.app.KeyguardManager
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.content.pm.ServiceInfo
import android.media.AudioAttributes
import android.media.AudioFormat
import android.media.AudioRecord
import android.media.AudioTrack
import android.media.MediaRecorder
import android.os.Build
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import android.os.PowerManager
import android.os.SystemClock
import android.util.Log
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.core.app.ServiceCompat
import androidx.core.content.ContextCompat
import com.k2fsa.sherpa.onnx.FeatureConfig
import com.k2fsa.sherpa.onnx.KeywordSpotter
import com.k2fsa.sherpa.onnx.KeywordSpotterConfig
import com.k2fsa.sherpa.onnx.OnlineModelConfig
import com.k2fsa.sherpa.onnx.OnlineTransducerModelConfig
import kotlin.concurrent.thread
import kotlin.math.PI
import kotlin.math.exp
import kotlin.math.min
import kotlin.math.roundToInt
import kotlin.math.sin
import kotlin.math.sqrt

/** The open microphone, and what was said since the name. Whoever gets it also closes it. */
class Open(val rec: AudioRecord, val since: List<ShortArray>)

/** One listening of the model that knows the name. */
interface Listening {
    fun feed(p: ShortArray)
    /** How many seconds ago the name was over, when it was heard just now. */
    fun hears(): Double?
    fun end()
}

/**
 * Waits for the name in 20 ms pieces of sound, exactly like the PC does (Sherpa.cs). The model lets go of what it heard
 * after every 1.6 s of silence, and misses a name that begins right then. So there are two of them, and the second one
 * begins anew all the time. In a quiet room neither runs.
 */
class Caller(private val fresh: () -> Listening) {
    private val before = ArrayDeque<ShortArray>()
    private var first: Listening? = null
    private var second: Listening? = null
    private var age = 0
    private var silent = 1000

    fun add(p: ShortArray, loud: Boolean): Double? {
        silent = if (loud) 0 else silent + 1
        if (silent > 75) { drop(); keep(p); return null }
        val one = first ?: fresh().also { n -> before.takeLast(20).forEach { n.feed(it) }; first = n; age = 0 }
        one.feed(p)
        if (++age >= 80) { second?.end(); second = fresh().also { n -> before.takeLast(65).forEach { n.feed(it) } }; age = 0 }
        second?.feed(p)
        keep(p)
        val late = one.hears() ?: second?.hears()
        if (late != null) clear()
        return late
    }
    private fun drop() { first?.end(); second?.end(); first = null; second = null }
    fun clear() { drop(); before.clear(); age = 0; silent = 1000 }
    private fun keep(p: ShortArray) { before.addLast(p); if (before.size > 70) before.removeFirst() }

    companion object {
        /** The model counts from where it last let go: a multiple of 1.6 s ago. */
        fun late(fed: Double, last: Double): Double { val since = (fed - last) % 1.6; return if (since > 0.2 && since < 1) since - 0.1 else 0.36 }
    }
}

/** What ends a conversation. */
object Goodbye {
    private val ENDS = Regex("""(?:(?:ok|okay|no|great|good)[, ]+)?(?:thanks?(?: you)?(?: very much| so much)?|never ?mind|nothing|no(?: thanks| thank you)?|that(?:'s| is) (?:all|it)|good ?bye|bye|stop listening|forget it)(?:[, ]+rap ?tra)?""", RegexOption.IGNORE_CASE)
    private val NAME = Regex("""^(?:(?:(?:hey|hi|ok|okay)[, ]+)?w?rap[ -]?tra|(?:hey|hi|ok|okay)[, ]+(?:w?rap(?:tor|ture|ter|per)|rafter|rap[ -]?tr[ao]))\b[,.!?: ]*""", RegexOption.IGNORE_CASE)
    /** Called once more in the middle of a conversation: the name is no part of the request. */
    fun unnamed(said: String) = said.replace(NAME, "")
    fun isIn(said: String) = ENDS.matches(said.trim(' ', '.', '!', ','))
}

/** Is there anything to hear at all? */
class Room {
    private var floor = 150.0
    fun loud(p: ShortArray): Boolean {
        var sum = 0.0
        for (x in p) sum += x.toDouble() * x
        val strong = sqrt(sum / maxOf(1, p.size))
        floor = (if (strong < floor) floor * 0.9 + strong * 0.1 else floor * 1.004).coerceIn(12.0, 1500.0)
        return strong > maxOf(50.0, floor * 1.7)
    }
}

/** The small sounds of a conversation, the same as on the PC. */
object Chime {
    private const val RATE = 24_000
    // The same two as on the PC (Tones.cs): a short call that rises, and its echo. And one that falls.
    private val up by lazy { make(MS, 0.15, listOf(740.0, 1108.73, 0.0, 0.11), listOf(1108.73, 1108.73, 0.105, 0.13)) }
    private val down by lazy { make(200, 0.11, listOf(1108.73, 554.37, 0.0, 0.19)) }
    private var track: AudioTrack? = null
    const val MS = 240
    /** Every note glides from its first pitch to its second. Only odd overtones: it sounds like wood, not like metal. */
    private fun make(ms: Int, loud: Double, vararg notes: List<Double>) = ShortArray(RATE * ms / 1000).also { o ->
        for (i in o.indices) {
            var v = 0.0
            for ((hz, to, from, long) in notes) {
                val x = i / RATE.toDouble() - from
                if (x < 0 || x > long) continue
                val turn = 2 * PI * (hz * x + (to - hz) * x * x / (2 * long))
                v += min(1.0, x / 0.006) * exp(-3.6 * x / long) * min(1.0, (long - x) / 0.02) * (sin(turn) + 0.2 * sin(3 * turn) + 0.06 * sin(5 * turn)) / 1.26
            }
            o[i] = (v * loud * 2 * 32767).roundToInt().coerceIn(-32767, 32767).toShort()
        }
    }
    fun go() = play(up)
    fun over() = play(down)
    private fun play(s: ShortArray) {
        try {
            track?.release()
            // As loud as the phone's other small sounds, and silent when the phone is.
            track = AudioTrack.Builder().setAudioAttributes(AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_ASSISTANCE_SONIFICATION).setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION).build())
                .setAudioFormat(AudioFormat.Builder().setSampleRate(RATE).setEncoding(AudioFormat.ENCODING_PCM_16BIT).setChannelMask(AudioFormat.CHANNEL_OUT_MONO).build())
                .setTransferMode(AudioTrack.MODE_STATIC).setBufferSizeInBytes(s.size * 2).build().also { it.write(s, 0, s.size); it.play() }
        } catch (e: RuntimeException) { Log.w("Raptra", "chime", e) }
    }
}

/**
 * “Hey Raptra”. The name is heard on this phone; nothing leaves it for that. What is said after it goes the same way as
 * with the button: to the phone's speech service, and from there to the PC.
 */
object Hey {
    private const val RATE = 16_000
    private val main = Handler(Looper.getMainLooper())
    @Volatile private var run = 0
    private var spotter: KeywordSpotter? = null
    private var cannot = false
    private var waits = 0L
    private var voice: Voice? = null
    private var again = 0

    /** The name is listened for right now. */
    var on by mutableStateOf(false)
        private set
    /** The page with the microphone, while it is on the screen. */
    var here: ((Open?) -> Unit)? = null
    /** The conversation began with the name, or with the assistant button: the answer is spoken, and then it listens on for a moment. */
    var called = false
    /** The user holds the assistant button of the phone. Counts up. */
    var pressed by mutableStateOf(0)

    fun may(c: Context) = ContextCompat.checkSelfPermission(c, Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED

    /** Begins, ends, and looks a few times a second whether the microphone is needed for something else. */
    fun look(app: App) {
        main.removeCallbacksAndMessages(TICK)
        val wanted = app.store.hey && app.pc != null && !cannot && (app.visible || Calls.up)
        val free = !app.agent.on && !Talk.hearing && voice?.on != true && (if (app.visible) here != null else Calls.up) && SystemClock.elapsedRealtime() >= waits &&
            // It would hear its own name from its own mouth.
            !(Talk.speaking && Regex("rap ?tra", RegexOption.IGNORE_CASE).containsMatchIn(Talk.last))
        if (wanted && free && may(app)) { if (!on) start(app) } else if (on) stop()
        if (wanted) main.postAtTime({ look(app) }, TICK, SystemClock.uptimeMillis() + 300)
    }
    private fun stop() { run++; on = false }

    private fun model(app: App): KeywordSpotter? = spotter ?: try {
        fun f(n: String) = "hear/name-$n"
        KeywordSpotter(app.assets, KeywordSpotterConfig(FeatureConfig(RATE, 80, 0f), OnlineModelConfig().apply { transducer = OnlineTransducerModelConfig().apply { encoder = f("encoder.onnx"); decoder = f("decoder.onnx"); joiner = f("joiner.onnx") }; tokens = f("tokens.txt"); numThreads = 1; provider = "cpu" },
            12, f("words.txt"), 2f, 0.15f, 1)).also { spotter = it }
    } catch (e: Throwable) { Log.w("Raptra", "hey", e); null } // also a missing library: then this phone cannot do it

    private class Stream(private val k: KeywordSpotter) : Listening {
        private val s = k.createStream("")
        private var fed = 0L
        override fun feed(p: ShortArray) { s.acceptWaveform(FloatArray(p.size) { p[it] / 32768f }, RATE); fed += p.size }
        override fun hears(): Double? {
            while (k.isReady(s)) {
                k.decode(s)
                val r = k.getResult(s)
                if (r.keyword.isNotBlank()) return Caller.late(fed / RATE.toDouble(), (r.timestamps.lastOrNull() ?: 0f).toDouble())
            }
            return null
        }
        override fun end() = s.release()
    }

    @SuppressLint("MissingPermission")
    private fun start(app: App) {
        on = true
        val mine = ++run
        thread(name = "hey", isDaemon = true) {
            val k = synchronized(this) { model(app) }
            if (k == null) { main.post { cannot = true; if (run == mine) stop() }; return@thread }
            val rec = try { AudioRecord(MediaRecorder.AudioSource.VOICE_RECOGNITION, RATE, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT, RATE * 2) } catch (_: RuntimeException) { null }
            if (rec?.state != AudioRecord.STATE_INITIALIZED) { rec?.release(); main.post { waits = SystemClock.elapsedRealtime() + 3000; if (run == mine) stop() }; return@thread }
            var given = false
            val caller = Caller { Stream(k) }
            try {
                rec.startRecording()
                val room = Room()
                val last = ArrayDeque<ShortArray>()
                while (run == mine) {
                    val p = ShortArray(RATE / 50)
                    if (rec.read(p, 0, p.size) <= 0) { main.post { waits = SystemClock.elapsedRealtime() + 3000; if (run == mine) stop() }; break }
                    last.addLast(p)
                    if (last.size > 100) last.removeFirst()
                    val late = caller.add(p, room.loud(p)) ?: continue
                    // A little more than that: the speech service needs the first word whole.
                    val open = Open(rec, last.takeLast((late * 50).roundToInt() + 6))
                    given = true
                    Log.i("Raptra", "hey: the name ended ${(late * 1000).roundToInt()} ms ago")
                    main.post { if (run == mine) woken(app, open) else shut(open) }
                    break
                }
            } catch (e: RuntimeException) { Log.w("Raptra", "hey", e) }
            finally { caller.clear(); if (!given) { try { rec.stop() } catch (_: RuntimeException) { }; rec.release() } }
        }
    }
    fun shut(o: Open?) { o?.rec?.let { try { it.stop() } catch (_: RuntimeException) { }; it.release() } }

    private fun woken(app: App, open: Open) {
        Log.i("Raptra", "hey: called by name")
        stop()
        Talk.quiet()
        called = true
        again = 0
        app.open()
        val page = here
        if (app.visible && page != null) { page(open); return }
        if (!app.store.heyLocked && app.getSystemService(KeyguardManager::class.java).isDeviceLocked) {
            shut(open)
            waits = SystemClock.elapsedRealtime() + 2500
            Talk.say(app, Tongue.say("Please unlock the phone first.", app.store.tongue), lang = app.store.tongue)
            return
        }
        away(app, open)
    }

    /** Nobody looks at the phone: it is all said and heard. */
    private fun away(app: App, open: Open?, brief: Boolean = false) {
        val v = voice ?: Voice(app, { why -> gone(app, why) }) { said, sure, lang -> heard(app, said, sure, lang) }.also { voice = it }
        v.start(app.store.tags, true, brief, open)
    }
    /** Nobody sees the screen, so a problem is said. Silence ends with the small tone, unless there was an answer before. */
    private fun gone(app: App, why: String?) { if (why != null) Talk.say(app, why, lang = "en") else if (voice?.brief != true) Chime.over() }
    private fun heard(app: App, all: String, sure: Boolean, lang: String) {
        val said = Goodbye.unnamed(all)
        if (said.isBlank()) { away(app, null); return }
        if (over(said)) { Chime.over(); return }
        if (sure) { again = 0; app.ask(said, true, lang); return }
        // Nobody sees the text to correct it. It asks once more, and never acts on a guess.
        if (again++ > 0) { Chime.over(); return }
        Talk.say(app, Tongue.say("I did not get that. Please say it again.", lang), Replies.Kind.Asks, true, lang)
    }
    /** After an answer, without the name. */
    fun follow(app: App, brief: Boolean) { if (!app.visible && Calls.up && called) away(app, null, brief) }
    /** “Thanks”, “never mind”: the end of a conversation, and nothing for the PC. */
    fun over(said: String) = called && Goodbye.isIn(said)

    private val TICK = Any()
}

/** Keeps the microphone open for the name when the app is not on the screen. Android shows a notification for that, and it ends there, too. */
class Calls : Service() {
    private var awake: PowerManager.WakeLock? = null
    override fun onBind(i: Intent?): IBinder? = null
    override fun onStartCommand(i: Intent?, flags: Int, id: Int): Int {
        val app = application as App
        if (i?.action == "end") { app.store.heyAway = false; stopSelf(); return START_NOT_STICKY }
        val shown = Watch.base(app, "runs").setOngoing(true).setSilent(true).setContentTitle("Listening for “Hey Raptra”").setContentText("The microphone is open. The name is heard on this phone only.")
            .addAction(0, "Stop", PendingIntent.getService(this, 5, Intent(this, Calls::class.java).setAction("end"), PendingIntent.FLAG_IMMUTABLE)).build()
        try { ServiceCompat.startForeground(this, 6, shown, if (Build.VERSION.SDK_INT >= 30) ServiceInfo.FOREGROUND_SERVICE_TYPE_MICROPHONE else 0) }
        catch (e: RuntimeException) { Log.w("Raptra", "calls", e); stopSelf(); return START_NOT_STICKY }
        @SuppressLint("WakelockTimeout") // as long as the user wants it, and the notification shows it
        if (awake == null) awake = getSystemService(PowerManager::class.java).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "raptra:hey").apply { acquire() }
        up = true
        if (!wants(app)) stopSelf() else Hey.look(app)
        return START_NOT_STICKY
    }
    override fun onDestroy() { up = false; awake?.let { if (it.isHeld) it.release() }; Hey.look(application as App); super.onDestroy() }

    companion object {
        var up by mutableStateOf(false)
            private set
        private fun wants(app: App) = app.store.hey && app.store.heyAway && app.pc != null && Hey.may(app)
        /** Called while the app is on the screen: only then Android allows the microphone. */
        fun look(app: App) {
            if (wants(app)) { if (!up && app.visible) try { ContextCompat.startForegroundService(app, Intent(app, Calls::class.java)) } catch (_: IllegalStateException) { } }
            else if (up) app.stopService(Intent(app, Calls::class.java))
        }
    }
}
