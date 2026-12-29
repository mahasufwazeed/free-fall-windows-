package app.raptra.phone

import java.io.File
import java.io.RandomAccessFile
import java.nio.file.Files
import java.util.concurrent.Executors
import java.util.concurrent.TimeUnit
import kotlin.random.Random
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put
import org.junit.After
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

/** The same as tests/Raptra.Tests/Files.cs on the PC and web/tests/files.test.mjs. */
class ParcelTest {
    private class Run(val done: Boolean, val seconds: Double, val sent: Int, val lost: Int, val count: Int) { override fun toString() = "done $done, $seconds s, $sent of $count sent, $lost lost" }

    /** A line made up here, in made-up time. */
    private fun over(size: Long, loses: Double, delay: Int, rate: Double, seed: Int): Run {
        val r = Random(seed)
        val from = Sending(size)
        val there = java.util.BitSet()
        val pieces = ArrayDeque<Pair<Double, Int>>()
        val answers = ArrayDeque<Triple<Double, Pair<Int, List<Int>>, Boolean>>()
        var free = 0.0
        var sent = 0
        var now = 0L
        while (now < 600_000 && !from.done) {
            while (true) { val n = from.next(now) ?: break; sent++; free = maxOf(free, now.toDouble()) + Parcel.length(size, n) * 1000 / rate; if (r.nextDouble() >= loses) pieces += (free + delay) to n }
            while (pieces.isNotEmpty() && pieces.first().first <= now) {
                there.set(pieces.removeFirst().second)
                val to = there.nextClearBit(0)
                val more = generateSequence(there.nextSetBit(to).takeIf { it >= 0 }) { i -> there.nextSetBit(i + 1).takeIf { it >= 0 } }.take(40).toList()
                if (r.nextDouble() >= loses) answers += Triple(now + delay.toDouble(), to to more, there.cardinality() == from.count)
            }
            while (answers.isNotEmpty() && answers.first().first <= now) { val (_, has, all) = answers.removeFirst(); from.got(has.first, has.second, all, now) }
            now += 5
        }
        return Run(from.done, now / 1000.0, sent, from.lost, from.count)
    }

    @Test fun aGoodLine() { val r = over(10_000_000, 0.0, 300, 1.5e6, 1); assertTrue("$r", r.done && r.sent == r.count && r.seconds < 20) }
    @Test fun aSlowLineGetsNoMoreThanItCanTake() {
        val r = over(3_000_000, 0.0, 400, 60e3, 2)
        assertTrue("$r", r.done && r.sent <= r.count + 3 && r.seconds < 75)
        val c = over(1_000_000, 0.0, 500, 20e3, 8)
        assertTrue("$c", c.done && c.lost == 0)
    }
    @Test fun verySlowLines() { for (rate in listOf(12e3, 8e3, 5e3)) { val r = over(1_500_000, 0.0, 1500, rate, 4); assertTrue("$rate: $r", r.done && r.sent <= r.count + 6 && r.seconds < 1.5e6 / rate * 1.5) } }
    @Test fun linesThatLoseSome() { for ((loses, seed) in listOf(0.02 to 3, 0.1 to 4, 0.3 to 5)) { val r = over(4_000_000, loses, 300, 8e5, seed); assertTrue("$loses: $r", r.done) } }

    @Test fun piecesLookTheSameAsOnThePc() {
        val p = Parcel.pack("0123456789abcdef", 70000, byteArrayOf(1, 2, 3))
        assertEquals("04" + "0123456789abcdef" + "00011170" + "010203", p.joinToString("") { "%02x".format(it) })
        assertEquals("0123456789abcdef" to 70000, Parcel.read(p))
        assertEquals("fedcba9876543210" to 1, Parcel.read(Parcel.pack("fedcba9876543210", 1, byteArrayOf(1))))
        assertNull(Parcel.read(p.copyOf(13)))
        assertEquals(listOf("999 bytes", "24 KB", "1.3 MB", "3.2 GB"), listOf(999L, 24_400L, 1_250_000L, 3_200_000_000L).map { Parcel.size(it) })
        assertEquals("btxt.exe", Parcel.clean("..\\..\\a/b\u202etxt.exe"))
        assertEquals("file", Parcel.clean("/"))
    }

    /** Two ends, 20 ms apart. */
    private inner class Pair2(val loses: Double = 0.0) {
        val folder: File = Files.createTempDirectory("parcels").toFile()
        val line = Executors.newScheduledThreadPool(1)
        @Volatile var cut = false
        @Volatile var pieces = 0
        /** So many of the last answers get lost. */
        val eats = java.util.concurrent.atomic.AtomicInteger()
        val came = java.util.concurrent.CopyOnWriteArrayList<Triple<Int, String, ByteArray>>()
        val chance = Random(7)
        val ends = List(2) { i ->
            Parcels(File(folder, "$i"), object : Parcels.Told {
                fun go(f: () -> Unit) { if (!cut && chance.nextDouble() >= loses) line.schedule(f, 20, TimeUnit.MILLISECONDS) }
                override fun post(o: JsonObject, key: String?) = if (o.on("done") && eats.getAndDecrement() > 0) Unit else go { other(i).said(o) }
                override fun piece(p: ByteArray, other: Int) { pieces++; go { other(i).got(p) } }
                override fun here() = !cut
                override fun changed() {}
                override fun came(file: File, name: String, type: String) { came += Triple(i, name, file.readBytes()); file.delete() }
                override fun room() = 100_000_000L
            })
        }
        fun other(i: Int): Parcels = ends[1 - i]
        fun source(b: ByteArray): Source { val f = File.createTempFile("from", "", folder); f.writeBytes(b); val r = RandomAccessFile(f, "r"); return Source(r.channel, r) }
    }
    private val made = mutableListOf<Pair2>()
    private fun pair(loses: Double = 0.0) = Pair2(loses).also { made += it }
    @After fun away() { for (p in made) { p.ends.forEach { it.end() }; Thread.sleep(80); p.line.shutdownNow(); p.folder.deleteRecursively() } }
    private fun until(ms: Long = 15_000, f: () -> Boolean): Boolean { val end = System.nanoTime() + ms * 1_000_000; while (!f()) { if (System.nanoTime() > end) return false; Thread.sleep(10) }; return true }

    @Test fun theLastAnswerGetsLostAndIsAskedForAgain() {
        for (n in listOf(0, 300_000)) {
            val p = pair()
            p.eats.set(2)
            val item = p.ends[0].send(p.source(Random(n).nextBytes(n)), "x.txt", "")
            assertTrue("$n: ${item.state} ${p.eats}", until(8000) { item.state == Parcels.State.There })
            assertEquals(1, p.came.size)
        }
    }
    @Test fun severalFilesOverALineThatLosesSome() {
        val p = pair(0.05)
        val one = Random(1).nextBytes(1_300_000)
        val two = Random(2).nextBytes(90_000)
        val all = listOf(p.ends[0].send(p.source(one), "photo.jpg", "image/jpeg"), p.ends[0].send(p.source(two), "letter.pdf", ""), p.ends[0].send(p.source(ByteArray(0)), "empty.txt", ""))
        assertTrue(all.joinToString { "${it.state} ${it.part}" }, until(25_000) { all.all { it.state == Parcels.State.There } })
        assertEquals(listOf("photo.jpg", "letter.pdf", "empty.txt"), p.came.map { it.second })
        assertArrayEquals(one, p.came[0].third)
        assertArrayEquals(two, p.came[1].third)
        assertTrue(until { !p.ends[0].busy && !p.ends[1].busy })
    }

    @Test fun afterABreakItGoesOn() {
        val p = pair()
        val film = Random(3).nextBytes(8_000_000)
        val i = p.ends[0].send(p.source(film), "film.mov", "")
        assertTrue(until { i.part > 0.2f })
        p.cut = true
        val had = i.part
        Thread.sleep(300)
        p.pieces = 0
        p.cut = false
        p.ends[0].anew()
        assertTrue(until { p.came.size == 1 })
        assertArrayEquals(film, p.came[0].third)
        assertTrue("${p.pieces} after $had", p.pieces <= Parcel.count(8_000_000) * (1 - had) + 26)
    }

    @Test fun takenBackAndRefused() {
        val p = pair()
        val i = p.ends[0].send(p.source(Random(4).nextBytes(6_000_000)), "x.mov", "")
        assertTrue(until { p.pieces > 3 })
        p.ends[0].back(i)
        assertTrue(until { !p.ends[1].busy && i.state == Parcels.State.Gone })
        assertEquals(0, p.came.size)
        val large = p.ends[0].send(p.source(ByteArray(10)), "y.txt", "")
        p.ends[0].said(buildJsonObject { put("t", "fileno"); put("f", large.f); put("why", "It is too large.") })
        assertTrue(until { large.state == Parcels.State.Failed && large.why == "It is too large." })
    }

    @Test fun theSmallPictureOfAFilmGoesFirst() {
        val p = pair()
        p.cut = true
        val film = p.ends[0].send(p.source(Random(5).nextBytes(400_000)), "film.mp4", "video/mp4")
        val look = p.ends[0].send(p.source(Random(6).nextBytes(20_000)), "look.jpg", "image/jpeg", film)
        assertEquals(film.f, look.of)
        p.cut = false
        assertTrue(until { film.state == Parcels.State.There })
        assertEquals(listOf("look.jpg", "film.mp4"), p.came.map { it.second })
    }
}
