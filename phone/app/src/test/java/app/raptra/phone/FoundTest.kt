package app.raptra.phone

import java.io.DataInputStream
import java.io.File
import java.io.IOException
import java.net.InetAddress
import java.net.ServerSocket
import java.net.Socket
import java.net.UnknownHostException
import java.text.SimpleDateFormat
import java.util.Collections
import java.util.Locale
import kotlin.concurrent.thread
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObject
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test

/** The PC is found from any network, and when it is not there, the phone knows why. */
class FoundTest {
    private val net = Names.network
    private val others = Names.public
    private val free = "broker.emqx.io"
    private val own = "relay.at-home.example"
    private fun ip(s: String): InetAddress = Names.number(s)!!
    private fun at(host: String, doubt: Boolean = false) = Names.of(host, doubt).joinToString(" ") { it.hostAddress!! }
    private val none: (String) -> List<InetAddress> = { throw UnknownHostException(it) }

    @After fun back() { Names.network = net; Names.public = others; Names.patience = 2000; Names.file = null }

    @Test fun `a network that answers no names, or wrong ones`() {
        val asked = Collections.synchronizedList(mutableListOf<String>())
        Names.file = null
        Names.patience = 300
        Names.public = { asked += it; listOf(ip("44.1.1.1")) }
        Names.network = { listOf(ip("10.0.0.1")) }
        assertEquals("10.0.0.1", at(free))
        assertEquals("192.168.1.5", at("192.168.1.5"))
        assertTrue(asked.isEmpty())
        Names.network = none
        assertEquals("somebody else is asked", "44.1.1.1", at(free))
        Names.network = { Thread.sleep(20_000); emptyList() }
        val t = System.nanoTime()
        assertEquals("44.1.1.1", at(free))
        assertTrue("not for long", (System.nanoTime() - t) / 1_000_000 < 1500)
        asked.clear()
        Names.network = none
        assertThrows(UnknownHostException::class.java) { at(own) }
        assertTrue("a relay of one's own is nobody's business", asked.isEmpty())
        Names.worked(own, ip("192.168.7.7"))
        Names.worked(free, ip("34.1.1.1"))
        Names.worked(free, ip("34.1.1.2"))
        assertEquals("192.168.7.7", at(own))
        assertEquals("34.1.1.2 34.1.1.1", at(free))
        assertTrue("where it was before, without asking anybody", asked.isEmpty())
        assertEquals("44.1.1.1 34.1.1.2 34.1.1.1", at(free, true))
        Names.network = { listOf(ip("10.9.9.9")) }
        assertEquals("a network that lies is not believed a second time", "44.1.1.1 34.1.1.2 34.1.1.1", at(free, true).removeSuffix(" 10.9.9.9"))
        Names.public = none
        Names.network = none
        assertEquals("34.1.1.2 34.1.1.1", at(free, true))
    }

    @Test fun `addresses are kept`() {
        val f = File.createTempFile("relays", ".json").also { it.delete() }
        try {
            Names.file = f
            Names.worked(free, ip("34.1.1.1"))
            Names.worked(free, ip("2a01::1"))
            Names.file = null
            Names.file = f
            Names.network = none
            assertEquals("2a01:0:0:0:0:0:0:1 34.1.1.1", at(free))
            f.writeText("{ broken")
            Names.file = f
            Names.public = none
            assertThrows(UnknownHostException::class.java) { at(free) }
        } finally { f.delete() }
    }

    @Test fun `numbers and answers`() {
        for (s in listOf("relay.example.com", "1.2.3", "1.2.3.400", "a.b.c.d", "")) assertNull(s, Names.number(s))
        assertEquals(listOf("44.232.241.40", "2a01:0:0:0:0:0:0:1"), Names.read("""{"Status":0,"Answer":[{"name":"a","type":5,"data":"b."},{"name":"b","type":1,"data":"44.232.241.40"},{"name":"b","type":28,"data":"2a01::1"},{"type":1,"data":"rubbish"}]}""").map { it.hostAddress })
        assertTrue(Names.read("""{"Status":3}""").isEmpty() && Names.read("no").isEmpty())
    }

    /** A relay, as small as it can be: lets everybody in, and gives the note it keeps. */
    private class Small(val note: ByteArray? = null) : AutoCloseable {
        val server = ServerSocket(0, 9, InetAddress.getByAddress(byteArrayOf(127, 0, 0, 1)))
        val calls = Collections.synchronizedList(mutableListOf<Socket>())
        init { thread(isDaemon = true) { try { while (true) { val s = server.accept(); calls += s; thread(isDaemon = true) { try { serve(s) } catch (_: IOException) { } } } } catch (_: IOException) { } } }
        private fun serve(s: Socket) {
            val i = DataInputStream(s.getInputStream())
            while (true) {
                val kind = i.readUnsignedByte()
                var n = 0; var shift = 0
                while (true) { val d = i.readUnsignedByte(); n = n or (d and 127 shl shift); if (d < 128) break; shift += 7 }
                val b = ByteArray(n).also { i.readFully(it) }
                if (kind == 0x10) s.getOutputStream().write(byteArrayOf(0x20, 2, 0, 0))
                if (kind == 0x82) {
                    val topic = b.copyOfRange(2, b.size - 1)
                    // What it keeps, before its yes: a relay may do that.
                    if (note != null) { val all = topic + note; s.getOutputStream().write(byteArrayOf(0x31, (all.size % 128 or 128).toByte(), (all.size / 128).toByte()) + all) }
                    s.getOutputStream().write(byteArrayOf(0x90.toByte(), 3, b[0], b[1], 0))
                }
            }
        }
        fun cut() = synchronized(calls) { calls.forEach { it.close() }; calls.clear() }
        override fun close() { server.close(); cut() }
    }
    private fun until(ms: Long, f: () -> Boolean): Long { val t = System.nanoTime(); while (!f()) { if ((System.nanoTime() - t) / 1_000_000 > ms) return -1; Thread.sleep(10) }; return (System.nanoTime() - t) / 1_000_000 }

    @Test fun `one computer of a relay is mute`() {
        Small().use { good ->
            val mute = ServerSocket(good.server.localPort, 9, InetAddress.getByAddress(byteArrayOf(127, 0, 0, 2)))
            val held = Collections.synchronizedList(mutableListOf<Socket>())
            thread(isDaemon = true) { try { while (true) held += mute.accept() } catch (_: IOException) { } }
            Names.network = { listOf(ip("127.0.0.2"), ip("127.0.0.1")) }
            val r = Relay(RelayAddress("two.test", good.server.localPort, false, null, null), "t", {}, {})
            val first = until(8000) { r.up }
            assertTrue("the other one, soon: $first ms", first in 0..4000)
            assertEquals(1, held.size)
            good.cut()
            until(2000) { !r.up }
            val again = until(8000) { r.up }
            assertTrue("after a break the one that answered first: $again ms", again in 0..2500 && held.size == 1)
            r.end()
            mute.close()
            held.forEach { it.close() }
        }
    }

    private val known = ByteArray(32) { it.toByte() }
    /** Made by the PC's own code, see Found.cs there. */
    private val sample = "04574ceee6c88e46088eef5979c1cf313fed56f09c791dd75baf2823c4dd0119f13ac68e13f2249945cf33579ad5ce6b677a3c4ac6f4f788ee8cde1979d77960db4d1a17067a23efa71fbf92e8c5ca062cd0bbaa6f17fafd8f12a251ea28f8e87b".chunked(2).map { it.toInt(16).toByte() }.toByteArray()

    @Test fun `the PC's last word`() {
        assertEquals("""{"v":1,"why":"off","at":1798772914801,"starts":true,"hotspot":false}""", String(Crypto.note(known, sample)!!))
        assertNull(Crypto.note(ByteArray(32), sample))
        assertNull(Crypto.note(known, sample.copyOf(20)))
        assertNull(Crypto.note(known, ByteArray(0)))
        Small(sample).use { relay ->
            val lines = Collections.synchronizedList(mutableListOf<Link.Line>())
            var word: Word? = null
            val link = Link(Pc("x", "TEST-PC", known, "tcp://127.0.0.1:${relay.server.localPort}"), "Test", object : Link.Told {
                override fun line(now: Link.Line) { lines += now }
                override fun word(w: Word) { word = w }
                override fun said(o: JsonObject) {}
            })
            val ms = until(8000) { lines.lastOrNull() == Link.Line.Silent }
            assertTrue("known in seconds, not after a quarter of a minute: $ms ms, $lines", ms in 0..6000)
            assertEquals("off", word?.why)
            link.end()
        }
    }

    @Test fun `what the phone says about it`() {
        val now = 1798790000000L // 1 January 2027, somewhere in the day
        fun clock(t: Long) = SimpleDateFormat("HH:mm", Locale.ROOT).format(t)
        fun says(why: String, ago: Long, starts: Boolean = false, hotspot: Boolean = false, mac: Boolean = false) = Word(why, now - ago, starts, hotspot, mac).says(now)
        val t = clock(now - 60_000)
        assertEquals("Your PC was shut down or restarted at $t. Sign in there, and it links by itself.", says("off", 60_000, true))
        assertEquals("Your PC was shut down or restarted at $t. Sign in and open Raptra there, and it links by itself.", says("off", 60_000))
        assertEquals("Your Mac went to sleep at $t. Wake it up, and it links by itself.", says("sleep", 60_000, mac = true))
        assertEquals("Raptra was closed there at $t. Open it again, and it links by itself.", says("quit", 60_000))
        assertEquals("Raptra is being updated there. That takes a minute or two.", says("update", 60_000))
        assertEquals("Raptra was updated there at ${clock(now - 900_000)} and has not come back. Open it there.", says("update", 900_000))
        assertEquals("Your PC is on, but its answer does not come through. Raptra keeps trying.", says("on", 60_000))
        assertEquals("Your PC has been out of reach since about ${clock(now - 900_000)}: asleep, switched off or without internet.", says("on", 900_000))
        assertTrue(says("on", 900_000, hotspot = true).endsWith("It was on a phone's hotspot, which may be gone."))
        assertTrue(says("quit", 24 * 3_600_000).startsWith("Raptra was closed there yesterday at "))
        assertEquals("Raptra was closed there on ${SimpleDateFormat("d MMMM", Locale.ENGLISH).format(now - 5 * 86_400_000L)} at ${clock(now - 5 * 86_400_000L)}. Open it again, and it links by itself.", says("quit", 5 * 86_400_000L))
        assertEquals(Word.NOTHING, says("something newer", 1000))
        assertEquals(Word("off", 1798772914801, true, false), Word.read(Json.parseToJsonElement(String(Crypto.note(known, sample)!!)) as JsonObject))
    }
}
