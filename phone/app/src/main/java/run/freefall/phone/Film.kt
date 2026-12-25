package run.freefall.phone

import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.Rect
import android.os.Handler
import android.os.Looper
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import java.nio.ByteBuffer

/** One packet of the live view: the pieces of the screen that changed. */
class Pieces(val n: Long, val w: Int, val h: Int, val x: Int, val y: Int, val whole: Boolean, val parts: List<Piece>) {
    class Piece(val x: Int, val y: Int, val w: Int, val h: Int, val from: Int, val size: Int)
    companion object {
        /** Null: that cannot be read. */
        fun read(p: ByteArray): Pieces? = try {
            val b = ByteBuffer.wrap(p)
            fun two() = b.short.toInt() and 0xFFFF
            b.get()
            val n = b.int.toLong() and 0xFFFFFFFFL
            val w = two(); val h = two(); val x = two(); val y = two()
            val whole = b.get() == 1.toByte()
            val parts = List(two()) {
                Piece(two(), two(), two(), two(), 0, 0).let { q ->
                    val size = b.int
                    val from = b.position()
                    require(size >= 0 && q.w > 0 && q.h > 0 && q.x + q.w <= w && q.y + q.h <= h)
                    b.position(from + size)
                    Piece(q.x, q.y, q.w, q.h, from, size)
                }
            }
            require(w in 1..4096 && h in 1..4096 && !b.hasRemaining())
            Pieces(n, w, h, x, y, whole, parts)
        } catch (_: java.nio.BufferUnderflowException) { null } catch (_: IllegalArgumentException) { null }
    }
}

/** The screen of the PC on the phone, put together from what changes there. */
class Film {
    private val main = Handler(Looper.getMainLooper())
    private var bitmap: Bitmap? = null
    private var last = -1L
    private var missedAt = -2_000_000_000L
    @Volatile private var turn = 0
    private val smooth = Paint(Paint.FILTER_BITMAP_FLAG)
    var image by mutableStateOf<ImageBitmap?>(null)
        private set
    /** The picture is from the last time the user looked. Better than nothing until the new one is here, but it has to say so. */
    var old by mutableStateOf(false)
        private set
    /** What is on the screen is what the PC shows. */
    val now get() = image != null && !old
    /** Counts up with every change, so that the picture is drawn again. */
    var drawn by mutableIntStateOf(0)
        private set
    /** Where the pointer of the PC is in the picture, if there. */
    var pointer by mutableStateOf<Offset?>(null)
        private set
    var newsAt by mutableLongStateOf(0L)
        private set

    /** Runs on the thread of the link. `seen` tells the PC that this one is on the screen, or that one was missing before it. */
    fun show(p: ByteArray, seen: (n: Long, missing: Boolean) -> Unit) {
        val f = Pieces.read(p) ?: return
        val mine = turn
        val pictures = f.parts.map { q -> BitmapFactory.decodeByteArray(p, q.from, q.size) }
        main.post {
            if (mine != turn) return@post
            if (!f.whole && (f.n != last + 1 || bitmap?.width != f.w || bitmap?.height != f.h) || pictures.any { it == null }) {
                // Once is enough: what is still on its way is missing something, too.
                val now = System.nanoTime()
                last = -1
                seen(f.n, now - missedAt > 1_500_000_000L)
                if (now - missedAt > 1_500_000_000L) missedAt = now
                return@post
            }
            last = f.n
            if (f.whole) missedAt = -2_000_000_000L
            val to = if (f.whole && (bitmap?.width != f.w || bitmap?.height != f.h)) Bitmap.createBitmap(f.w, f.h, Bitmap.Config.ARGB_8888).also { bitmap = it; image = it.asImageBitmap() } else bitmap!!
            val c = Canvas(to)
            f.parts.forEachIndexed { i, q ->
                // On a slow line the PC sends some of them smaller, and in full size a moment later.
                if (pictures[i].width == q.w && pictures[i].height == q.h) c.drawBitmap(pictures[i], q.x.toFloat(), q.y.toFloat(), null)
                else c.drawBitmap(pictures[i], null, Rect(q.x, q.y, q.x + q.w, q.y + q.h), smooth)
                pictures[i].recycle()
            }
            if (f.whole) old = false
            pointer = if (f.x == 0xFFFF || f.y == 0xFFFF) null else Offset(f.x.toFloat(), f.y.toFloat())
            drawn++
            newsAt = System.nanoTime()
            seen(f.n, false)
        }
    }
    /** A whole picture, from a PC that does not know the live view yet. */
    fun show(jpeg: ByteArray) {
        val mine = turn
        val b = BitmapFactory.decodeByteArray(jpeg, 0, jpeg.size) ?: return
        main.post { if (mine == turn) { bitmap = b; image = b.asImageBitmap(); old = false; pointer = null; drawn++; newsAt = System.nanoTime() } }
    }
    /** The user looks away. The last picture stays for a moment, in case they come back. */
    fun rest() { turn++; last = -1; missedAt = -2_000_000_000L; pointer = null; old = image != null }
    fun end() { rest(); bitmap = null; image = null; old = false }
}
