package app.raptra.phone

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

/** The PC has the same test: tests/Raptra.Tests/Sounds.cs. */
class OutboxTest {
    @Test fun aRelayThatTakesOnlyAFew() {
        val box = Outbox(8)
        val went = mutableListOf<Pair<Long, Int>>()
        var wait = 0L
        for (at in 0L until 20_000L step 5) {
            if (at % 200 == 0L) box.add(byteArrayOf(1), at, true)
            if (at % 130 == 0L) box.add(byteArrayOf(2), at, key = "seen")
            if (at == 3000L) box.add(byteArrayOf(3), at)
            while (true) { val p = box.next(at).first ?: break; went += at to p[0].toInt(); if (p[0].toInt() == 1) wait = maxOf(wait, at % 200) }
        }
        assertTrue(went.maxOf { a -> went.count { it.first >= a.first && it.first < a.first + 1000 } } <= 8)
        assertEquals(100, went.count { it.second == 1 })
        assertTrue("$wait ms", wait <= 5)
        assertTrue(went.count { it.second == 2 } in 31..59)
        assertTrue(went.any { it.second == 3 && it.first < 4500 })
    }

    @Test fun aFileNeverHoldsUpAnythingElse() {
        val box = Outbox(8)
        repeat(4) { box.add(byteArrayOf(4), 0, late = true) }
        box.add(byteArrayOf(0), 0)
        box.add(byteArrayOf(3), 0, true)
        assertEquals(listOf(3, 0, 4), List(3) { box.next(0).first!![0].toInt() })
        // The last two places a second stay free of it.
        assertEquals(3, generateSequence { box.next(0).first }.count())
        assertEquals(-1L, box.next(0).second)
    }

    @Test fun onlyTheNewestState() {
        val few = Outbox(1)
        few.add(byteArrayOf(1), 0)
        few.add(byteArrayOf(5, 1), 0, key = "a")
        few.add(byteArrayOf(5, 2), 0, key = "a")
        few.add(byteArrayOf(6), 0, key = "b")
        val all = (0L until 4000L step 10).mapNotNull { few.next(it).first }
        assertEquals(listOf(listOf<Byte>(1), listOf<Byte>(5, 2), listOf<Byte>(6)), all.map { it.toList() })
        few.add(byteArrayOf(1), 5000)
        assertEquals(-1L, few.next(25_000).second)
        assertEquals(8, Outbox.takes("broker.emqx.io"))
        assertTrue(Outbox.takes("broker.hivemq.com") > 25)
    }
}
