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
        assertNotNull("far behind, as a piece of a file is", pc.unpack(all[3]))
        assertNull(pc.unpack(all[3]))
        repeat(1100) { phone.pack(byteArrayOf(1)) }
        assertNotNull(pc.unpack(phone.pack(byteArrayOf(9))))
        assertNull("too old", pc.unpack(all[4]))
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

    @Test fun waysThroughNetworksThatLetLittleThrough() {
        assertTrue(RelayAddress.all("").all { it.doors.size == 2 && it.doors[0] == Door(8883, null) && it.doors[1].web == "/mqtt" })
        val spare = RelayAddress.spare("")
        assertTrue("the port of web pages", spare.size == 2 && spare.all { it.tls && it.doors == listOf(Door(443, "/mqtt")) })
        assertEquals(listOf("public" to "public", "demo" to null), spare.map { it.user to it.password })
        assertTrue("never beside a relay of one's own", RelayAddress.spare("me@home.example.com:8883").isEmpty())
        assertEquals(RelayAddress("x.example.com", 9443, true, "a", "b@c", "/way/in"), RelayAddress.read("wss://a:b%40c@x.example.com:9443/way/in"))
        assertEquals(RelayAddress("127.0.0.1", 81, false, null, null, "/mqtt"), RelayAddress.read("ws://127.0.0.1:81"))
    }

    /** A web socket as a relay answers it: sizes of all three kinds, a ping in between, and a page to sign in on instead. */
    @Test fun webSocket() {
        val server = java.net.ServerSocket(0, 5, java.net.InetAddress.getLoopbackAddress())
        val echoed = java.util.concurrent.LinkedBlockingQueue<Int>()
        kotlin.concurrent.thread(isDaemon = true) {
            for (round in 0..1) server.accept().use { c ->
                val i = java.io.DataInputStream(c.getInputStream())
                val o = c.getOutputStream()
                var head = ""
                while (!head.endsWith("\r\n\r\n")) head += i.readByte().toInt().toChar()
                if (round == 1) { o.write("HTTP/1.1 200 OK\r\nContent-Length: 0\r\n\r\n".toByteArray()); return@use }
                val key = Regex("(?i)sec-websocket-key: (\\S+)").find(head)!!.groupValues[1]
                val yes = java.util.Base64.getEncoder().encodeToString(java.security.MessageDigest.getInstance("SHA-1").digest((key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11").toByteArray()))
                o.write("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nsec-websocket-accept: $yes\r\n\r\n".toByteArray())
                try {
                    while (true) {
                        val kind = i.readUnsignedByte() and 15
                        val short = i.readUnsignedByte()
                        assertTrue("a phone's frames are masked", short and 128 != 0)
                        val n = when (short and 127) { 126 -> i.readUnsignedShort(); 127 -> i.readLong().toInt(); else -> short and 127 }
                        val mask = ByteArray(4).also { i.readFully(it) }
                        val body = ByteArray(n).also { i.readFully(it) }
                        for (k in body.indices) body[k] = (body[k].toInt() xor mask[k and 3].toInt()).toByte()
                        echoed.add(kind)
                        if (kind != 2) continue
                        o.write(byteArrayOf(0x89.toByte(), 1, 7)) // a ping, and the answer in two pieces
                        val half = n / 2
                        for ((at, end) in listOf(0 to half, half to n)) {
                            val m = end - at
                            o.write((if (at == 0) 2 else 0) or (if (end == n) 0x80 else 0))
                            when { m < 126 -> o.write(m); m < 65536 -> { o.write(126); o.write(m shr 8); o.write(m) }; else -> { o.write(127); o.write(ByteArray(4)); for (s in listOf(24, 16, 8, 0)) o.write(m shr s) } }
                            o.write(body, at, m)
                        }
                    }
                } catch (_: java.io.IOException) { }
            }
        }
        java.net.Socket(server.inetAddress, server.localPort).use { s ->
            s.soTimeout = 5000
            val w = Web(s, "x", "/mqtt")
            val input = java.io.DataInputStream(w.input)
            for (n in listOf(2, 125, 126, 300, 65_535, 65_536, 200_000)) {
                val sent = kotlin.random.Random(n).nextBytes(n)
                w.output.write(sent)
                assertArrayEquals("$n bytes", sent, ByteArray(n).also { input.readFully(it) })
            }
            assertTrue("pings are answered", generateSequence { echoed.poll(200, java.util.concurrent.TimeUnit.MILLISECONDS) }.count { it == 10 } >= 6)
        }
        java.net.Socket(server.inetAddress, server.localPort).use { s ->
            s.soTimeout = 5000
            assertTrue("a page to sign in on is no relay", runCatching { Web(s, "x", "/mqtt") }.exceptionOrNull() is java.io.IOException)
        }
        server.close()
    }
}
