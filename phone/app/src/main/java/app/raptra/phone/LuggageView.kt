package app.raptra.phone

import android.Manifest
import android.content.ActivityNotFoundException
import android.content.ClipData
import android.content.ClipboardManager
import android.content.pm.PackageManager
import android.net.Uri
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.content.ContextCompat

/** Left of the field. */
@Composable
internal fun Plus(app: App, open: Boolean, set: (Boolean) -> Unit) {
    val c = LocalPaint.current
    val focus = LocalFocusManager.current
    Key(if (open) R.drawable.close else R.drawable.add, if (open) "Close" else "Add photos, videos or files", {
        val no = if (open) null else app.luggage.closed()
        app.luggage.note = no
        if (no == null) { focus.clearFocus(); set(!open) }
    }, Modifier.width(44.dp).offset(x = (-4).dp), size = 56.dp, tint = if (open) c.ink2 else c.accentText)
}

/** Above the field: what goes along, and where more of it comes from. */
@Composable
internal fun Packed(app: App, open: Boolean, close: () -> Unit) {
    val c = LocalPaint.current
    val l = app.luggage
    val context = LocalContext.current
    fun came(all: List<Uri>) { close(); l.add(all) }
    var shot by rememberSaveable { mutableStateOf("") }
    val photos = rememberLauncherForActivityResult(ActivityResultContracts.PickMultipleVisualMedia(Luggage.TOGETHER)) { came(it) }
    val papers = rememberLauncherForActivityResult(ActivityResultContracts.OpenMultipleDocuments()) { came(it) }
    val camera = rememberLauncherForActivityResult(ActivityResultContracts.TakePicture()) { ok -> if (ok && shot.isNotEmpty()) came(listOf(Uri.parse(shot))) }
    val films = rememberLauncherForActivityResult(ActivityResultContracts.CaptureVideo()) { ok -> if (ok && shot.isNotEmpty()) came(listOf(Uri.parse(shot))) }
    fun <T> open(what: () -> T) { try { what() } catch (_: ActivityNotFoundException) { l.note = "This phone has no app for that." } }
    fun shoot(film: Boolean) { val u = l.shot(film); shot = u.toString(); open { if (film) films.launch(u) else camera.launch(u) } }
    var wanted by rememberSaveable { mutableStateOf(false) }
    // Who may read codes with the camera has to ask for it here, too.
    val may = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { ok -> if (ok) shoot(wanted) else l.note = "Raptra may not use the camera. Allow it in the settings of Android, or take the photo with the camera app and choose it here." }
    fun take(film: Boolean) { wanted = film; if (ContextCompat.checkSelfPermission(context, Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED) shoot(film) else may.launch(Manifest.permission.CAMERA) }

    l.note?.let { Note(it, Modifier.fillMaxWidth().padding(bottom = 8.dp), color = c.wait) }
    if (open) Row(Modifier.fillMaxWidth().padding(bottom = 10.dp), Arrangement.spacedBy(8.dp)) {
        val each = Modifier.weight(1f)
        Way(R.drawable.photo, "Photos", "Photos and videos of this phone", each) { open { photos.launch(PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageAndVideo)) } }
        Way(R.drawable.camera, "Camera", "Take a photo", each) { take(false) }
        Way(R.drawable.film, "Film", "Film something", each) { take(true) }
        Way(R.drawable.paper, "Files", "Files and documents of this phone", each) { open { papers.launch(arrayOf("*/*")) } }
    }
    if (l.picked.isNotEmpty()) Row(Modifier.fillMaxWidth().padding(bottom = 10.dp).horizontalScroll(rememberScrollState()), Arrangement.spacedBy(8.dp)) {
        val each = if (l.picked.size == 1) Modifier.widthIn(min = 250.dp, max = 330.dp) else Modifier.width(236.dp)
        for (p in l.picked) File(app, p, each) { l.off(p) }
    }
}

@Composable
private fun Way(icon: Int, name: String, about: String, modifier: Modifier, does: () -> Unit) {
    val c = LocalPaint.current
    Column(modifier.heightIn(min = 72.dp).clip(Medium).background(c.raised).border(1.dp, c.edge, Medium).clickable(role = Role.Button, onClick = does).semantics { contentDescription = about }.padding(vertical = 10.dp, horizontal = 2.dp), Arrangement.Center, Alignment.CenterHorizontally) {
        Icon(painterResource(icon), null, Modifier.size(24.dp), tint = c.accentText)
        Spacer(Modifier.height(6.dp))
        Text(name, color = c.ink, fontFamily = Narrow, fontWeight = FontWeight.Medium, fontSize = 14.sp, maxLines = 1)
    }
}

/** One file: what it looks like, its name, and how far it is. */
@Composable
private fun File(app: App, p: Pick, modifier: Modifier = Modifier, off: (() -> Unit)? = null) {
    val c = LocalPaint.current
    app.luggage.beat // how far it is
    val i = p.item
    val bad = i.state == Parcels.State.Failed
    val goes = i.state == Parcels.State.Waits || i.state == Parcels.State.Goes
    Box(modifier.clip(Medium).background(c.raised).border(1.dp, if (bad) c.bad else c.edge, Medium)) {
        Row(Modifier.fillMaxWidth().heightIn(min = 58.dp).then(if (bad) Modifier.clickable(role = Role.Button) { app.luggage.again(p) } else Modifier).padding(start = 8.dp), verticalAlignment = Alignment.CenterVertically) {
            Box(Modifier.size(44.dp).clip(Small).background(c.edge), Alignment.Center) {
                val t = p.thumb
                if (t != null) Image(t, null, Modifier.fillMaxSize(), contentScale = ContentScale.Crop) else Icon(painterResource(p.kind.sign), null, Modifier.size(24.dp), tint = c.ink2)
            }
            Spacer(Modifier.width(10.dp))
            Column(Modifier.weight(1f).padding(vertical = 7.dp)) {
                Text(p.name, color = c.ink, fontSize = 14.sp, lineHeight = 19.sp, maxLines = 1, overflow = TextOverflow.MiddleEllipsis)
                Text(if (bad) i.why ?: "Tap to try again" else if (goes && i.part > 0) "${(i.part * 100).toInt().coerceAtMost(99)} % of ${Parcel.size(i.size)}" else Parcel.size(i.size), color = if (bad) c.bad else c.ink2, fontSize = 13.sp, lineHeight = 18.sp, maxLines = 2)
            }
            if (off != null) Key(R.drawable.close, "Take ${p.name} off", off, tint = c.ink2, sign = 20.dp) else Spacer(Modifier.width(10.dp))
        }
        if (goes) Box(Modifier.matchParentSize(), Alignment.BottomStart) { Box(Modifier.fillMaxWidth(i.part.coerceIn(0f, 1f)).height(3.dp).background(c.pulse)) }
    }
}

/** An order whose files are still on their way. */
@Composable
internal fun Travelling(app: App) {
    val b = app.luggage.bundle ?: return
    val c = LocalPaint.current
    val pc = app.pc?.name ?: "the PC"
    Card(spark = c.pulse) {
        Part("On its way to $pc", color = c.accentText)
        if (b.text.isNotEmpty()) { Spacer(Modifier.height(8.dp)); Text(b.text) }
        Spacer(Modifier.height(10.dp))
        Column(verticalArrangement = Arrangement.spacedBy(8.dp)) { for (p in b.all) File(app, p, Modifier.fillMaxWidth()) }
        Spacer(Modifier.height(10.dp))
        Note("$pc begins when all of it is there. It goes on when you leave Raptra.")
        Say("Take it back", { app.luggage.takeBack() }, Modifier.offset(x = (-10).dp), c.ink2)
    }
}
/** The same in the small dock of the live view. */
@Composable
internal fun TravellingSmall(app: App) {
    val b = app.luggage.bundle ?: return
    Row(Modifier.fillMaxWidth().padding(bottom = 10.dp).horizontalScroll(rememberScrollState()), Arrangement.spacedBy(8.dp)) { for (p in b.all) File(app, p, Modifier.width(236.dp)) }
}

/** What the PC sent to this phone. */
private val LINK = Regex("https://\\S+", RegexOption.IGNORE_CASE)

@Composable
internal fun Arrivals(app: App) {
    val c = LocalPaint.current
    val l = app.luggage
    l.beat // how far it is
    l.coming?.let { i ->
        Card(spark = c.good) {
            Part("Coming from ${app.pc?.name ?: "the PC"}", color = c.good, bar = c.good)
            Spacer(Modifier.height(8.dp))
            Text(i.name, maxLines = 2, overflow = TextOverflow.MiddleEllipsis)
            Note("${(i.part * 100).toInt().coerceAtMost(99)} % of ${Parcel.size(i.size)}")
            Spacer(Modifier.height(10.dp))
            Box(Modifier.fillMaxWidth().height(3.dp).background(c.edge)) { Box(Modifier.fillMaxWidth(i.part.coerceIn(0f, 1f)).height(3.dp).background(c.pulse)) }
        }
    }
    for (f in l.came) Card(spark = c.good) {
        Part("From ${app.pc?.name ?: "the PC"}", color = c.good, bar = c.good)
        Spacer(Modifier.height(10.dp))
        f.thumb?.takeIf { f.kind != Kind.Paper }?.let { Image(it, f.name, Modifier.fillMaxWidth().heightIn(max = 260.dp).background(Color(0xFF07090B)).clickable { l.open(f) }, contentScale = ContentScale.Fit); Spacer(Modifier.height(10.dp)) }
        Row(verticalAlignment = Alignment.CenterVertically) {
            if (f.thumb == null || f.kind == Kind.Paper) { Icon(painterResource(f.kind.sign), null, Modifier.size(28.dp), tint = c.accentText); Spacer(Modifier.width(12.dp)) }
            Column(Modifier.weight(1f)) { Text(f.name, maxLines = 2, overflow = TextOverflow.MiddleEllipsis); Note("${Parcel.size(f.size)} · ${f.where}") }
        }
        Spacer(Modifier.height(12.dp))
        val words = f.words
        if (words != null) { SelectionContainer { Text(words, Modifier.fillMaxWidth().heightIn(max = 220.dp).verticalScroll(rememberScrollState())) }; Spacer(Modifier.height(12.dp)) }
        val context = LocalContext.current
        var taken by remember(f) { mutableStateOf(false) }
        Row(Modifier.fillMaxWidth(), Arrangement.spacedBy(10.dp)) { if (words != null) Act(if (taken) "Copied" else "Copy", { context.getSystemService(ClipboardManager::class.java).setPrimaryClip(ClipData.newPlainText("Raptra", words)); taken = true }, Modifier.weight(1f), main = true) else Act("Open", { l.open(f) }, Modifier.weight(1f), main = true); if (words != null && LINK.matches(words)) Act("Open", { l.visit(words) }, Modifier.weight(1f)) else Act("Share", { l.share(f) }, Modifier.weight(1f)) }
        Say("Put it away here", { l.came -= f }, Modifier.offset(x = (-10).dp), c.ink2)
    }
}
