package app.raptra.phone

import java.io.Closeable
import java.io.File
import java.io.IOException
import java.io.RandomAccessFile
import java.nio.ByteBuffer
import java.nio.channels.FileChannel
import java.security.SecureRandom
import java.util.TreeMap
import java.util.TreeSet
import java.util.concurrent.Executors
import java.util.concurrent.RejectedExecutionException
import java.util.concurrent.ScheduledFuture
import java.util.concurrent.TimeUnit
import kotlin.math.max
import kotlin.math.min
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.intOrNull
import kotlinx.serialization.json.longOrNull
import kotlinx.serialization.json.put

/*
 * Files between this phone and the PC. The same rules as in Core/Parcels.cs on the PC and web/js/parcel.js:
 *
 *   {"t":"file","f":16 hex digits,"name","size","type"}   the one that has it offers it, again after every break
 *   [4][f, 8 bytes][number, 4 bytes][up to 128 KB]        its pieces, over one relay, sealed like everything else
 *   {"t":"filegot","f","to":n,"more":[...],"done"}        the other one has all pieces before n, and these beyond it
 *   {"t":"fileno","f","why"}, {"t":"filestop","f"}        it is not wanted; it is not sent any more
 */

object Parcel {
    const val MARK: Byte = 4
    const val PIECE = 128 * 1024
    const val HEAD = 13
    private val hex = Regex("[0-9a-f]{16}")
    private val chance = SecureRandom()

    fun named(f: String) = hex.matches(f)
    fun name() = ByteArray(8).also { chance.nextBytes(it) }.joinToString("") { "%02x".format(it) }
    fun count(size: Long) = max(1L, (size + PIECE - 1) / PIECE).toInt()
    fun length(size: Long, n: Int) = min(PIECE.toLong(), size - n.toLong() * PIECE).toInt()
    fun pack(f: String, n: Int, data: ByteArray): ByteArray = ByteBuffer.allocate(HEAD + data.size).put(MARK).putLong(java.lang.Long.parseUnsignedLong(f, 16)).putInt(n).put(data).array()
    /** Which file, and which piece of it. */
    fun read(p: ByteArray): Pair<String, Int>? = if (p.size > HEAD && p[0] == MARK) ByteBuffer.wrap(p, 1, 12).let { "%016x".format(it.long) to it.int } else null

    fun size(b: Long): String {
        fun short(x: Double, digits: Int) = "%.${digits}f".format(java.util.Locale.US, x).trimEnd('0').trimEnd('.')
        return when { b < 1000 -> "$b bytes"; b < 1_000_000 -> "${Math.round(b / 1000.0)} KB"; b < 1_000_000_000 -> "${short(b / 1e6, 1)} MB"; else -> "${short(b / 1e9, 2)} GB" }
    }
    private val odd = Regex("[\\u0000-\\u001f\\u007f-\\u009f\\u200e\\u200f\\u061c\\u202a-\\u202e\\u2066-\\u2069\\ufeff]")
    /** A name without a folder in it, and without signs that turn it around. */
    fun clean(s: String) = s.split('/', '\\').last().replace(odd, "").trim().ifEmpty { "file" }.let { if (it.length <= 150) it else it.take(140) + it.takeLast(10) }
}

/** What goes out: which piece next, and when one has to go again. How much is on the way at once follows the delay. */
class Sending(size: Long) {
    private class Away(val at: Long, val again: Boolean, var passed: Int = 0)

    val count = Parcel.count(size)
    private val there = java.util.BitSet(count)
    private val away = TreeMap<Int, Away>()
    private val again = TreeSet<Int>()
    private var next = 0
    private var have = 0
    private var room = 2.0
    private var patience = 0
    private var rtt = 0.0
    private var quick = Double.MAX_VALUE
    private var calm = false
    private var calmed = 0L
    var done = false
        private set
    var lost = 0
        private set
    /** Several in a row did not arrive: another relay may be better. */
    var silent = 0
        private set
    val part get() = if (done) 1f else have / count.toFloat()
    /** Every piece is there, and only the word that it is whole is missing. */
    val all get() = !done && have == count

    fun next(now: Long): Int? {
        if (done) return null
        if (away.isNotEmpty() && now - away.values.maxOf { it.at } > (if (rtt > 0) max(5000.0, rtt * 4) else 20_000.0) * (1 shl patience)) {
            again += away.keys
            lost += away.size
            away.clear()
            room = LEAST
            calm = true
            silent++
            // On a slow line they are only late. Without more patience the same pieces would fill it again and again.
            patience = min(if (rtt > 0) 1 else 3, patience + 1)
        }
        if (away.size >= room.toInt()) return null
        val once = again.pollFirst()
        val go = once ?: run { next = there.nextClearBit(next); if (next >= count) return null; next++ }
        away[go] = Away(now, once != null)
        return go
    }

    fun got(to: Int, more: List<Int>, all: Boolean, now: Long) {
        if (all) { done = true; return }
        var news = 0
        fun has(n: Int) {
            if (n !in 0 until count || there[n]) return
            there.set(n)
            have++
            again -= n
            val a = away.remove(n) ?: return
            news++
            if (a.again) return // of which of the two is this the answer?
            val took = (now - a.at).toDouble()
            patience = 0
            rtt = if (rtt == 0.0) took else rtt * 0.8 + took * 0.2
            quick = min(quick, took)
        }
        var n = there.nextClearBit(0)
        while (n < min(to, count)) { has(n); n = there.nextClearBit(n) }
        more.forEach { has(it) }
        if (news == 0) return
        silent = 0
        val last = more.maxOrNull() ?: (to - 1)
        for ((i, a) in away.headMap(last, false).toList()) {
            a.passed += news
            if (a.passed < 3) continue
            away -= i
            again += i
            lost++
            slower(now, 0.7)
        }
        if (rtt > quick * 2 + 700) slower(now, 0.8) else room = min(MOST, room + if (calm) news / room else news.toDouble())
    }
    private fun slower(now: Long, by: Double) {
        calm = true
        if (now - calmed < max(500.0, rtt)) return
        calmed = now
        room = max(LEAST, room * by)
    }
    /** A new line: what was on the way is gone. */
    fun anew() { again += away.keys; away.clear(); room = 2.0; rtt = 0.0; quick = Double.MAX_VALUE; calm = false }
    /** The PC knows nothing of it any more. */
    fun fromStart() { there.clear(); again.clear(); away.clear(); next = 0; have = 0; done = false; anew() }

    private companion object { const val MOST = 24.0; const val LEAST = 2.0 }
}

/** What comes in: pieces that become a file. */
class Receiving(val file: File, val size: Long) : Closeable {
    private val to = RandomAccessFile(file, "rw").apply { setLength(size) }
    val count = Parcel.count(size)
    private val there = java.util.BitSet(count).apply { if (size == 0L) set(0) }
    val done get() = there.cardinality() == count
    val part get() = there.cardinality() / count.toFloat()

    fun put(n: Int, piece: ByteArray): Boolean {
        if (n !in 0 until count || there[n] || piece.size - Parcel.HEAD != Parcel.length(size, n)) return false
        to.seek(n.toLong() * Parcel.PIECE)
        to.write(piece, Parcel.HEAD, piece.size - Parcel.HEAD)
        there.set(n)
        return true
    }
    fun has(): Pair<Int, List<Int>> {
        val first = there.nextClearBit(0)
        val more = generateSequence(there.nextSetBit(first).takeIf { it >= 0 }) { i -> there.nextSetBit(i + 1).takeIf { it >= 0 } }.take(40).toList()
        return first to more
    }
    override fun close() = to.close()
}

/** A file somewhere on this phone. It stays open, so that nobody has to ask for it again. */
class Source(private val from: FileChannel, private val also: Closeable? = null) : Closeable {
    val size = from.size()
    @Throws(IOException::class)
    fun read(n: Int): ByteArray {
        val b = ByteBuffer.allocate(Parcel.length(size, n))
        while (b.hasRemaining()) if (from.read(b, n.toLong() * Parcel.PIECE + b.position()) < 0) throw IOException("shorter than before")
        return b.array()
    }
    override fun close() { try { from.close() } catch (_: IOException) { }; try { also?.close() } catch (_: IOException) { } }
}

/**
 * The files on their way, in both directions. Everything happens on one thread of its own, and nothing here knows Android,
 * so that it can be tested without a phone.
 */
class Parcels(private val folder: File, private val told: Told) {
    interface Told {
        fun post(o: JsonObject, key: String?)
        /** `other`: over another relay, because that one swallows them. */
        fun piece(p: ByteArray, other: Int)
        /** Is the PC there? */
        fun here(): Boolean
        fun changed()
        fun came(file: File, name: String, type: String)
        fun room(): Long
    }
    enum class State { Waits, Goes, There, Failed, Gone }

    class Item internal constructor(val f: String, val name: String, val size: Long, val type: String, val of: String?, internal val from: Source) {
        internal val way = Sending(size)
        internal var offered = 0L
        internal var heard = 0L
        @Volatile var state = State.Waits
            internal set
        @Volatile var part = 0f
            internal set
        @Volatile var why: String? = null
            internal set
    }
    private class In(val into: Receiving, val name: String, val type: String, var heard: Long) { val began = heard; var news = false; var toldAt = 0L; var fresh = true }

    private val work = Executors.newSingleThreadScheduledExecutor { Thread(it, "files").apply { isDaemon = true } }
    private val out = mutableListOf<Item>()
    private val comes = HashMap<String, In>()
    private val done = LinkedHashSet<String>()
    private var clock: ScheduledFuture<*>? = null
    private var shown = 0L
    @Volatile var busy = false
        private set
    class Coming(val name: String, val size: Long, val part: Float)
    /** What comes from the PC right now, once it takes longer than a moment. */
    @Volatile var coming: Coming? = null
        private set

    init { later { folder.mkdirs(); folder.listFiles()?.forEach { if (it.name.endsWith(".part")) it.delete() } } }

    private fun now() = System.nanoTime() / 1_000_000
    private fun later(f: () -> Unit) { try { work.execute { try { f() } catch (e: RuntimeException) { android.util.Log.w("Raptra", "files", e) } } } catch (_: RejectedExecutionException) { } }

    /** `of`: it is the small picture of another one, for the model on the PC. It goes before that one. */
    fun send(from: Source, name: String, type: String, of: Item? = null): Item {
        val i = Item(Parcel.name(), Parcel.clean(name), from.size, type, of?.f, from)
        later {
            if (of != null && of.state == State.Gone) { drop(i); return@later }
            val at = if (of == null) -1 else out.indexOf(of)
            if (of != null) out.add(max(0, at), i) else out += i
            wake()
        }
        return i
    }
    /** Taken back: the PC throws away what it has of it. */
    fun back(i: Item) = later { for (o in out.filter { it === i || it.of == i.f }) drop(o); if (i.state != State.Gone) drop(i); told.changed() }
    private fun drop(i: Item) { told.post(buildJsonObject { put("t", "filestop"); put("f", i.f) }, null); out -= i; i.state = State.Gone; i.from.close() }
    /** The line is new. What the PC has of a file it says when it is offered again. */
    fun anew() = later { for (o in out) if (o.state == State.Goes) { o.state = State.Waits; o.offered = 0 }; wake() }

    fun said(o: JsonObject) = later {
        val f = o.text("f")
        if (!Parcel.named(f)) return@later
        val i = out.find { it.f == f }
        when (o.text("t")) {
            "filegot" -> if (i != null) {
                i.heard = now()
                if (i.state == State.Waits) i.state = State.Goes
                if (o.on("new") && i.way.part > 0) i.way.fromStart()
                i.way.got((o["to"] as? JsonPrimitive)?.intOrNull ?: 0, (o["more"] as? JsonArray)?.take(64)?.mapNotNull { (it as? JsonPrimitive)?.intOrNull }.orEmpty(), o.on("done"), now())
                i.part = i.way.part
                if (i.way.done) end(i, State.There)
                told.changed()
                tick()
            }
            "fileno" -> if (i != null) { i.why = o.text("why").ifEmpty { "The PC did not take it." }; end(i, State.Failed); told.changed(); tick() }
            "filestop" -> comes.remove(f)?.let { it.into.close(); it.into.file.delete(); told.changed(); tick() }
            "file" -> offered(f, o)
        }
    }
    private fun end(i: Item, how: State) { i.state = how; i.from.close(); out -= i }

    private fun all(f: String) = told.post(buildJsonObject { put("t", "filegot"); put("f", f); put("done", true) }, "filegot $f")
    private fun offered(f: String, o: JsonObject) {
        if (f in done) { all(f); return }
        val i = comes[f] ?: run {
            val size = (o["size"] as? JsonPrimitive)?.longOrNull ?: return
            if (size < 0) return
            fun no(why: String) = told.post(buildJsonObject { put("t", "fileno"); put("f", f); put("why", why) }, null)
            if (comes.size >= TOGETHER) { no("Too many files at once."); return }
            if (size > told.room()) { no("The phone has too little space left for it."); return }
            val into = try { folder.mkdirs(); Receiving(File(folder, "$f.part"), size) } catch (_: IOException) { no("The phone could not write it down."); return }
            In(into, Parcel.clean(o.text("name")), o.text("type").take(100), now()).also { comes[f] = it }
        }
        i.heard = now()
        tell(f, i)
        over(f, i)
        wake()
    }
    fun got(p: ByteArray) = later {
        val (f, n) = Parcel.read(p) ?: return@later
        val i = comes[f] ?: run { if (f in done) all(f); return@later }
        i.heard = now()
        // Also for one that was there already: its answer may have got lost.
        i.news = true
        try { i.into.put(n, p) } catch (_: IOException) {
            comes -= f
            i.into.close(); i.into.file.delete()
            told.post(buildJsonObject { put("t", "fileno"); put("f", f); put("why", "The phone could not write it down.") }, null)
            return@later
        }
        over(f, i)
        wake()
    }
    private fun tell(f: String, i: In) {
        val (to, more) = i.into.has()
        told.post(buildJsonObject { put("t", "filegot"); put("f", f); put("to", to); put("more", JsonArray(more.map { JsonPrimitive(it) })); if (i.fresh) put("new", true) }, if (i.fresh) null else "filegot $f")
        i.fresh = false; i.news = false; i.toldAt = now()
    }
    private fun over(f: String, i: In) {
        if (!i.into.done) return
        comes -= f
        done += f
        if (done.size > 300) done -= done.first()
        i.into.close()
        all(f)
        val to = File(folder, f)
        if (i.into.file.renameTo(to)) told.came(to, i.name, i.type)
        told.changed()
    }

    private fun wake() { if (clock == null) clock = work.scheduleWithFixedDelay({ try { tick() } catch (e: RuntimeException) { android.util.Log.w("Raptra", "files", e) } }, 100, 100, TimeUnit.MILLISECONDS); tick() }
    private fun tick() {
        val t = now()
        for ((f, i) in comes.toList()) {
            if (i.news && t - i.toldAt > 200) tell(f, i)
            if (t - i.heard > FORGOTTEN) { comes -= f; i.into.close(); i.into.file.delete() }
        }
        // One after the other: two at once would only take from each other.
        val o = out.firstOrNull()
        if (o != null && told.here()) {
            val waits = o.state == State.Waits
            // Offered until it is taken. Offered again, it is a small question: how far are you? An answer that got lost comes back at once that way.
            if (o.offered == 0L || t - (if (waits) o.offered else maxOf(o.offered, o.heard)) > (if (o.way.all) 1000 else 3000)) {
                o.offered = t
                if (waits) o.way.anew()
                told.post(buildJsonObject { put("t", "file"); put("f", o.f); put("name", o.name); put("size", o.size); put("type", o.type); if (o.of != null) put("of", o.of) }, "file ${o.f}")
            }
            if (!waits) while (true) {
                val n = o.way.next(t) ?: break
                val b = try { o.from.read(n) } catch (_: IOException) {
                    told.post(buildJsonObject { put("t", "filestop"); put("f", o.f) }, null)
                    o.why = "This phone could not read it any more. Choose it again."
                    end(o, State.Failed)
                    told.changed()
                    break
                }
                told.piece(Parcel.pack(o.f, n, b), o.way.silent)
            }
        }
        coming = comes.values.firstOrNull { t - it.heard < 10_000 && t - it.began > 1000 }?.let { Coming(it.name, it.into.size, it.into.part) }
        busy = out.isNotEmpty() || comes.isNotEmpty()
        if (!busy) { clock?.cancel(false); clock = null; told.changed() } else if (t - shown > 300) { shown = t; told.changed() }
    }
    fun end() { later { out.toList().forEach { drop(it) }; comes.values.forEach { it.into.close(); it.into.file.delete() }; comes.clear() } }

    private companion object { const val TOGETHER = 60; const val FORGOTTEN = 15 * 60_000L }
}
