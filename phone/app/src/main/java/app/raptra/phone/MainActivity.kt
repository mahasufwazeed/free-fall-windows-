package app.raptra.phone

import android.Manifest
import android.content.ClipboardManager
import android.content.Intent
import android.content.pm.PackageManager
import android.media.AudioManager
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.os.SystemClock
import androidx.activity.ComponentActivity
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.animation.animateContentSize
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Icon
import androidx.compose.material3.LocalTextStyle
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.Typography
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.focus.onFocusChanged
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.layout.onPlaced
import androidx.compose.ui.layout.positionInParent
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.content.ContextCompat
import androidx.core.content.IntentCompat
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LifecycleEventEffect
import kotlinx.coroutines.delay
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject

class MainActivity : ComponentActivity() {
    override fun onNewIntent(intent: Intent) { super.onNewIntent(intent); asked(intent) }
    /** The assistant button of the phone, or that of a headset: it listens at once. */
    private fun asked(i: Intent?) {
        if (i?.action == Intent.ACTION_ASSIST || i?.action == Intent.ACTION_VOICE_COMMAND) Hey.pressed++
        if (i?.action == Intent.ACTION_SEND || i?.action == Intent.ACTION_SEND_MULTIPLE) shared(i)
    }
    /** From the Share menu of another app. Nothing happens on the PC before the user says what to do with it. */
    private fun shared(i: Intent) {
        val app = application as App
        if (app.pc == null) { app.joinProblem = "Link a PC first. Then share it again."; return }
        val all = if (i.action == Intent.ACTION_SEND) listOfNotNull(IntentCompat.getParcelableExtra(i, Intent.EXTRA_STREAM, Uri::class.java)) else IntentCompat.getParcelableArrayListExtra(i, Intent.EXTRA_STREAM, Uri::class.java).orEmpty()
        val words = i.getCharSequenceExtra(Intent.EXTRA_TEXT)?.toString()?.trim().orEmpty()
        app.luggage.add(all)
        if (words.isNotEmpty() && all.isEmpty()) app.draft = words.take(4000)
    }

    override fun onCreate(b: Bundle?) {
        super.onCreate(b)
        enableEdgeToEdge()
        volumeControlStream = AudioManager.STREAM_MUSIC // the volume keys are for the voice, also between two sentences
        val app = application as App
        // Not again when it only comes back from the list of recent apps.
        if (b == null && intent.flags and Intent.FLAG_ACTIVITY_LAUNCHED_FROM_HISTORY == 0) asked(intent)
        setContent {
            val dark = isSystemInDarkTheme()
            val c = if (dark) Dark else Light
            val scheme = (if (dark) darkColorScheme() else lightColorScheme()).copy(primary = c.fill, onPrimary = c.onFill, background = c.surface, surface = c.surface, onSurface = c.ink, onBackground = c.ink, surfaceContainerHigh = c.raised, onSurfaceVariant = c.ink2, outline = c.ink2)
            CompositionLocalProvider(LocalPaint provides c) {
                MaterialTheme(scheme, typography = Typography(bodyLarge = TextStyle(fontSize = 16.sp, lineHeight = 23.sp))) {
                    Surface(Modifier.fillMaxSize(), color = c.surface) { if (app.pc == null) Connect(app) else Remote(app) }
                }
            }
        }
    }
}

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
        if (yes) scanning = true else { typing = true; app.joinProblem = "Raptra may not use the camera. Allow it in the settings of the phone, or paste the code instead." }
    }
    if (scanning) {
        Scan({ scanning = false; app.join(it) }, { scanning = false; typing = true; app.joinProblem = it }) { scanning = false }
        return
    }
    Column(Modifier.fillMaxSize().safeDrawingPadding().imePadding()) { Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(horizontal = 24.dp, vertical = 20.dp)) {
        val joining = app.joining
        if (joining != null) {
            Row(verticalAlignment = Alignment.CenterVertically) { Raptor(30.dp); Spacer(Modifier.width(12.dp)); Wordmark(15.dp) }
            Spacer(Modifier.height(72.dp))
            val d = app.digits
            Raptor(96.dp, if (d == null) Mood.Thinking else Mood.Waiting)
            Spacer(Modifier.height(24.dp))
            Title(if (d == null) "Looking for ${joining.name}" else "Allow it on ${joining.name}", 28.sp)
            Spacer(Modifier.height(18.dp))
            if (d == null) Hunt(40.dp) else {
                Row(Modifier.clearAndSetSemantics { contentDescription = "Digits $d" }, Arrangement.spacedBy(10.dp)) {
                    for (x in d) Box(Modifier.weight(1f).widthIn(max = 72.dp).height(76.dp).clip(Medium).background(c.raised).border(1.5.dp, c.wait, Medium), Alignment.Center) { Title(x.toString(), 40.sp) }
                }
                Spacer(Modifier.height(16.dp))
                Note("The PC must show the same four digits. Then choose “Allow” there.")
            }
            app.joinProblem?.let { Spacer(Modifier.height(16.dp)); Note(it, color = c.bad) }
            Spacer(Modifier.height(28.dp))
            Act("Cancel", { app.cancel() })
            return@Column
        }
        Spacer(Modifier.height(8.dp))
        Row(verticalAlignment = Alignment.CenterVertically) {
            Raptor(84.dp)
            Spacer(Modifier.width(18.dp))
            Column { Wordmark(26.dp); Spacer(Modifier.height(8.dp)); Text("Sees. Dives. Strikes.", color = c.accentText, fontFamily = Narrow, fontWeight = FontWeight.Bold, fontSize = 17.sp) }
        }
        Spacer(Modifier.height(24.dp))
        Text("Give the order here, and Raptra strikes on your PC, wherever you are. Anything risky waits for your yes on this phone.", color = c.ink2, fontSize = 16.sp, lineHeight = 23.sp)
        Spacer(Modifier.height(22.dp))
        Part("Link your PC")
        Spacer(Modifier.height(12.dp))
        for ((n, t) in listOf("1" to "Open Raptra on the PC", "2" to "Settings, Phone, “Connect a phone”", "3" to "Scan the code that appears")) Row(Modifier.padding(vertical = 5.dp), verticalAlignment = Alignment.CenterVertically) {
            Box(Modifier.size(28.dp), Alignment.Center) { Diamond(c.pulse, false, 28.dp); Text(n, color = c.accentText, fontFamily = Narrow, fontWeight = FontWeight.Bold, fontSize = 14.sp) }
            Spacer(Modifier.width(12.dp))
            Text(t)
        }
    }
    // Always in sight, however small the phone is.
    if (app.joining == null) Column(Modifier.fillMaxWidth().padding(start = 24.dp, end = 24.dp, top = 10.dp, bottom = 12.dp)) {
        app.joinProblem?.let { Note(it, color = c.bad); Spacer(Modifier.height(12.dp)) }
        Act("Scan the code", {
            focus.clearFocus(); app.joinProblem = null
            if (ContextCompat.checkSelfPermission(context, Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED) scanning = true else camera.launch(Manifest.permission.CAMERA)
        }, Modifier.fillMaxWidth(), main = true, high = 56.dp)
        Spacer(Modifier.height(6.dp))
        if (!typing) Say("Paste the code instead", { typing = true }, Modifier.fillMaxWidth(), c.ink2)
        else {
            Spacer(Modifier.height(6.dp))
            Field(typed, { typed = it }, "raptra://pair…", Modifier.fillMaxWidth(), about = "Code", options = KeyboardOptions(imeAction = ImeAction.Go), actions = KeyboardActions(onGo = { join() }))
            Spacer(Modifier.height(10.dp))
            Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                Act("Paste", { context.getSystemService(ClipboardManager::class.java).primaryClip?.getItemAt(0)?.coerceToText(context)?.let { typed = it.toString() } }, Modifier.weight(1f))
                Act("Connect", { join() }, Modifier.weight(1f), main = true, enabled = typed.isNotBlank())
            }
        }
    } }
}

// The remote control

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
    // “Hey Raptra”: not on the live page, where it listens anyway.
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
    val microphone = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { ok -> if (ok) voice.start(app.store.tags) else voice.problem = "Raptra may not use the microphone. Allow it in the settings of Android, or type instead." }
    fun mayNotify() { if (Build.VERSION.SDK_INT >= 33 && ContextCompat.checkSelfPermission(context, Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED) notify.launch(Manifest.permission.POST_NOTIFICATIONS) }
    val assistant = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { ok -> if (ok) voice.start(app.store.tags, true) else voice.problem = "Raptra may not use the microphone. Allow it in the settings of Android, or type instead." }
    LaunchedEffect(Hey.pressed) {
        if (Hey.pressed == 0) return@LaunchedEffect
        Hey.pressed = 0
        if (looking) return@LaunchedEffect // there it listens already
        Hey.called = true
        Talk.quiet()
        settings = false
        if (Hey.may(context)) voice.start(app.store.tags, true) else assistant.launch(Manifest.permission.RECORD_AUDIO)
    }
    var adding by rememberSaveable { mutableStateOf(false) }
    LaunchedEffect(app.draft, looking) { if (!looking) app.draft?.let { text = it; app.draft = null; voice.cancel() } }
    val along = app.luggage.picked.isNotEmpty() && app.state?.part("question") == null
    fun send() { if (text.isBlank() && !along || app.luggage.picked.isNotEmpty() && !Sort.small(text.trim()) && app.luggage.stuck()) return; Hey.called = false; app.ask(text, false); text = ""; check = false; adding = false; focus.clearFocus(); mayNotify() }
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

    val task = s?.part("task")
    val answer = s?.text("answer").orEmpty()
    val asks = s?.text("asks").orEmpty()
    val mood = when {
        voice.on -> Mood.Listening
        !here || asked || s?.on("locked") == true || s?.on("ready") == false -> Mood.Waiting
        busy || app.sending != null -> Mood.Working
        task?.on("ended") == true -> if (task.on("landed")) Mood.Done else Mood.Trouble
        else -> Mood.Ready
    }
    var sealing by rememberSaveable { mutableStateOf(false) }
    val lies = LocalConfiguration.current.let { it.screenWidthDp > it.screenHeightDp }
    val typing = WindowInsets.ime.getBottom(LocalDensity.current) > 0
    val head = @Composable {
        Row(Modifier.fillMaxWidth().padding(start = 16.dp, end = 8.dp, top = 8.dp, bottom = 8.dp), verticalAlignment = Alignment.CenterVertically) {
            Raptor(42.dp, mood)
            Spacer(Modifier.width(14.dp))
            Column(Modifier.weight(1f)) {
                Title(pc.name, 20.sp, lines = 1)
                Note(when {
                    app.line == Link.Line.NoNet -> "No connection"
                    app.line == Link.Line.Silent -> "Not there right now"
                    !here -> "Finding it"
                    s?.on("locked") == true -> "Linked. The PC is locked"
                    s?.on("ready") == false -> "Linked. Raptra is starting there"
                    else -> "Linked · ${stance(s?.text("mode"))}"
                }, lines = 2)
            }
            Key(if (talks) R.drawable.sound else R.drawable.silent, if (talks) "Talking is on" else "Talking is off", { talks = !talks; app.store.talk = talks; if (!talks) Talk.drop() }, tint = if (talks) c.ink else c.ink2)
            Key(R.drawable.more, "Settings", { settings = true })
        }
        Box(Modifier.fillMaxWidth().height(1.dp).background(c.edge))
    }
    val page = rememberScrollState()
    val stage = @Composable { place: Modifier ->
        // What became of an order comes into sight by itself: on a small phone it is below the plates.
        var stream by remember { mutableIntStateOf(0) }
        val news = app.sending?.second ?: task?.text("id")
        var seen by rememberSaveable { mutableStateOf(news) }
        LaunchedEffect(news) { if (news != null && news != seen && question == null && (app.sending != null || busy)) { delay(120); page.animateScrollTo((stream - 24).coerceAtLeast(0)) }; seen = news }
        LaunchedEffect(question?.text("id")) { if (question != null) page.animateScrollTo(0) }
        Column(place.verticalScroll(page).padding(horizontal = 16.dp, vertical = 14.dp).animateContentSize(), verticalArrangement = Arrangement.spacedBy(14.dp)) {
            app.problem?.let { Card(spark = c.bad) { Note(it, color = c.ink) } }
            Away(app)
            s?.text("note")?.takeIf { it.isNotEmpty() }?.let { Card(spark = c.wait) { Note(it, color = c.ink) } }
            // Somebody waits for the answer: nothing stands above it.
            if (question != null) Question(question, app) { voice.cancel() }
            BellCards(app)
            Arrivals(app)
            // On top, also before the PC is there: nothing may push them away under a finger that aims at one.
            Row(Modifier.height(IntrinsicSize.Min), Arrangement.spacedBy(12.dp)) {
                Tile(R.drawable.screen, "Live view", if (app.store.agent && app.agent.names.isNotEmpty()) "With ${app.agent.name}" else "See it and talk", "Live: see the PC and talk", here, false, Modifier.weight(1f).fillMaxHeight()) { voice.cancel(); looking = true }
                Seal(app, here, Modifier.weight(1f).fillMaxHeight()) { sealing = true }
            }
            val opens = s?.on("apps") == true
            if (opens || app.shortcuts.chosen.isNotEmpty()) ShortcutCard(app) else if (here) Note("To open apps of the PC from here, update Raptra on the PC.")
            Spacer(Modifier.onPlaced { stream = it.positionInParent().y.toInt() })
            WatchCard(app)
            Travelling(app)
            if ((s?.number("waits") ?: 0.0) > 0 && app.luggage.bundle == null && app.luggage.picked.isEmpty() && app.sending == null) Card(spark = c.wait) { Note("${pc.name} waits for files that were on their way when Raptra was closed here. Please choose them again.", color = c.ink); Say("Never mind", { app.never() }, Modifier.offset(x = (-10).dp), c.ink2) }
            if (app.luggage.bundle == null) app.sending?.let { (_, t) -> Card { Part("On its way to ${pc.name}"); Spacer(Modifier.height(8.dp)); Text(t) } }
            if (task != null) Task(s, task)
            if (asks.isNotEmpty()) Card(spark = c.wait) { Part("Raptra asks", color = c.wait, bar = c.wait); Spacer(Modifier.height(8.dp)); SelectionContainer { Text(asks) }; Spacer(Modifier.height(6.dp)); Note("Say or type your answer.") }
            else if (answer.isNotEmpty()) Card(spark = c.good) {
                Row {
                    SelectionContainer(Modifier.weight(1f)) { Text(answer, fontSize = 17.sp, lineHeight = 25.sp) }
                    // The finger gets its 48 dp, the text is not pushed around.
                    Key(R.drawable.sound, "Say it", { Talk.say(app, answer) }, Modifier.offset(x = 12.dp, y = (-12).dp), tint = c.ink2, sign = 20.dp)
                }
            }
            val trouble = s?.text("trouble").orEmpty()
            if (trouble.isNotEmpty() && trouble != task?.text("problem")) Card(spark = c.bad) { Note(trouble, color = c.ink) }
            if (task != null && !busy && question == null) Say("Clear", { app.clear() }, color = c.ink2)
            if (task == null && answer.isEmpty() && app.sending == null && app.luggage.bundle == null && question == null) Ideas(app, s?.text("left").orEmpty()) { app.ask(it, false, alone = true); mayNotify() }
        }
    }
    // The dock: words on the left, the voice on the right.
    val dock = @Composable {
        Column(Modifier.fillMaxWidth().background(c.sunken)) {
            Box(Modifier.fillMaxWidth().height(1.dp).background(c.edge))
            Column(Modifier.fillMaxWidth().padding(start = 14.dp, end = 14.dp, top = 12.dp, bottom = 8.dp)) {
                Packed(app, adding && !voice.on) { adding = false }
                val shown = voice.problem ?: if (check) "Is this right? Then send it." else Talk.trouble
                if (voice.on) {
                    Text(voice.words.ifEmpty { if (question != null) "Listening. ${sayIt(app)}." else if (asks(s)) "Listening for your answer" else "Listening" }, Modifier.fillMaxWidth().padding(bottom = 10.dp), color = if (voice.words.isEmpty()) c.ink2 else c.ink, fontSize = 18.sp, lineHeight = 25.sp, textAlign = TextAlign.Center, maxLines = 5)
                    Wings(voice.level, Mood.Listening, Modifier.fillMaxWidth().height(64.dp).clickable(role = Role.Button) { talk() }.semantics { contentDescription = "Done talking" }, 54.dp)
                    Row(Modifier.fillMaxWidth().padding(top = 6.dp), Arrangement.SpaceBetween, Alignment.CenterVertically) { Say("Cancel", { voice.cancel() }, color = c.ink2); Say("Send it", { talk() }) }
                } else {
                    if (shown != null) Note(shown, Modifier.fillMaxWidth().padding(bottom = 8.dp), color = if (voice.problem != null) c.bad else c.wait)
                    Row(verticalAlignment = Alignment.Bottom, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                        Plus(app, adding) { adding = it }
                        TextBar(text, { text = it }, if (asks(s) || question != null && app.luggage.picked.isNotEmpty()) "Your answer" else if (along) (if (app.luggage.picked.size > 1) "What to do with them?" else "What to do with it?") else if (busy) "Type" else if (Hey.on) "“Hey Raptra”, or type" else "Type an order", Modifier.weight(1f), can = along) { send() }
                        if (busy) Key(R.drawable.stop, "Stop", { app.stop() }, size = 56.dp, plate = c.bad, tint = if (c.dark) Color.Black else Color.White, sign = 26.dp)
                        Key(R.drawable.mic, "Talk", { talk() }, size = 56.dp, plate = c.fill, tint = c.onFill, sign = 28.dp)
                    }
                    Row(Modifier.fillMaxWidth().heightIn(min = 44.dp).padding(top = 4.dp), Arrangement.SpaceBetween, Alignment.CenterVertically) {
                        val names = speaks.mapNotNull { Tongue.name(it) }
                        // All of them are understood at the same time. Where the phone cannot do that, the user picks one.
                        if (Voice.many) Text(names.joinToString(" / ") { it.own }, Modifier.weight(1f, false).clip(Small).clickable { settings = true }.padding(horizontal = 6.dp, vertical = 10.dp).semantics { contentDescription = "Understands ${names.joinToString(", ") { it.english }}. Change" }, color = c.ink2, fontSize = 14.sp, maxLines = 2)
                        else FlowRow(Modifier.weight(1f, false)) {
                            for (n in names) {
                                val chosen = n.code == tongue
                                Text(n.own, Modifier.clip(Small).clickable { tongue = n.code; app.store.tongue = n.code }.background(if (chosen) c.raised else Color.Transparent).padding(horizontal = 12.dp, vertical = 10.dp).semantics { contentDescription = "Speak ${n.english}" }, color = if (chosen) c.ink else c.ink2, fontSize = 14.sp, fontWeight = if (chosen) FontWeight.SemiBold else FontWeight.Normal)
                            }
                        }
                        if (Talk.speaking) Say("Quiet", { Talk.quiet() })
                    }
                }
            }
        }
    }
    // The keyboard belongs to the field on this page. Another page over it would open half covered.
    LaunchedEffect(looking, settings, sealing) { if (looking || settings || sealing) focus.clearFocus() }
    // What lies under another page is not read aloud.
    val under = Modifier.fillMaxSize().safeDrawingPadding().imePadding().then(if (looking || settings || sealing) Modifier.clearAndSetSemantics {} else Modifier)
    // Held sideways, the page is on the left and everything to talk with on the right, as in the live view.
    if (lies) Row(under) {
        stage(Modifier.weight(1f).fillMaxHeight())
        Box(Modifier.fillMaxHeight().width(1.dp).background(c.edge))
        Column(Modifier.width(320.dp).fillMaxHeight()) { if (!typing) head(); Spacer(Modifier.weight(1f)); dock() }
    } else Column(under) { head(); stage(Modifier.weight(1f)); dock() }

    if (looking) Live(app) { looking = false }
    if (sealing) SealPage(app) { sealing = false }
    if (settings) Settings(app, speaks, { speaks = it; app.store.languages = it; tongue = app.store.tongue }, talks, { talks = it }) { settings = false }
}

/** How it works on the PC, by the names it has there. */
internal fun stance(mode: String?) = when (mode) { "DryRun", "Dry run" -> "Scout"; "Background" -> "Shadow"; "Drive" -> "Strike"; "Guide" -> "Coach"; else -> mode.orEmpty() }

/** A field with two cut corners. */
@Composable
internal fun Field(text: String, change: (String) -> Unit, hint: String, modifier: Modifier = Modifier, about: String? = null, lines: Int = 1, options: KeyboardOptions = KeyboardOptions.Default, actions: KeyboardActions = KeyboardActions.Default, after: (@Composable () -> Unit)? = null) {
    val c = LocalPaint.current
    var here by remember { mutableStateOf(false) }
    BasicTextField(text, change, modifier.onFocusChanged { here = it.isFocused }.then(if (about != null) Modifier.semantics { contentDescription = about } else Modifier), textStyle = LocalTextStyle.current.merge(TextStyle(color = c.ink, fontSize = 16.sp, lineHeight = 22.sp)), maxLines = lines, singleLine = lines == 1,
        keyboardOptions = options, keyboardActions = actions, cursorBrush = SolidColor(c.pulse), decorationBox = { inner ->
            Row(Modifier.heightIn(min = 56.dp).clip(Medium).background(c.raised).border(if (here) 1.5.dp else 1.dp, if (here) c.pulse else c.edge, Medium).padding(start = 14.dp, end = if (after == null) 14.dp else 4.dp), verticalAlignment = Alignment.CenterVertically) {
                Box(Modifier.weight(1f).padding(vertical = 10.dp)) { if (text.isEmpty()) Text(hint, color = c.ink2, fontSize = 16.sp, maxLines = 1, overflow = TextOverflow.Ellipsis); inner() }
                after?.invoke()
            }
        })
}

/** Enter sends. A pasted text may have lines. */
@Composable
internal fun TextBar(text: String, change: (String) -> Unit, hint: String, modifier: Modifier = Modifier, lines: Int = 5, can: Boolean = false, send: () -> Unit) {
    val c = LocalPaint.current
    Field(text, { if (it.endsWith("\n") && it.trim() == text.trim()) send() else change(it) }, hint, modifier, lines = lines, options = KeyboardOptions(imeAction = ImeAction.Send), actions = KeyboardActions(onSend = { send() }),
        after = if (text.isBlank() && !can) null else { { Key(R.drawable.send, "Send", send, tint = c.accentText) } })
}

/** One of the two large plates on the first page. */
@Composable
private fun Tile(icon: Int, title: String, note: String, about: String, enabled: Boolean, lit: Boolean, modifier: Modifier, more: (() -> Unit)? = null, does: () -> Unit) {
    val c = LocalPaint.current
    Box(modifier) {
        Column(Modifier.fillMaxSize().clip(Large).background(if (lit) c.chosen else c.sunken).border(1.dp, if (lit) c.good else c.edge, Large).clickable(enabled, role = Role.Button, onClick = does).semantics { contentDescription = about }.padding(start = 14.dp, end = 8.dp, top = 12.dp, bottom = 12.dp).alpha(if (enabled) 1f else 0.5f)) {
            Icon(painterResource(icon), null, Modifier.size(24.dp), tint = if (lit) c.good else c.accentText)
            Spacer(Modifier.height(8.dp))
            Title(title, 18.sp)
            Text(note, color = c.ink2, fontSize = 13.sp, lineHeight = 17.sp)
        }
        if (more != null) Key(R.drawable.more, "Only one of them", more, Modifier.align(Alignment.TopEnd).padding(end = 10.dp, top = 4.dp), tint = c.ink2, sign = 20.dp)
    }
}

/** One tap for both locks of the PC. */
@Composable
private fun Seal(app: App, here: Boolean, modifier: Modifier, more: () -> Unit) {
    val now = app.locks
    if (now == null) { Tile(R.drawable.lock_open, "Seal the PC", if (here) "Needs a newer Raptra on the PC" else "Display and keys", "Lock display, keyboard and mouse", false, false, modifier) {}; return }
    Tile(if (now.any) R.drawable.lock else R.drawable.lock_open, if (now.any) "Sealed" else "Seal the PC", if (app.locking != null) "One moment" else if (now.both) "Tap to open it" else if (now.display) "The display only" else if (now.input) "Keys and mouse only" else "Display and keys",
        if (now.both) "Unlock both" else if (now.any) "Unlock" else "Lock display, keyboard and mouse", app.locking == null, now.any, modifier, more) { app.lock(now.toggled()) }
}

@Composable
private fun SealPage(app: App, close: () -> Unit) = Page("Seal the PC", close) { Spacer(Modifier.height(16.dp)); LockCard(app); app.problem?.let { Spacer(Modifier.height(12.dp)); Note(it, color = LocalPaint.current.bad) } }

/** One button for both locks of the PC, and a latch for each. */
@Composable
internal fun LockCard(app: App) {
    val c = LocalPaint.current
    val now = app.locks
    if (now == null) { Card { Note("To lock the display, keyboard and mouse of the PC from here, update Raptra on the PC.") }; return }
    val shown = app.locking ?: now
    Card(spark = if (now.any) c.good else null) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Icon(painterResource(if (now.any) R.drawable.lock else R.drawable.lock_open), null, Modifier.size(28.dp), tint = if (now.any) c.good else c.ink2)
            Spacer(Modifier.width(14.dp))
            Column(Modifier.weight(1f)) { Title("At the PC", 18.sp); Note(if (app.locking != null) "One moment" else now.words()) }
        }
        app.state?.part("lock")?.text("note")?.takeIf { it.isNotEmpty() }?.let { Spacer(Modifier.height(8.dp)); Note(it, color = c.wait) }
        Spacer(Modifier.height(16.dp))
        Act(if (now.both) "Unlock both" else if (now.any) "Unlock" else "Lock display, keyboard and mouse", { app.lock(now.toggled()) }, Modifier.fillMaxWidth(), main = !now.any, enabled = app.locking == null, high = 54.dp)
        Spacer(Modifier.height(18.dp))
        Part("Only one of them")
        Spacer(Modifier.height(10.dp))
        Choice("Display", "Blurred at the PC. Here you see it clearly.", shown.display) { app.lock(shown.copy(display = it)) }
        Spacer(Modifier.height(10.dp))
        Choice("Keyboard and mouse", "They do nothing at the PC. This phone works on.", shown.input) { app.lock(shown.copy(input = it)) }
        Spacer(Modifier.height(12.dp))
        Note("Without the phone, signing in again at the PC ends both.")
    }
}

internal fun asks(s: JsonObject?) = s?.text("asks").orEmpty().isNotEmpty()
/** What answers a question, in the language that was spoken last. */
internal fun sayIt(app: App) = Tongue.name(app.store.tongue)!!.code.let { "Say “${Tongue.word("now", it)}” or “${Tongue.word("no", it)}”" }

@Composable
internal fun Question(q: JsonObject, app: App, tight: Modifier? = null, hint: String = "", done: () -> Unit) {
    val c = LocalPaint.current
    val id = q.text("id")
    // The clock runs on the PC; this one goes along with it.
    var left by remember(id) { mutableFloatStateOf((q.number("left") ?: 0.0).toFloat()) }
    val all = remember(id) { left.coerceAtLeast(1f) }
    var given by remember(id) { mutableStateOf(false) }
    LaunchedEffect(id, app.stateAt) { while (true) { left = ((q.number("left") ?: 0.0) - (SystemClock.elapsedRealtime() - app.stateAt) / 1000.0).toFloat().coerceAtLeast(0f); delay(250) } }
    val buttons = @Composable { high: Dp ->
        Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            Act("No", { given = true; done(); app.answer(id, false) }, Modifier.weight(1f), enabled = !given, high = high)
            Act("Do it now", { given = true; done(); app.answer(id, true) }, Modifier.weight(1.4f), main = true, enabled = !given, high = high)
        }
    }
    // The time that is left, as a line that gets shorter.
    val clock = @Composable { Box(Modifier.fillMaxWidth().height(4.dp).background(c.edge)) { Box(Modifier.fillMaxWidth((left / all).coerceIn(0f, 1f)).height(4.dp).background(c.wait)) } }
    // Below the live picture: the words give way when it gets narrow, the buttons never do.
    if (tight != null) Column(tight) {
        Row(verticalAlignment = Alignment.CenterVertically) { Part("Raptra asks", Modifier.weight(1f), c.wait, c.wait); Title("${left.toInt()} s", 18.sp, color = c.wait) }
        Spacer(Modifier.height(6.dp))
        Column(Modifier.weight(1f, false).verticalScroll(rememberScrollState())) {
            Text(q.text("ask"), fontSize = 18.sp, lineHeight = 24.sp, fontWeight = FontWeight.SemiBold)
            Note(listOf(q.text("why"), hint).filter { it.isNotEmpty() }.joinToString(" "))
        }
        Spacer(Modifier.height(10.dp))
        buttons(50.dp)
        Spacer(Modifier.height(10.dp))
        clock()
        Spacer(Modifier.height(10.dp))
    } else Card(spark = c.wait) {
        Row(verticalAlignment = Alignment.CenterVertically) { Raptor(34.dp, Mood.Waiting); Spacer(Modifier.width(12.dp)); Part("Raptra asks", Modifier.weight(1f), c.wait, c.wait); Title("${left.toInt()} s", 22.sp, color = c.wait) }
        Spacer(Modifier.height(12.dp))
        Text(q.text("ask"), fontSize = 19.sp, lineHeight = 26.sp, fontWeight = FontWeight.SemiBold)
        q.text("why").takeIf { it.isNotEmpty() }?.let { Spacer(Modifier.height(4.dp)); Note(it) }
        Spacer(Modifier.height(16.dp))
        buttons(54.dp)
        Spacer(Modifier.height(12.dp))
        clock()
        Spacer(Modifier.height(8.dp))
        Note("No answer means no.")
    }
}

@Composable
private fun Task(s: JsonObject, task: JsonObject) {
    val c = LocalPaint.current
    val ended = task.on("ended")
    val landed = task.on("landed")
    Card(spark = if (!ended) c.pulse else if (landed) c.good else c.bad) {
        Part(if (!ended) "On target" else if (landed) "Struck" else "Missed", color = if (!ended) c.accentText else if (landed) c.good else c.bad, bar = if (!ended) c.pulse else if (landed) c.good else c.bad)
        Spacer(Modifier.height(8.dp))
        Title(task.text("title"), 19.sp)
        Spacer(Modifier.height(4.dp))
        Text(if (!ended) s.text("line") else Tongue.say(if (landed) "Done." else "Not done.", s.text("lang")).trimEnd('.', '।'), color = if (!ended) c.accentText else if (landed) c.good else c.bad, fontSize = 14.sp, fontWeight = FontWeight.SemiBold)
        task.text("problem").takeIf { ended && it.isNotEmpty() }?.let { Spacer(Modifier.height(6.dp)); Note(it, color = c.bad) }
        val plan = (s["plan"] as? JsonArray).orEmpty().mapNotNull { it as? JsonObject }
        val steps = (s["steps"] as? JsonArray).orEmpty().mapNotNull { it as? JsonObject }
        if (plan.isNotEmpty()) { Spacer(Modifier.height(12.dp)); plan.forEachIndexed { i, x -> Step(x, true, i < plan.lastIndex) } }
        val last = if (plan.isNotEmpty()) steps.takeLast(4) else steps.takeLast(12)
        if (last.isNotEmpty()) { Spacer(Modifier.height(12.dp)); last.forEachIndexed { i, x -> Step(x, false, i < last.lastIndex) } }
    }
}

/** One step, with the line that leads to the next. */
@Composable
internal fun Step(x: JsonObject, large: Boolean, more: Boolean = false) {
    val c = LocalPaint.current
    val state = x.text("state")
    val color = when (state) { "done" -> c.good; "failed" -> c.bad; "later" -> c.ink2; "waiting" -> c.wait; else -> c.pulse }
    Row(Modifier.drawBehind { if (more) drawLine(c.edge, Offset(8.dp.toPx(), 20.dp.toPx()), Offset(8.dp.toPx(), size.height + 6.dp.toPx()), 2.dp.toPx()) }.padding(vertical = 4.dp)) {
        Diamond(color, state != "later", 12.dp, Modifier.padding(start = 2.dp, top = 4.dp).then(if (state == "done" || state == "failed") Modifier.semantics { contentDescription = state } else Modifier))
        Spacer(Modifier.width(14.dp))
        Text(x.text("text"), Modifier.weight(1f), color = if (state == "later") c.ink2 else c.ink, fontSize = if (large) 15.sp else 14.sp, lineHeight = 20.sp)
        x.text("time").takeIf { it.isNotEmpty() && it.length < 9 }?.let { Note(it) }
    }
}

@Composable
private fun Ideas(app: App, left: String, pick: (String) -> Unit) {
    val c = LocalPaint.current
    Spacer(Modifier.height(2.dp))
    Title("Give it a target", 26.sp)
    Note("Say it in your language, and the answer comes in the same one. For example: “Open Chrome and search for trains to Madurai”.")
    if (left.isNotEmpty()) Card(Modifier.clip(Large).clickable(role = Role.Button) { pick("continue the task") }, spark = c.pulse) { Part("Still open"); Spacer(Modifier.height(8.dp)); Text(left); Spacer(Modifier.height(4.dp)); Note("Tap to go on with it") }
    val recent = app.store.recent
    if (recent.isNotEmpty()) {
        Part("Strike again")
        Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
            for (t in recent) Row(Modifier.fillMaxWidth().clip(Medium).background(c.sunken).border(1.dp, c.edge, Medium).clickable(role = Role.Button) { pick(t) }.padding(horizontal = 14.dp, vertical = 13.dp), verticalAlignment = Alignment.CenterVertically) {
                Text(t, Modifier.weight(1f), maxLines = 2, overflow = TextOverflow.Ellipsis)
                Spacer(Modifier.width(10.dp))
                Icon(painterResource(R.drawable.refresh), null, Modifier.size(18.dp), tint = c.ink2)
            }
        }
    } else FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
        for (t in listOf("What is on the screen?", "Pause the music", "Volume 40", "Battery") + (if ((app.state?.number("files") ?: 0.0) > 0) listOf("Send me a screenshot") else emptyList()) + (if (app.state?.containsKey("watch") == true) listOf("Tell me when the download is finished") else emptyList()))
            Box(Modifier.heightIn(min = 44.dp).clip(Medium).background(c.raised).border(1.dp, c.edge, Medium).clickable(role = Role.Button) { pick(t) }.padding(horizontal = 16.dp), Alignment.Center) { Text(t, fontFamily = Narrow, fontWeight = FontWeight.Medium, fontSize = 16.sp) }
    }
}

/** Why the PC is not there, since when, and what to do about it. */
@Composable
internal fun Away(app: App) {
    // It gets older while somebody looks at it.
    var tick by remember { mutableIntStateOf(0) }
    LaunchedEffect(app.line) { while (app.line == Link.Line.Silent) { delay(20_000); tick++ } }
    val why = remember(app.line, app.word, tick) { app.trouble() } ?: return
    Card(spark = LocalPaint.current.wait) {
        Note(why, color = LocalPaint.current.ink)
        Spacer(Modifier.height(12.dp))
        Act("Try again", { app.again() }, high = 46.dp)
    }
}
