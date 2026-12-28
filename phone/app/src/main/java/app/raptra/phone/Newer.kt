package app.raptra.phone

import android.os.Handler
import android.os.Looper
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject
import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL
import kotlin.concurrent.thread

/** Looks for a newer version, and only when the user asks for it. The file itself is downloaded by the browser. */
object Newer {
    private const val PROJECT = "https://github.com/mahasufwazeed/raptra"
    /** The address from before Raptra had its name. GitHub sends on whoever asks there, and may still answer with it. */
    private const val BEFORE = "https://github.com/mahasufwazeed/free-fall-windows-"
    private const val LATEST = "https://api.github.com/repos/mahasufwazeed/raptra/releases/latest"
    private const val FILE = "Raptra-Android.apk"

    class Release(val version: String, val file: String, val megabytes: Long)

    var looking by mutableStateOf(false)
        private set
    /** What came of it, as a sentence. */
    var said by mutableStateOf<String?>(null)
        private set
    var found by mutableStateOf<Release?>(null)
        private set

    fun after(a: String, b: String): Boolean {
        val x = a.split('.').map { it.toIntOrNull() ?: return false }
        val y = b.split('.').map { it.toIntOrNull() ?: return false }
        for (i in 0 until maxOf(x.size, y.size)) { val d = x.getOrElse(i) { 0 } - y.getOrElse(i) { 0 }; if (d != 0) return d > 0 }
        return false
    }

    /** The version of the phone app stands in the title of a release: “Raptra 0.12.0 and Raptra for Android 1.6.0”. */
    fun read(json: String): Release? {
        val all = try { Json.parseToJsonElement(json) as? JsonObject } catch (_: IllegalArgumentException) { null } ?: return null
        val version = Regex("""Android (\d+(?:\.\d+)+)""").find(all.text("name"))?.groupValues?.get(1) ?: return null
        val file = (all["assets"] as? JsonArray)?.filterIsInstance<JsonObject>()?.firstOrNull { it.text("name") == FILE && it.text("browser_download_url").let { u -> u.startsWith("$PROJECT/releases/download/") || u.startsWith("$BEFORE/releases/download/") } } ?: return null
        return Release(version, file.text("browser_download_url"), (file.text("size").toLongOrNull() ?: 0) / 1_048_576)
    }

    fun look(mine: String) {
        if (looking) return
        looking = true
        said = null
        found = null
        thread(name = "newer", isDaemon = true) {
            var words = "GitHub cannot be reached. Is this phone online?"
            var there: Release? = null
            try {
                val c = URL(LATEST).openConnection() as HttpURLConnection
                try {
                    c.connectTimeout = 15_000
                    c.readTimeout = 15_000
                    c.setRequestProperty("User-Agent", "Raptra")
                    c.setRequestProperty("Accept", "application/vnd.github+json")
                    if (c.responseCode == 200) {
                        val r = read(c.inputStream.bufferedReader().use { it.readText() })
                        if (r != null && after(r.version, mine)) { there = r; words = "Version ${r.version} is there, ${r.megabytes} MB. Your browser downloads it, then open the file to install it. Your settings stay." }
                        else words = if (r == null) "GitHub did not answer as expected." else "This is the newest version."
                    } else words = if (c.responseCode == 403 || c.responseCode == 429) "GitHub answers only a few questions an hour from one place. Please try again later." else "GitHub did not answer as expected (${c.responseCode})."
                } finally { c.disconnect() }
            } catch (_: IOException) { }
            Handler(Looper.getMainLooper()).post { found = there; said = words; looking = false }
        }
    }
}
