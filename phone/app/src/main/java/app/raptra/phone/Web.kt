package app.raptra.phone

import java.io.ByteArrayOutputStream
import java.io.EOFException
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
import java.net.Socket
import java.security.MessageDigest
import java.util.Base64

/**
 * The same packets inside a web socket, as a web page sends them. Many guest and mobile networks let nothing else through.
 * Only what a relay needs: no compression, and nothing larger than its packets.
 */
class Web(private val s: Socket, host: String, path: String) {
    private val from = s.getInputStream().buffered()
    private val to = s.getOutputStream()

    init {
        val key = Base64.getEncoder().encodeToString(Crypto.random(16))
        to.write("GET $path HTTP/1.1\r\nHost: $host\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Key: $key\r\nSec-WebSocket-Version: 13\r\nSec-WebSocket-Protocol: mqtt\r\n\r\n".toByteArray())
        to.flush()
        val head = ByteArrayOutputStream()
        while (!head.toString().endsWith("\r\n\r\n")) {
            val b = from.read()
            if (b < 0 || head.size() > 16_000) throw IOException("no web socket")
            head.write(b)
        }
        val lines = head.toString().split("\r\n")
        val proof = Base64.getEncoder().encodeToString(MessageDigest.getInstance("SHA-1").digest((key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11").toByteArray()))
        // A page to sign in on a guest network answers here, too. It cannot know this.
        if (" 101" !in lines[0] || lines.none { it.substringBefore(':').equals("Sec-WebSocket-Accept", true) && it.substringAfter(':').trim() == proof }) throw IOException("no web socket: ${lines[0].take(60)}")
    }

    private fun frame(kind: Int, body: ByteArray, at: Int = 0, n: Int = body.size) {
        val mask = Crypto.random(4)
        val head = when {
            n < 126 -> byteArrayOf((0x80 or kind).toByte(), (0x80 or n).toByte())
            n < 65536 -> byteArrayOf((0x80 or kind).toByte(), 0xFE.toByte(), (n shr 8).toByte(), n.toByte())
            else -> byteArrayOf((0x80 or kind).toByte(), 0xFF.toByte(), 0, 0, 0, 0, (n shr 24).toByte(), (n shr 16).toByte(), (n shr 8).toByte(), n.toByte())
        }
        val all = ByteArray(head.size + 4 + n)
        head.copyInto(all)
        mask.copyInto(all, head.size)
        for (i in 0 until n) all[head.size + 4 + i] = (body[at + i].toInt() xor mask[i and 3].toInt()).toByte()
        synchronized(to) { to.write(all); to.flush() }
    }

    val output = object : OutputStream() {
        override fun write(b: Int) = frame(2, byteArrayOf(b.toByte()))
        override fun write(b: ByteArray, off: Int, len: Int) { if (len > 0) frame(2, b, off, len) }
        override fun close() = s.close()
    }

    val input = object : InputStream() {
        private var left = 0L
        private fun one() = from.read().also { if (it < 0) throw EOFException() }
        private fun all(n: Int) = ByteArray(n).also { var at = 0; while (at < n) { val k = from.read(it, at, n - at); if (k < 0) throw EOFException(); at += k } }

        /** Goes on to the next piece with something in it. False: the other side closed it. */
        private fun more(): Boolean {
            while (left == 0L) {
                val kind = one() and 15
                val short = one()
                if (short and 128 != 0) throw IOException("unreadable")
                val n = when (short) { 126 -> all(2).fold(0L) { a, b -> a shl 8 or (b.toLong() and 255) }; 127 -> all(8).fold(0L) { a, b -> a shl 8 or (b.toLong() and 255) }; else -> short.toLong() }
                if (n < 0 || n > 4L * 1024 * 1024 || kind > 7 && n > 125) throw IOException("too large")
                when (kind) {
                    0, 1, 2 -> left = n
                    8 -> return false
                    9 -> frame(10, all(n.toInt()))
                    else -> all(n.toInt())
                }
            }
            return true
        }
        override fun read(): Int { if (!more()) return -1; left--; return one() }
        override fun read(b: ByteArray, off: Int, len: Int): Int {
            if (len == 0) return 0
            if (!more()) return -1
            val k = from.read(b, off, minOf(len.toLong(), left).toInt())
            if (k < 0) throw EOFException()
            left -= k
            return k
        }
        override fun available() = minOf(left, from.available().toLong()).toInt()
        override fun close() = s.close()
    }
}
