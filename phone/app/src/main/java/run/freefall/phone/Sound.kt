package run.freefall.phone

import java.nio.ByteBuffer
import java.util.TreeMap
import kotlin.math.sqrt

/** Sound between the phone and the PC, in four bits a sample (IMA ADPCM). The same as Core/Sound.cs on the PC, where it is described. */
object Adpcm {
    private val steps = intArrayOf(
        7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97, 107, 118, 130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371, 408, 449,
        494, 544, 598, 658, 724, 796, 876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358, 5894, 6484, 7132, 7845, 8630, 9493,
        10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767)
    private val moves = intArrayOf(-1, -1, -1, -1, 2, 4, 6, 8)
    private const val HEAD = 3

    /** Where the sound stands, and how large the steps are. */
    private class Place(var at: Int = 0, var step: Int = 0) {
        fun go(code: Int) {
            val s = steps[step]
            val d = (s shr 3) + (if (code and 4 != 0) s else 0) + (if (code and 2 != 0) s shr 1 else 0) + (if (code and 1 != 0) s shr 2 else 0)
            at = (if (code and 8 != 0) at - d else at + d).coerceIn(-32768, 32767)
            step = (step + moves[code and 7]).coerceIn(0, steps.size - 1)
        }
    }

    /** Goes on from piece to piece, so that there is no click between them. */
    class Packer {
        private val p = Place()
        fun pack(pcm: ShortArray, n: Int = pcm.size): ByteArray {
            val o = ByteArray(HEAD + n / 2)
            o[0] = (p.at shr 8).toByte()
            o[1] = p.at.toByte()
            o[2] = p.step.toByte()
            for (i in 0 until n / 2 * 2) {
                var d = pcm[i] - p.at
                val s = steps[p.step]
                var code = 0
                if (d < 0) { code = 8; d = -d }
                if (d >= s) { code = code or 4; d -= s }
                if (d >= s shr 1) { code = code or 2; d -= s shr 1 }
                if (d >= s shr 2) code = code or 1
                p.go(code)
                o[HEAD + i / 2] = (o[HEAD + i / 2].toInt() or (if (i % 2 == 0) code else code shl 4)).toByte()
            }
            return o
        }
    }

    fun unpack(b: ByteArray): ShortArray {
        if (b.size <= HEAD) return ShortArray(0)
        val p = Place((b[0].toInt() shl 8) or (b[1].toInt() and 255), (b[2].toInt() and 255).coerceAtMost(steps.size - 1))
        return ShortArray((b.size - HEAD) * 2) { i ->
            val x = b[HEAD + i / 2].toInt()
            p.go(if (i % 2 == 0) x and 15 else x shr 4 and 15)
            p.at.toShort()
        }
    }
}

/** One piece on its way. */
class Piece(val round: Byte, val kind: Int, val n: Long, val body: ByteArray) {
    fun bytes(): ByteArray = ByteBuffer.allocate(7 + body.size).put(MARK).put(round).put(kind.toByte()).putInt(n.toInt()).put(body).array()

    companion object {
        const val MARK: Byte = 3
        const val SOUND = 0
        /** Nobody talks. Said again once a second. */
        const val QUIET = 1
        /** What came before is not to be heard any more. */
        const val HUSH = 2
        fun read(b: ByteArray): Piece? = if (b.size < 7 || b[0] != MARK || b[2] !in 0..2) null else Piece(b[1], b[2].toInt(), ByteBuffer.wrap(b, 3, 4).int.toLong() and 0xFFFFFFFFL, b.copyOfRange(7, b.size))
    }
}

/** Each piece comes over both relays, because the free ones lose some. Here they come out once and in their order. */
class InOrder {
    private val early = TreeMap<Long, Piece>()
    private var next = 1L
    private var since = -1L
    var lost = 0L
        private set
    val came get() = next - 1 - lost

    fun take(p: Piece, now: Long): List<Piece> {
        if (p.n < next || early.containsKey(p.n)) return emptyList()
        early[p.n] = p
        val o = mutableListOf<Piece>()
        while (true) {
            while (true) { o += early.remove(next) ?: break; next++; since = -1 }
            if (early.isEmpty()) return o
            if (since < 0) since = now
            if (now - since < WAIT && early.size < 12) return o
            lost += early.firstKey() - next
            next = early.firstKey()
        }
    }
    private companion object { const val WAIT = 350 }
}

fun loudness(p: ShortArray, n: Int = p.size, from: Int = 0): Double {
    var sum = 0.0
    for (i in from until from + n) sum += p[i].toDouble() * p[i]
    return sqrt(sum / maxOf(1, n))
}

/**
 * Which of what the microphone hears goes to the PC, in pieces of 20 ms. Silence does not have to travel. And while the
 * phone itself talks out loud, it hears itself: only what is clearly louder than that is the user, who interrupts.
 */
class Gate {
    private var floor = 80.0
    private var least = Double.MAX_VALUE // of the last two seconds
    private var since = 0
    private val recent = BooleanArray(8)
    private var at = 0
    private var hang = 0
    /** How loud the phone was in the last 0.9 seconds. That long its sound may be on the way back to it. */
    private val played = DoubleArray(45)
    private var pat = 0
    /** How loud the phone hears itself, as a part of what it plays. */
    private var own = 0.6
    private val owns = ArrayDeque<Double>()
    private var most = 0.0
    private var talked = 0
    /** Something goes to the PC. */
    var open = false
        private set
    /** The user talks while the phone does. */
    var over = false
        private set
    var level = 0f
        private set

    /** `playing`: how loud the phone is right now, 0 when it is silent or only in the ears of the user. */
    fun hear(strong: Double, playing: Double): Boolean {
        played[pat] = playing
        pat = (pat + 1) % played.size
        // As soon as the user talks the phone is softer, so what it played before that counts for less long.
        var loud = 0.0
        for (i in 1..(if (over) 18 else played.size)) loud = maxOf(loud, played[(pat - i + played.size) % played.size])
        val talks: Boolean
        val need: Int
        if (loud > 40) {
            talks = strong > maxOf(own * loud * (if (over) 1.3 else 1.7) + floor * 2, if (over) 250.0 else 350.0)
            need = if (over) 2 else 5
            // The answer began before the pause after the user's sentence was over. It is not a part of that sentence.
            if (open && !over) hang = minOf(hang, 4)
            if (loud > 300) learn(strong / loud, !talks || over)
        } else {
            // The room: falls at once, rises slowly.
            floor = if (strong < floor) floor * 0.85 + strong * 0.15 else floor * (if (open) 1.0008 else 1.01)
            // Speech has a gap at least every second. What has none for two is a fan or a motor: it belongs to the room.
            least = minOf(least, strong)
            if (++since >= 100) { if (least > floor * 1.5) floor = least * 1.2; least = Double.MAX_VALUE; since = 0 }
            floor = floor.coerceIn(8.0, 2500.0)
            talks = strong > maxOf(floor * 1.9, 70.0)
            need = 2
        }
        level = if (talks) (strong / 6000).toFloat().coerceIn(0.1f, 1f) else 0f
        recent[at] = talks
        at = (at + 1) % recent.size
        if (recent.count { it } >= need) { over = loud > 40; open = true; hang = 50 }
        else if (open && --hang <= 0) { open = false; over = false }
        return open
    }

    /**
     * Every half second of its own voice: the loudest it heard. The bar is the highest of the last three seconds. It rises
     * only a little at a time, because a soft voice in the room looks just like an echo.
     */
    private fun learn(part: Double, counts: Boolean) {
        if (counts) most = maxOf(most, part)
        if (++talked < 25) return
        if (most > 0) {
            owns.addLast(minOf(most, own * 1.15).coerceAtLeast(0.01))
            if (owns.size > 6) owns.removeFirst()
            if (owns.size >= 3) own = owns.max()
        }
        most = 0.0
        talked = 0
    }
}
