package app.raptra.phone

import android.Manifest
import android.content.pm.PackageManager
import android.media.AudioManager
import android.os.Build
import android.os.SystemClock
import androidx.activity.compose.BackHandler
import androidx.activity.compose.LocalActivity
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.animation.animateContentSize
import androidx.compose.animation.core.VectorConverter
import androidx.compose.animation.core.animate
import androidx.compose.animation.core.animateDpAsState
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.gestures.detectTransformGestures
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.FilterQuality
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.platform.LocalSoftwareKeyboardController
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.IntSize
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.content.ContextCompat
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LifecycleEventEffect
import kotlin.math.roundToInt
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject

/** The live page: the screen of the PC, and a conversation about what happens there. */
@Composable
internal fun Live(app: App, close: () -> Unit) {
    val c = LocalPaint.current
    val context = LocalContext.current
    val s = app.state
    val here = app.line == Link.Line.Here && s != null
    val busy = here && s?.on("busy") == true
    val question = s?.part("question")
    val talk = remember { Conversation(app) }
    var talks by remember { mutableStateOf(app.store.talk) }
    var refused by remember { mutableStateOf(false) }
    // The Live model of the PC, when it has one and the user wants it. Otherwise the phone itself understands commands and requests.
    val a = app.agent
    val wants = remember { app.store.agent }
    val agent = a.on || (wants && a.names.isNotEmpty())
    var begun by rememberSaveable { mutableStateOf(false) } // who ended it, maybe in the notification, does not want it to begin again by itself
    var resume by rememberSaveable { mutableStateOf(true) } // paused stays paused, also after a call or in another colour
    val microphone = rememberLauncherForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) { all -> val ok = all[Manifest.permission.RECORD_AUDIO] == true; refused = !ok; if (ok) { if (agent) { begun = true; a.start() } else talk.start() } }
    fun may() = ContextCompat.checkSelfPermission(context, Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED
    // With notifications Android shows during the conversation that it goes on, and where it ends.
    fun request() = microphone.launch(if (Build.VERSION.SDK_INT >= 33) arrayOf(Manifest.permission.RECORD_AUDIO, Manifest.permission.POST_NOTIFICATIONS) else arrayOf(Manifest.permission.RECORD_AUDIO))
    fun leave() { a.end(); close() }
    BackHandler { leave() }
    val view = LocalView.current
    DisposableEffect(Unit) {
        // Here the conversation decides when to listen.
        val before = Talk.listen
        Talk.listen = null
        view.keepScreenOn = true
        if (!may()) request()
        onDispose { view.keepScreenOn = false; talk.end(); app.unwatch(); Talk.listen = before }
    }
    LifecycleEventEffect(Lifecycle.Event.ON_START) { app.watch(); if (!agent && s != null && resume && may()) talk.start() }
    // The Live conversation goes on, like a call.
    LifecycleEventEffect(Lifecycle.Event.ON_STOP) { app.unwatch(); a.away(); if (!agent) { resume = talk.on; if (talk.on) talk.pause(null) } }
    LaunchedEffect(agent, s != null) {
        if (s == null || !may() || !app.visible) return@LaunchedEffect
        if (!agent) { if (resume) talk.start() } else { if (talk.on) talk.pause(null); if (!begun) { begun = true; a.start() } }
    }
    val activity = LocalActivity.current
    DisposableEffect(a.on) {
        activity?.volumeControlStream = if (a.on) AudioManager.STREAM_VOICE_CALL else AudioManager.STREAM_MUSIC
        onDispose { activity?.volumeControlStream = AudioManager.STREAM_MUSIC }
    }

    // Talking and writing, both at any time.
    var text by rememberSaveable { mutableStateOf("") }
    val focus = LocalFocusManager.current
    val keyboard = LocalSoftwareKeyboardController.current
    val writes = !agent || s?.on("writes") == true
    val typing = WindowInsets.ime.getBottom(LocalDensity.current) > 0
    var adding by rememberSaveable { mutableStateOf(false) }
    LaunchedEffect(app.draft) { app.draft?.let { text = it; app.draft = null } }
    fun send() {
        val t = text.trim()
        val along = app.luggage.picked.isNotEmpty() && question == null
        if (t.isEmpty() && !along || !here || along && app.luggage.stuck()) return
        text = ""
        adding = false
        // What happens now is on the screen of the PC, and that needs the room.
        focus.clearFocus()
        keyboard?.hide()
        app.problem = null
        refused = false
        if (agent && question != null) app.reply(question.text("id"), t) else if (agent && along) { begun = true; app.luggage.give(t) { a.write(t, it) } } else if (agent) { begun = true; a.write(t) } else talk.write(t)
    }

    var locks by rememberSaveable { mutableStateOf(false) }
    var closer by remember { mutableStateOf(false) }
    val picture = @Composable { m: Modifier -> Monitor(app, busy, m) { closer = it } }
    val listens = if (agent) a.on && !a.muted && !a.silent else talk.on
    val loud = if (agent) a.speaking else Talk.speaking
    val mood = when { !here || question != null -> Mood.Waiting; loud -> Mood.Ready; busy -> Mood.Working; listens -> Mood.Listening; else -> Mood.Ready }
    val head = @Composable {
        Row(Modifier.fillMaxWidth().padding(start = 16.dp, end = 8.dp, top = 6.dp, bottom = 6.dp), verticalAlignment = Alignment.CenterVertically) {
            Column(Modifier.weight(1f)) {
                Title(app.pc?.name.orEmpty(), 18.sp, lines = 1)
                Row(verticalAlignment = Alignment.CenterVertically) {
                    val live = here && app.film.now && app.pictureProblem == null
                    Diamond(if (live) c.good else c.wait, true, 9.dp)
                    Spacer(Modifier.width(7.dp))
                    Note(if (!here) "Finding it" else if (s?.on("live") != true) "Every few seconds" else if (live) "Live" else if (app.film.old) "The last picture. The new one is coming" else "Waiting for the picture")
                }
            }
            Key(if (talks) R.drawable.sound else R.drawable.silent, if (talks) "Talking is on" else "Talking is off", { talks = !talks; app.store.talk = talks; if (!talks) { Talk.drop(); if (a.on) a.quiet() } }, tint = if (talks) c.ink else c.ink2)
            Key(if (app.locks?.any == true) R.drawable.lock else R.drawable.lock_open, if (app.locks?.any == true) "The PC is locked for others" else "Lock the PC for others", { locks = true }, enabled = here, tint = if (app.locks?.any == true) c.good else c.ink)
            Key(R.drawable.close, "Close", { leave() })
        }
    }
    val words = @Composable {
        val problem = app.problem ?: s?.text("note")?.takeIf { it.isNotEmpty() } ?: if (here && s?.on("live") != true) "For a moving picture, update Raptra on the PC."
            else if (here && !writes) "To write here, too, update Raptra on the PC."
            else if (!here || !wants || agent) null else if (s?.part("talk") == null) "To talk with a Live model here, such as Gemini Live, update Raptra on the PC." else "To talk with a Live model here, add a key from Google (Gemini) or OpenAI on the PC, in Settings > Models."
        if (problem != null) Note(problem, color = c.wait)
        if (agent) {
            if (a.you.isNotEmpty()) Text(a.you, color = c.ink2, fontSize = 16.sp, lineHeight = 22.sp, maxLines = 4, overflow = TextOverflow.Ellipsis)
            if (a.it.isNotEmpty() && question == null) SelectionContainer { Text(a.it, fontSize = 18.sp, lineHeight = 26.sp) }
            if (question == null) (s?.part("talk")?.part("step"))?.let { Step(it, true) }
            (a.note ?: (if (a.weak) "The connection is weak: part of what you say does not arrive. You can also type." else null) ?: Talk.trouble)?.let { Note(it, color = c.wait) }
            if (!a.on && a.you.isEmpty() && a.it.isEmpty()) Note("What you say goes through your PC to ${a.company.ifEmpty { "the company of the model" }}, as when you talk at the PC. ${a.name} sees the screen there and works on it.")
        } else {
            val said = talk.words.ifEmpty { talk.you }
            if (said.isNotEmpty()) Text(said, color = if (talk.words.isEmpty()) c.ink2 else c.ink, fontSize = 16.sp, lineHeight = 22.sp, maxLines = 4, overflow = TextOverflow.Ellipsis)
            val task = s?.part("task")
            val step = (s?.get("steps") as? JsonArray)?.lastOrNull() as? JsonObject
            val asks = s?.text("asks").orEmpty()
            val answer = s?.text("answer").orEmpty()
            if (question == null) when {
                asks.isNotEmpty() -> Text(asks, fontSize = 18.sp, lineHeight = 25.sp)
                busy -> if (step != null) Step(step, true) else Text(s?.text("line").orEmpty(), color = c.accentText)
                answer.isNotEmpty() -> SelectionContainer { Text(answer, fontSize = 17.sp, lineHeight = 24.sp) }
                task?.on("ended") == true -> Text(if (task.on("landed")) Tongue.say("Done.", s?.text("lang").orEmpty()) else task.text("problem").ifEmpty { Tongue.say("That did not work.", s?.text("lang").orEmpty()) }, color = if (task.on("landed")) c.good else c.bad)
            }
            (talk.note ?: Talk.trouble)?.let { Note(it, color = c.wait) }
        }
        if (refused) Note("Raptra may not use the microphone. Allow it in the settings of Android.", color = c.bad)
    }
    val foot = @Composable { small: Boolean ->
        Column(Modifier.fillMaxWidth().padding(start = 14.dp, end = 14.dp, top = 10.dp, bottom = 10.dp), horizontalAlignment = Alignment.CenterHorizontally) {
            // With the keyboard open the microphone goes on, but the room belongs to the picture.
            if (question != null && !small) Question(question, app, Modifier.weight(1f, false), if (question.on("hands")) "" else sayIt(app) + ".") {}
            else if (!typing || !writes) {
                Wings(if (agent) a.level else if (talk.listening) talk.level else 0f, mood, Modifier.fillMaxWidth().height(46.dp).padding(horizontal = 12.dp), 38.dp)
                Spacer(Modifier.height(6.dp))
                Note(if (agent) when {
                    !a.on -> "Tap the microphone to talk with ${a.name}"
                    !here -> if (app.line == Link.Line.Silent || app.line == Link.Line.NoNet) "The PC is not there right now" else "Finding the PC"
                    !a.live -> "Starting ${a.name}"
                    a.speaking -> "Talk or tap to interrupt"
                    a.silent -> "Type here. Tap the microphone to talk, too"
                    a.muted -> "It does not hear you. Tap to go on"
                    else -> if (writes) "Just talk, or type" else "Just talk"
                } else when {
                    Talk.speaking -> "Tap to interrupt"
                    !talk.on -> "Tap the microphone to talk"
                    !here -> if (app.line == Link.Line.Silent || app.line == Link.Line.NoNet) "The PC is not there right now" else "Finding the PC"
                    asks(s) -> "Say your answer"
                    busy -> "Say “stop”, or what comes next"
                    else -> if (writes) "Just talk, or type" else "Just talk"
                }, align = TextAlign.Center)
                Spacer(Modifier.height(10.dp))
            }
            if (writes) { TravellingSmall(app); Packed(app, adding) { adding = false } }
            Row(Modifier.fillMaxWidth(), Arrangement.spacedBy(10.dp), Alignment.Bottom) {
                if (writes) Plus(app, adding) { adding = it }
                if (writes) TextBar(text, { text = it }, if (question != null || (!agent && asks(s))) "Your answer" else if (app.luggage.picked.isNotEmpty()) (if (app.luggage.picked.size > 1) "What to do with them?" else "What to do with it?") else "Type an order", Modifier.weight(1f), 3, app.luggage.picked.isNotEmpty() && question == null) { send() } else Spacer(Modifier.weight(1f))
                if (typing && writes) return@Row
                if (busy) Key(R.drawable.stop, "Stop", { app.stop() }, size = 56.dp, plate = c.bad, tint = if (c.dark) Color.Black else Color.White, sign = 26.dp)
                Key(if (loud) R.drawable.sound else if (agent && (a.muted || a.on && a.silent)) R.drawable.mic_off else R.drawable.mic, if (loud) "Interrupt" else if (!listens) "Talk" else if (agent) "Close the microphone" else "Pause the conversation",
                    { if (agent && a.on && a.speaking) a.quiet() else if (!may()) request() else if (!agent) talk.touch() else if (!a.on || a.silent) a.start() else a.mute(!a.muted) },
                    size = 56.dp, plate = if (listens) c.fill else c.raised, tint = if (listens) c.onFill else c.ink, line = if (listens) null else c.edge, sign = 28.dp)
            }
            if (agent && a.on && question == null && !(typing && writes)) Say("End the talk", { a.end() }, Modifier.padding(top = 4.dp), c.ink2)
        }
    }

    Surface(Modifier.fillMaxSize().then(if (locks) Modifier.clearAndSetSemantics {} else Modifier), color = c.surface) {
        BoxWithConstraints(Modifier.fillMaxSize().safeDrawingPadding()) {
            val (wide, tall) = maxWidth to maxHeight
            // Not by the room that is left: the keyboard makes a phone wider than it is high, and with another page the text would be gone.
            val lies = LocalConfiguration.current.let { it.screenWidthDp > it.screenHeightDp }
            val small = typing && tall < 380.dp
            if (lies) Row(Modifier.fillMaxSize()) {
                picture(Modifier.weight(1f).fillMaxHeight())
                Column(Modifier.width(290.dp).fillMaxHeight()) {
                    // A question needs the room: nobody may answer what cannot be read.
                    if (!small && (question == null || tall > 400.dp)) head()
                    Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(horizontal = 16.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) { words() }
                    foot(small)
                }
            } else Column(Modifier.fillMaxSize()) {
                if (!small) head()
                // As high as the screen of the PC needs, and more for a closer look.
                val image = app.film.image
                val flat = wide * (if (image == null) 0.5625f else image.height / image.width.toFloat())
                val high by animateDpAsState(if (closer) maxOf(flat, tall * 0.5f) else minOf(flat, tall * 0.5f), label = "picture")
                picture(Modifier.fillMaxWidth().height(high))
                Column(Modifier.fillMaxWidth().weight(1f).verticalScroll(rememberScrollState()).padding(16.dp).animateContentSize(), verticalArrangement = Arrangement.spacedBy(10.dp)) { words() }
                Box(Modifier.fillMaxWidth().height(1.dp).background(c.edge))
                Box(Modifier.background(c.sunken)) { foot(small) }
            }
        }
    }
    if (locks) Page("Seal the PC", { locks = false }) { Spacer(Modifier.height(16.dp)); LockCard(app); app.problem?.let { Spacer(Modifier.height(12.dp)); Note(it, color = c.bad) } }
}

/** The picture itself. Two fingers or a double tap bring it closer; then it follows the pointer while the PC works. */
@Composable
private fun Monitor(app: App, busy: Boolean, modifier: Modifier, closer: (Boolean) -> Unit) {
    val c = LocalPaint.current
    val film = app.film
    val image = film.image
    var zoom by remember { mutableFloatStateOf(1f) }
    var at by remember { mutableStateOf(Offset.Zero) } // how far the middle is moved
    var room by remember { mutableStateOf(IntSize.Zero) }
    var touched by remember { mutableLongStateOf(0L) }
    fun fit() = if (image == null || room.width == 0) 1f else minOf(room.width / image.width.toFloat(), room.height / image.height.toFloat())
    fun hold(o: Offset, z: Float): Offset {
        val i = image ?: return Offset.Zero
        val mx = ((i.width * fit() * z - room.width) / 2).coerceAtLeast(0f)
        val my = ((i.height * fit() * z - room.height) / 2).coerceAtLeast(0f)
        return Offset(o.x.coerceIn(-mx, mx), o.y.coerceIn(-my, my))
    }
    LaunchedEffect(zoom > 1.2f) { closer(zoom > 1.2f) }
    val pointer = film.pointer
    LaunchedEffect(pointer, busy) {
        if (busy && zoom > 1.2f && pointer != null && image != null && SystemClock.elapsedRealtime() - touched > 3000) {
            val to = hold(Offset((image.width / 2f - pointer.x) * fit() * zoom, (image.height / 2f - pointer.y) * fit() * zoom), zoom)
            animate(Offset.VectorConverter, at, to, animationSpec = tween(250)) { v, _ -> at = v }
        }
    }
    Box(modifier.clipToBounds().background(Color(0xFF07090B)).onSizeChanged { room = it; at = hold(at, zoom) }
        .pointerInput(image) {
            detectTransformGestures { centre, pan, z, _ ->
                touched = SystemClock.elapsedRealtime()
                val before = zoom
                zoom = (zoom * z).coerceIn(1f, 8f)
                val from = centre - Offset(room.width / 2f, room.height / 2f)
                at = hold((at - from) * (zoom / before) + from + pan, zoom)
            }
        }
        .pointerInput(image) {
            detectTapGestures(onDoubleTap = { p ->
                touched = SystemClock.elapsedRealtime()
                val before = zoom
                zoom = if (zoom > 1.2f) 1f else 3f
                val from = p - Offset(room.width / 2f, room.height / 2f)
                at = hold((at - from) * (zoom / before) + from, zoom)
            })
        }, Alignment.Center) {
        if (image != null) Canvas(Modifier.fillMaxSize().semantics { contentDescription = "The screen of the PC" }) {
            film.drawn // drawn again with every piece that comes
            val k = fit() * zoom
            val w = image.width * k
            val h = image.height * k
            val x = (size.width - w) / 2 + at.x
            val y = (size.height - h) / 2 + at.y
            drawImage(image, dstOffset = IntOffset(x.roundToInt(), y.roundToInt()), dstSize = IntSize(w.roundToInt(), h.roundToInt()), filterQuality = FilterQuality.Medium, alpha = if (film.old) 0.45f else 1f)
            film.pointer?.let { p ->
                val o = Offset(x + p.x * k, y + p.y * k)
                // The raptor, with its beak on the place where the PC works.
                val bird = 26.dp.toPx()
                raptor(Offset(o.x - bird / 2, o.y - bird * 0.98f), bird, if (busy) Mood.Working else Mood.Ready, glow = 0.6f, outlined = true)
            }
        }
        if (image == null) Canvas(Modifier.fillMaxSize().padding(18.dp)) { brackets(Offset.Zero, size, 22.dp.toPx(), 2.dp.toPx(), Volt.copy(alpha = 0.7f)) }
        if (!film.now && app.pictureProblem == null) Hunt(40.dp, color = Volt)
        app.pictureProblem?.let { Text(it, Modifier.align(if (image == null) Alignment.Center else Alignment.BottomCenter).padding(16.dp).clip(Small).background(Color(0xE607090B)).padding(10.dp), color = Color.White, fontSize = 14.sp, lineHeight = 20.sp, textAlign = TextAlign.Center) }
    }
}

