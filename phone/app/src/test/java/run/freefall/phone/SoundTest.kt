package run.freefall.phone

import java.security.MessageDigest
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.log10
import kotlin.math.sin
import kotlin.math.sqrt
import kotlin.random.Random
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class SoundTest {
    private fun hex(b: ByteArray) = MessageDigest.getInstance("SHA-256").digest(b).take(8).joinToString("") { "%02x".format(it) }

    /** Something like a voice: three tones that come and go. */
    private fun voice(n: Int, rate: Int, loud: Double = 6000.0) = ShortArray(n) { i ->
        val t = i.toDouble() / rate
        (loud * (0.3 + 0.7 * abs(sin(2 * PI * 2.5 * t))) * (0.6 * sin(2 * PI * 180 * t) + 0.3 * sin(2 * PI * 720 * t) + 0.1 * sin(2 * PI * 2400 * t))).toInt().toShort()
    }

    /** The PC has the same test with the same numbers: tests/Freefall.Tests/Sounds.cs. */
    @Test fun thePcReadsTheSame() {
        val pcm = ShortArray(1280) { i -> ((i * i * 7L + i * 131L) % 24001 - 12000).toInt().toShort() }
        val p = Adpcm.Packer()
        val a = p.pack(pcm)
        val b = p.pack(pcm)
        assertEquals(643, a.size)
        assertEquals(KNOWN, hex(a + b))
        val back = Adpcm.unpack(b)
        assertEquals(READ, hex(ByteArray(back.size * 2) { (back[it / 2].toInt() shr (if (it % 2 == 0) 0 else 8)).toByte() }))
        assertEquals("03fe020000012c0102", Piece(-2, Piece.HUSH, 300, byteArrayOf(1, 2)).bytes().joinToString("") { "%02x".format(it) })
        assertNull(Piece.read(byteArrayOf(3, 1, 9, 0, 0, 0, 1)))
    }

    @Test fun aVoiceStaysAVoice() {
        val v = voice(16000, 16000)
        val p = Adpcm.Packer()
        val back = v.toList().chunked(1280).flatMap { Adpcm.unpack(p.pack(it.toShortArray())).toList() }
        var s = 0.0
        var e = 0.0
        for (i in 200 until 16000) { s += v[i].toDouble() * v[i]; e += (v[i] - back[i]).toDouble().let { it * it } }
        assertTrue("${10 * log10(s / e)} dB", 10 * log10(s / e) > 24)
    }

    private fun piece(n: Long) = Piece(1, 0, n, ByteArray(0))
    @Test fun onceAndInOrder() {
        val o = InOrder()
        val got = mutableListOf<Long>()
        // The second relay is 60 ms behind and brings everything again; two pieces come the wrong way round.
        for ((i, n) in listOf(1L, 2L, 1L, 4L, 3L, 2L, 3L, 4L, 5L, 5L).withIndex()) got += o.take(piece(n), i * 40L).map { it.n }
        assertEquals(listOf(1L, 2L, 3L, 4L, 5L), got)
        assertEquals(0, o.lost)
        // One that nobody brings is waited for, but not for ever.
        assertEquals(emptyList<Long>(), o.take(piece(7), 1000).map { it.n })
        assertEquals(emptyList<Long>(), o.take(piece(8), 1200).map { it.n })
        assertEquals(listOf(7L, 8L, 9L), o.take(piece(9), 1360).map { it.n })
        assertEquals(1, o.lost)
        assertEquals(emptyList<Long>(), o.take(piece(6), 1400).map { it.n })
    }

    /** Pieces of 20 ms of `sound` in a room that is a little loud. */
    private fun run(g: Gate, seconds: Double, room: Double = 60.0, playing: (Int) -> Double = { 0.0 }, sound: (Int) -> Double): List<Boolean> {
        val r = Random(5)
        return List((seconds * 50).toInt()) { i -> g.hear(sound(i) + room * (0.7 + 0.6 * r.nextDouble()), playing(i)) }
    }
    /** Loud and soft like speech, with short gaps. */
    private fun talk(i: Int, loud: Double) = if (i % 25 < 20) loud * (0.4 + 0.6 * abs(sin(i * 0.7))) else 0.0

    @Test fun silenceStaysHereAndWordsDoNot() {
        val g = Gate()
        assertTrue(run(g, 6.0) { 0.0 }.drop(100).none { it })
        val said = run(g, 3.0) { talk(it, 1500.0) }
        assertTrue("begins after ${said.indexOf(true)}", said.indexOf(true) in 0..4)
        assertTrue(said.drop(5).all { it }) // also through the gaps
        val after = run(g, 3.0) { 0.0 }
        assertTrue(after.take(40).all { it }) // the model needs to hear that the sentence is over
        assertFalse(after.last())
        // Softly, from far away
        assertTrue(run(g, 2.0) { talk(it, 260.0) }.count { it } > 80)
    }
    @Test fun aFanIsPartOfTheRoom() {
        val g = Gate()
        run(g, 2.0) { 0.0 }
        assertFalse(run(g, 14.0, room = 700.0) { 0.0 }.last())
    }
    @Test fun itDoesNotAnswerItself() {
        for (own in listOf(0.02, 0.1, 0.4)) { // a good phone, a middling one, one that cancels nothing
            val g = Gate()
            run(g, 3.0) { 0.0 }
            val out = { i: Int -> talk(i, 5000.0) }
            val echo = run(g, 12.0, playing = out) { i -> if (i < 8) 0.0 else out(i - 8) * own }
            assertTrue("own $own: ${echo.count { it }}", echo.none { it })
            // Nor the end of it, when the phone is silent already
            assertTrue(run(g, 0.4) { i -> if (i < 8) out(600 + i - 8) * own else 0.0 }.none { it })
        }
    }
    /** The user talks from `from` on for two seconds, over a phone that gives way as the app does. What got through of it, and what before it. */
    private fun interrupt(own: Double, from: Int, loud: Double): Pair<Int, Int> {
        val g = Gate()
        run(g, 3.0) { 0.0 }
        val r = Random(9)
        val echo = DoubleArray(from + 200)
        var soft = 1.0
        var early = 0
        var heard = 0
        for (i in 0 until from + 100) {
            val out = talk(i, 5000.0) * soft
            echo[i + 11] = out * own
            val open = g.hear(sqrt(echo[i] * echo[i] + (if (i >= from) talk(i - from, loud) else 0.0).let { it * it }) + 60 * (0.7 + 0.6 * r.nextDouble()), out)
            soft = if (open && g.over) 0.25 else 1.0
            if (open) if (i < from) early++ else heard++
        }
        return early to heard
    }
    @Test fun theUserMayInterrupt() {
        for (own in listOf(0.02, 0.05, 0.09)) for (from in listOf(150, 233, 310, 420, 500)) {
            val (early, heard) = interrupt(own, from, 3000.0)
            assertEquals("own $own from $from", 0, early)
            assertTrue("own $own from $from: $heard of 100", heard > 75)
        }
    }
    @Test fun anAnswerThatComesAtOnce() {
        for (own in listOf(0.05, 0.4)) {
            val g = Gate()
            run(g, 3.0) { 0.0 }
            assertTrue(run(g, 2.0) { talk(it, 2000.0) }.last())
            assertTrue(run(g, 0.3) { 0.0 }.last())
            val answer = run(g, 6.0, playing = { talk(it, 5000.0) }) { i -> if (i < 8) 0.0 else talk(i - 8, 5000.0) * own }
            assertTrue("own $own: ${answer.count { it }}", answer.count { it } < 7)
        }
        // Who goes on talking is still heard.
        val g = Gate()
        run(g, 3.0) { 0.0 }
        run(g, 2.0) { talk(it, 3000.0) }
        assertTrue(run(g, 2.0, playing = { talk(it, 2000.0) * 0.25 }) { i -> talk(i, 3000.0) }.count { it } > 90)
    }
    @Test fun aSoftVoiceIsNoEcho() {
        // It is not loud enough at first. Then the bar must not rise with it.
        for (from in listOf(233, 420)) assertTrue(interrupt(0.05, from, 1300.0).second > 60)
    }
    @Test fun louderOutInTheMiddle() {
        val g = Gate()
        run(g, 3.0) { 0.0 }
        val out = { i: Int -> talk(i, 5000.0) }
        val echo = run(g, 30.0, playing = out) { i -> if (i < 8) 0.0 else out(i - 8) * (if (i < 500) 0.08 else 0.24) }
        // Somebody turned it up: it may take that for a voice once, not again and again.
        assertTrue(echo.take(500).none { it })
        assertTrue("${echo.count { it }}", echo.count { it } < 250 && echo.drop(900).none { it })
    }

    private companion object { const val KNOWN = "297526b9b826d1d1"; const val READ = "354645cee892d6f8" }
}
