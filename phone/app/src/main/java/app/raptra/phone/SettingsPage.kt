package app.raptra.phone

import android.Manifest
import android.content.ActivityNotFoundException
import android.content.Intent
import android.os.Build
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.selection.toggleable
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp

@Composable
internal fun Settings(app: App, speaks: List<String>, speak: (List<String>) -> Unit, talks: Boolean, talk: (Boolean) -> Unit, close: () -> Unit) = Page("Settings", close, "Linked to ${app.pc?.name.orEmpty()}") {
    val c = LocalPaint.current
    var sure by remember { mutableStateOf(false) }
    @Composable fun Group(name: String, content: @Composable ColumnScope.() -> Unit) { Spacer(Modifier.height(20.dp)); Part(name); Spacer(Modifier.height(10.dp)); Card { Column(verticalArrangement = Arrangement.spacedBy(14.dp), content = content) } }
    Group("I speak") {
        var every by remember { mutableStateOf(false) }
        // What is ticked now keeps its place while the list is open.
        val first = remember { (speaks + listOf("en", "ta", "hi")).distinct() }
        Column {
            for (n in if (every) Tongue.names.sortedBy { x -> first.indexOf(x.code).let { if (it < 0) 99 else it } } else Tongue.names.filter { it.code in first }.sortedBy { first.indexOf(it.code) }) {
                val on = n.code in speaks
                val may = if (on) speaks.size > 1 else speaks.size < 3
                Row(Modifier.fillMaxWidth().clip(Small).toggleable(on, may, Role.Checkbox) { speak(if (it) speaks + n.code else speaks - n.code) }.heightIn(min = 48.dp), verticalAlignment = Alignment.CenterVertically) {
                    Text(if (n.english == n.own || n.code == "en") n.english else "${n.english} · ${n.own}", Modifier.weight(1f), color = if (may || on) c.ink else c.ink2)
                    Tick(on, enabled = may)
                }
            }
            if (!every) Say("More languages", { every = true }, Modifier.offset(x = (-10).dp))
        }
        Note("${if (Voice.many) "Up to three, understood at the same time. " else ""}Raptra answers in the language you speak. The phone's own speech service writes down what you say; with Google's, that can happen at Google.")
    }
    Group("Its voice") {
        Choice("Raptra talks to you", "On this phone, in your language: answers, questions and what became of an order.", talks, true) { app.store.talk = it; talk(it); if (!it) Talk.drop() }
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
            Act("Try it", { Talk.say(app, Tongue.say("This is how I talk to you.", app.store.tongue), lang = app.store.tongue) }, icon = R.drawable.sound)
            Talk.trouble?.let { Note(it, color = c.bad) }
        }
    }
    Group("By name") { HeySettings(app) }
    Group("Live talk") {
        var agent by remember { mutableStateOf(app.store.agent) }
        val names = app.agent.names
        Choice("Live agent", when {
            names.isNotEmpty() -> "In the live view ${app.agent.name} listens, answers and works, as on the PC. Your voice goes through the PC to ${app.agent.company}. Off: the phone itself understands orders."
            app.state?.part("talk") != null -> "Needs a key from Google (Gemini) or OpenAI on the PC, in Settings > Models."
            else -> "Gemini Live or OpenAI Realtime in the live view, with a newer Raptra on the PC."
        }, agent, true) { agent = it; app.store.agent = it }
        if (agent && names.size > 1) Pick("Talk with", names.map { it to it }, app.agent.name) { app.agent(it) }
    }
    Group("The link") {
        Text("Linked to ${app.pc?.name}", fontWeight = FontWeight.SemiBold)
        Note("Encrypted from this phone to the PC. The relays in between (${(RelayAddress.all(app.pc?.relays) + RelayAddress.spare(app.pc?.relays)).joinToString { it.host }}) see that something is sent, never what.")
        Act(if (sure) "Really cut the link?" else "Cut the link", { if (!sure) sure = true else { app.leave(); close() } }, color = c.bad)
    }
    Group("About") {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Raptor(44.dp)
            Spacer(Modifier.width(14.dp))
            Column { Wordmark(16.dp); Spacer(Modifier.height(6.dp)); Note("For Android ${BuildConfig.VERSION_NAME}") }
        }
        Note(if (Newer.looking) "Asking GitHub…" else Newer.said ?: "GitHub is asked for a newer version only when you press this. Nothing about you is sent.")
        val browser = LocalContext.current
        val newer = Newer.found
        Act(if (newer == null) "Look for a new version" else "Download ${newer.version}", {
            if (newer == null) Newer.look(BuildConfig.VERSION_NAME)
            else try { browser.startActivity(Intent(Intent.ACTION_VIEW, android.net.Uri.parse(newer.file))) } catch (_: ActivityNotFoundException) { }
        }, enabled = !Newer.looking)
        Note("Raptra is free and open source, under the MIT License. The part on the PC that plans the steps comes from the open-source project Freefall.")
    }
    Spacer(Modifier.height(28.dp))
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
    val microphone = rememberLauncherForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) { all -> if (all[Manifest.permission.RECORD_AUDIO] == true || Hey.may(context)) set(true) else problem = "Raptra may not use the microphone. Allow it in the settings of Android." }
    Choice("“Hey Raptra”", "Say the name, then what you want. The name is heard on this phone; nothing is sent for that.", hey, true) {
        problem = null
        if (!it) set(false) else if (Hey.may(context)) set(true)
        else microphone.launch(if (Build.VERSION.SDK_INT >= 33) arrayOf(Manifest.permission.RECORD_AUDIO, Manifest.permission.POST_NOTIFICATIONS) else arrayOf(Manifest.permission.RECORD_AUDIO))
    }
    problem?.let { Note(it, color = c.bad) }
    if (hey) {
        Choice("Also when the app is closed", "The microphone stays open, and a notification shows it. This needs more battery.", away) { away = it; app.store.heyAway = it; Calls.look(app) }
        if (away) Choice("Also when the phone is locked", "Then anyone near the phone can ask your PC for something. What is risky still needs a “do it now”.", locked) { locked = it; app.store.heyLocked = it }
    }
    Text("Assistant button", fontWeight = FontWeight.SemiBold)
    Note("Choose Raptra as the digital assistant of this phone. Then the power button or the home button, held, opens it, and it listens at once.")
    Act("Choose the assistant", {
        val go = listOf(android.provider.Settings.ACTION_VOICE_INPUT_SETTINGS, android.provider.Settings.ACTION_MANAGE_DEFAULT_APPS_SETTINGS)
        if (go.none { a -> try { context.startActivity(Intent(a)); true } catch (_: ActivityNotFoundException) { false } }) problem = "Look in the settings of Android for “Digital assistant app”."
    })
}
