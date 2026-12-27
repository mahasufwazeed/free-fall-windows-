package run.freefall.phone

import android.graphics.BitmapFactory
import android.os.Handler
import android.os.Looper
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import java.io.File
import java.util.concurrent.Executors
import kotlinx.coroutines.delay
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.contentOrNull

/** An app that is installed on the PC. The PC gave it the id and opens it by that; what stands behind it the phone never learns. */
data class PcApp(val id: String, val name: String) {
    companion object {
        /** So many fit on the first page before it is only shortcuts. */
        const val MOST = 24
        private val ID = Regex("[0-9a-f]{16}")
        private fun one(e: JsonElement): PcApp? {
            val a = e as? JsonArray ?: return null
            val (id, name) = List(2) { (a.getOrNull(it) as? JsonPrimitive)?.contentOrNull.orEmpty() }
            return if (ID.matches(id) && name.isNotBlank()) PcApp(id, name) else null
        }
        fun all(o: JsonObject) = (o["apps"] as? JsonArray).orEmpty().mapNotNull { one(it) }.distinctBy { it.id }

        fun read(kept: String): List<PcApp> = try { (Json.parseToJsonElement(kept) as? JsonArray).orEmpty().mapNotNull { one(it) } } catch (_: IllegalArgumentException) { emptyList() }
        fun write(all: List<PcApp>) = JsonArray(all.map { JsonArray(listOf(JsonPrimitive(it.id), JsonPrimitive(it.name))) }).toString()

        /** Every word that was typed is in the name, in any order. */
        fun find(all: List<PcApp>, typed: String): List<PcApp> {
            val words = typed.lowercase().split(' ').filter { it.isNotEmpty() }
            return all.filter { a -> a.name.lowercase().let { n -> words.all { it in n } } }
        }
        /** On the page or off it. Null: there is no room for one more. */
        fun toggled(chosen: List<PcApp>, a: PcApp) = if (chosen.any { it.id == a.id }) chosen.filter { it.id != a.id } else if (chosen.size >= MOST) null else chosen + a
        /** An app may have a new name since it was chosen. */
        fun renamed(chosen: List<PcApp>, all: List<PcApp>) = chosen.map { c -> all.find { it.id == c.id } ?: c }
    }
}

/** The apps of the PC on this phone: which the user chose, all there are, what they look like, and what became of the last tap. */
class Shortcuts(private val app: App) {
    private val main by lazy { Handler(Looper.getMainLooper()) }
    var chosen by mutableStateOf(PcApp.read(app.store.shortcuts))
        private set
    var all by mutableStateOf<List<PcApp>>(emptyList())
        private set
    /** Counts up with every list that comes. */
    var lists by mutableIntStateOf(0)
        private set
    var problem by mutableStateOf<String?>(null)
        private set
    /** The one that is being opened. */
    var opening by mutableStateOf<String?>(null)
        private set
    /** What came of it: the words, and whether it worked. */
    var said by mutableStateOf<Pair<String, Boolean>?>(null)
        private set
    val icons = Icons(app)
    private val late = Runnable { told("${app.pc?.name ?: "The PC"} did not say whether it is open. The live picture shows it.", false) }
    private val quiet = Runnable { if (said?.second == true) said = null }

    fun toggle(a: PcApp): Boolean {
        val now = PcApp.toggled(chosen, a) ?: return false
        keep(now)
        return true
    }
    private fun keep(now: List<PcApp>) { if (now == chosen) return; chosen = now; app.store.shortcuts = PcApp.write(now) }

    fun open(a: PcApp) {
        if (opening != null) return
        said = null
        opening = a.id
        app.openOnPc(a.id)
        // The answer itself may get lost. Later than the time after which a tap that never arrived is given up.
        main.removeCallbacks(late)
        main.postDelayed(late, 27_000)
    }

    fun heard(o: JsonObject) {
        when (o.text("t")) {
            "apps" -> { val now = PcApp.all(o); problem = o.text("why").ifEmpty { null }; if (now.isNotEmpty()) { all = now; keep(PcApp.renamed(chosen, now)) }; lists++ }
            "icons" -> icons.heard(o)
            "opened" -> if (o.text("app") == opening) told(o.text("said"), o.on("ok"))
        }
    }
    fun lost(kind: String) {
        val pc = app.pc?.name ?: "The PC"
        when (kind) { "open" -> told("$pc did not answer, so nothing was opened.", false); "apps" -> problem = "$pc did not answer." }
    }
    private fun told(words: String, ok: Boolean) {
        opening = null
        main.removeCallbacks(late)
        said = words to ok
        main.removeCallbacks(quiet)
        if (ok) main.postDelayed(quiet, 5000)
    }
    fun forget() { keep(emptyList()); all = emptyList(); opening = null; said = null; problem = null; icons.forget() }
}

/** The pictures of the apps. Each one is asked for once and then kept, so that it costs mobile data only the first time. */
class Icons(private val app: App) {
    private val main by lazy { Handler(Looper.getMainLooper()) }
    private val disk = Executors.newSingleThreadExecutor { Thread(it, "icons").apply { isDaemon = true } }
    private val dir by lazy { File(app.filesDir, "icons").apply { mkdirs() } }
    private val here = mutableStateMapOf<String, ImageBitmap>()
    private val looked = HashSet<String>()
    private val none = HashSet<String>()
    private val wanted = LinkedHashSet<Pair<String, Int>>()
    private val asked = HashMap<String, Long>()
    private val ask = Runnable { ask() }

    fun of(id: String, edge: Int) = here["$id-$edge"] ?: here["$id-$LARGE"] ?: here["$id-$SMALL"]

    /** It is on the screen now. */
    fun want(id: String, edge: Int) {
        val key = "$id-$edge"
        if (key in here || key in none) return
        if (!looked.add(key)) { missing(id, edge); return }
        disk.execute {
            val f = File(dir, "$key.png")
            val b = if (f.exists()) BitmapFactory.decodeFile(f.path)?.asImageBitmap() else null
            main.post { if (b != null) here[key] = b else missing(id, edge) }
        }
    }
    /** Scrolled past before it was asked for. */
    fun unwant(id: String, edge: Int) { wanted.remove(id to edge) }
    private fun missing(id: String, edge: Int) { wanted.add(id to edge); main.removeCallbacks(ask); main.postDelayed(ask, 200) }

    private fun ask() {
        main.removeCallbacks(ask)
        if (wanted.isEmpty()) return
        val t = android.os.SystemClock.elapsedRealtime()
        if (app.line == Link.Line.Here && app.state?.on("apps") == true) {
            val due = wanted.filter { t - (asked["${it.first}-${it.second}"] ?: -60_000L) > 9000 }
            val edge = due.firstOrNull()?.second
            val now = due.filter { it.second == edge }.take(if (edge == LARGE) 6 else 12)
            // A few on the way at a time: the line may be slow, and the user talks over it, too.
            if (edge != null && asked.count { t - it.value < 9000 && it.key !in here } < 18) { now.forEach { asked["${it.first}-${it.second}"] = t }; app.askIcons(now.map { it.first }, edge) }
        }
        main.postDelayed(ask, 700)
    }

    fun heard(o: JsonObject) {
        val edge = o.number("edge")?.toInt() ?: return
        for ((id, v) in o.part("icons").orEmpty()) {
            val key = "$id-$edge"
            if (!KEY.matches(key)) continue
            wanted.remove(id to edge)
            val png = try { java.util.Base64.getDecoder().decode((v as? JsonPrimitive)?.contentOrNull.orEmpty()) } catch (_: IllegalArgumentException) { continue }
            if (png.isEmpty()) { none.add(key); continue }
            disk.execute {
                val b = BitmapFactory.decodeByteArray(png, 0, png.size)?.asImageBitmap()
                if (b != null) try { File(dir, "$key.new").run { writeBytes(png); renameTo(File(dir, "$key.png")) } } catch (_: java.io.IOException) { } // then it is fetched again another day
                main.post { if (b != null) here[key] = b else none.add(key) }
            }
        }
        if (wanted.isNotEmpty()) { main.removeCallbacks(ask); main.post(ask) }
    }
    fun forget() { here.clear(); looked.clear(); none.clear(); wanted.clear(); asked.clear(); disk.execute { dir.listFiles()?.forEach { it.delete() } } }

    companion object {
        const val SMALL = 48
        const val LARGE = 96
        private val KEY = Regex("[0-9a-f]{16}-[0-9]{2,3}")
    }
}

// On the screen

@Composable
private fun Picture(app: App, a: PcApp, edge: Int, size: Dp) {
    val c = LocalPaint.current
    val icons = app.shortcuts.icons
    DisposableEffect(a.id, app.line == Link.Line.Here) { icons.want(a.id, edge); onDispose { icons.unwant(a.id, edge) } }
    val b = icons.of(a.id, edge)
    if (b != null) Image(b, null, Modifier.size(size))
    // Until the picture is there, or when Windows has none.
    else Box(Modifier.size(size).clip(RoundedCornerShape(size / 4)).background(c.edge), Alignment.Center) { Text(a.name.first().uppercase(), color = c.ink2, fontWeight = FontWeight.SemiBold, modifier = Modifier.clearAndSetSemantics {}) }
}

/** On the first page: a tap opens the app on the PC. */
@Composable
internal fun ShortcutCard(app: App) {
    val c = LocalPaint.current
    val s = app.shortcuts
    var choosing by rememberSaveable { mutableStateOf(false) }
    Card {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text("Shortcuts", Modifier.weight(1f), fontWeight = FontWeight.SemiBold)
            if (s.chosen.isNotEmpty()) TextButton({ choosing = true }, Modifier.offset(x = 12.dp).height(36.dp), contentPadding = PaddingValues(horizontal = 12.dp)) { Text("Change", color = c.ink2) }
        }
        if (s.chosen.isEmpty()) {
            Spacer(Modifier.height(4.dp))
            Note("Open the apps of your PC with one tap.")
            Spacer(Modifier.height(12.dp))
            OutlinedButton({ choosing = true }, Modifier.fillMaxWidth().height(50.dp), shape = RoundedCornerShape(12.dp)) {
                Icon(painterResource(R.drawable.add), null, Modifier.size(20.dp), tint = c.accentText)
                Spacer(Modifier.width(10.dp))
                Text("Add apps", color = c.ink)
            }
        } else {
            // This line is always there, and what came of a tap stands in it: a line that comes and goes would move the buttons
            // below it under a finger, and "Unlock" is one of them.
            val said = s.said
            Note(said?.first ?: "One tap opens it on the PC.", color = if (said == null) c.ink2 else if (said.second) c.landed else c.hold, lines = if (said?.second == false) 4 else 1)
            Spacer(Modifier.height(6.dp))
            BoxWithConstraints(Modifier.fillMaxWidth()) {
                val across = (maxWidth / 84.dp).toInt().coerceIn(3, 8)
                Column {
                    // The last place is for one more.
                    for (row in (s.chosen + null).chunked(across)) Row(Modifier.fillMaxWidth()) {
                        for (a in row) if (a != null) Tile(a.name, Modifier.weight(1f), s.opening == null || s.opening == a.id, "Open ${a.name}", { s.open(a) }, { choosing = true }) {
                            Picture(app, a, Icons.LARGE, 42.dp)
                            if (s.opening == a.id) CircularProgressIndicator(Modifier.size(54.dp), color = c.accent, strokeWidth = 2.5.dp)
                        } else Tile("Add", Modifier.weight(1f), true, "Add apps", { choosing = true }, null) {
                            Box(Modifier.size(42.dp).clip(CircleShape).background(c.edge), Alignment.Center) { Icon(painterResource(R.drawable.add), null, Modifier.size(22.dp), tint = c.ink) }
                        }
                        repeat(across - row.size) { Spacer(Modifier.weight(1f)) }
                    }
                }
            }
        }
    }
    if (choosing) Chooser(app) { choosing = false }
}

@OptIn(ExperimentalFoundationApi::class)
@Composable
private fun Tile(name: String, modifier: Modifier, bright: Boolean, does: String, tap: () -> Unit, hold: (() -> Unit)?, picture: @Composable BoxScope.() -> Unit) =
    Column(modifier.clip(RoundedCornerShape(12.dp)).combinedClickable(onClickLabel = does, role = Role.Button, onLongClickLabel = if (hold != null) "Change the shortcuts" else null, onLongClick = hold, onClick = tap).padding(horizontal = 2.dp, vertical = 6.dp).alpha(if (bright) 1f else 0.5f), horizontalAlignment = Alignment.CenterHorizontally) {
        Box(Modifier.size(56.dp), Alignment.Center, content = picture)
        Text(name, Modifier.fillMaxWidth(), color = LocalPaint.current.ink, fontSize = 12.sp, lineHeight = 15.sp, textAlign = TextAlign.Center, maxLines = 2, overflow = TextOverflow.Ellipsis)
    }

/** All apps of the PC. A tick puts one on the first page. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun Chooser(app: App, close: () -> Unit) {
    val c = LocalPaint.current
    val s = app.shortcuts
    val pc = app.pc?.name ?: "the PC"
    var typed by rememberSaveable { mutableStateOf("") }
    var full by remember { mutableStateOf(false) }
    // Asked again when the answer got lost on the way.
    LaunchedEffect(Unit) { val had = s.lists; repeat(4) { if (s.lists == had) { app.askApps(); delay(8000) } } }
    ModalBottomSheet(close, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = c.surface) {
        Column(Modifier.fillMaxWidth().fillMaxHeight(0.92f).padding(horizontal = 16.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f)) {
                    Text("Apps on $pc", fontSize = 20.sp, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    Note(if (full) "${PcApp.MOST} are the most. Take one off first." else if (s.chosen.isEmpty()) "Tick what you want on the first page." else "${s.chosen.size} on the first page", color = if (full) c.hold else c.ink2)
                }
                Button(close, shape = RoundedCornerShape(10.dp)) { Text("Done") }
            }
            Spacer(Modifier.height(12.dp))
            OutlinedTextField(typed, { typed = it }, Modifier.fillMaxWidth(), placeholder = { Text("Search", color = c.ink2) }, singleLine = true, shape = RoundedCornerShape(12.dp), keyboardOptions = KeyboardOptions(imeAction = ImeAction.Search),
                trailingIcon = { if (typed.isNotEmpty()) IconButton({ typed = "" }) { Icon(painterResource(R.drawable.close), "Clear the search", Modifier.size(20.dp), tint = c.ink2) } })
            Spacer(Modifier.height(8.dp))
            // One that is no longer installed can still be taken off.
            val all = remember(s.all, s.chosen) { s.all + (if (s.all.isEmpty()) s.chosen else s.chosen.filter { x -> s.all.none { it.id == x.id } }) }
            val found = remember(all, typed) { PcApp.find(all, typed) }
            if (s.all.isEmpty()) Row(Modifier.fillMaxWidth().padding(vertical = 12.dp), verticalAlignment = Alignment.CenterVertically) {
                if (s.problem == null) { CircularProgressIndicator(Modifier.size(22.dp), color = c.accent, strokeWidth = 2.5.dp); Spacer(Modifier.width(12.dp)) }
                Note(s.problem ?: "Asking $pc which apps it has", color = if (s.problem == null) c.ink2 else c.hold)
            } else if (found.isEmpty()) Note("No app of that name on $pc.", Modifier.padding(vertical = 12.dp))
            LazyColumn(Modifier.fillMaxWidth().weight(1f).imePadding(), contentPadding = PaddingValues(bottom = 24.dp)) {
                items(found, { it.id }) { a ->
                    val on = s.chosen.any { it.id == a.id }
                    Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(10.dp)).toggleable(on, role = Role.Checkbox) { full = !s.toggle(a) }.padding(horizontal = 4.dp, vertical = 9.dp), verticalAlignment = Alignment.CenterVertically) {
                        Picture(app, a, Icons.SMALL, 30.dp)
                        Spacer(Modifier.width(14.dp))
                        Text(a.name, Modifier.weight(1f), maxLines = 2, overflow = TextOverflow.Ellipsis)
                        Checkbox(on, null, Modifier.padding(horizontal = 6.dp))
                    }
                }
            }
        }
    }
}
