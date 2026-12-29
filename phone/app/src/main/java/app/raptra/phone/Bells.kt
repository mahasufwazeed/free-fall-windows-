package app.raptra.phone

import android.media.RingtoneManager
import android.os.Handler
import android.os.Looper
import androidx.compose.foundation.layout.*
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive

/** Something the PC has to tell, also when nobody looks at the phone: what the user waited for has happened, or a reminder is due. */
data class Bell(val id: String, val kind: String, val title: String, val text: String, val at: Long)

/** What Raptra keeps watch for on the PC. */
data class Vigil(val id: String, val what: String, val seen: String) {
    companion object {
        fun of(state: JsonObject?) = (state?.get("watch") as? JsonArray).orEmpty().mapNotNull { it as? JsonObject }.map { Vigil(it.text("id"), it.text("what"), it.text("seen")) }.filter { it.id.isNotEmpty() }
        /** The phone stays in touch for that: something is watched, or a timer of the PC runs out within the hour. */
        fun waits(state: JsonObject?, now: Long = System.currentTimeMillis()) = of(state).isNotEmpty() || (state?.number("due") ?: 0.0) - now in 1.0..3_600_000.0
    }
}

class Bells(private val app: App) {
    var all by mutableStateOf(listOf<Bell>())
        private set
    /** The PC sends a bell until it knows that it arrived, so the same one can come twice. */
    private val heard = ArrayDeque<String>()

    fun heard(o: JsonObject) {
        val b = Bell(o.text("id"), o.text("kind"), o.text("title"), o.text("text"), (o.number("at") ?: 0.0).toLong())
        if (b.id.isEmpty()) return
        app.post(JsonObject(mapOf("t" to JsonPrimitive("bellgot"), "id" to JsonPrimitive(b.id))), null)
        if (b.id in heard) return
        heard.addLast(b.id)
        if (heard.size > 100) heard.removeFirst()
        all = (listOf(b) + all).take(8)
        if (!app.visible) { Watch.rang(app, b); return }
        // In a conversation with the Live model the card is enough.
        if (app.agent.on) return
        try { RingtoneManager.getRingtone(app, RingtoneManager.getDefaultUri(RingtoneManager.TYPE_NOTIFICATION))?.play() } catch (_: RuntimeException) { }
        Handler(Looper.getMainLooper()).postDelayed({ if (app.visible) Talk.tell(app, b.text) }, 1100)
    }
    fun away(b: Bell) { all = all - b }
    fun forget() { all = emptyList(); heard.clear() }
}

@Composable
internal fun BellCards(app: App) {
    val c = LocalPaint.current
    for (b in app.bells.all) Card(spark = c.good) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Part(b.title, Modifier.weight(1f), color = c.good, bar = c.good)
            if (b.at > 0) Note(android.text.format.DateFormat.getTimeFormat(app).format(b.at))
        }
        Spacer(Modifier.height(10.dp))
        Text(b.text, fontSize = 18.sp, lineHeight = 25.sp, fontWeight = FontWeight.SemiBold)
        Spacer(Modifier.height(4.dp))
        Say("Put it away", { app.bells.away(b) }, Modifier.offset(x = (-10).dp), c.ink2)
    }
}

@Composable
internal fun WatchCard(app: App) {
    val c = LocalPaint.current
    val all = Vigil.of(app.state)
    if (all.isEmpty()) return
    Card(spark = c.pulse) {
        Part("Keeping watch")
        for (v in all) {
            Spacer(Modifier.height(10.dp))
            Row(verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f)) {
                    Text(v.what, fontSize = 17.sp, lineHeight = 23.sp, maxLines = 3, overflow = TextOverflow.Ellipsis)
                    if (v.seen.isNotEmpty()) Note(v.seen, lines = 2)
                }
                Spacer(Modifier.width(10.dp))
                Act("End", { app.unwatch(v.id) }, high = 44.dp, about = "Stop keeping watch: ${v.what}")
            }
        }
        Spacer(Modifier.height(10.dp))
        Note("You can close Raptra. This phone stays in touch with ${app.pc?.name ?: "the PC"} and rings when it has happened.")
    }
}
