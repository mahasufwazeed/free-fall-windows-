package app.raptra.phone

import android.content.ActivityNotFoundException
import android.content.ContentValues
import android.content.Intent
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.ImageDecoder
import android.graphics.Paint
import android.graphics.pdf.PdfRenderer
import android.media.MediaMetadataRetriever
import android.net.Uri
import android.os.Build
import android.os.Environment
import android.os.Handler
import android.os.Looper
import android.os.ParcelFileDescriptor
import android.os.SystemClock
import android.provider.MediaStore
import android.provider.OpenableColumns
import android.system.ErrnoException
import android.system.Os
import android.system.OsConstants
import android.util.Log
import android.webkit.MimeTypeMap
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.core.content.FileProvider
import java.io.File
import java.io.FileInputStream
import java.io.FileNotFoundException
import java.io.IOException
import java.io.RandomAccessFile
import java.util.concurrent.Executors
import kotlin.math.max
import kotlin.math.roundToInt
import kotlinx.serialization.json.JsonObject

enum class Kind(val sign: Int) {
    Photo(R.drawable.photo), Film(R.drawable.film), Sound(R.drawable.music), Paper(R.drawable.paper);
    companion object { fun of(type: String) = when (type.substringBefore('/')) { "image" -> Photo; "video" -> Film; "audio" -> Sound; else -> Paper } }
}

/** A file that goes along with the next order. It starts travelling as soon as it is chosen. */
class Pick(val name: String, val type: String, private val open: () -> Source, private val parcels: Parcels) {
    val kind = Kind.of(type)
    var item by mutableStateOf(parcels.send(open(), name, type))
        private set
    var thumb by mutableStateOf<ImageBitmap?>(null)
    /** What this phone makes of it for the model, when the PC could not open it itself. */
    @Volatile var look: File? = null
    /** Nothing more is made of it. */
    @Volatile var ready = false
    fun looked(f: File) { look = f; parcels.send(source(f), "look.jpg", "image/jpeg", item) }
    @Throws(IOException::class)
    fun again() { parcels.back(item); item = parcels.send(open(), name, type); look?.let { parcels.send(source(it), "look.jpg", "image/jpeg", item) } }
    companion object { fun source(f: File): Source { val r = RandomAccessFile(f, "r"); return Source(r.channel, r) } }
}

/** A file that came from the PC. */
class Came(val name: String, val type: String, val size: Long, val uri: Uri, val where: String) { var thumb by mutableStateOf<ImageBitmap?>(null)
    /** A short text, such as a link that was copied on the PC: to be read and used at once. */
    var words by mutableStateOf<String?>(null)
    val kind get() = Kind.of(type) }

/** What goes along with an order, and what the PC sends. The screen reads it on the main thread. */
class Luggage(private val app: App) {
    /** `order`: the order that has them. It reached the PC when `told`. */
    class Bundle(val all: List<Pick>, val text: String) { internal var order: String? = null; internal var told = false }

    private val main = Handler(Looper.getMainLooper())
    private val work = Executors.newFixedThreadPool(2) { Thread(it, "luggage").apply { isDaemon = true } }
    private val looks = File(app.cacheDir, "looks")
    @Volatile var there = false

    val picked = mutableStateListOf<Pick>()
    /** An order has them, and they are still on their way. */
    var bundle by mutableStateOf<Bundle?>(null)
        private set
    var note by mutableStateOf<String?>(null)
    val came = mutableStateListOf<Came>()
    /** Counts up whenever one has come further. */
    var beat by mutableIntStateOf(0)
        private set
    val busy get() = bundle != null || parcels.busy
    val coming get() = parcels.coming

    val parcels: Parcels = Parcels(File(app.cacheDir, "parcels"), object : Parcels.Told {
        override fun post(o: JsonObject, key: String?) = app.post(o, key)
        override fun piece(p: ByteArray, other: Int) = app.piece(p, other)
        override fun here() = there
        override fun changed() { main.post { beat++; settle() } }
        override fun came(file: File, name: String, type: String) = keep(file, name, type)
        override fun room() = app.cacheDir.usableSpace / 2 - 100_000_000
    })

    init { work.execute { looks.deleteRecursively(); looks.mkdirs(); File(app.cacheDir, "shots").listFiles()?.forEach { if (System.currentTimeMillis() - it.lastModified() > 86_400_000) it.delete() } } }

    /** Why no file can go. Null: one can. While the PC is not there, what it said last counts. */
    fun closed(): String? {
        val s = app.state ?: return null
        val most = s.number("files") ?: return "To send files, update Raptra on the PC."
        return if (most <= 0) "${app.pc?.name ?: "The PC"} takes no files. That is switched off there, in Settings > Phone." else null
    }

    /** From the gallery, the camera, the files of this phone, or another app that shares them. */
    fun add(uris: List<Uri>) {
        if (uris.isEmpty()) return
        note = closed()
        if (note != null) return
        val most = app.state?.number("files")?.toLong() ?: Long.MAX_VALUE
        val room = TOGETHER - picked.size
        if (uris.size > room) note = "$TOGETHER files at once are the most."
        // Opened at once: what another app lends is lent only for now. One thread, so that they keep their order.
        work.execute {
            for (u in uris.take(room)) {
                val p = try { pick(u, most) } catch (e: Exception) {
                    if (e !is IOException && e !is RuntimeException) throw e
                    Log.w("Raptra", "luggage: ${e.javaClass.simpleName}")
                    main.post { note = if (e is TooLarge) e.message else "One of them could not be read. Try it from the Files of the phone." }
                    continue
                }
                main.post { picked += p }
                look(p, u)
            }
        }
    }
    private class TooLarge(message: String) : IOException(message)

    private fun pick(u: Uri, most: Long): Pick {
        // Only what another app hands over, never something of Raptra's own that somebody names from outside.
        if (u.scheme != "content" || u.authority?.startsWith(app.packageName) == true && u.path?.startsWith("/shots/") != true) throw FileNotFoundException("not lent")
        val r = app.contentResolver
        var name = ""
        try { r.query(u, arrayOf(OpenableColumns.DISPLAY_NAME), null, null, null)?.use { if (it.moveToFirst()) name = it.getString(0).orEmpty() } } catch (_: RuntimeException) { }
        var type = r.getType(u).orEmpty()
        if (name.isEmpty()) name = u.lastPathSegment?.substringAfterLast('/').orEmpty().ifEmpty { "file" }
        if (type.isEmpty() || type == "application/octet-stream") type = MimeTypeMap.getSingleton().getMimeTypeFromExtension(name.substringAfterLast('.', "").lowercase()) ?: type
        if (Regex("\\d+(\\.\\w+)?").matches(name)) taken(u)?.let { name = (if (type.startsWith("video/")) "Film " else "Photo ") + it + name.substring(name.substringBefore('.').length) }
        if (File(name).extension.isEmpty()) MimeTypeMap.getSingleton().getExtensionFromMimeType(type)?.let { name += ".$it" }
        val virtual = lazy { try { r.getStreamTypes(u, "*/*")?.let { all -> all.find { it == "application/pdf" } ?: all.firstOrNull() } } catch (_: RuntimeException) { null } }
        // A document that exists only in the cloud has no bytes of its own; the app it belongs to makes a PDF of it.
        val first = try { open(u, null) } catch (e: FileNotFoundException) { virtual.value?.let { t -> type = t; name = name.substringBeforeLast('.') + "." + (MimeTypeMap.getSingleton().getExtensionFromMimeType(t) ?: "pdf"); open(u, t) } ?: throw e }
        if (first.size > most) { first.close(); throw TooLarge("$name is larger than ${Parcel.size(most)}, the most over this connection.") }
        var opened: Source? = first
        return Pick(name, type, { opened?.also { opened = null } ?: open(u, if (virtual.isInitialized()) virtual.value else null) }, parcels)
    }
    /** The photo picker of Android tells no names, only numbers. When it was taken says more. */
    private fun taken(u: Uri): String? = try { app.contentResolver.query(u, arrayOf(MediaStore.MediaColumns.DATE_TAKEN), null, null, null)?.use { if (it.moveToFirst() && it.getLong(0) > 0) stamp(it.getLong(0)) else null } } catch (_: RuntimeException) { null }
    private fun stamp(at: Long): String = java.text.SimpleDateFormat("yyyy-MM-dd HH.mm.ss", java.util.Locale.US).format(java.util.Date(at))
    private fun open(u: Uri, typed: String?): Source {
        val r = app.contentResolver
        if (typed == null) {
            val fd = r.openFileDescriptor(u, "r") ?: throw FileNotFoundException("nothing there")
            val file = try { OsConstants.S_ISREG(Os.fstat(fd.fileDescriptor).st_mode) } catch (_: ErrnoException) { false }
            if (file) return Source(FileInputStream(fd.fileDescriptor).channel, fd)
            return copied(ParcelFileDescriptor.AutoCloseInputStream(fd))
        }
        return copied(r.openTypedAssetFileDescriptor(u, typed, null)?.createInputStream() ?: throw FileNotFoundException("nothing there"))
    }
    /** It comes like water from a pipe: once, and only in its order. So it is caught first. */
    private fun copied(from: java.io.InputStream): Source {
        looks.mkdirs()
        val f = File.createTempFile("caught", null, looks)
        try { from.use { i -> f.outputStream().use { i.copyTo(it) } }; return Pick.source(f) } finally { f.delete() /* it stays as long as it is open */ }
    }

    // What this phone can show of it, and what it makes for the model

    private fun look(p: Pick, u: Uri) {
        try {
            when {
                p.kind == Kind.Photo -> {
                    small(u, THUMB)?.let { b -> main.post { p.thumb = b.asImageBitmap() } }
                    // The PC may not be able to open the photos of some phones.
                    if (p.type !in PLAIN) small(u, EDGE)?.let { p.looked(jpeg(it)) }
                }
                p.kind == Kind.Film -> film(u)?.let { (sheet, one) -> main.post { p.thumb = one.asImageBitmap() }; p.looked(jpeg(sheet)) }
                p.type == "application/pdf" -> page(u)?.let { b -> main.post { p.thumb = b.asImageBitmap() } }
            }
        } catch (e: Exception) { Log.w("Raptra", "luggage: no picture: ${e.javaClass.simpleName}") } catch (_: OutOfMemoryError) { Log.w("Raptra", "luggage: a picture too large to show") } finally { p.ready = true }
    }
    private fun jpeg(b: Bitmap): File { looks.mkdirs(); return File.createTempFile("look", ".jpg", looks).also { f -> f.outputStream().use { b.compress(Bitmap.CompressFormat.JPEG, 82, it) } } }

    /** The photo, no longer than `edge`, the right way up. */
    private fun small(u: Uri, edge: Int): Bitmap? {
        if (Build.VERSION.SDK_INT >= 28) return ImageDecoder.decodeBitmap(ImageDecoder.createSource(app.contentResolver, u)) { d, info, _ ->
            val by = minOf(1f, edge / max(info.size.width, info.size.height).toFloat())
            d.setTargetSize(max(1, (info.size.width * by).roundToInt()), max(1, (info.size.height * by).roundToInt()))
            d.allocator = ImageDecoder.ALLOCATOR_SOFTWARE
        }
        val o = BitmapFactory.Options().apply { inJustDecodeBounds = true }
        app.contentResolver.openInputStream(u)?.use { BitmapFactory.decodeStream(it, null, o) }
        o.inJustDecodeBounds = false
        o.inSampleSize = max(1, max(o.outWidth, o.outHeight) / edge)
        return app.contentResolver.openInputStream(u)?.use { BitmapFactory.decodeStream(it, null, o) }
    }
    /** Nine moments from start to end on one sheet, each with its time, and one of them alone. */
    private fun film(u: Uri): Pair<Bitmap, Bitmap>? {
        val m = MediaMetadataRetriever()
        try {
            m.setDataSource(app, u)
            val long = m.extractMetadata(MediaMetadataRetriever.METADATA_KEY_DURATION)?.toLongOrNull() ?: 0
            val side = if (long < 2000) 1 else if (long < 6000) 2 else 3
            var sheet: Bitmap? = null
            var one: Bitmap? = null
            var draw: Canvas? = null
            val ink = Paint(Paint.ANTI_ALIAS_FLAG).apply { textSize = 22f; isFakeBoldText = true }
            for (i in 0 until side * side) {
                val at = long * (2 * i + 1) / (2 * side * side)
                val cell = EDGE / side
                val f = (if (Build.VERSION.SDK_INT >= 27) m.getScaledFrameAtTime(at * 1000, MediaMetadataRetriever.OPTION_CLOSEST, cell, cell) else m.getFrameAtTime(at * 1000, MediaMetadataRetriever.OPTION_CLOSEST)) ?: continue
                val by = minOf(1f, cell / max(f.width, f.height).toFloat())
                val (w, h) = (f.width * by).roundToInt() to (f.height * by).roundToInt()
                val s = sheet ?: Bitmap.createBitmap(w * side, h * side, Bitmap.Config.ARGB_8888).also { sheet = it; draw = Canvas(it) }
                val (x, y) = (i % side) * w to (i / side) * h
                draw?.run {
                    drawBitmap(f, null, android.graphics.Rect(x, y, x + w, y + h), null)
                    val t = "%d:%02d".format(java.util.Locale.US, at / 60_000, at / 1000 % 60)
                    drawRect(x.toFloat(), y.toFloat(), x + ink.measureText(t) + 12, y + 30f, Paint().apply { color = 0xAA000000.toInt() })
                    ink.color = Color.WHITE
                    drawText(t, x + 6f, y + 23f, ink)
                }
                if (one == null || i == side * side / 2) one = Bitmap.createScaledBitmap(f, max(1, f.width * THUMB / max(f.width, f.height)), max(1, f.height * THUMB / max(f.width, f.height)), true)
                if (s.width == 0) return null
            }
            return sheet?.let { s -> one?.let { s to it } }
        } finally { m.release() }
    }
    /** The first page of a PDF. */
    private fun page(u: Uri): Bitmap? = app.contentResolver.openFileDescriptor(u, "r")?.use { fd -> PdfRenderer(fd).use { d -> d.openPage(0).use { p ->
        val by = THUMB / max(p.width, p.height).toFloat()
        Bitmap.createBitmap(max(1, (p.width * by).roundToInt()), max(1, (p.height * by).roundToInt()), Bitmap.Config.ARGB_8888).also { it.eraseColor(Color.WHITE); p.render(it, null, null, PdfRenderer.Page.RENDER_MODE_FOR_DISPLAY) }
    } } }

    // With an order

    fun off(p: Pick) { parcels.back(p.item); picked -= p; if (picked.isEmpty()) note = null }
    fun again(p: Pick) { note = null; work.execute { try { p.again() } catch (_: IOException) { main.post { note = "This phone could not read it any more. Choose it again." } } catch (_: SecurityException) { main.post { note = "This phone could not read it any more. Choose it again." } } } }
    /** One of them cannot go: the user has to see that before the order goes without it. */
    fun stuck(): Boolean { if (picked.none { it.item.state == Parcels.State.Failed }) return false; note = "Not all of them can go. Tap one to try again, or take it off."; return true }

    /** The order that has this text takes them along. `go`: with their numbers, once what this phone makes of them for the model is on its way, too. */
    fun give(text: String, go: (List<String>) -> Unit) {
        val b = Bundle(picked.toList(), text)
        picked.clear()
        note = null
        bundle = b
        val end = SystemClock.elapsedRealtime() + 15_000
        fun look() {
            if (bundle !== b) return // taken back meanwhile
            if (b.all.all { it.ready } || SystemClock.elapsedRealtime() > end) go(b.all.map { it.item.f }) else main.postDelayed({ look() }, 80)
        }
        look()
    }
    /** The order with this number has them. */
    fun ordered(id: String?) { val b = bundle ?: return; b.order = id }
    fun arrived(id: String) { val b = bundle ?: return; if (b.order == id) { b.told = true; settle() } }
    private fun settle() {
        val b = bundle ?: return
        // An order that has not reached the PC yet may still come back, and they with it.
        if (!b.told || b.all.any { it.item.state == Parcels.State.Waits || it.item.state == Parcels.State.Goes }) return
        bundle = null
        b.all.forEach { it.look?.delete() }
        Watch.look(app)
    }
    /** The order did not reach the PC: they are where they were. Returns its text. */
    fun lost(): String? { val b = bundle ?: return null; bundle = null; picked.addAll(0, b.all); return b.text }
    fun takeBack() { val b = bundle ?: return; bundle = null; b.all.forEach { parcels.back(it.item) }; app.never() }
    fun forget() { picked.forEach { parcels.back(it.item) }; bundle?.all?.forEach { parcels.back(it.item) }; picked.clear(); bundle = null; note = null; came.clear() }

    // From the PC

    /** It is put where the user finds it: photos in the gallery, everything else in Downloads. */
    private fun keep(file: File, name: String, said: String) {
        val type = said.ifEmpty { MimeTypeMap.getSingleton().getMimeTypeFromExtension(name.substringAfterLast('.', "").lowercase()) ?: "application/octet-stream" }
        val size = file.length()
        val c = try { if (Build.VERSION.SDK_INT >= 29) shelve(file, name, type, size) else aside(file, name, type, size) } catch (e: Exception) {
            if (e !is IOException && e !is RuntimeException) throw e
            Log.w("Raptra", "luggage: not in the gallery: ${e.javaClass.simpleName}")
            try { aside(file, name, type, size) } catch (_: IOException) { main.post { app.problem = "$name came from the PC, but this phone could not store it." }; return }
        }
        main.post { came.add(0, c); while (came.size > 12) came.removeAt(came.size - 1); Watch.came(app, name) }
        if (name.endsWith(".txt", true) && size <= 20_000) work.execute { try { val t = app.contentResolver.openInputStream(c.uri)?.use { it.readBytes().toString(Charsets.UTF_8).trim() }; main.post { c.words = t?.ifEmpty { null } } } catch (e: Exception) { Log.w("Raptra", "luggage: no text: ${e.javaClass.simpleName}") } }
        work.execute { try { (if (c.kind == Kind.Photo) small(c.uri, 900) else if (c.kind == Kind.Film) film(c.uri)?.second else if (type == "application/pdf") page(c.uri) else null)?.let { b -> main.post { c.thumb = b.asImageBitmap() } } } catch (e: Exception) { Log.w("Raptra", "luggage: no picture: ${e.javaClass.simpleName}") } }
    }
    @androidx.annotation.RequiresApi(29)
    private fun shelve(file: File, name: String, type: String, size: Long): Came {
        val kind = Kind.of(type)
        val (at, folder) = when (kind) {
            Kind.Photo -> MediaStore.Images.Media.getContentUri(MediaStore.VOLUME_EXTERNAL_PRIMARY) to Environment.DIRECTORY_PICTURES
            Kind.Film -> MediaStore.Video.Media.getContentUri(MediaStore.VOLUME_EXTERNAL_PRIMARY) to Environment.DIRECTORY_MOVIES
            else -> MediaStore.Downloads.getContentUri(MediaStore.VOLUME_EXTERNAL_PRIMARY) to Environment.DIRECTORY_DOWNLOADS
        }
        val r = app.contentResolver
        val v = ContentValues().apply { put(MediaStore.MediaColumns.DISPLAY_NAME, name); put(MediaStore.MediaColumns.MIME_TYPE, type); put(MediaStore.MediaColumns.RELATIVE_PATH, "$folder/Raptra"); put(MediaStore.MediaColumns.IS_PENDING, 1) }
        val u = r.insert(at, v) ?: throw IOException("not taken")
        try {
            (r.openOutputStream(u) ?: throw IOException("not taken")).use { o -> file.inputStream().use { it.copyTo(o) } }
            r.update(u, ContentValues().apply { put(MediaStore.MediaColumns.IS_PENDING, 0) }, null, null)
        } catch (e: Exception) { r.delete(u, null, null); throw e }
        file.delete()
        return Came(name, type, size, u, "In $folder, in the folder Raptra".replace("Download,", "Downloads,"))
    }
    private fun aside(file: File, name: String, type: String, size: Long): Came {
        val folder = File(app.filesDir, "from-pc").apply { mkdirs() }
        var to = File(folder, name)
        var n = 2
        while (to.exists()) to = File(folder, "${name.substringBeforeLast('.')} (${n++})" + (if ('.' in name) ".${name.substringAfterLast('.')}" else ""))
        if (!file.renameTo(to)) { file.copyTo(to); file.delete() }
        return Came(name, type, size, FileProvider.getUriForFile(app, "${app.packageName}.files", to), "Kept in Raptra. Share it to another app to store it there")
    }
    fun open(c: Came) = go(Intent(Intent.ACTION_VIEW).setDataAndType(c.uri, c.type))
    fun share(c: Came) = go(Intent.createChooser(Intent(Intent.ACTION_SEND).setType(c.type).putExtra(Intent.EXTRA_STREAM, c.uri).apply { clipData = android.content.ClipData.newRawUri(c.name, c.uri); addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION) }, null))
    /** A link that came from the PC. */
    fun visit(link: String) = go(Intent(Intent.ACTION_VIEW, Uri.parse(link)).addCategory(Intent.CATEGORY_BROWSABLE))
    private fun go(i: Intent) { try { app.startActivity(i.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK)) } catch (_: ActivityNotFoundException) { app.problem = "No app on this phone opens that. Share it to one that does." } }

    /** A place for a photo or a film that the camera takes for Raptra. */
    fun shot(film: Boolean): Uri {
        val f = File(File(app.cacheDir, "shots").apply { mkdirs() }, (if (film) "Film " else "Photo ") + stamp(System.currentTimeMillis()) + if (film) ".mp4" else ".jpg")
        return FileProvider.getUriForFile(app, "${app.packageName}.files", f)
    }

    companion object {
        const val TOGETHER = 20
        private const val THUMB = 160
        private const val EDGE = 1568
        /** These every PC opens. */
        private val PLAIN = setOf("image/jpeg", "image/png", "image/gif", "image/webp", "image/bmp", "image/x-ms-bmp")
    }
}
