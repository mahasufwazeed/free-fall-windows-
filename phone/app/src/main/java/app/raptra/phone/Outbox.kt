package app.raptra.phone

/**
 * What waits to go out over one relay. The free relay of EMQX takes ten messages a second from one client and throws the
 * rest away without a word, so a voice in small pieces arrived with holes. Here nothing goes out faster than the relay
 * takes it: sound first, the pieces of a file last, and of what only says how things are now only the newest. The same as
 * Core/Outbox.cs on the PC.
 */
class Outbox(private val perSecond: Int) {
    private class Item(val packet: ByteArray, val at: Long, val key: String?)

    private val first = mutableListOf<Item>()
    private val rest = mutableListOf<Item>()
    private val last = mutableListOf<Item>()
    private val went = ArrayDeque<Long>()
    val count get() = first.size + rest.size + last.size

    /** `key`: takes the place of what still waits under the same name. `late`: everything else goes before it. */
    fun add(packet: ByteArray, now: Long, soon: Boolean = false, key: String? = null, late: Boolean = false) {
        val to = if (soon) first else if (late) last else rest
        val item = Item(packet, now, key)
        val i = if (key == null) -1 else to.indexOfFirst { it.key == key }
        if (i >= 0) { to[i] = item; return }
        to += item
        if (to.size > MOST) to.removeAt(0)
    }

    /** The next one, or how long to wait until there can be one. -1: nothing waits. */
    fun next(now: Long): Pair<ByteArray?, Long> {
        first.removeAll { now - it.at > OLD }
        rest.removeAll { now - it.at > OLD }
        last.removeAll { now - it.at > OLD }
        if (count == 0) return null to -1L
        while (went.isNotEmpty() && now - went.first() >= 1000) went.removeFirst()
        // The last place is for sound, so that a piece of it never has to wait for the others.
        val from = if (first.isNotEmpty()) first else if (rest.isNotEmpty()) rest else last
        if (went.size >= maxOf(1, perSecond - (if (from === first) 0 else if (from === rest) 1 else 2))) return null to maxOf(1L, 1000 - (now - went.first()))
        val next = from.removeAt(0)
        went.addLast(now)
        return next.packet to 0L
    }

    fun clear() { first.clear(); rest.clear(); last.clear() }

    companion object {
        /** Of 12.5 a second 23 % got lost, of 8 next to none, measured with numbered packets on 2026-12-27. */
        const val FREE = 8
        const val USUAL = 60
        private const val MOST = 64
        private const val OLD = 15_000L
        /** How many messages a second this relay takes. */
        fun takes(host: String) = if (host.endsWith("emqx.io", true)) FREE else USUAL
    }
}
