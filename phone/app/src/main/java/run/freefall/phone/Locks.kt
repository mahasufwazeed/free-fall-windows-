package run.freefall.phone

import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive

/** The two locks of the PC: what people there see, and what they can touch. The phone sees and does everything all the same. */
data class Locks(val display: Boolean = false, val input: Boolean = false) {
    val any get() = display || input
    val both get() = display && input

    /** The one button: locks both, and when something is locked it opens all. */
    fun toggled() = if (any) Locks() else Locks(display = true, input = true)

    fun words() = when {
        both -> "Display, keyboard and mouse are locked"
        display -> "The display is locked"
        input -> "Keyboard and mouse are locked"
        else -> "Not locked"
    }

    /** `n` counts up, so that what comes late does not undo what came after it. */
    fun message(n: Long) = mapOf("display" to JsonPrimitive(display), "input" to JsonPrimitive(input), "n" to JsonPrimitive(n))

    companion object {
        /** Null: that PC does not know the locks yet. */
        fun of(state: JsonObject?) = state?.part("lock")?.let { Locks(it.on("display"), it.on("input")) }
    }
}
