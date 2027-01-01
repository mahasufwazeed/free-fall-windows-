package app.raptra.phone

import android.app.Activity
import android.app.Application
import android.net.ConnectivityManager
import android.net.Network
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.provider.Settings
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive

/** The line to the PC is open while the app is on the screen, and after that as long as a task runs. */
class App : Application() {
    val store by lazy { Store(this) }
    private val main = Handler(Looper.getMainLooper())
    @Volatile private var link: Link? = null
    private var pairing: Link? = null
    private var shown = 0
    private val later = Runnable { if (shown == 0 && !Watch.on && !agent.on) close() }
    /** The Live model of the PC, on this phone. */
    val agent = Agent(this)
    val shortcuts by lazy { Shortcuts(this) }
    /** Files that go along with an order, and those from the PC. */
    val luggage by lazy { Luggage(this) }
    val bells by lazy { Bells(this) }
    /** For the field: what another app shares, or an order that did not get through. */
    var draft by mutableStateOf<String?>(null)

    // What the screen shows. Written on the main thread only.
    var pc by mutableStateOf<Pc?>(null)
    var line by mutableStateOf(Link.Line.Looking)
    var state by mutableStateOf<JsonObject?>(null)
    var stateAt by mutableLongStateOf(0L)
    /** What the PC left at the relays, for when it does not answer. */
    var word by mutableStateOf<Word?>(null)
    /** Asked for, and not confirmed by the PC yet. */
    var sending by mutableStateOf<Pair<String, String>?>(null)
    var problem by mutableStateOf<String?>(null)
    /** The locks as the user just chose them, until the PC says how they are. */
    var locking by mutableStateOf<Locks?>(null)
    val locks get() = Locks.of(state)
    val film = Film()
    var pictureProblem by mutableStateOf<String?>(null)
    /** While a PC is being connected: its name, then the digits. */
    var joining by mutableStateOf<Pc?>(null)
    var digits by mutableStateOf<String?>(null)
    var joinProblem by mutableStateOf<String?>(null)
    val visible get() = shown > 0

    override fun onCreate() {
        super.onCreate()
        Tongue.load(assets.open("tongues.txt").bufferedReader().readLines())
        Names.file = java.io.File(filesDir, "relays.json")
        pc = store.pc
        Watch.channels(this)
        registerActivityLifecycleCallbacks(object : ActivityLifecycleCallbacks {
            override fun onActivityStarted(a: Activity) { if (shown++ == 0) { main.removeCallbacks(later); open(); Talk.warm(this@App); Watch.seen(this@App); Calls.look(this@App); Hey.look(this@App) } }
            override fun onActivityStopped(a: Activity) { if (--shown == 0) main.postDelayed(later, 15_000) }
            override fun onActivityCreated(a: Activity, b: Bundle?) {}
            override fun onActivityResumed(a: Activity) {}
            override fun onActivityPaused(a: Activity) {}
            override fun onActivitySaveInstanceState(a: Activity, b: Bundle) {}
            override fun onActivityDestroyed(a: Activity) {}
        })
        val nets = getSystemService(ConnectivityManager::class.java)
        nets.registerDefaultNetworkCallback(object : ConnectivityManager.NetworkCallback() {
            var last: Network? = nets.activeNetwork
            override fun onAvailable(n: Network) { if (last != n) main.post { link?.again(); pairing?.again() }; last = n }
        })
    }

    private val phoneName: String get() = Settings.Global.getString(contentResolver, Settings.Global.DEVICE_NAME)?.takeIf { it.isNotBlank() } ?: Build.MODEL ?: "Android phone"

    fun open() {
        val p = pc ?: return
        if (link != null) return
        line = Link.Line.Looking
        lateinit var mine: Link
        mine = Link(p, phoneName, object : Link.Told {
            fun on(f: () -> Unit) { main.post { if (link === mine) f() } }
            override fun line(now: Link.Line) = on { val back = now == Link.Line.Here && line != now; line = now; Watch.look(this@App); if (back && watching) watch(true) }.also { val there = now == Link.Line.Here; if (link === mine) { val back = there && !luggage.there; luggage.there = there; if (back) luggage.parcels.anew() } }
            override fun word(w: Word) = on { word = w }
            override fun said(o: JsonObject) { if (o.text("t").startsWith("file")) { if (link === mine) luggage.parcels.said(o) } else on { hear(o) } }
            override fun piece(p: ByteArray) { if (link === mine) luggage.parcels.got(p) }
            override fun picture(jpeg: ByteArray) { film.show(jpeg); on { pictureProblem = null } }
            override fun sound(p: Piece) { if (link === mine) agent.sound(p) }
            override fun film(p: ByteArray) { film.show(p) { n, missing -> pictureProblem = null; mine.seen(n, missing) } }
            override fun arrived(id: String) = on { if (sending?.first == id) sending = null; luggage.arrived(id) }
            override fun lost(what: JsonObject) = on {
                if (sending?.first == what.text("id")) sending = null
                if ("files" in what) luggage.lost()?.let { if (it.isNotEmpty()) draft = it }
                when (what.text("t")) {
                    "do" -> problem = "Not sent: ${p.name} did not answer."
                    // Known only half a minute later. By then a newer request may have brought the picture.
                    "screen", "live" -> if (watching && !film.now) pictureProblem = "${p.name} did not answer."
                    "talk" -> if (what.on("on")) agent.end("${p.name} did not answer.")
                    "answer", "reply", "stop" -> problem = "That did not reach ${p.name}."
                    "open", "apps" -> shortcuts.lost(what.text("t"))
                    "say" -> agent.lost()
                    "lock" -> { locking = null; problem = "${p.name} did not answer, so its locks are as they were." }
                }
                if (what.text("t") !in listOf("screen", "live", "talk", "agent", "lock", "open", "apps", "icons", "say")) Talk.lost(this@App, "That did not reach the PC. Is it on and awake?")
                Watch.look(this@App)
            }
        })
        link = mine
    }

    /** The internet is there, as far as Android knows. Then it is the network that lets Raptra through to nobody. */
    private val online get() = getSystemService(ConnectivityManager::class.java).run { getNetworkCapabilities(activeNetwork)?.hasCapability(android.net.NetworkCapabilities.NET_CAPABILITY_VALIDATED) == true }
    /** Why the PC cannot be reached, and what to do. Null while it can, or while it is still being looked for. */
    fun trouble(): String? = when (line) {
        Link.Line.NoNet -> if (online) "This network lets Raptra through to none of its relays. Try mobile data, or another Wi-Fi." else "This phone has no internet right now."
        Link.Line.Silent -> word?.says(System.currentTimeMillis()) ?: Word.NOTHING
        else -> null
    }
    fun again() { link?.again(); line = Link.Line.Looking }

    fun close() { link?.end(); link = null; luggage.there = false; if (!watching) film.end() }

    private fun hear(o: JsonObject) {
        when (o.text("t")) {
            "state" -> { if (locking != null && (Locks.of(o) == locking || Locks.of(o) != locks || !o.part("lock")?.text("note").isNullOrEmpty())) locking = null; state = o; stateAt = android.os.SystemClock.elapsedRealtime(); Talk.look(this); if (!Watch.on && visible && Vigil.waits(o)) Watch.begin(this); Watch.look(this); agent.look() }
            "bell" -> bells.heard(o)
            "words" -> agent.words(o)
            "apps", "icons", "opened" -> shortcuts.heard(o)
            "noscreen" -> pictureProblem = o.text("why")
            "gone" -> forget("${pc?.name ?: "The PC"} removed this phone. Connect it again if that was not meant.")
        }
    }

    // What the user wants

    internal fun post(o: JsonObject, key: String?) { link?.post(o, key) }
    internal fun piece(p: ByteArray, other: Int) { link?.piece(p, other) }
    /** An order whose files the user takes back. */
    internal fun never() { sending = null; link?.ask("stop"); Watch.look(this) }

    /** `lang`: the language it was heard in. What is typed the PC reads itself. `alone`: without the files that were chosen. */
    fun ask(text: String, spoken: Boolean, lang: String? = null, alone: Boolean = false) {
        val t = text.trim()
        // An answer to a question is no order that files could go along with.
        val along = !alone && luggage.picked.isNotEmpty() && !Sort.small(t) && (t.isNotEmpty() || state?.part("question") == null)
        if (t.isEmpty() && !along) return
        problem = null
        open()
        if (along) {
            if (luggage.stuck()) return
            if (t.isNotEmpty()) store.tongue = lang ?: Tongue.of(t, store.tongue)
            luggage.give(t) { ids ->
                val id = link?.ask("do", mapOf("text" to JsonPrimitive(t), "spoken" to JsonPrimitive(spoken), "files" to JsonArray(ids.map { JsonPrimitive(it) })) + (if (lang != null) mapOf("lang" to JsonPrimitive(lang)) else emptyMap()))
                luggage.ordered(id)
                if (id != null) sending = id to t.ifEmpty { "Keep it on the PC" } else luggage.lost()
            }
            Talk.asked(this, spoken)
            Watch.begin(this)
            return
        }
        val id = link?.ask("do", mapOf("text" to JsonPrimitive(t), "spoken" to JsonPrimitive(spoken)) + (if (lang != null) mapOf("lang" to JsonPrimitive(lang)) else emptyMap())) ?: return
        if (Tongue.answer(t) == null) store.tongue = lang ?: Tongue.of(t, store.tongue)
        sending = id to t
        Talk.asked(this, spoken)
        if (!Sort.small(t)) store.recent = listOf(t) + store.recent
        Watch.begin(this)
    }
    fun answer(question: String, yes: Boolean) { Talk.quiet(); open(); link?.ask("answer", mapOf("q" to JsonPrimitive(question), "yes" to JsonPrimitive(yes))) }
    /** Raptra need not keep watch for this any longer. */
    fun unwatch(id: String) { link?.ask("unwatch", mapOf("id" to JsonPrimitive(id))) }
    fun stop() { Talk.quiet(); link?.ask("stop"); agent.end("Stopped.") }
    /** What was said to a question during a Live conversation. */
    fun reply(question: String, text: String) { link?.ask("reply", mapOf("q" to JsonPrimitive(question), "text" to JsonPrimitive(text))) }
    fun talk(on: Boolean, round: Long) { open(); link?.ask("talk", mapOf("on" to JsonPrimitive(on), "round" to JsonPrimitive(round)), true); if (watching) watch(false) }
    fun sound(p: Piece) { link?.sound(p) }
    /** Which Live model, by its name. */
    fun agent(name: String) { link?.ask("agent", mapOf("name" to JsonPrimitive(name)), true) }
    /** Nobody looks, and nothing runs: the line is not needed much longer. */
    fun closeSoon() { main.removeCallbacks(later); main.postDelayed(later, 5000) }
    fun clear() { problem = null; link?.ask("clear") }
    /** Written to the Live model, in the conversation that has this number. */
    fun write(text: String, round: Long, files: List<String> = emptyList()) { val id = link?.ask("say", mapOf("text" to JsonPrimitive(text), "round" to JsonPrimitive(round)) + (if (files.isEmpty()) emptyMap() else mapOf("files" to JsonArray(files.map { JsonPrimitive(it) })))); if (files.isNotEmpty()) luggage.ordered(id) }
    fun openOnPc(id: String) { problem = null; open(); link?.ask("open", mapOf("app" to JsonPrimitive(id)), true) }
    fun askApps() { open(); link?.ask("apps", instead = true) }
    fun askIcons(ids: List<String>, edge: Int) { link?.ask("icons", mapOf("of" to JsonArray(ids.map { JsonPrimitive(it) }), "edge" to JsonPrimitive(edge))) }
    private var lockSaid = 0L
    /** The blur on the display of the PC, and its keyboard and mouse. */
    fun lock(want: Locks) {
        problem = null
        open()
        lockSaid = maxOf(lockSaid + 1, System.currentTimeMillis())
        locking = want
        link?.ask("lock", want.message(lockSaid), true)
    }

    /** The live view is on the phone's screen. */
    var watching = false
        private set
    private val keep = Runnable { if (watching) watch(!film.now) }
    private val drop = Runnable { if (!watching) film.end() }
    /** Counts up each time the live page opens. By this the PC knows which “no longer” belongs to which look, whatever comes late. */
    private var look = 0L
    /** Asks for the live view, and every 20 seconds says that somebody still looks. */
    fun watch(whole: Boolean = true) {
        if (!watching) look = maxOf(look + 1, System.currentTimeMillis())
        watching = true
        main.removeCallbacks(keep)
        main.removeCallbacks(drop)
        val live = state?.on("live") == true
        // Paid by the megabyte: smaller, and with more patience.
        val dear = getSystemService(ConnectivityManager::class.java).isActiveNetworkMetered
        if (live) link?.ask("live", mapOf("on" to JsonPrimitive(true), "look" to JsonPrimitive(look), "soft" to JsonPrimitive(true), "edge" to JsonPrimitive(if (dear) 1280 else 1600), "rate" to JsonPrimitive(if (agent.on) (if (dear) 40 else 130) else if (dear) 60 else 200) /* the voices need room */, "whole" to JsonPrimitive(whole)), true)
        else if (line == Link.Line.Here && state != null) link?.ask("screen") // a PC from before the live view: a picture now and then
        main.postDelayed(keep, if (live) 20_000 else if (state == null) 500 else if (dear) 6000 else 2500)
    }
    fun unwatch() {
        if (!watching) return
        watching = false
        main.removeCallbacks(keep)
        if (state?.on("live") == true) link?.ask("live", mapOf("on" to JsonPrimitive(false), "look" to JsonPrimitive(look)), true)
        film.rest()
        main.postDelayed(drop, 180_000)
        pictureProblem = null
    }

    // Connecting a PC

    fun join(code: String?) {
        val p = code?.let { readCode(it) }
        if (p == null) { joinProblem = "That is not the code of a PC. On the PC open Raptra, Settings, Phone, and choose “Connect a phone”."; return }
        cancel()
        joining = p
        joinProblem = null
        lateinit var mine: Link
        mine = Link(p, phoneName, object : Link.Told {
            fun on(f: () -> Unit) { main.post { if (pairing === mine) f() } }
            override fun line(now: Link.Line) = on { joinProblem = when (now) { Link.Line.NoNet -> if (online) "This network lets Raptra through to none of its relays. Try mobile data, or another Wi-Fi." else "This phone has no internet right now."; Link.Line.Silent -> "The PC does not answer. Is it online? The code may also be too old: make a new one."; else -> null } }
            override fun digits(four: String) = on { digits = four }
            override fun said(o: JsonObject) = on {
                when (o.text("t")) {
                    "paired" -> {
                        val secret = bytes(o.text("secret"))
                        if (secret?.size == Crypto.SECRET) {
                            val own = Pc(o.text("id"), o.text("pc").ifBlank { p.name }, secret, p.relays)
                            store.pc = own
                            cancel()
                            close()
                            state = null
                            word = null
                            pc = own
                            open()
                        }
                    }
                    "refused" -> { cancel(); joinProblem = "It was refused on the PC." }
                }
            }
        })
        pairing = mine
    }
    fun cancel() { pairing?.end(); pairing = null; joining = null; digits = null }

    /** The PC forgets this phone too, when it can be reached. */
    fun leave() { link?.ask("leave"); val l = link; link = null; main.postDelayed({ l?.end() }, 3000); forget(null) }
    private fun forget(why: String?) {
        close()
        store.pc = null
        pc = null
        state = null
        word = null
        locking = null
        shortcuts.forget()
        luggage.forget()
        bells.forget()
        watching = false
        film.end()
        joinProblem = why
        agent.end(tell = false)
        Calls.look(this)
        Talk.drop()
        Watch.end(this)
    }
}
