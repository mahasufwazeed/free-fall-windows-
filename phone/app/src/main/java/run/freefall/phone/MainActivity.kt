package run.freefall.phone

import android.Manifest
import android.content.ClipboardManager
import android.content.pm.PackageManager
import android.os.Build
import android.os.Bundle
import android.os.SystemClock
import androidx.activity.ComponentActivity
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.animation.animateContentSize
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectTransformGestures
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.scale
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.content.ContextCompat
import kotlinx.coroutines.delay
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject

/** The colours of Freefall on the PC. */
class Paint(val ink: Color, val ink2: Color, val surface: Color, val raised: Color, val edge: Color, val accent: Color, val accentText: Color, val hold: Color, val landed: Color, val cutaway: Color)

val Light = Paint(Color(0xFF15171C), Color(0xFF555B67), Color.White, Color(0xFFF2F3F5), Color(0x1F15171C), Color(0xFFD9441A), Color(0xFFC23A12), Color(0xFFA86F00), Color(0xFF127A50), Color(0xFFC4264A))
val Dark = Paint(Color(0xFFF3F4F7), Color(0xFFA9AEBA), Color(0xFF15171C), Color(0xFF23262E), Color(0x24FFFFFF), Color(0xFFDB4718), Color(0xFFFF8A63), Color(0xFFFFBB2E), Color(0xFF38C98B), Color(0xFFFF6E8A))
val LocalPaint = staticCompositionLocalOf { Light }

class MainActivity : ComponentActivity() {
    override fun onCreate(b: Bundle?) {
        super.onCreate(b)
        enableEdgeToEdge()
        val app = application as App
        setContent {
            val dark = isSystemInDarkTheme()
            val c = if (dark) Dark else Light
            val scheme = if (dark) darkColorScheme(primary = c.accent, onPrimary = Color.White, background = c.surface, surface = c.surface, onSurface = c.ink, onBackground = c.ink, surfaceContainerHigh = c.raised, onSurfaceVariant = c.ink2, outline = c.ink2)
            else lightColorScheme(primary = c.accent, onPrimary = Color.White, background = c.surface, surface = c.surface, onSurface = c.ink, onBackground = c.ink, surfaceContainerHigh = c.surface, onSurfaceVariant = c.ink2, outline = c.ink2)
            CompositionLocalProvider(LocalPaint provides c) {
                MaterialTheme(colorScheme = scheme) {
                    Surface(Modifier.fillMaxSize(), color = c.surface) { if (app.pc == null) Connect(app) else Remote(app) }
                }
            }
        }
    }
}

@Composable
private fun Note(text: String, modifier: Modifier = Modifier, color: Color = LocalPaint.current.ink2, align: TextAlign? = null) = Text(text, modifier, color = color, fontSize = 14.sp, lineHeight = 20.sp, textAlign = align)

@Composable
private fun Card(modifier: Modifier = Modifier, border: Color = LocalPaint.current.edge, content: @Composable ColumnScope.() -> Unit) =
    Column(modifier.fillMaxWidth().clip(RoundedCornerShape(14.dp)).background(LocalPaint.current.raised).border(1.dp, border, RoundedCornerShape(14.dp)).padding(16.dp), content = content)

// The first screen: which PC?

@Composable
private fun Connect(app: App) {
    val c = LocalPaint.current
    val context = LocalContext.current
    var typed by rememberSaveable { mutableStateOf("") }
    var typing by rememberSaveable { mutableStateOf(false) }
    val focus = LocalFocusManager.current
    // Without the keyboard there is room for what went wrong.
    fun join() { focus.clearFocus(); app.join(typed) }
    var scanning by rememberSaveable { mutableStateOf(false) }
    val camera = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { yes ->
        if (yes) scanning = true else { typing = true; app.joinProblem = "Freefall may not use the camera. Allow it in the settings of the phone, or paste the code instead." }
    }
    if (scanning) {
        Scan({ scanning = false; app.join(it) }, { scanning = false; typing = true; app.joinProblem = it }) { scanning = false }
        return
    }
    Column(Modifier.fillMaxSize().safeDrawingPadding().imePadding().verticalScroll(rememberScrollState()).padding(24.dp), horizontalAlignment = Alignment.CenterHorizontally) {
        Spacer(Modifier.height(36.dp))
        Image(painterResource(R.drawable.logo), null, Modifier.size(84.dp))
        Spacer(Modifier.height(20.dp))
        val joining = app.joining
        if (joining != null) {
            Text(if (app.digits == null) "Looking for ${joining.name}" else "Allow it on ${joining.name}", fontSize = 24.sp, fontWeight = FontWeight.SemiBold, textAlign = TextAlign.Center)
            Spacer(Modifier.height(14.dp))
            val d = app.digits
            if (d == null) CircularProgressIndicator(color = c.accent) else {
                Text(d, fontSize = 52.sp, fontWeight = FontWeight.Bold, letterSpacing = 8.sp, modifier = Modifier.semantics { contentDescription = "Digits $d" })
                Spacer(Modifier.height(8.dp))
                Note("The PC must show the same four digits. Then choose “Allow” there.", align = TextAlign.Center)
            }
            app.joinProblem?.let { Spacer(Modifier.height(16.dp)); Note(it, color = c.cutaway, align = TextAlign.Center) }
            Spacer(Modifier.height(24.dp))
            TextButton({ app.cancel() }) { Text("Cancel", color = c.ink2) }
            return@Column
        }
        Text("Your PC, from anywhere", fontSize = 26.sp, fontWeight = FontWeight.SemiBold, textAlign = TextAlign.Center)
        Spacer(Modifier.height(10.dp))
        Note("Say on the phone what your PC should do. Freefall does it there, and asks you here before anything risky.", align = TextAlign.Center)
        Spacer(Modifier.height(24.dp))
        Card {
            Text("On the PC", fontWeight = FontWeight.SemiBold)
            Spacer(Modifier.height(6.dp))
            Note("1.  Open Freefall for Windows 0.6 or later.\n2.  Settings, Phone, “Connect a phone”.\n3.  Scan the code that appears.")
        }
        Spacer(Modifier.height(20.dp))
        app.joinProblem?.let { Note(it, color = c.cutaway, align = TextAlign.Center); Spacer(Modifier.height(14.dp)) }
        Button({
            focus.clearFocus(); app.joinProblem = null
            if (ContextCompat.checkSelfPermission(context, Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED) scanning = true else camera.launch(Manifest.permission.CAMERA)
        }, Modifier.fillMaxWidth().height(54.dp), shape = RoundedCornerShape(12.dp)) { Text("Scan the code", fontSize = 17.sp, fontWeight = FontWeight.SemiBold) }
        Spacer(Modifier.height(8.dp))
        if (!typing) TextButton({ typing = true }) { Text("Paste the code instead", color = c.ink2) }
        else {
            OutlinedTextField(typed, { typed = it }, Modifier.fillMaxWidth(), label = { Text("Code") }, placeholder = { Text("freefall://pair…") }, singleLine = true, keyboardOptions = KeyboardOptions(imeAction = ImeAction.Go), keyboardActions = KeyboardActions(onGo = { join() }))
            Spacer(Modifier.height(8.dp))
            Row {
                OutlinedButton({ context.getSystemService(ClipboardManager::class.java).primaryClip?.getItemAt(0)?.coerceToText(context)?.let { typed = it.toString() } }, shape = RoundedCornerShape(10.dp)) { Text("Paste", color = c.ink) }
                Spacer(Modifier.width(8.dp))
                Button({ join() }, enabled = typed.isNotBlank(), shape = RoundedCornerShape(10.dp)) { Text("Connect") }
            }
        }
    }
}

// The remote control

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun Remote(app: App) {
    val c = LocalPaint.current
    val context = LocalContext.current
    val focus = LocalFocusManager.current
    val pc = app.pc ?: return
    val s = app.state
    var text by rememberSaveable { mutableStateOf("") }
    var check by rememberSaveable { mutableStateOf(false) }
    var settings by rememberSaveable { mutableStateOf(false) }
    var looking by rememberSaveable { mutableStateOf(false) }
    var tamil by remember { mutableStateOf(app.store.language) }
    val voice = remember { Voice(context.applicationContext) { said, sure -> if (sure) { check = false; app.ask(said, true) } else { text = said; check = true } } }
    DisposableEffect(Unit) { onDispose { voice.cancel() } }
    val notify = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) {}
    val microphone = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { ok -> if (ok) voice.start(app.store.language) else voice.problem = "Freefall may not use the microphone. Allow it in the settings of Android, or type instead." }
    fun mayNotify() { if (Build.VERSION.SDK_INT >= 33 && ContextCompat.checkSelfPermission(context, Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED) notify.launch(Manifest.permission.POST_NOTIFICATIONS) }
    fun send() { if (text.isBlank()) return; app.ask(text, false); text = ""; check = false; focus.clearFocus(); mayNotify() }
    fun talk() {
        if (voice.on) { voice.stop(); return }
        focus.clearFocus()
        if (ContextCompat.checkSelfPermission(context, Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED) voice.start(app.store.language) else microphone.launch(Manifest.permission.RECORD_AUDIO)
    }
    val here = app.line == Link.Line.Here && s != null
    val question = s?.part("question")
    val busy = here && s?.on("busy") == true

    Column(Modifier.fillMaxSize().safeDrawingPadding().imePadding()) {
        Row(Modifier.fillMaxWidth().padding(start = 20.dp, end = 8.dp, top = 6.dp, bottom = 6.dp), verticalAlignment = Alignment.CenterVertically) {
            Box(Modifier.size(10.dp).clip(CircleShape).background(when { !here -> c.hold; s?.on("locked") == true || s?.on("ready") == false -> c.hold; else -> c.landed }))
            Spacer(Modifier.width(12.dp))
            Column(Modifier.weight(1f)) {
                Text(pc.name, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis)
                Note(when {
                    app.line == Link.Line.NoNet -> "No connection. Is the phone online?"
                    app.line == Link.Line.Silent -> "The PC does not answer. Is it on and awake?"
                    !here -> "Connecting"
                    s?.on("locked") == true -> "Connected. The PC is locked"
                    s?.on("ready") == false -> "Connected. Freefall is starting there"
                    else -> "Connected. ${s?.text("mode")} mode"
                })
            }
            IconButton({ looking = true; app.look() }, enabled = here) { Icon(painterResource(R.drawable.screen), "Show the screen of the PC", tint = if (here) c.ink else c.edge) }
            IconButton({ settings = true }) { Icon(painterResource(R.drawable.more), "Settings", tint = c.ink) }
        }
        HorizontalDivider(color = c.edge)

        Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(16.dp).animateContentSize(), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            app.problem?.let { Card(border = c.cutaway) { Note(it, color = c.ink) } }
            s?.text("note")?.takeIf { it.isNotEmpty() }?.let { Card(border = c.hold) { Note(it, color = c.ink) } }
            app.sending?.let { (_, t) -> Card { Note("Sending to ${pc.name}"); Spacer(Modifier.height(4.dp)); Text(t) } }
            if (question != null) Question(question, app)
            val task = s?.part("task")
            if (task != null) Task(s, task)
            val asks = s?.text("asks").orEmpty()
            val answer = s?.text("answer").orEmpty()
            if (asks.isNotEmpty()) Card(border = c.hold) { Text("Freefall asks", fontWeight = FontWeight.SemiBold, color = c.hold); Spacer(Modifier.height(6.dp)); SelectionContainer { Text(asks) }; Spacer(Modifier.height(6.dp)); Note("Say or type your answer.") }
            else if (answer.isNotEmpty()) Card { SelectionContainer { Text(answer, lineHeight = 23.sp) } }
            val trouble = s?.text("trouble").orEmpty()
            if (trouble.isNotEmpty() && trouble != task?.text("problem")) Card(border = c.cutaway) { Note(trouble, color = c.ink) }
            if (task != null && !busy && question == null) TextButton({ app.clear() }) { Text("Clear", color = c.ink2) }
            if (task == null && answer.isEmpty() && app.sending == null && question == null) Ideas(app, s?.text("left").orEmpty()) { app.ask(it, false); mayNotify() }
        }

        HorizontalDivider(color = c.edge)
        Column(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 10.dp), horizontalAlignment = Alignment.CenterHorizontally) {
            val shown = voice.problem ?: if (check) "Is this right? Then send it." else null
            if (voice.on) Text(voice.words.ifEmpty { "Listening" }, Modifier.fillMaxWidth().padding(bottom = 8.dp), color = if (voice.words.isEmpty()) c.ink2 else c.ink, fontSize = 18.sp, textAlign = TextAlign.Center, maxLines = 5)
            else {
                if (shown != null) Note(shown, Modifier.fillMaxWidth().padding(bottom = 8.dp), color = if (voice.problem != null) c.cutaway else c.hold, align = TextAlign.Center)
                // Enter sends. A pasted text may have lines.
                OutlinedTextField(text, { if (it.endsWith("\n") && it.trim() == text.trim()) send() else text = it }, Modifier.fillMaxWidth(), placeholder = { Text(if (asks(s)) "Your answer" else "Or type it", color = c.ink2) }, maxLines = 5, shape = RoundedCornerShape(12.dp),
                    keyboardOptions = KeyboardOptions(imeAction = ImeAction.Send), keyboardActions = KeyboardActions(onSend = { send() }),
                    trailingIcon = { IconButton({ send() }, enabled = text.isNotBlank()) { Icon(painterResource(R.drawable.send), "Send", tint = if (text.isNotBlank()) c.accentText else c.ink2) } })
            }
            Spacer(Modifier.height(12.dp))
            BoxWithConstraints(Modifier.fillMaxWidth()) {
                // On a small phone, or with large letters, the two languages stand one above the other.
                val narrow = maxWidth / 2 - 46.dp < (108 * LocalDensity.current.fontScale).dp
                val around = Modifier.align(Alignment.CenterStart).clip(RoundedCornerShape(10.dp)).border(1.dp, c.edge, RoundedCornerShape(10.dp))
                val both = @Composable {
                    for ((label, tag) in listOf("EN" to "en-IN", "தமிழ்" to "ta-IN")) {
                        val chosen = if (tag == "ta-IN") tamil.startsWith("ta") else !tamil.startsWith("ta")
                        Text(label, (if (narrow) Modifier.fillMaxWidth() else Modifier).clickable { tamil = tag; app.store.language = tag }.background(if (chosen) c.raised else Color.Transparent).padding(horizontal = 12.dp, vertical = if (narrow) 9.dp else 12.dp).semantics { contentDescription = if (tag == "ta-IN") "Speak Tamil" else "Speak English" },
                            color = if (chosen) c.ink else c.ink2, fontSize = 14.sp, fontWeight = if (chosen) FontWeight.SemiBold else FontWeight.Normal, textAlign = TextAlign.Center)
                    }
                }
                if (narrow) Column(around.width(IntrinsicSize.Max)) { both() } else Row(around) { both() }
                val size by animateFloatAsState(if (voice.on) 1f + voice.level * 0.16f else 1f, label = "level")
                Box(Modifier.align(Alignment.Center).scale(size).size(76.dp).clip(CircleShape).background(if (voice.on) c.cutaway else c.accent).clickable { talk() }.semantics { contentDescription = if (voice.on) "Done talking" else "Talk" }, Alignment.Center) {
                    Icon(painterResource(if (voice.on) R.drawable.check else R.drawable.mic), null, Modifier.size(34.dp), tint = Color.White)
                }
                if (voice.on) TextButton({ voice.cancel() }, Modifier.align(Alignment.CenterEnd)) { Text("Cancel", color = c.ink2) }
                else if (busy) Button({ app.stop() }, Modifier.align(Alignment.CenterEnd), colors = ButtonDefaults.buttonColors(containerColor = c.cutaway, contentColor = if (isSystemInDarkTheme()) Color.Black else Color.White), shape = RoundedCornerShape(12.dp), contentPadding = PaddingValues(horizontal = 14.dp)) {
                    if (!narrow) { Icon(painterResource(R.drawable.stop), null, Modifier.size(18.dp)); Spacer(Modifier.width(6.dp)) }
                    Text("Stop")
                }
            }
        }
    }

    if (looking) Screen(app) { looking = false; app.picture = null }
    if (settings) ModalBottomSheet({ settings = false }, containerColor = c.surface) { Settings(app, tamil, { tamil = it }) { settings = false } }
}

private fun asks(s: JsonObject?) = s?.text("asks").orEmpty().isNotEmpty()

@Composable
private fun Question(q: JsonObject, app: App) {
    val c = LocalPaint.current
    val id = q.text("id")
    // The clock runs on the PC; this one goes along with it.
    var left by remember(id) { mutableIntStateOf((q.number("left") ?: 0.0).toInt()) }
    var given by remember(id) { mutableStateOf(false) }
    LaunchedEffect(id, app.stateAt) { while (true) { left = ((q.number("left") ?: 0.0) - (SystemClock.elapsedRealtime() - app.stateAt) / 1000.0).toInt().coerceAtLeast(0); delay(250) } }
    Card(border = c.hold) {
        Row { Text("Freefall asks", Modifier.weight(1f), fontWeight = FontWeight.SemiBold, color = c.hold); Note("$left s") }
        Spacer(Modifier.height(8.dp))
        Text(q.text("ask"), fontSize = 18.sp, lineHeight = 25.sp)
        q.text("why").takeIf { it.isNotEmpty() }?.let { Spacer(Modifier.height(4.dp)); Note(it) }
        Spacer(Modifier.height(14.dp))
        Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            Button({ given = true; app.answer(id, true) }, Modifier.weight(1f).height(50.dp), enabled = !given, shape = RoundedCornerShape(12.dp)) { Text("Do it now", fontWeight = FontWeight.SemiBold) }
            OutlinedButton({ given = true; app.answer(id, false) }, Modifier.weight(1f).height(50.dp), enabled = !given, shape = RoundedCornerShape(12.dp)) { Text("No", color = c.ink) }
        }
        Spacer(Modifier.height(8.dp))
        Note("Without an answer nothing is done.")
    }
}

@Composable
private fun Task(s: JsonObject, task: JsonObject) {
    val c = LocalPaint.current
    Card {
        val ended = task.on("ended")
        Row {
            Text(task.text("title"), Modifier.weight(1f), fontWeight = FontWeight.SemiBold)
            Spacer(Modifier.width(8.dp))
            Text(if (!ended) s.text("line") else if (task.on("landed")) "Done" else "Not done", color = if (!ended) c.accentText else if (task.on("landed")) c.landed else c.cutaway, fontSize = 14.sp, fontWeight = FontWeight.SemiBold, modifier = Modifier.widthIn(max = 150.dp), textAlign = TextAlign.End)
        }
        task.text("problem").takeIf { ended && it.isNotEmpty() }?.let { Spacer(Modifier.height(6.dp)); Note(it, color = c.cutaway) }
        val plan = (s["plan"] as? JsonArray).orEmpty().mapNotNull { it as? JsonObject }
        val steps = (s["steps"] as? JsonArray).orEmpty().mapNotNull { it as? JsonObject }
        if (plan.isNotEmpty()) { Spacer(Modifier.height(10.dp)); plan.forEach { Step(it, true) } }
        if (steps.isNotEmpty()) { Spacer(Modifier.height(10.dp)); (if (plan.isNotEmpty()) steps.takeLast(4) else steps.takeLast(12)).forEach { Step(it, false) } }
    }
}

@Composable
private fun Step(x: JsonObject, large: Boolean) {
    val c = LocalPaint.current
    val state = x.text("state")
    Row(Modifier.padding(vertical = 3.dp), verticalAlignment = Alignment.CenterVertically) {
        Box(Modifier.size(18.dp), Alignment.Center) {
            when (state) {
                "done" -> Icon(painterResource(R.drawable.check), "done", Modifier.size(15.dp), tint = c.landed)
                "failed" -> Icon(painterResource(R.drawable.close), "failed", Modifier.size(15.dp), tint = c.cutaway)
                "later" -> Box(Modifier.size(7.dp).clip(CircleShape).border(1.dp, c.ink2, CircleShape))
                else -> Box(Modifier.size(9.dp).clip(CircleShape).background(if (state == "waiting") c.hold else c.accent))
            }
        }
        Spacer(Modifier.width(8.dp))
        Text(x.text("text"), Modifier.weight(1f), color = if (state == "later") c.ink2 else c.ink, fontSize = if (large) 15.sp else 14.sp, lineHeight = 20.sp)
        x.text("time").takeIf { it.isNotEmpty() && it.length < 9 }?.let { Note(it) }
    }
}

@Composable
private fun Ideas(app: App, left: String, pick: (String) -> Unit) {
    val c = LocalPaint.current
    Spacer(Modifier.height(4.dp))
    Text("What should your PC do?", fontSize = 22.sp, fontWeight = FontWeight.SemiBold)
    Note("Tap the microphone and say it, in English or Tamil. For example: “Open Chrome and search for trains to Madurai”.")
    if (left.isNotEmpty()) Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(12.dp)).background(c.raised).clickable { pick("continue the task") }.padding(14.dp)) { Column { Note("Go on with"); Text(left) } }
    val recent = app.store.recent
    if (recent.isNotEmpty()) Note("Again")
    for (t in recent.ifEmpty { listOf("What is on the screen?", "Pause the music", "Volume 40", "Battery") })
        Text(t, Modifier.fillMaxWidth().clip(RoundedCornerShape(12.dp)).background(c.raised).clickable { pick(t) }.padding(14.dp), maxLines = 2, overflow = TextOverflow.Ellipsis)
}

@Composable
private fun Screen(app: App, close: () -> Unit) {
    val c = LocalPaint.current
    BackHandler { close() }
    var zoom by remember { mutableFloatStateOf(1f) }
    var x by remember { mutableFloatStateOf(0f) }
    var y by remember { mutableFloatStateOf(0f) }
    var asked by remember { mutableStateOf(true) }
    val jpeg = app.picture
    val image = remember(jpeg) { jpeg?.let { android.graphics.BitmapFactory.decodeByteArray(it, 0, it.size)?.asImageBitmap() } }
    LaunchedEffect(jpeg, app.pictureProblem) { if (jpeg != null || app.pictureProblem != null) asked = false }
    Surface(Modifier.fillMaxSize(), color = c.surface) {
        Column(Modifier.fillMaxSize().safeDrawingPadding()) {
            Row(Modifier.fillMaxWidth().padding(start = 20.dp, end = 8.dp, top = 6.dp, bottom = 6.dp), verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f)) { Text("Screen of ${app.pc?.name}", fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis); Note("A picture, not a film. Pinch to zoom.") }
                IconButton({ asked = true; app.look() }, enabled = !asked) { Icon(painterResource(R.drawable.refresh), "New picture", tint = if (asked) c.ink2 else c.ink) }
                IconButton(close) { Icon(painterResource(R.drawable.close), "Close", tint = c.ink) }
            }
            HorizontalDivider(color = c.edge)
            Box(Modifier.weight(1f).fillMaxWidth().clip(RoundedCornerShape(0.dp)).pointerInput(Unit) {
                detectTransformGestures { _, pan, z, _ ->
                    zoom = (zoom * z).coerceIn(1f, 6f)
                    val mx = size.width * (zoom - 1) / 2
                    val my = size.height * (zoom - 1) / 2
                    x = (x + pan.x).coerceIn(-mx, mx)
                    y = (y + pan.y).coerceIn(-my, my)
                }
            }, Alignment.Center) {
                val problem = app.pictureProblem
                if (image != null) Image(image, "The screen of the PC", Modifier.fillMaxWidth().graphicsLayer { scaleX = zoom; scaleY = zoom; translationX = x; translationY = y })
                else if (problem == null) CircularProgressIndicator(color = c.accent)
                if (problem != null) Note(problem, Modifier.align(if (image == null) Alignment.Center else Alignment.BottomCenter).padding(24.dp).background(c.surface), color = c.cutaway, align = TextAlign.Center)
            }
        }
    }
}

@Composable
private fun Settings(app: App, language: String, speak: (String) -> Unit, close: () -> Unit) {
    val c = LocalPaint.current
    var aloud by remember { mutableStateOf(app.store.aloud) }
    var sure by remember { mutableStateOf(false) }
    Column(Modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(start = 20.dp, end = 20.dp, bottom = 28.dp), verticalArrangement = Arrangement.spacedBy(16.dp)) {
        Text("Settings", fontSize = 22.sp, fontWeight = FontWeight.SemiBold)
        Text("I speak", fontWeight = FontWeight.SemiBold)
        for ((label, tag) in listOf("English (India)" to "en-IN", "English (US)" to "en-US", "Tamil" to "ta-IN", "The language of this phone" to "")) {
            Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(10.dp)).clickable { app.store.language = tag; speak(tag) }, verticalAlignment = Alignment.CenterVertically) {
                RadioButton(language == tag, { app.store.language = tag; speak(tag) }); Text(label)
            }
        }
        Note("The phone's own speech service writes down what you say; with Google's, that can happen at Google. Freefall answers in English.")
        Row(verticalAlignment = Alignment.CenterVertically) {
            Column(Modifier.weight(1f)) { Text("Read answers aloud", fontWeight = FontWeight.SemiBold); Note("On this phone, in English.") }
            Switch(aloud, { aloud = it; app.store.aloud = it })
        }
        Text("Connected to ${app.pc?.name}", fontWeight = FontWeight.SemiBold)
        Note("Encrypted from this phone to the PC. The relay in between (${RelayAddress.all(app.pc?.relays).joinToString { it.host }}) sees that something is sent, never what.")
        OutlinedButton({ if (!sure) sure = true else { app.leave(); close() } }, shape = RoundedCornerShape(10.dp)) { Text(if (sure) "Really disconnect?" else "Disconnect this phone", color = c.cutaway) }
        Note("Freefall for Android ${BuildConfig.VERSION_NAME}")
    }
}
