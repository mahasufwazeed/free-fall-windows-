package app.raptra.phone

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class HeyTest {
    /** Stands for the model: it hears a name of 40 pieces, but only when it got the first of them, and not when it just let go. */
    private class Model(val log: MutableList<Model>) : Listening {
        val got = ArrayList<Short>()
        var over = false
        private var told = false
        init { log += this }
        override fun feed(p: ShortArray) { got += p[0] }
        override fun hears(): Double? {
            val i = got.indexOf(1)
            // Every 80 pieces it lets go: a name that begins in the 14 after that is missed.
            if (told || i < 0 || i % 80 < 14 && i >= 80 || got.size < i + 45) return null
            told = true
            return 0.1
        }
        override fun end() { over = true }
    }
    private fun piece(x: Int) = shortArrayOf(x.toShort())

    @Test fun nameIsHeardWhereverItBegins() {
        for (start in 0..400) {
            val all = ArrayList<Model>()
            val c = Caller { Model(all) }
            var heard = -1
            for (i in 0 until start + 200) {
                val x = i - start
                val late = c.add(piece(if (x in 0 until 40) x + 1 else 0), i < 5 || x in 0 until 40 || (start > 80 && i % 60 < 10))
                if (late != null && heard < 0) heard = x
            }
            assertTrue("a name after $start pieces: $heard", heard in 40..75)
            assertTrue("all are given back", all.dropLast(2).all { it.over })
        }
    }
    @Test fun quietRoomCostsNothing() {
        val all = ArrayList<Model>()
        val c = Caller { Model(all) }
        repeat(5000) { assertNull(c.add(piece(0), false)) }
        assertEquals(0, all.size)
        c.add(piece(9), true)
        assertEquals(1, all.size)
        assertEquals("with a little of what came before", 21, all[0].got.size)
        repeat(100) { c.add(piece(0), false) }
        assertTrue(all.all { it.over })
    }
    @Test fun whereTheNameEnded() {
        assertEquals(0.4, Caller.late(10.0, 9.5), 0.001)
        assertEquals("it counts from where it let go", 0.4, Caller.late(10.0, 9.5 - 3.2), 0.001)
        assertEquals("nonsense is not believed", 0.36, Caller.late(10.0, 10.0), 0.001)
        assertEquals(0.36, Caller.late(10.0, 8.6), 0.001)
    }
    @Test fun loudAndQuiet() {
        val r = Room()
        fun tone(a: Int) = ShortArray(320) { (if (it / 20 % 2 == 0) a else -a).toShort() }
        repeat(200) { r.loud(tone(10)) }
        assertFalse(r.loud(tone(12)))
        assertTrue(r.loud(tone(300)))
        repeat(1500) { r.loud(tone(400)) } // a fan
        assertFalse("a fan is part of the room", r.loud(tone(420)))
        assertTrue(r.loud(tone(1500)))
    }
    @Test fun theNameIsNoPartOfTheRequest() {
        for ((all, rest) in listOf("hey rap tra volume 40" to "volume 40", "Hey Raptor, open Chrome" to "open Chrome", "Raptor facts for my son" to "Raptor facts for my son", "Hey Raptra, open Chrome" to "open Chrome", "Raptra" to "", "OK Raptra." to "", "What is a raptor?" to "What is a raptor?", "raptraing objects" to "raptraing objects")) assertEquals(rest, Goodbye.unnamed(all))
    }
    @Test fun theEndOfAConversation() {
        for (x in listOf("Thanks", "thank you.", "OK, thanks", "Never mind", "No, thank you", "that's all", "bye", "Thank you, Raptra")) assertTrue(x, Goodbye.isIn(x))
        for (x in listOf("no", "stop it now", "thanks to Anna write a mail", "nothing works, restart the PC", "yes", "open Chrome")) assertEquals(x, x == "no", Goodbye.isIn(x))
    }
}
