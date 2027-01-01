package app.raptra.phone

import java.text.SimpleDateFormat
import java.util.Calendar
import java.util.Date
import java.util.Locale
import kotlinx.serialization.json.JsonObject

/**
 * What the PC left at the relays: that it is there, or why it is not, and since when. `starts`: Raptra comes back by itself
 * after a restart. `hotspot`: it was online through a phone.
 */
data class Word(val why: String, val at: Long, val starts: Boolean, val hotspot: Boolean, val mac: Boolean = false) {
    /** It said itself that nobody is there. */
    val gone get() = why != "on"

    /** Why nobody answers, and what to do. `now`: the clock of this phone; that of the PC may be a little off. */
    fun says(now: Long): String {
        val it = if (mac) "Your Mac" else "Your PC"
        val then = time(at, now)
        val back = if (starts) "Sign in there, and it links by itself." else "Sign in and open Raptra there, and it links by itself."
        return when (why) {
            "sleep" -> "$it went to sleep $then. Wake it up, and it links by itself."
            "off" -> "$it was shut down or restarted $then. $back"
            "out" -> "Somebody signed out there $then. $back"
            "quit" -> "Raptra was closed there $then. Open it again, and it links by itself."
            "update" -> if (now - at < 10 * 60_000) "Raptra is being updated there. That takes a minute or two." else "Raptra was updated there $then and has not come back. Open it there."
            "end" -> "Raptra ended there $then. Open it again, and it links by itself."
            "no" -> "Phones are switched off there. Switch them on in Raptra, Settings, Phone."
            "on" -> if (now - at < STILL) "$it is on, but its answer does not come through. Raptra keeps trying."
                else if (hotspot) "$it has been out of reach since about ${time(at, now).removePrefix("at ")}. It was on a phone's hotspot, which may be gone."
                else "$it has been out of reach since about ${time(at, now).removePrefix("at ")}: asleep, switched off or without internet."
            else -> NOTHING
        }
    }

    companion object {
        /** It says so again every two and a half minutes. */
        private const val STILL = 6 * 60_000L
        /** A PC from before the notes, or one that was never there since. */
        const val NOTHING = "The PC does not answer. Is it on and awake, and is Raptra open there?"

        fun read(o: JsonObject) = Word(o.text("why"), o.number("at")?.toLong() ?: 0L, o.on("starts"), o.on("hotspot"), o.on("mac"))

        private fun time(at: Long, now: Long): String {
            fun day(t: Long) = Calendar.getInstance().run { timeInMillis = t; get(Calendar.YEAR) * 400 + get(Calendar.DAY_OF_YEAR) }
            val clock = SimpleDateFormat("HH:mm", Locale.ROOT).format(Date(at))
            val before = Calendar.getInstance().run { timeInMillis = now; add(Calendar.DAY_OF_YEAR, -1); timeInMillis }
            return when (day(at)) { day(now) -> "at $clock"; day(before) -> "yesterday at $clock"; else -> "on ${SimpleDateFormat("d MMMM", Locale.ENGLISH).format(Date(at))} at $clock" }
        }
    }
}
