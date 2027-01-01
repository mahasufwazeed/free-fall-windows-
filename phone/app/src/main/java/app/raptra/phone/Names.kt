package app.raptra.phone

import java.io.File
import java.io.IOException
import java.net.InetAddress
import java.net.URL
import java.net.URLEncoder
import java.net.UnknownHostException
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.TimeUnit
import javax.net.ssl.HttpsURLConnection
import kotlin.concurrent.thread
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.contentOrNull

/**
 * Finds the relays also in a network where names are not answered, or answered wrongly. The same as Core/Names.cs on the PC:
 * addresses that worked are kept, and the free relays are also asked for at two public name services, by their number. A relay
 * of the user's own is never asked for there. Wrong addresses do no harm: whoever is there has to show the relay's certificate.
 */
object Names {
    /** Where the addresses are kept. */
    var file: File? = null
        set(f) { field = f; synchronized(kept) { kept.clear(); kept.putAll(load(f)) } }
    private val kept = HashMap<String, List<String>>()
    private val free = (RelayAddress.all(null) + RelayAddress.spare(null)).map { it.host }.toSet()
    private val services = listOf("https://1.1.1.1/dns-query", "https://8.8.8.8/resolve", "https://[2606:4700:4700::1111]/dns-query")

    /** For tests: the name service of the network, and the public ones. */
    var network: (String) -> List<InetAddress> = { InetAddress.getAllByName(it).toList() }
    var public: (String) -> List<InetAddress> = ::ask
    /** How long the network may take while there are other ways. */
    var patience = 2000L

    private fun load(f: File?): Map<String, List<String>> = try {
        (f?.takeIf { it.exists() }?.let { Json.parseToJsonElement(it.readText()) } as? JsonObject)?.mapValues { (_, v) -> (v as? JsonArray)?.mapNotNull { (it as? JsonPrimitive)?.contentOrNull }.orEmpty() }.orEmpty()
    } catch (_: IOException) { emptyMap() } catch (_: IllegalArgumentException) { emptyMap() }

    /** An address that is written as a number. Never asks anybody. */
    fun number(s: String): InetAddress? {
        val t = s.trim('[', ']')
        val four = t.split('.').let { p -> p.size == 4 && p.all { x -> x.length in 1..3 && x.all(Char::isDigit) && x.toInt() < 256 } }
        val six = ':' in t && t.all { it in "0123456789abcdefABCDEF:." }
        return if (!four && !six) null else try { InetAddress.getByName(t) } catch (_: UnknownHostException) { null }
    }

    /** Somebody besides the network may know where it is. */
    fun others(host: String) = host in free || synchronized(kept) { host in kept }

    /** Somebody was there, and it was the relay. */
    fun worked(host: String, at: InetAddress) {
        if (number(host) != null) return
        synchronized(kept) {
            val one = at.hostAddress?.substringBefore('%') ?: return
            val was = kept[host].orEmpty()
            if (was.firstOrNull() == one) return
            kept[host] = (listOf(one) + (was - one)).take(4)
            val f = file ?: return
            try {
                val part = File(f.path + ".part")
                part.writeText(JsonObject(kept.mapValues { (_, v) -> JsonArray(v.map { JsonPrimitive(it) }) }).toString())
                java.nio.file.Files.move(part.toPath(), f.toPath(), java.nio.file.StandardCopyOption.REPLACE_EXISTING)
            } catch (_: IOException) { }
        }
    }

    /** Where this relay can be. `doubt`: what the network said last time led nowhere. */
    fun of(host: String, doubt: Boolean): List<InetAddress> {
        number(host)?.let { return listOf(it) }
        val old = synchronized(kept) { kept[host].orEmpty() }.mapNotNull { number(it) }
        val net = asked { network(host) }
        if (!others(host)) return net.within(15_000).orEmpty().ifEmpty { throw UnknownHostException(host) }
        if (!doubt) {
            val said = net.within(patience).orEmpty()
            if (said.isNotEmpty()) return (said + old).distinct()
            // Kept ones at once. Without any, or when they led nowhere too, somebody else is asked.
            if (old.isNotEmpty()) return old
        }
        val found = if (host in free) asked { public(host) }.within(7000).orEmpty() else emptyList()
        val late = net.within(if (found.isEmpty() && old.isEmpty()) 7000 else 1).orEmpty()
        return (found + old + late).distinct().ifEmpty { throw UnknownHostException(host) }
    }

    /** A question on a thread of its own: nobody can stop one that the system asks. */
    private class Asked(val came: LinkedBlockingQueue<List<InetAddress>>) {
        private var has: List<InetAddress>? = null
        fun within(ms: Long): List<InetAddress>? = has ?: came.poll(ms, TimeUnit.MILLISECONDS)?.also { has = it }
    }
    private fun asked(f: () -> List<InetAddress>) = Asked(LinkedBlockingQueue<List<InetAddress>>()).also { a ->
        thread(name = "names", isDaemon = true) { a.came.add(try { f() } catch (_: IOException) { emptyList() } catch (_: RuntimeException) { emptyList() }) }
    }

    /** All services at once: the first one that knows it. */
    private fun ask(host: String): List<InetAddress> {
        val came = LinkedBlockingQueue<List<InetAddress>>()
        for (s in services) thread(name = "names", isDaemon = true) { came.add(try { one(s, host) } catch (_: IOException) { emptyList() } catch (_: RuntimeException) { emptyList() }) }
        for (i in services.indices) came.poll(7, TimeUnit.SECONDS)?.let { if (it.isNotEmpty()) return it }
        return emptyList()
    }
    private fun one(service: String, host: String): List<InetAddress> {
        val c = URL("$service?name=${URLEncoder.encode(host, "UTF-8")}&type=${if ('[' in service) "AAAA" else "A"}").openConnection() as HttpsURLConnection
        try {
            c.connectTimeout = 4000
            c.readTimeout = 4000
            c.useCaches = false
            c.setRequestProperty("Accept", "application/dns-json")
            return read(c.inputStream.use { String(it.readBytes()) })
        } finally { c.disconnect() }
    }
    /** The addresses in an answer. 1 and 28 are addresses; the rest says under which other name it can be found. */
    fun read(json: String): List<InetAddress> = try {
        ((Json.parseToJsonElement(json) as? JsonObject)?.get("Answer") as? JsonArray).orEmpty().mapNotNull { it as? JsonObject }
            .filter { it.text("type") == "1" || it.text("type") == "28" }.mapNotNull { number(it.text("data")) }.distinct().take(8)
    } catch (_: IllegalArgumentException) { emptyList() }
}
