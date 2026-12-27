package run.freefall.phone

import java.io.DataInputStream
import java.io.IOException
import java.io.OutputStream
import java.net.InetSocketAddress
import java.net.Socket
import java.net.URLDecoder
import javax.net.ssl.SSLException
import javax.net.ssl.SSLSocket
import javax.net.ssl.SSLSocketFactory
import kotlin.concurrent.thread
import kotlin.math.min
import kotlin.math.pow

/** Where the two meet. "host:port" is TLS; "tcp://host:port" is not, for a relay at home (the packets are sealed anyway). */
data class RelayAddress(val host: String, val port: Int, val tls: Boolean, val user: String?, val password: String?) {
    override fun toString() = "$host:$port" // never the password

    companion object {
        const val USUAL = "broker.emqx.io:8883, broker.hivemq.com:8883"

        fun all(text: String?) = (if (text.isNullOrBlank()) USUAL else text).split(',', ' ', '\n').filter { it.isNotBlank() }.mapNotNull { read(it.trim()) }.distinct()

        fun read(text: String): RelayAddress? {
            val tls = !text.startsWith("tcp://", true)
            var s = text.substringAfter("://")
            var user: String? = null
            var password: String? = null
            if ('@' in s) {
                val who = s.substringBeforeLast('@').split(':', limit = 2).map { URLDecoder.decode(it, "UTF-8") }
                user = who[0]
                password = who.getOrNull(1)
                s = s.substringAfterLast('@')
            }
            val parts = s.trimEnd('/').split(':')
            val port = if (parts.size == 1) (if (tls) 8883 else 1883) else parts[1].toIntOrNull() ?: return null
            if (parts.size > 2 || parts[0].isEmpty() || port !in 1..65535) return null
            return RelayAddress(parts[0], port, tls, user, password)
        }
    }
}

/** One line to a relay: the few packets of MQTT 3.1.1 that are needed. It comes back by itself after a break. */
class Relay(val address: RelayAddress, private val topic: String, private val got: (ByteArray) -> Unit, private val changed: () -> Unit) {
    private val out = Outbox(Outbox.takes(address.host))
    /** Guards `out`, and tells that something new is in it. */
    private val news = Object()
    @Volatile private var over = false
    @Volatile private var socket: Socket? = null
    @Volatile private var wire: Socket? = null
    @Volatile var up = false
        private set
    @Volatile private var heard = 0L
    private val pause = Object()
    private val main = thread(name = "relay ${address.host}", isDaemon = true) { run() }

    /** `soon`: sound, which cannot wait. `key`: only the newest of this kind counts. */
    fun send(to: String, body: ByteArray, soon: Boolean = false, key: String? = null) {
        if (!up) return
        val p = packet(0x30, text(to) + body)
        synchronized(news) { out.add(p, now(), soon, key); news.notifyAll() }
    }

    /** On another network the old line is dead, and waiting would only take longer. Not on the main thread: closing TLS writes. */
    fun again() {
        close(wire) // first the bare one, so that nobody waits for a dead network
        close(socket)
        synchronized(pause) { pause.notifyAll() }
    }

    fun end() {
        over = true
        again()
    }

    private fun now() = System.nanoTime() / 1_000_000

    private fun run() {
        var tries = 0
        while (!over) {
            try { line() } catch (_: IOException) { } catch (_: RuntimeException) { }
            close(socket)
            if (up) { up = false; tries = 0 }
            changed()
            if (over) return
            val wait = (min(30.0, 2.0.pow(min(tries, 5))) * (750 + Math.random() * 500)).toLong()
            tries++
            synchronized(pause) { if (!over) try { pause.wait(wait) } catch (_: InterruptedException) { return } }
        }
    }

    private fun line() {
        val plain = Socket()
        socket = plain
        wire = plain
        plain.tcpNoDelay = true
        plain.connect(InetSocketAddress(address.host, address.port), 15_000)
        plain.soTimeout = 30_000
        val s = if (!address.tls) plain else ((SSLSocketFactory.getDefault() as SSLSocketFactory).createSocket(plain, address.host, address.port, true) as SSLSocket).apply {
            // Without this Java checks the certificate, but not whether it is this relay's.
            sslParameters = sslParameters.apply { endpointIdentificationAlgorithm = "HTTPS" }
            startHandshake()
            if (!session.isValid) throw SSLException("no valid session")
        }
        socket = s
        if (over) return
        val input = DataInputStream(s.getInputStream().buffered())
        val output = s.getOutputStream()
        val flags = 2 or (if (address.user != null) 0x80 else 0) or (if (address.password != null) 0x40 else 0)
        write(output, packet(0x10, text("MQTT") + byteArrayOf(4, flags.toByte(), 0, ALIVE.toByte()) + text("f" + Crypto.random(10).joinToString("") { "%02x".format(it) }) +
            (address.user?.let { text(it) } ?: ByteArray(0)) + (address.password?.let { text(it) } ?: ByteArray(0))))
        val (kind, hello) = read(input)
        if (kind != 0x20 || hello.size < 2 || hello[1] != 0.toByte()) throw IOException("refused")
        write(output, packet(0x82, byteArrayOf(0, 1) + text(topic) + byteArrayOf(0)))
        do { val (k, _) = read(input) } while (k != 0x90) // only now nothing gets lost
        synchronized(news) { out.clear() }
        heard = now()
        s.soTimeout = ALIVE * 1100
        up = true
        changed()
        val writer = thread(name = "relay out", isDaemon = true) {
            try {
                var said = now()
                while (!s.isClosed) {
                    val p = synchronized(news) {
                        val (next, wait) = out.next(now())
                        // Something new, or the moment at which the relay takes the next one.
                        if (next == null) news.wait(if (wait < 0) maxOf(1L, ALIVE * 400L - (now() - said)) else wait)
                        next
                    }
                    // Nothing for a while: the relay hears that this end is there.
                    if (p != null) write(output, p) else if (now() - said >= ALIVE * 400L) write(output, byteArrayOf(0xC0.toByte(), 0)) else continue
                    said = now()
                }
            } catch (_: IOException) { close(s) } catch (_: InterruptedException) { }
        }
        try {
            while (!over) {
                val (k, body) = read(input)
                heard = now()
                if (k shr 4 != 3 || body.size < 2) continue
                val n = (body[0].toInt() and 255 shl 8) or (body[1].toInt() and 255)
                val skip = 2 + n + if (k and 6 == 0) 0 else 2
                if (body.size >= skip) got(body.copyOfRange(skip, body.size))
            }
        } finally { writer.interrupt() }
    }

    private fun write(o: OutputStream, p: ByteArray) { o.write(p); o.flush() }

    private fun read(s: DataInputStream): Pair<Int, ByteArray> {
        val kind = s.readUnsignedByte()
        var n = 0
        var shift = 0
        while (true) {
            val d = s.readUnsignedByte()
            n = n or (d and 127 shl shift)
            if (d < 128) break
            shift += 7
            if (shift > 21) throw IOException("unreadable")
        }
        if (n > 512 * 1024) throw IOException("too large")
        return kind to ByteArray(n).also { s.readFully(it) }
    }

    private fun close(s: Socket?) { try { s?.close() } catch (_: IOException) { } catch (_: RuntimeException) { } }

    private companion object {
        const val ALIVE = 40
        fun text(s: String) = s.toByteArray().let { byteArrayOf((it.size shr 8).toByte(), it.size.toByte()) + it }
        fun packet(kind: Int, body: ByteArray): ByteArray {
            var head = byteArrayOf(kind.toByte())
            var n = body.size
            do { val d = n % 128; n /= 128; head += (if (n > 0) d or 128 else d).toByte() } while (n > 0)
            return head + body
        }
    }
}
