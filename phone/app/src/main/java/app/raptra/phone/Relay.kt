package app.raptra.phone

import java.io.DataInputStream
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
import java.net.InetAddress
import java.net.Socket
import java.net.URLDecoder
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.TimeUnit
import javax.net.ssl.SSLException
import javax.net.ssl.SSLSocket
import javax.net.ssl.SSLSocketFactory
import kotlin.concurrent.thread
import kotlin.math.min
import kotlin.math.pow

/** A way into a relay. `web`: through a web socket at this path. */
data class Door(val port: Int, val web: String?)

/**
 * Where the two meet. "host:port" is TLS; "tcp://host:port" is not, for a relay at home (the packets are sealed anyway).
 * "wss://host/path": the same inside a web socket.
 */
data class RelayAddress(val host: String, val port: Int, val tls: Boolean, val user: String?, val password: String?, val web: String? = null) {
    override fun toString() = "$host:$port" // never the password

    /** The ways into this relay, the usual one first. */
    val doors get() = when {
        web == null && port == 8883 && host.equals("broker.emqx.io", true) -> listOf(Door(8883, null), Door(8084, "/mqtt"))
        web == null && port == 8883 && host.equals("broker.hivemq.com", true) -> listOf(Door(8883, null), Door(8884, "/mqtt"))
        else -> listOf(Door(port, web))
    }

    companion object {
        const val USUAL = "broker.emqx.io:8883, broker.hivemq.com:8883"
        /**
         * Many guest, company and mobile networks let nothing through but web pages, which is port 443. These two free relays
         * can be reached there. The PC listens at them, too; the phone goes there only when it does not find the PC at the usual ones.
         */
        const val SPARE = "wss://public:public@public.cloud.shiftr.io/mqtt, wss://demo@demo.tbmq.io/mqtt"

        /** Never beside a relay of the user's own. */
        fun spare(text: String?) = if (text.isNullOrBlank()) all(SPARE) else emptyList()

        fun all(text: String?) = (if (text.isNullOrBlank()) USUAL else text).split(',', ' ', '\n').filter { it.isNotBlank() }.mapNotNull { read(it.trim()) }.distinct()

        fun read(text: String): RelayAddress? {
            val scheme = text.substringBefore("://", "").lowercase()
            val tls = scheme != "tcp" && scheme != "ws"
            val web = scheme == "ws" || scheme == "wss"
            var s = text.substringAfter("://")
            var user: String? = null
            var password: String? = null
            if ('@' in s) {
                val who = s.substringBeforeLast('@').split(':', limit = 2).map { URLDecoder.decode(it, "UTF-8") }
                user = who[0]
                password = who.getOrNull(1)
                s = s.substringAfterLast('@')
            }
            val path = if (web) s.substringAfter('/', "").let { if (it.isEmpty()) "/mqtt" else "/$it" } else null
            if (web) s = s.substringBefore('/')
            val parts = s.trimEnd('/').split(':')
            val port = if (parts.size == 1) (if (web) (if (tls) 443 else 80) else if (tls) 8883 else 1883) else parts[1].toIntOrNull() ?: return null
            if (parts.size > 2 || parts[0].isEmpty() || port !in 1..65535) return null
            return RelayAddress(parts[0], port, tls, user, password, path)
        }
    }
}

/** One line to a relay: the few packets of MQTT 3.1.1 that are needed. It comes back by itself after a break. */
class Relay(val address: RelayAddress, private val topic: String, private val got: (ByteArray) -> Unit, private val changed: () -> Unit) {
    private val out = Outbox(Outbox.takes(address.host))
    /** Guards `out`, and tells that something new is in it. */
    private val news = Object()
    @Volatile private var over = false
    /** Every socket of this line, also those of a door that is only being tried. */
    private val open = mutableSetOf<Socket>()
    private var door: Door? = null
    @Volatile var up = false
        private set
    @Volatile private var heard = 0L
    private val pause = Object()
    private var soon = false
    private val main = thread(name = "relay ${address.host}", isDaemon = true) { run() }

    /** `soon`: sound, which cannot wait. `key`: only the newest of this kind counts. `late`: a piece of a file. */
    fun send(to: String, body: ByteArray, soon: Boolean = false, key: String? = null, late: Boolean = false) {
        if (!up) return
        val p = packet(0x30, text(to) + body)
        synchronized(news) { out.add(p, now(), soon, key, late); news.notifyAll() }
    }

    /** On another network the old line is dead, and waiting would only take longer. Not on the main thread: closing TLS writes. */
    fun again() {
        shut()
        synchronized(pause) { soon = true; pause.notifyAll() }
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
            shut()
            if (up) { up = false; tries = 0 }
            changed()
            if (over) return
            val wait = (min(30.0, 2.0.pow(min(tries, 5))) * (750 + Math.random() * 500)).toLong()
            tries++
            // Told that the network is another one: at once, and the pauses begin small again.
            synchronized(pause) { if (!over) try { pause.wait(if (soon) 200 else wait) } catch (_: InterruptedException) { return }; if (soon) { soon = false; tries = 0 } }
        }
    }

    private fun keep(s: Socket): Socket { synchronized(open) { open.add(s) }; if (over) close(s); return s }
    /** The bare ones close first, so that nobody waits for a dead network: closing TLS writes. */
    private fun shut(but: Way? = null) {
        val all = synchronized(open) { open.toList().also { open.clear(); if (but != null) open.addAll(but.sockets) } }
        for (s in all.sortedBy { it is SSLSocket }) if (but == null || s !in but.sockets) close(s)
    }

    private class Way(val door: Door, val sockets: List<Socket>, val socket: Socket, val input: InputStream, val output: OutputStream)

    private fun through(d: Door): Way {
        val plain = reach(InetAddress.getAllByName(address.host).toList(), d.port, 15_000) { keep(it) }
        plain.soTimeout = 20_000
        val s = if (!address.tls) plain else ((SSLSocketFactory.getDefault() as SSLSocketFactory).createSocket(plain, address.host, d.port, true) as SSLSocket).apply {
            keep(this)
            // Without this Java checks the certificate, but not whether it is this relay's.
            sslParameters = sslParameters.apply { endpointIdentificationAlgorithm = "HTTPS" }
            startHandshake()
            if (!session.isValid) throw SSLException("no valid session")
        }
        if (d.web == null) return Way(d, listOf(plain, s), s, s.getInputStream().buffered(), s.getOutputStream())
        val w = Web(s, address.host, d.web)
        return Way(d, listOf(plain, s), s, w.input, w.output)
    }

    /**
     * The door that opened last time first. A network that blocks a port mostly swallows it without a word, so after a moment
     * the next door is tried beside it.
     */
    private fun enter(): Way {
        val doors = address.doors.sortedBy { if (it == door) 0 else 1 }
        val came = LinkedBlockingQueue<Any>()
        var found = false
        var next = 0
        var busy = 0
        var why: Exception? = null
        val end = now() + 30_000
        while (true) {
            if (next < doors.size) {
                val d = doors[next++]
                busy++
                thread(name = "door ${address.host}", isDaemon = true) {
                    val x: Any = try { through(d) } catch (e: IOException) { e } catch (e: RuntimeException) { IOException(e) }
                    // Open at last, but another one was sooner.
                    synchronized(came) { if (found) (x as? Way)?.sockets?.forEach { close(it) } else came.add(x) }
                }
            } else if (busy == 0) throw IOException("not reachable", why)
            val left = end - now()
            if (left <= 0 || over) throw IOException("no answer in time", why)
            when (val x = came.poll(if (next < doors.size) minOf(2500L, left) else minOf(500L, left), TimeUnit.MILLISECONDS)) {
                is Way -> {
                    door = x.door
                    synchronized(came) { found = true; came.forEach { late -> (late as? Way)?.sockets?.forEach { close(it) } } }
                    shut(x)
                    return x
                }
                is Exception -> { busy--; why = x }
            }
        }
    }

    private fun line() {
        val way = enter()
        val s = way.socket
        if (over) return
        s.soTimeout = 30_000
        val input = DataInputStream(way.input)
        val output = way.output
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
