package app.raptra.phone

import java.io.IOException
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.Socket
import java.net.UnknownHostException
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.TimeUnit
import kotlin.concurrent.thread

/** For tests: a network that swallows what goes to a port. */
internal var swallowed: ((Int) -> Boolean)? = null

/**
 * The first address of a relay that answers. Java tries only one of them, and one of the free relays has two addresses
 * nobody listens at: on a network with IPv6 the phone never got to that relay, and lost sound had no second way.
 * `made` is told of every socket, so that a break from outside closes it, too.
 */
fun reach(at: List<InetAddress>, port: Int, millis: Int, made: (Socket) -> Unit = {}): Socket {
    // The two kinds take turns, so that a network without one of them loses nothing.
    val by = at.groupBy { it.javaClass }.values.flatMap { it.mapIndexed { i, a -> i to a } }.sortedBy { it.first }.map { it.second }.take(8)
    if (by.isEmpty()) throw UnknownHostException("no address")
    if (swallowed?.invoke(port) == true) { Thread.sleep(millis.toLong()); throw IOException("no answer in time") }
    val came = LinkedBlockingQueue<Pair<Socket, IOException?>>()
    val open = mutableSetOf<Socket>()
    var next = 0
    var why: IOException? = null
    val end = System.nanoTime() + millis * 1_000_000L
    try {
        while (true) {
            if (next < by.size) {
                val s = Socket()
                val a = by[next++]
                open.add(s)
                made(s)
                thread(name = "reach", isDaemon = true) {
                    came.add(s to try { s.tcpNoDelay = true; s.connect(InetSocketAddress(a, port), millis); null } catch (e: IOException) { e } catch (e: RuntimeException) { IOException(e) })
                }
            } else if (open.isEmpty()) throw why ?: IOException("not reachable")
            val left = (end - System.nanoTime()) / 1_000_000
            if (left <= 0) throw why ?: IOException("no answer in time")
            val (s, wrong) = came.poll(if (next < by.size) minOf(250L, left) else left, TimeUnit.MILLISECONDS) ?: continue
            open.remove(s)
            if (wrong == null) return s
            why = wrong
            close(s)
        }
    } finally { open.forEach { close(it) } }
}

private fun close(s: Socket) { try { s.close() } catch (_: IOException) { } }
