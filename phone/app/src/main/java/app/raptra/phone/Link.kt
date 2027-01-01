package app.raptra.phone

import android.util.Log
import java.net.URLDecoder
import java.util.UUID
import java.util.concurrent.Executors
import java.util.concurrent.RejectedExecutionException
import java.util.concurrent.TimeUnit
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.contentOrNull
import kotlinx.serialization.json.doubleOrNull
import kotlinx.serialization.json.put
import kotlin.concurrent.thread

/** The PC this phone belongs to. */
class Pc(val id: String, val name: String, val secret: ByteArray, val relays: String)

fun JsonObject.text(name: String) = (this[name] as? JsonPrimitive)?.contentOrNull ?: ""
fun JsonObject.on(name: String) = (this[name] as? JsonPrimitive)?.booleanOrNull ?: false
fun JsonObject.number(name: String) = (this[name] as? JsonPrimitive)?.doubleOrNull
fun JsonObject.part(name: String) = this[name] as? JsonObject

/** Is it the code of a PC? A PC that has not been updated since the new name shows it with the old one. */
fun ours(code: String) = code.startsWith("raptra://pair?") || code.startsWith("freefall://pair?") || forWeb.containsMatchIn(code)
/** The one for an iPhone is a web address. Whoever scans it here means this phone. */
private val forWeb = Regex("^https://[^#]+#s=")

/** What the QR code says. */
fun readCode(text: String): Pc? {
    val s = text.trim()
    if (!ours(s)) return null
    val q = s.substringAfter(if (forWeb.containsMatchIn(s)) '#' else '?').split('&').mapNotNull { p -> p.split('=', limit = 2).takeIf { it.size == 2 } }.associate { it[0] to runCatching { URLDecoder.decode(it[1].replace("+", "%2B"), "UTF-8") }.getOrDefault("") }
    val secret = bytes(q["s"]) ?: return null
    return if (secret.size == Crypto.SECRET) Pc("", q["n"].orEmpty().ifBlank { "Your PC" }, secret, q["r"].orEmpty()) else null
}

fun bytes(s: String?): ByteArray? = try { s?.let { java.util.Base64.getUrlDecoder().decode(it) } } catch (_: IllegalArgumentException) { null }

/**
 * The conversation with the PC: says hello, keeps in touch, sends again what did not arrive, and never does anything twice.
 * Everything happens on one thread of its own.
 */
class Link(private val pc: Pc, private val phone: String, private val told: Told) {
    enum class Line { NoNet, Looking, Silent, Here }

    interface Told {
        fun line(now: Line)
        /** The PC's last word, read at a relay. */
        fun word(w: Word) {}
        fun said(o: JsonObject)
        fun picture(jpeg: ByteArray) {}
        /** Pieces of the live view. */
        fun film(p: ByteArray) {}
        /** The voice of the Live model, perhaps twice and not in order. */
        fun sound(p: Piece) {}
        /** A piece of a file. */
        fun piece(p: ByteArray) {}
        fun digits(four: String) {}
        /** What was asked for did not reach the PC. */
        fun lost(what: JsonObject) {}
        fun arrived(id: String) {}
    }

    private class Waiting(val what: JsonObject, val since: Long, var sent: Long = 0, var times: Int = 0)

    private val work = Executors.newSingleThreadScheduledExecutor { Thread(it, "link").apply { isDaemon = true } }
    private val to = Crypto.topic(pc.secret, "pc")
    @Volatile private var relays: List<Relay>
    /** When each relay last brought something from the PC. */
    private val brought = HashMap<Relay, Long>()
    private var spares = false
    /** The phone came into another network. */
    @Volatile private var moved = 0L
    private val hellos = ArrayDeque<Crypto.Hello>()
    private var session: Session? = null
    private var began = now()
    private var helloAt = 0L
    private var pingAt = 0L
    private var heard = 0L
    /** The PC said something since the welcome. Until then the first question may have been lost. */
    private var spoke = false
    private val waiting = LinkedHashMap<String, Waiting>()
    private var line: Line? = null
    /** The newest one, and when it was read. */
    private var word: Word? = null
    private var wordAt = 0L
    private var over = false

    init {
        relays = emptyList()
        relays = RelayAddress.all(pc.relays).map { relay(it) }
        work.scheduleWithFixedDelay({ try { look() } catch (e: RuntimeException) { Log.w("Raptra", "look", e) } }, 200, 500, TimeUnit.MILLISECONDS)
    }

    private fun relay(a: RelayAddress): Relay {
        lateinit var r: Relay
        r = Relay(a, Crypto.topic(pc.secret, "phone"), { b -> later { if (got(b)) brought[r] = now() } }, { later { if (up()) { helloAt = 0; pingAt = 0 }; look() } })
        return r
    }

    private fun now() = System.nanoTime() / 1_000_000
    private fun up() = relays.any { it.up }
    private fun later(f: () -> Unit) { try { work.execute(f) } catch (_: RejectedExecutionException) { } }

    /** Something for the PC to do. Returns the id under which `arrived` or `lost` tells what became of it. `instead`: what was asked before of this kind no longer counts. */
    fun ask(kind: String, more: Map<String, JsonElement> = emptyMap(), instead: Boolean = false): String {
        val id = UUID.randomUUID().toString().replace("-", "")
        val o = JsonObject(mapOf<String, JsonElement>("t" to JsonPrimitive(kind), "id" to JsonPrimitive(id)) + more)
        later { if (instead) waiting.values.removeAll { it.what.text("t") == kind }; waiting[id] = Waiting(o, now()); look() }
        return id
    }

    /** This piece of the live view is on the screen. Sent once: the next one says it again. */
    fun seen(n: Long, missing: Boolean) = later { session?.let { post(it, buildJsonObject { put("t", "seen"); put("n", n); if (missing) put("whole", true) }, if (missing) null else "seen") } }

    /** What the microphone hears, for the Live model. Over two relays: the PC takes each piece once. */
    fun sound(p: Piece) = later {
        val s = session ?: return@later
        val packet = s.pack(p.bytes())
        // Two ways are enough, those over which the PC answered last.
        for (r in relays.filter { it.up }.sortedByDescending { brought[it] ?: 0 }.take(2)) r.send(to, packet, true)
    }

    /** Something that needs no answer, such as what has come of a file. */
    fun post(o: JsonObject, key: String? = null) = later { session?.let { post(it, o, key) } }
    /** A piece of a file: over one relay, the quicker one, and behind everything else. `other`: another one, because that one swallows them. */
    fun piece(p: ByteArray, other: Int) = later {
        val s = session ?: return@later
        val ways = relays.filter { it.up }.sortedByDescending { brought[it] ?: 0 }
        if (ways.isNotEmpty()) ways[other % ways.size].send(to, s.pack(p), late = true)
    }

    fun again() { moved = now(); thread(isDaemon = true) { relays.forEach { it.again() } } }

    fun end() {
        later {
            if (over) return@later
            session?.let { post(it, buildJsonObject { put("t", "bye") }) }
            over = true
            work.schedule({ relays.forEach { it.end() }; work.shutdown() }, 300, TimeUnit.MILLISECONDS)
        }
    }

    private fun out(p: ByteArray, soon: Boolean = false, key: String? = null) = relays.forEach { it.send(to, p, soon, key) }
    /** `key`: of what still waits under this name only the newest goes out. */
    private fun post(s: Session, o: JsonObject, key: String? = null) = out(s.pack(byteArrayOf(0) + o.toString().toByteArray()), key = key)

    private fun look() {
        if (over) return
        val t = now()
        val s = session
        // Not found at the usual relays: this network or the PC's lets only web pages through. Then the two meet at the others.
        val since = maxOf(began, moved)
        if (!spares && (heard < since && t - since > 4000 || t - maxOf(heard, since) > 15_000)) {
            spares = true
            relays = relays + RelayAddress.spare(pc.relays).map { relay(it) }
        }
        if (up()) {
            if (s == null || t - heard > GONE) {
                if (t - helloAt > 3500 || helloAt == 0L) {
                    helloAt = t
                    val h = Crypto.hello(pc.secret, buildJsonObject { put("name", phone); put("v", 1) }.toString().toByteArray())
                    hellos.addLast(h)
                    if (hellos.size > 4) hellos.removeFirst()
                    out(h.packet)
                }
            }
            if (s != null) {
                // One that was not answered is repeated soon; otherwise now and then.
                if (pingAt == 0L || t - pingAt > (if (!spoke) 1_500 else if (heard >= pingAt) 12_000 else 3_000)) { pingAt = t; post(s, buildJsonObject { put("t", "ping"); put("over", relays.filter { it.up }.joinToString(" ") { it.address.host }) }, "ping") }
                for (w in waiting.values) if (w.sent == 0L || t - w.sent > (if (w.times < 3) 1500 else 3000)) { w.sent = t; w.times++; post(s, w.what) }
            }
        }
        val old = waiting.values.filter { t - it.since > 25_000 }
        for (w in old) { waiting.remove(w.what.text("id")); told.lost(w.what) }
        val l = when {
            s != null && t - heard < GONE && up() -> Line.Here
            !up() -> if (t - since > 12_000) Line.NoNet else Line.Looking
            t - maxOf(heard, since) > 14_000 -> Line.Silent
            // It said itself that it is not there. A moment, in case that is from before it came back.
            word?.gone == true && t - maxOf(since, wordAt) > 2500 -> Line.Silent
            else -> Line.Looking
        }
        if (l != line) { line = l; told.line(l) }
    }

    /** True: it is from the PC. */
    private fun got(p: ByteArray): Boolean {
        if (over) return false
        if (Crypto.isNote(p)) { Crypto.note(pc.secret, p)?.let { read(it) }; return false }
        if (Crypto.isWelcome(p)) {
            val (s, _) = hellos.firstNotNullOfOrNull { Crypto.welcomed(pc.secret, it, p) } ?: return false
            if (session?.id.contentEquals(s.id)) return true
            if (session != null && now() - heard < GONE) return true // an answer to an older hello
            session = s
            hellos.clear()
            heard = now()
            spoke = false
            pingAt = 0
            for (w in waiting.values) w.sent = 0
            told.digits(Crypto.digits(s))
            look()
            return true
        }
        val plain = session?.unpack(p) ?: return false
        heard = now()
        spoke = true
        if (plain.isEmpty()) return true
        if (plain[0] == 1.toByte()) { told.picture(plain.copyOfRange(1, plain.size)); return true }
        if (plain[0] == 2.toByte()) { told.film(plain); return true }
        if (plain[0] == Piece.MARK) { Piece.read(plain)?.let { told.sound(it) }; return true }
        if (plain[0] == Parcel.MARK) { told.piece(plain); return true }
        val o = try { Json.parseToJsonElement(String(plain, 1, plain.size - 1)) as? JsonObject } catch (_: IllegalArgumentException) { null } ?: return true
        if (o.text("t") == "got") { if (waiting.remove(o.text("id")) != null) told.arrived(o.text("id")) } else told.said(o)
        look()
        return true
    }

    /** Each relay keeps one, and not every relay got the newest. */
    private fun read(note: ByteArray) {
        val w = try { (Json.parseToJsonElement(String(note)) as? JsonObject)?.let { Word.read(it) } } catch (_: IllegalArgumentException) { null } ?: return
        val old = word
        if (old != null && w.at <= old.at) return
        word = w
        wordAt = now()
        told.word(w)
        // It is there again, or just went away: nobody waits for the next round.
        if (!w.gone && (old == null || old.gone)) helloAt = 0
        if (w.gone && session != null && (old?.gone == false || Math.abs(System.currentTimeMillis() - w.at) < 60_000)) { heard = minOf(heard, now() - GONE); helloAt = now(); pingAt = now() } // not at once: it may still answer while it leaves
        look()
    }

    private companion object { const val GONE = 20_000L }
}
