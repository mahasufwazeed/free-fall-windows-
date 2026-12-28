package app.raptra.phone

import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

/** The parts that need no phone. The whole conversation is tested with the PC's own code: see README.md. */
class LinkTest {
    private val known = ByteArray(32) { it.toByte() }
    private fun hex(s: String) = s.chunked(2).map { it.toInt(16).toByte() }.toByteArray()

    @Test fun keysAsInTheStandard() = assertArrayEquals( // RFC 5869, the first example
        hex("3cb25f25faacd57a90434f64d0362f2a2d2d0a90cf1a5a4c5db02d56ecc4c5bf34007208d5b887185865"),
        Crypto.derive(ByteArray(22) { 11 }, hex("000102030405060708090a0b0c"), hex("f0f1f2f3f4f5f6f7f8f9"), 42))

    @Test fun sameTopicsAsThePc() {
        assertEquals("freefall/6bf05ac20326c3192aeae4bc47eb1365", Crypto.topic(known, "pc"))
        assertEquals("freefall/6be281be44885f9a7603a69ece173c7b", Crypto.topic(known, "phone"))
    }

    @Test fun nothingOpensTwiceOrChanged() {
        val a = ByteArray(32) { 1 }
        val b = ByteArray(32) { 2 }
        val phone = Session(ByteArray(8), a, b)
        val pc = Session(ByteArray(8), b, a)
        val all = List(70) { phone.pack(byteArrayOf(it.toByte())) }
        assertArrayEquals(byteArrayOf(5), pc.unpack(all[5]))
        assertNull(pc.unpack(all[5]))
        assertNotNull(pc.unpack(all[2]))
        assertNull(pc.unpack(all[9].clone().also { it[20] = (it[20] + 1).toByte() }))
        assertNotNull(pc.unpack(all[9]))
        assertNotNull(pc.unpack(all[69]))
        assertNull(pc.unpack(all[3])) // too old
        assertNull(phone.unpack(all[10])) // its own
        assertNull(pc.unpack(ByteArray(3)))
    }

    @Test fun codes() {
        val s = java.util.Base64.getUrlEncoder().withoutPadding().encodeToString(known)
        val p = readCode(" raptra://pair?s=$s&n=B%C3%BCro%20PC&r=me%3Ap%2540ss%40relay.example.com ")!!
        assertEquals("Büro PC", p.name)
        assertArrayEquals(known, p.secret)
        assertEquals(RelayAddress("relay.example.com", 8883, true, "me", "p@ss"), RelayAddress.all(p.relays).single())
        assertNull(readCode("https://example.com"))
        assertEquals("a PC from before the new name", "PC", readCode("freefall://pair?s=$s&n=PC")!!.name)
        assertEquals("the one for an iPhone", "PC", readCode("https://example.com/raptra/#s=$s&n=PC")!!.name)
        assertNull(readCode("raptra://pair?s=abc&n=x"))
    }

    @Test fun relays() {
        assertEquals(2, RelayAddress.all("").size)
        assertTrue(RelayAddress.all(null).all { it.tls && it.port == 8883 })
        assertEquals(RelayAddress("192.168.1.5", 1883, false, null, null), RelayAddress.read("tcp://192.168.1.5"))
        assertNull(RelayAddress.read("host:99999"))
    }
}
