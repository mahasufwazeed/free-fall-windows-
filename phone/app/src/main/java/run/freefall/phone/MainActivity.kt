package run.freefall.phone

import android.Manifest
import android.content.ClipboardManager
import android.content.ActivityNotFoundException
import android.content.Intent
import android.content.pm.PackageManager
import android.media.AudioManager
import android.os.Build
import android.os.Bundle
import android.os.SystemClock
import androidx.activity.ComponentActivity
import androidx.activity.compose.BackHandler
import androidx.activity.compose.LocalActivity
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.animation.animateContentSize
import androidx.compose.animation.core.VectorConverter
import androidx.compose.animation.core.animate
import androidx.compose.animation.core.animateDpAsState
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.gestures.detectTransformGestures
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.*
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.ui.draw.scale
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.FilterQuality
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.platform.LocalSoftwareKeyboardController
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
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
import kotlinx.coroutines.delay
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject

/** The colours of Freefall on the PC. */
class Paint(val ink: Color, val ink2: Color, val surface: Color, val raised: Color, val edge: Color, val accent: Color, val accentText: Color, val hold: Color, val landed: Color, val cutaway: Color)

val Light = Paint(Color(0xFF15171C), Color(0xFF555B67), Color.White, Color(0xFFF2F3F5), Color(0x1F15171C), Color(0xFFD9441A), Color(0xFFC23A12), Color(0xFFA86F00), Color(0xFF127A50), Color(0xFFC4264A))
val Dark = Paint(Color(0xFFF3F4F7), Color(0xFFA9AEBA), Color(0xFF15171C), Color(0xFF23262E), Color(0x24FFFFFF), Color(0xFFDB4718), Color(0xFFFF8A63), Color(0xFFFFBB2E), Color(0xFF38C98B), Color(0xFFFF6E8A))
val LocalPaint = staticCompositionLocalOf { Light }

class MainActivity : ComponentActivity() {
    override fun onNewIntent(intent: Intent) { super.onNewIntent(intent); asked(intent) }
    /** The assistant button of the phone, or that of a headset: it listens at once. */
    private fun asked(i: Intent?) { if (i?.action == Intent.ACTION_ASSIST || i?.action == Intent.ACTION_VOICE_COMMAND) Hey.pressed++ }

    override fun onCreate(b: Bundle?) {
        super.onCreate(b)
        enableEdgeToEdge()
        volumeControlStream = AudioManager.STREAM_MUSIC // the volume keys are for the voice, also between two sentences
        val app = application as App
        if (b == null) asked(intent)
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
internal fun Note(text: String, modifier: Modifier = Modifier, color: Color = LocalPaint.current.ink2, align: TextAlign? = null, lines: Int = Int.MAX_VALUE) = Text(text, modifier, color = color, fontSize = 14.sp, lineHeight = 20.sp, textAlign = align, maxLines = lines, overflow = TextOverflow.Ellipsis)

@Composable
internal fun Card(modifier: Modifier = Modifier, border: Color = LocalPaint.current.edge, content: @Composable ColumnScope.() -> Unit) =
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
    var looking by rememberSaveable { mutableStateOf(app.agent.on) } // it may go on since the app was closed
    var speaks by remember { mutableStateOf(app.store.languages) }
    var tongue by remember { mutableStateOf(app.store.tongue) }
    val again = remember { arrayOf({}) }
    val voice = remember { Voice(context.applicationContext) { all, sure, lang -> val said = Goodbye.unnamed(all); if (said.isBlank()) again[0]() else if (Hey.over(said)) Chime.over() else if (sure) { check = false; app.ask(said, true, lang) } else { text = said; check = true; Talk.note(app, "I am not sure I understood. Please check the text, then send it.", lang) } } }
    again[0] = { voice.start(app.store.tags, true) }
    DisposableEffect(Unit) {
        Talk.listen = { brief -> if (!voice.on && text.isBlank() && Hey.may(context)) voice.start(app.store.tags, true, brief) }
        onDispose { Talk.listen = null; voice.close() }
    }
    // “Hey Freefall”: not on the live page, where it listens anyway.
    DisposableEffect(looking) {
        val page: (Open?) -> Unit = { settings = false; check = false; voice.start(app.store.tags, true, false, it) }
        if (!looking) Hey.here = page
        Hey.look(app)
        onDispose { if (Hey.here === page) Hey.here = null; Hey.look(app) }
    }
    LifecycleEventEffect(Lifecycle.Event.ON_STOP) { voice.cancel() }
    LaunchedEffect(voice.problem) { voice.problem?.let { Talk.note(app, it) } }
    var talks by remember { mutableStateOf(app.store.talk) }
    val notify = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) {}
    val microphone = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { ok -> if (ok) voice.start(app.store.tags) else voice.problem = "Freefall may not use the microphone. Allow it in the settings of Android, or type instead." }
    fun mayNotify() { if (Build.VERSION.SDK_INT >= 33 && ContextCompat.checkSelfPermission(context, Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED) notify.launch(Manifest.permission.POST_NOTIFICATIONS) }
    val assistant = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { ok -> if (ok) voice.start(app.store.tags, true) else voice.problem = "Freefall may not use the microphone. Allow it in the settings of Android, or type instead." }
    LaunchedEffect(Hey.pressed) {
        if (Hey.pressed == 0) return@LaunchedEffect
        Hey.pressed = 0
        if (looking) return@LaunchedEffect // there it listens already
        Hey.called = true
        Talk.quiet()
        settings = false
        if (Hey.may(context)) voice.start(app.store.tags, true) else assistant.launch(Manifest.permission.RECORD_AUDIO)
    }
    fun send() { if (text.isBlank()) return; Hey.called = false; app.ask(text, false); text = ""; check = false; focus.clearFocus(); mayNotify() }
    fun talk() {
        if (voice.on) { voice.stop(); return }
        Hey.called = false
        focus.clearFocus()
        if (ContextCompat.checkSelfPermission(context, Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED) voice.start(app.store.tags) else microphone.launch(Manifest.permission.RECORD_AUDIO)
    }
    val here = app.line == Link.Line.Here && s != null
    val question = s?.part("question")
    val busy = here && s?.on("busy") == true
    // Answered on the PC, or too late: nobody has to say anything any more.
    val asked = question != null || asks(s)
    LaunchedEffect(asked) { if (!asked && voice.on && voice.auto && !Hey.called) voice.cancel() }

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
            IconButton({ talks = !talks; app.store.talk = talks; if (!talks) Talk.drop() }) { Icon(painterResource(if (talks) R.drawable.sound else R.drawable.silent), if (talks) "Talking is on" else "Talking is off", tint = if (talks) c.ink else c.ink2) }
            IconButton({ voice.cancel(); looking = true }, enabled = here) { Icon(painterResource(R.drawable.screen), "Live: see the PC and talk", tint = if (here) c.ink else c.edge) }
            IconButton({ settings = true }) { Icon(painterResource(R.drawable.more), "Settings", tint = c.ink) }
        }
        HorizontalDivider(color = c.edge)

        Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(16.dp).animateContentSize(), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            app.problem?.let { Card(border = c.cutaway) { Note(it, color = c.ink) } }
            s?.text("note")?.takeIf { it.isNotEmpty() }?.let { Card(border = c.hold) { Note(it, color = c.ink) } }
            // Somebody waits for the answer: nothing stands above it.
            if (question != null) Question(question, app) { voice.cancel() }
            // On top, also before the PC is there: nothing may push them away under a finger that aims at one.
            val opens = s?.on("apps") == true
            if (opens || app.shortcuts.chosen.isNotEmpty()) ShortcutCard(app)
            if (here) { LockCard(app); if (!opens) Card { Note("To open apps of the PC from here, update Freefall on the PC to version 0.11.0.") } }
            app.sending?.let { (_, t) -> Card { Note("Sending to ${pc.name}"); Spacer(Modifier.height(4.dp)); Text(t) } }
            val task = s?.part("task")
            if (task != null) Task(s, task)
            val asks = s?.text("asks").orEmpty()
            val answer = s?.text("answer").orEmpty()
            if (asks.isNotEmpty()) Card(border = c.hold) { Text("Freefall asks", fontWeight = FontWeight.SemiBold, color = c.hold); Spacer(Modifier.height(6.dp)); SelectionContainer { Text(asks) }; Spacer(Modifier.height(6.dp)); Note("Say or type your answer.") }
            else if (answer.isNotEmpty()) Card {
                Row {
                    SelectionContainer(Modifier.weight(1f)) { Text(answer, lineHeight = 23.sp) }
                    // The finger gets its 48 dp, the text is not pushed around.
                    IconButton({ Talk.say(app, answer) }, Modifier.offset(x = 12.dp, y = (-12).dp)) { Icon(painterResource(R.drawable.sound), "Say it", Modifier.size(20.dp), tint = c.ink2) }
                }
            }
            val trouble = s?.text("trouble").orEmpty()
            if (trouble.isNotEmpty() && trouble != task?.text("problem")) Card(border = c.cutaway) { Note(trouble, color = c.ink) }
            if (task != null && !busy && question == null) TextButton({ app.clear() }) { Text("Clear", color = c.ink2) }
            if (task == null && answer.isEmpty() && app.sending == null && question == null) Ideas(app, here, s?.text("left").orEmpty(), { voice.cancel(); looking = true }) { app.ask(it, false); mayNotify() }
        }

        HorizontalDivider(color = c.edge)
        Column(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 10.dp), horizontalAlignment = Alignment.CenterHorizontally) {
            val shown = voice.problem ?: if (check) "Is this right? Then send it." else Talk.trouble
            if (voice.on) Text(voice.words.ifEmpty { if (question != null) "Listening. ${sayIt(app)}." else if (asks(s)) "Listening for your answer" else "Listening" }, Modifier.fillMaxWidth().padding(bottom = 8.dp), color = if (voice.words.isEmpty()) c.ink2 else c.ink, fontSize = 18.sp, textAlign = TextAlign.Center, maxLines = 5)
            else {
                if (shown != null) Note(shown, Modifier.fillMaxWidth().padding(bottom = 8.dp), color = if (voice.problem != null) c.cutaway else c.hold, align = TextAlign.Center)
                TextBar(text, { text = it }, if (asks(s)) "Your answer" else if (Hey.on) "Say “Hey Freefall”, or type it" else "Or type it") { send() }
            }
            Spacer(Modifier.height(12.dp))
            BoxWithConstraints(Modifier.fillMaxWidth()) {
                // On a small phone, or with large letters, the two languages stand one above the other.
                val narrow = maxWidth / 2 - 46.dp < (108 * LocalDensity.current.fontScale).dp
                val around = Modifier.align(Alignment.CenterStart).clip(RoundedCornerShape(10.dp)).border(1.dp, c.edge, RoundedCornerShape(10.dp))
                val names = speaks.mapNotNull { Tongue.name(it) }
                val each = @Composable {
                    for (n in names) {
                        val chosen = n.code == tongue
                        Text(n.own, (if (narrow) Modifier.fillMaxWidth() else Modifier).clickable { tongue = n.code; app.store.tongue = n.code }.background(if (chosen) c.raised else Color.Transparent).padding(horizontal = 12.dp, vertical = if (narrow) 9.dp else 12.dp).semantics { contentDescription = "Speak ${n.english}" },
                            color = if (chosen) c.ink else c.ink2, fontSize = 14.sp, fontWeight = if (chosen) FontWeight.SemiBold else FontWeight.Normal, textAlign = TextAlign.Center)
                    }
                }
                // All of them are understood at the same time. Where the phone cannot do that, the user picks one.
                if (Voice.many) Text(names.joinToString(if (narrow || names.size > 2) "\n" else " · ") { it.own }, around.clickable { settings = true }.padding(horizontal = 12.dp, vertical = if (names.size > 2) 6.dp else 12.dp).semantics { contentDescription = "Understands ${names.joinToString(", ") { it.english }}. Change" }, color = c.ink2, fontSize = 14.sp, lineHeight = 19.sp, textAlign = TextAlign.Center)
                else if (narrow || names.size > 2) Column(around.width(IntrinsicSize.Max)) { each() } else Row(around) { each() }
                val size by animateFloatAsState(if (voice.on) 1f + voice.level * 0.16f else 1f, label = "level")
                Box(Modifier.align(Alignment.Center).scale(size).size(76.dp).clip(CircleShape).background(if (voice.on) c.cutaway else c.accent).clickable { talk() }.semantics { contentDescription = if (voice.on) "Done talking" else "Talk" }, Alignment.Center) {
                    Icon(painterResource(if (voice.on) R.drawable.check else R.drawable.mic), null, Modifier.size(34.dp), tint = Color.White)
                }
                if (voice.on) TextButton({ voice.cancel() }, Modifier.align(Alignment.CenterEnd)) { Text("Cancel", color = c.ink2) }
                else if (busy) Button({ app.stop() }, Modifier.align(Alignment.CenterEnd), colors = ButtonDefaults.buttonColors(containerColor = c.cutaway, contentColor = if (isSystemInDarkTheme()) Color.Black else Color.White), shape = RoundedCornerShape(12.dp), contentPadding = PaddingValues(horizontal = 14.dp)) {
                    if (!narrow) { Icon(painterResource(R.drawable.stop), null, Modifier.size(18.dp)); Spacer(Modifier.width(6.dp)) }
                    Text("Stop")
                } else if (Talk.speaking) TextButton({ Talk.quiet() }, Modifier.align(Alignment.CenterEnd)) { Text("Quiet", color = c.ink2) }
            }
        }
    }

    if (looking) Live(app) { looking = false }
    if (settings) ModalBottomSheet({ settings = false }, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = c.surface) { Settings(app, speaks, { speaks = it; app.store.languages = it; tongue = app.store.tongue }, talks, { talks = it }) { settings = false } }
}

/** Enter sends. A pasted text may have lines. */
@Composable
private fun TextBar(text: String, change: (String) -> Unit, hint: String, lines: Int = 5, send: () -> Unit) {
    val c = LocalPaint.current
    OutlinedTextField(text, { if (it.endsWith("\n") && it.trim() == text.trim()) send() else change(it) }, Modifier.fillMaxWidth(), placeholder = { Text(hint, color = c.ink2) }, maxLines = lines, shape = RoundedCornerShape(12.dp),
        keyboardOptions = KeyboardOptions(imeAction = ImeAction.Send), keyboardActions = KeyboardActions(onSend = { send() }),
        trailingIcon = { IconButton({ send() }, enabled = text.isNotBlank()) { Icon(painterResource(R.drawable.send), "Send", tint = if (text.isNotBlank()) c.accentText else c.ink2) } })
}

/** One button for both locks of the PC, and a switch for each. */
@Composable
private fun LockCard(app: App) {
    val c = LocalPaint.current
    val now = app.locks
    if (now == null) { Card { Note("To lock the display, keyboard and mouse of the PC from here, update Freefall on the PC to version 0.10.0.") }; return }
    val shown = app.locking ?: now
    var open by rememberSaveable { mutableStateOf(false) }
    Card(border = if (now.any) c.landed else c.edge) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Icon(painterResource(if (now.any) R.drawable.lock else R.drawable.lock_open), null, Modifier.size(24.dp), tint = if (now.any) c.landed else c.ink2)
            Spacer(Modifier.width(12.dp))
            Column(Modifier.weight(1f)) {
                Text("At the PC", fontWeight = FontWeight.SemiBold)
                Note(if (app.locking != null) "One moment" else now.words())
            }
        }
        app.state?.part("lock")?.text("note")?.takeIf { it.isNotEmpty() }?.let { Spacer(Modifier.height(8.dp)); Note(it, color = c.hold) }
        Spacer(Modifier.height(12.dp))
        val press = { app.lock(now.toggled()) }
        if (now.any) OutlinedButton(press, Modifier.fillMaxWidth().height(50.dp), enabled = app.locking == null, shape = RoundedCornerShape(12.dp)) { Text(if (now.both) "Unlock both" else "Unlock", color = c.ink, fontWeight = FontWeight.SemiBold) }
        else Button(press, Modifier.fillMaxWidth().height(50.dp), enabled = app.locking == null, shape = RoundedCornerShape(12.dp)) { Text("Lock display, keyboard and mouse", fontWeight = FontWeight.SemiBold, textAlign = TextAlign.Center) }
        if (!open) TextButton({ open = true }, Modifier.align(Alignment.CenterHorizontally)) { Text("Only one of them", color = c.ink2) }
        else {
            Spacer(Modifier.height(12.dp))
            Choice("Display", "Blurred at the PC. Here you see it clearly.", shown.display) { app.lock(shown.copy(display = it)) }
            Spacer(Modifier.height(10.dp))
            Choice("Keyboard and mouse", "They do nothing at the PC. This phone works on.", shown.input) { app.lock(shown.copy(input = it)) }
            Spacer(Modifier.height(10.dp))
            Note("Without the phone, a sign-in to Windows at the PC ends both.")
        }
    }
}

private fun asks(s: JsonObject?) = s?.text("asks").orEmpty().isNotEmpty()
/** What answers a question, in the language that was spoken last. */
private fun sayIt(app: App) = Tongue.name(app.store.tongue)!!.code.let { "Say “${Tongue.word("now", it)}” or “${Tongue.word("no", it)}”" }

@Composable
private fun Question(q: JsonObject, app: App, done: () -> Unit) {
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
            Button({ given = true; done(); app.answer(id, true) }, Modifier.weight(1f).height(50.dp), enabled = !given, shape = RoundedCornerShape(12.dp)) { Text("Do it now", fontWeight = FontWeight.SemiBold) }
            OutlinedButton({ given = true; done(); app.answer(id, false) }, Modifier.weight(1f).height(50.dp), enabled = !given, shape = RoundedCornerShape(12.dp)) { Text("No", color = c.ink) }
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
            Text(if (!ended) s.text("line") else if (task.on("landed")) Tongue.say("Done.", s.text("lang")).trimEnd('.', '।') else Tongue.say("Not done.", s.text("lang")).trimEnd('.', '।'), color = if (!ended) c.accentText else if (task.on("landed")) c.landed else c.cutaway, fontSize = 14.sp, fontWeight = FontWeight.SemiBold, modifier = Modifier.widthIn(max = 150.dp), textAlign = TextAlign.End)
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
private fun Ideas(app: App, here: Boolean, left: String, live: () -> Unit, pick: (String) -> Unit) {
    val c = LocalPaint.current
    Spacer(Modifier.height(4.dp))
    Text("What should your PC do?", fontSize = 22.sp, fontWeight = FontWeight.SemiBold)
    Note("Tap the microphone and say it in your language: the answer comes in the same one. For example: “Open Chrome and search for trains to Madurai”.")
    OutlinedButton(live, Modifier.fillMaxWidth().height(50.dp), enabled = here, shape = RoundedCornerShape(12.dp)) {
        Icon(painterResource(R.drawable.screen), null, Modifier.size(20.dp), tint = if (here) c.accentText else c.ink2)
        Spacer(Modifier.width(10.dp))
        Text(if (app.store.agent && app.agent.names.isNotEmpty()) "Talk with ${app.agent.name} and see it" else "Go live: see it and talk", color = if (here) c.ink else c.ink2)
    }
    if (left.isNotEmpty()) Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(12.dp)).background(c.raised).clickable { pick("continue the task") }.padding(14.dp)) { Column { Note("Go on with"); Text(left) } }
    val recent = app.store.recent
    if (recent.isNotEmpty()) Note("Again")
    for (t in recent.ifEmpty { listOf("What is on the screen?", "Pause the music", "Volume 40", "Battery") })
        Text(t, Modifier.fillMaxWidth().clip(RoundedCornerShape(12.dp)).background(c.raised).clickable { pick(t) }.padding(14.dp), maxLines = 2, overflow = TextOverflow.Ellipsis)
}

/** The live page: the screen of the PC, and a conversation about what happens there. */
@Composable
private fun Live(app: App, close: () -> Unit) {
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
    fun send() {
        val t = text.trim()
        if (t.isEmpty() || !here) return
        text = ""
        // What happens now is on the screen of the PC, and that needs the room.
        focus.clearFocus()
        keyboard?.hide()
        app.problem = null
        refused = false
        if (agent && question != null) app.reply(question.text("id"), t) else if (agent) { begun = true; a.write(t) } else talk.write(t)
    }

    var locks by rememberSaveable { mutableStateOf(false) }
    var closer by remember { mutableStateOf(false) }
    val picture = @Composable { m: Modifier -> Monitor(app, busy, m) { closer = it } }
    val head = @Composable {
        Row(Modifier.fillMaxWidth().padding(start = 20.dp, end = 8.dp, top = 6.dp, bottom = 6.dp), verticalAlignment = Alignment.CenterVertically) {
            Column(Modifier.weight(1f)) {
                Text(app.pc?.name.orEmpty(), fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis)
                Row(verticalAlignment = Alignment.CenterVertically) {
                    val live = here && app.film.now && app.pictureProblem == null
                    Box(Modifier.size(8.dp).clip(CircleShape).background(if (live) c.landed else c.hold))
                    Spacer(Modifier.width(7.dp))
                    Note(if (!here) "Connecting" else if (s?.on("live") != true) "Every few seconds" else if (live) "Live" else if (app.film.old) "The last picture. The new one is coming" else "Waiting for the picture")
                }
            }
            IconButton({ talks = !talks; app.store.talk = talks; if (!talks) { Talk.drop(); if (a.on) a.quiet() } }) { Icon(painterResource(if (talks) R.drawable.sound else R.drawable.silent), if (talks) "Talking is on" else "Talking is off", tint = if (talks) c.ink else c.ink2) }
            IconButton({ locks = true }, enabled = here) { Icon(painterResource(if (app.locks?.any == true) R.drawable.lock else R.drawable.lock_open), if (app.locks?.any == true) "The PC is locked for others" else "Lock the PC for others", tint = if (!here) c.edge else if (app.locks?.any == true) c.landed else c.ink) }
            IconButton({ leave() }) { Icon(painterResource(R.drawable.close), "Close", tint = c.ink) }
        }
    }
    val words = @Composable {
        val problem = app.problem ?: s?.text("note")?.takeIf { it.isNotEmpty() } ?: if (here && s?.on("live") != true) "For a moving picture, update Freefall on the PC to version 0.7.0."
            else if (here && !writes) "To write here, too, update Freefall on the PC to version 0.11.0."
            else if (!here || !wants || agent) null else if (s?.part("talk") == null) "To talk with a Live model here, such as Gemini Live, update Freefall on the PC to version 0.9.0." else "To talk with a Live model here, add a key from Google (Gemini) or OpenAI on the PC, in Settings > Models."
        if (problem != null) Note(problem, color = c.hold)
        if (question != null) Question(question, app) {}
        if (agent) {
            if (a.you.isNotEmpty()) Text(a.you, color = c.ink2, fontSize = 16.sp, lineHeight = 22.sp, maxLines = 4, overflow = TextOverflow.Ellipsis)
            if (a.it.isNotEmpty() && question == null) SelectionContainer { Text(a.it, fontSize = 18.sp, lineHeight = 26.sp) }
            if (question == null) (s?.part("talk")?.part("step"))?.let { Step(it, true) }
            (a.note ?: (if (a.weak) "The connection is weak: part of what you say does not arrive. You can also type." else null) ?: Talk.trouble)?.let { Note(it, color = c.hold) }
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
                task?.on("ended") == true -> Text(if (task.on("landed")) Tongue.say("Done.", s?.text("lang").orEmpty()) else task.text("problem").ifEmpty { Tongue.say("That did not work.", s?.text("lang").orEmpty()) }, color = if (task.on("landed")) c.landed else c.cutaway)
            }
            (talk.note ?: Talk.trouble)?.let { Note(it, color = c.hold) }
        }
        if (refused) Note("Freefall may not use the microphone. Allow it in the settings of Android.", color = c.cutaway)
    }
    val foot = @Composable {
        Column(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 10.dp), horizontalAlignment = Alignment.CenterHorizontally) {
            if (writes) TextBar(text, { text = it }, if (question != null || (!agent && asks(s))) "Your answer" else "Or type it", 3) { send() }
            // With the keyboard open the microphone goes on, but the room belongs to the picture.
            if (typing && writes) return@Column
            if (writes) Spacer(Modifier.height(10.dp))
            if (agent) Note(when {
                !a.on -> "Tap to talk with ${a.name}"
                !here -> "Connecting"
                question?.on("hands") == true -> "Tap your answer"
                question != null -> sayIt(app)
                !a.live -> "Starting ${a.name}"
                a.speaking -> "Talk or tap to interrupt"
                a.silent -> "Type here. Tap to talk, too"
                a.muted -> "It does not hear you. Tap to go on"
                else -> if (writes) "Just talk, or type" else "Just talk"
            }, align = TextAlign.Center) else Note(when {
                Talk.speaking -> "Tap to interrupt"
                !talk.on -> "Tap to talk"
                !here -> "Connecting"
                question != null -> sayIt(app)
                asks(s) -> "Say your answer"
                busy -> "Say “stop”, or what comes next"
                else -> if (writes) "Just talk, or type" else "Just talk"
            }, align = TextAlign.Center)
            Spacer(Modifier.height(8.dp))
            Box(Modifier.fillMaxWidth()) {
                val size by animateFloatAsState(1f + (if (agent) a.level * 0.18f else if (talk.listening) talk.level * 0.18f else 0f), label = "level")
                val open = if (agent) a.on && !a.muted && !a.silent else talk.on
                val loud = if (agent) a.speaking else Talk.speaking
                Box(Modifier.align(Alignment.Center).scale(size).size(72.dp).clip(CircleShape).background(if (open) c.accent else c.raised).border(1.dp, if (open) c.accent else c.edge, CircleShape).clickable { if (agent && a.on && a.speaking) a.quiet() else if (!may()) request() else if (!agent) talk.touch() else if (!a.on || a.silent) a.start() else a.mute(!a.muted) }
                    .semantics { contentDescription = if (loud) "Interrupt" else if (!open) "Talk" else if (agent) "Close the microphone" else "Pause the conversation" }, Alignment.Center) {
                    Icon(painterResource(if (loud) R.drawable.sound else if (agent && (a.muted || a.on && a.silent)) R.drawable.mic_off else R.drawable.mic), null, Modifier.size(32.dp), tint = if (open) Color.White else c.ink)
                }
                if (agent && a.on) OutlinedButton({ a.end() }, Modifier.align(Alignment.CenterStart), shape = RoundedCornerShape(12.dp), contentPadding = PaddingValues(horizontal = 16.dp)) { Text("End", color = c.ink) }
                if (busy) Button({ app.stop() }, Modifier.align(Alignment.CenterEnd), colors = ButtonDefaults.buttonColors(containerColor = c.cutaway, contentColor = if (isSystemInDarkTheme()) Color.Black else Color.White), shape = RoundedCornerShape(12.dp), contentPadding = PaddingValues(horizontal = 14.dp)) { Text("Stop") }
            }
        }
    }

    if (locks) LockSheet(app) { locks = false }
    Surface(Modifier.fillMaxSize(), color = c.surface) {
        BoxWithConstraints(Modifier.fillMaxSize().safeDrawingPadding()) {
            val (wide, tall) = maxWidth to maxHeight
            // Not by the room that is left: the keyboard makes a phone wider than it is high, and with another page the text would be gone.
            val lies = LocalConfiguration.current.let { it.screenWidthDp > it.screenHeightDp }
            val small = typing && tall < 380.dp
            if (lies) Row(Modifier.fillMaxSize()) {
                picture(Modifier.weight(1f).fillMaxHeight())
                Column(Modifier.width(280.dp).fillMaxHeight()) {
                    if (!small) head()
                    Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(horizontal = 16.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) { words() }
                    foot()
                }
            } else Column(Modifier.fillMaxSize()) {
                if (!small) head()
                // As high as the screen of the PC needs, and more for a closer look.
                val image = app.film.image
                val flat = wide * (if (image == null) 0.5625f else image.height / image.width.toFloat())
                val high by animateDpAsState(if (closer) maxOf(flat, tall * 0.5f) else minOf(flat, tall * 0.5f), label = "picture")
                picture(Modifier.fillMaxWidth().height(high))
                Column(Modifier.fillMaxWidth().weight(1f).verticalScroll(rememberScrollState()).padding(16.dp).animateContentSize(), verticalArrangement = Arrangement.spacedBy(10.dp)) { words() }
                HorizontalDivider(color = c.edge)
                foot()
            }
        }
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun LockSheet(app: App, close: () -> Unit) = ModalBottomSheet(close, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = LocalPaint.current.surface) {
    Column(Modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(start = 16.dp, end = 16.dp, bottom = 28.dp)) { LockCard(app); app.problem?.let { Spacer(Modifier.height(10.dp)); Note(it, color = LocalPaint.current.cutaway) } }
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
    Box(modifier.clipToBounds().background(Color(0xFF0B0C0F)).onSizeChanged { room = it; at = hold(at, zoom) }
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
                drawCircle(Color.White, 6.dp.toPx(), o)
                drawCircle(c.accent, 4.5.dp.toPx(), o)
            }
        }
        if (!film.now && app.pictureProblem == null) CircularProgressIndicator(color = c.accent)
        app.pictureProblem?.let { Text(it, Modifier.align(if (image == null) Alignment.Center else Alignment.BottomCenter).padding(16.dp).clip(RoundedCornerShape(8.dp)).background(Color(0xE60B0C0F)).padding(10.dp), color = Color.White, fontSize = 14.sp, lineHeight = 20.sp, textAlign = TextAlign.Center) }
    }
}

@Composable
private fun Settings(app: App, speaks: List<String>, speak: (List<String>) -> Unit, talks: Boolean, talk: (Boolean) -> Unit, close: () -> Unit) {
    val c = LocalPaint.current
    var sure by remember { mutableStateOf(false) }
    Column(Modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(start = 20.dp, end = 20.dp, bottom = 28.dp), verticalArrangement = Arrangement.spacedBy(16.dp)) {
        Text("Settings", fontSize = 22.sp, fontWeight = FontWeight.SemiBold)
        Text("I speak", fontWeight = FontWeight.SemiBold)
        var every by remember { mutableStateOf(false) }
        // What is ticked now keeps its place while the list is open.
        val first = remember { (speaks + listOf("en", "ta", "hi")).distinct() }
        for (n in if (every) Tongue.names.sortedBy { x -> first.indexOf(x.code).let { if (it < 0) 99 else it } } else Tongue.names.filter { it.code in first }.sortedBy { first.indexOf(it.code) }) {
            val on = n.code in speaks
            val may = if (on) speaks.size > 1 else speaks.size < 3
            Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(10.dp)).toggleable(on, may, Role.Checkbox) { speak(if (it) speaks + n.code else speaks - n.code) }.heightIn(min = 48.dp), verticalAlignment = Alignment.CenterVertically) {
                Checkbox(on, null, Modifier.padding(horizontal = 12.dp), enabled = may); Text(if (n.english == n.own || n.code == "en") n.english else "${n.english} · ${n.own}", color = if (may || on) c.ink else c.ink2)
            }
        }
        if (!every) TextButton({ every = true }) { Text("More languages", color = c.accentText) }
        Note("${if (Voice.many) "Up to three, understood at the same time. " else ""}Freefall answers in the language you speak. The phone's own speech service writes down what you say; with Google's, that can happen at Google.")
        HorizontalDivider(color = c.edge)
        Choice("Freefall talks to you", "On this phone, in your language: answers, questions and what became of a request.", talks, true) { app.store.talk = it; talk(it); if (!it) Talk.drop() }
        if (talks) {
            var typed by remember { mutableStateOf(app.store.talkTyped) }
            var listens by remember { mutableStateOf(app.store.listens) }
            var away by remember { mutableStateOf(app.store.talkAway) }
            var accent by remember { mutableStateOf(app.store.accent) }
            var speed by remember { mutableFloatStateOf(app.store.speed) }
            Choice("Also when I type", null, typed) { typed = it; app.store.talkTyped = it }
            Choice("Listen after a question", "When you spoke, the microphone opens by itself for your answer, for a few seconds.", listens) { listens = it; app.store.listens = it }
            Choice("Out loud when the app is closed", "Off: then only with headphones.", away) { away = it; app.store.talkAway = it }
            Pick("English", listOf("Indian" to "IN", "American" to "US", "British" to "GB"), accent) { accent = it; app.store.accent = it }
            Pick("Speed", listOf("Slow" to 0.8f, "Normal" to 1f, "Fast" to 1.25f), speed) { speed = it; app.store.speed = it }
            OutlinedButton({ Talk.say(app, Tongue.say("This is how I talk to you.", app.store.tongue), lang = app.store.tongue) }, shape = RoundedCornerShape(10.dp)) { Text("Try it", color = c.ink) }
            Talk.trouble?.let { Note(it, color = c.cutaway) }
        }
        HorizontalDivider(color = c.edge)
        HeySettings(app)
        HorizontalDivider(color = c.edge)
        var agent by remember { mutableStateOf(app.store.agent) }
        val names = app.agent.names
        Choice("Live agent", when {
            names.isNotEmpty() -> "On the live page ${app.agent.name} listens, answers and works, as on the PC. Your voice goes through the PC to ${app.agent.company}. Off: the phone itself understands commands and requests."
            app.state?.part("talk") != null -> "Needs a key from Google (Gemini) or OpenAI on the PC, in Settings > Models."
            else -> "Gemini Live or OpenAI Realtime on the live page, with Freefall 0.9.0 or newer on the PC."
        }, agent, true) { agent = it; app.store.agent = it }
        if (agent && names.size > 1) Pick("Talk with", names.map { it to it }, app.agent.name) { app.agent(it) }
        HorizontalDivider(color = c.edge)
        Text("Connected to ${app.pc?.name}", fontWeight = FontWeight.SemiBold)
        Note("Encrypted from this phone to the PC. The relay in between (${RelayAddress.all(app.pc?.relays).joinToString { it.host }}) sees that something is sent, never what.")
        OutlinedButton({ if (!sure) sure = true else { app.leave(); close() } }, shape = RoundedCornerShape(10.dp)) { Text(if (sure) "Really disconnect?" else "Disconnect this phone", color = c.cutaway) }
        HorizontalDivider(color = c.edge)
        Text("Freefall for Android ${BuildConfig.VERSION_NAME}", fontWeight = FontWeight.SemiBold)
        Note(if (Newer.looking) "Asking GitHub…" else Newer.said ?: "GitHub is asked for a newer version only when you press this. Nothing about you is sent.")
        val browser = LocalContext.current
        val newer = Newer.found
        OutlinedButton({
            if (newer == null) Newer.look(BuildConfig.VERSION_NAME)
            else try { browser.startActivity(Intent(Intent.ACTION_VIEW, android.net.Uri.parse(newer.file))) } catch (_: ActivityNotFoundException) { }
        }, enabled = !Newer.looking, shape = RoundedCornerShape(10.dp)) { Text(if (newer == null) "Look for a new version" else "Download ${newer.version}", color = c.ink) }
    }
}

/** Calling it by name, and the assistant button of the phone. */
@Composable
private fun HeySettings(app: App) {
    val c = LocalPaint.current
    val context = LocalContext.current
    var hey by remember { mutableStateOf(app.store.hey) }
    var away by remember { mutableStateOf(app.store.heyAway) }
    var locked by remember { mutableStateOf(app.store.heyLocked) }
    var problem by remember { mutableStateOf<String?>(null) }
    // Stopped in the notification
    LaunchedEffect(Calls.up) { away = app.store.heyAway }
    fun set(on: Boolean) { hey = on; app.store.hey = on; Calls.look(app); Hey.look(app) }
    val microphone = rememberLauncherForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) { all -> if (all[Manifest.permission.RECORD_AUDIO] == true || Hey.may(context)) set(true) else problem = "Freefall may not use the microphone. Allow it in the settings of Android." }
    Choice("Hey Freefall", "Say the name, then what you want. The name is heard on this phone; nothing is sent for that.", hey, true) {
        problem = null
        if (!it) set(false) else if (Hey.may(context)) set(true)
        else microphone.launch(if (Build.VERSION.SDK_INT >= 33) arrayOf(Manifest.permission.RECORD_AUDIO, Manifest.permission.POST_NOTIFICATIONS) else arrayOf(Manifest.permission.RECORD_AUDIO))
    }
    problem?.let { Note(it, color = c.cutaway) }
    if (hey) {
        Choice("Also when the app is closed", "The microphone stays open, and a notification shows it. This needs more battery.", away) { away = it; app.store.heyAway = it; Calls.look(app) }
        if (away) Choice("Also when the phone is locked", "Then anyone near the phone can ask your PC for something. What is risky still needs a “do it now”.", locked) { locked = it; app.store.heyLocked = it }
    }
    Text("Assistant button")
    Note("Choose Freefall as the digital assistant of this phone. Then the power button or the home button, held, opens it, and it listens at once.")
    OutlinedButton({
        val go = listOf(android.provider.Settings.ACTION_VOICE_INPUT_SETTINGS, android.provider.Settings.ACTION_MANAGE_DEFAULT_APPS_SETTINGS)
        if (go.none { a -> try { context.startActivity(Intent(a)); true } catch (_: ActivityNotFoundException) { false } }) problem = "Look in the settings of Android for “Digital assistant app”."
    }, shape = RoundedCornerShape(10.dp)) { Text("Choose the assistant", color = c.ink) }
}

@Composable
private fun Choice(title: String, note: String?, on: Boolean, strong: Boolean = false, set: (Boolean) -> Unit) =
    Row(Modifier.fillMaxWidth().toggleable(on, role = Role.Switch, onValueChange = set), verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f).padding(end = 12.dp)) { Text(title, fontWeight = if (strong) FontWeight.SemiBold else FontWeight.Normal); if (note != null) Note(note) }
        Switch(on, null)
    }

@Composable
private fun <T> Pick(title: String, all: List<Pair<String, T>>, now: T, set: (T) -> Unit) {
    val c = LocalPaint.current
    Column {
        Text(title)
        Spacer(Modifier.height(8.dp))
        Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(10.dp)).border(1.dp, c.edge, RoundedCornerShape(10.dp))) {
            for ((label, value) in all) Text(label, Modifier.weight(1f).selectable(value == now, role = Role.RadioButton) { set(value) }.background(if (value == now) c.raised else Color.Transparent).padding(vertical = 12.dp),
                color = if (value == now) c.ink else c.ink2, fontSize = 14.sp, fontWeight = if (value == now) FontWeight.SemiBold else FontWeight.Normal, textAlign = TextAlign.Center)
        }
    }
}
