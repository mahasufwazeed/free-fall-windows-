package run.freefall.phone

import java.nio.ByteBuffer
import kotlin.math.PI
import kotlin.math.sin
import kotlin.random.Random
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

/** The live page: which sentence means what, where a sentence begins and ends, and the pieces of the picture. */
class ConversationTest {
    private fun all(what: Sort.What, busy: Boolean, asked: Boolean, vararg said: String) = said.forEach { assertEquals(it, what, Sort.of(it, busy, asked)) }

    @Test fun whatASentenceMeans() {
        all(Sort.What.Send, false, false, "Open Chrome.", "stop the music", "no idea what this is, explain it", "What is on the screen?", "குரோம் ஓபன் பண்ணு")
        all(Sort.What.Stop, true, false, "Stop.", "stop it", "Cancel", "No", "wait", "நிறுத்து", "போதும்")
        all(Sort.What.Nothing, false, false, "", "please", "yes", "OK", "Hmm", "Stop", "thank you")
        all(Sort.What.Nothing, true, false, "yes", "do it now", "okay")
        all(Sort.What.Next, true, false, "Then send it to Anna", "open Notepad too", "பிறகு சேவ் பண்ணு")
        all(Sort.What.Send, true, false, "No, the other one", "Actually open Edge", "instead search for trains", "இல்ல அடுத்தது")
        all(Sort.What.Sleep, false, false, "Stop listening", "Goodbye!", "that's all")
        all(Sort.What.Sleep, true, true, "stop listening")
        // An open question: the PC decides, also about a no.
        all(Sort.What.Send, true, true, "do it now", "no", "yes", "cancel", "the first one")
    }

    @Test fun whatIsOfferedAgain() { assertTrue(Sort.small("Do it now.") && Sort.small("stop")); assertFalse(Sort.small("stop the music")) }

    @Test fun itsOwnVoice() {
        assertTrue(Sort.echo("there are three trains to madurai", "There are three trains to Madurai tonight."))
        assertTrue(Sort.echo("I need your answer press delete", "I need your answer. Press Delete account? Should I?"))
        assertFalse(Sort.echo("do it now", "I need your answer. Press Delete account? Should I?"))
        assertFalse(Sort.echo("open the first train please", "There are three trains to Madurai tonight."))
        assertFalse(Sort.echo("yes", "Yes"))
    }

    private fun sound(ms: Int, strong: Int) = List(ms / 20) { ShortArray(320) { i -> (sin(2 * PI * 200 * i / 16000) * strong + Random(it * 320 + i).nextInt(-40, 40)).toInt().toShort() } }
    private fun hear(s: Sentence, vararg parts: List<ShortArray>): List<String> {
        val o = mutableListOf<String>()
        var t = 0
        for (p in parts.toList().flatten()) { t += 20; val n = s.hear(p); if (n == Sentence.Now.Begins || n == Sentence.Now.Ends) o += "$n ${(t + 250) / 500 * 0.5}" }
        return o
    }

    @Test fun whereASentenceBeginsAndEnds() {
        assertEquals("a quiet room", emptyList<String>(), hear(Sentence(), sound(5000, 0)))
        assertEquals(listOf("Begins 1.0", "Ends 4.0"), hear(Sentence(), sound(1000, 0), sound(2000, 3000), sound(3000, 0)))
        assertEquals("a breath in between", listOf("Begins 1.0", "Ends 4.5"), hear(Sentence(), sound(1000, 0), sound(1000, 3000), sound(500, 0), sound(1000, 3000), sound(3000, 0)))
        assertEquals("a click is no word", emptyList<String>(), hear(Sentence(), sound(1000, 0), sound(60, 9000), sound(2000, 0)))
        val fan = hear(Sentence(), sound(1000, 0), sound(40_000, 500))
        assertTrue("a fan that starts is not talk for ever: $fan", fan.size == 2 && fan[1].substringAfter(' ').toDouble() < 7)
        assertEquals("over a fan", 2, hear(Sentence().also { hear(it, sound(6000, 300)); it.reset() }, sound(4000, 300), sound(1500, 4000), sound(3000, 300)).size)
        val long = hear(Sentence(), sound(500, 0), *Array(130) { if (it % 2 == 0) sound(340, 5000) else sound(60, 60) }, sound(2000, 0))
        assertTrue("$long", long.size >= 2 && long[1] == "Ends 20.5")
    }

    @Test fun thePieces() {
        fun packet(n: Int, w: Int, h: Int, whole: Int, vararg q: IntArray) = ByteBuffer.allocate(16 + q.sumOf { 12 + it[4] }).apply {
            put(2); putInt(n); for (v in listOf(w, h, 7, 0xFFFF)) putShort(v.toShort()); put(whole.toByte()); putShort(q.size.toShort())
            for (p in q) { for (i in 0..3) putShort(p[i].toShort()); putInt(p[4]); put(ByteArray(p[4])) }
        }.array()
        val f = Pieces.read(packet(5, 1280, 40000 % 720 + 400, 1, intArrayOf(32, 64, 96, 32, 100), intArrayOf(0, 0, 32, 32, 7)))!!
        assertEquals(listOf(5L, 1280, 7, 0xFFFF, true, 2), listOf(f.n, f.w, f.x, f.y, f.whole, f.parts.size))
        assertEquals(listOf(32, 64, 96, 32, 28, 100), f.parts[0].let { listOf(it.x, it.y, it.w, it.h, it.from, it.size) })
        assertNull("outside", Pieces.read(packet(5, 100, 100, 0, intArrayOf(90, 0, 32, 32, 3))))
        assertNull("cut off", Pieces.read(packet(5, 1280, 720, 0, intArrayOf(0, 0, 32, 32, 9)).copyOf(30)))
        assertNull("too long", Pieces.read(packet(5, 1280, 720, 0) + 1))
        assertEquals(0, Pieces.read(packet(6, 1280, 720, 0))!!.parts.size)
    }

    @Test fun aSentenceCanBeReadTwice() {
        val s = Said(listOf(shortArrayOf(1), shortArrayOf(2)))
        val got = java.util.Collections.synchronizedList(mutableListOf<Short>())
        val reader = kotlin.concurrent.thread { var i = 0; while (true) got.add((s.piece(i++) ?: break)[0]) }
        Thread.sleep(50); s.add(shortArrayOf(3)); Thread.sleep(50); s.end(); reader.join(2000)
        assertEquals(listOf<Short>(1, 2, 3), got.toList())
        assertEquals(listOf<Short>(1, 2, 3), generateSequence(0) { it + 1 }.map { s.piece(it) }.takeWhile { it != null }.map { it!![0] }.toList())
    }
}
