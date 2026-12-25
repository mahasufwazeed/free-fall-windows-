package run.freefall.phone

import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject

/**
 * What the phone says to a request that was made on it. Only decides the words: Talk.kt says them.
 *
 * The PC may be in the same room, listening. While a question is open it takes "yes", "OK", "do it" or "do it now" for the
 * user's yes, and "Freefall" at the start for a call. So the phone never says any of these by itself.
 */
class Replies {
    enum class Kind { Taken, Part, Asks, Result }
    /** `listen`: the user is expected to say something now. */
    data class Say(val words: String, val kind: Kind, val listen: Boolean = false)

    /** Something was asked for, and its result was not said yet. */
    var open = false
        private set
    /** The request was spoken, not typed. */
    var spoken = false
        private set
    private var old = ""
    private var at = 0L
    private var question = ""
    private var part = ""
    private var taken = false
    private var quiet = 0L

    fun asked(state: JsonObject?, spoken: Boolean, now: Long) {
        this.spoken = spoken
        // An answer to a question, or a new wish in the middle: what is old stays old.
        if (open && state?.part("question") != null) return
        if (!open) { old = seen(state); question = state?.part("question")?.text("id").orEmpty() }
        open = true
        at = now
        part = ""
        taken = false
        quiet = 0
    }
    fun drop() { open = false }

    /** Called with every news from the PC, and a few times a second while something is open. */
    fun look(s: JsonObject?, delivered: Boolean, now: Long): Say? {
        if (!open || s == null) return null
        s.part("question")?.let { q ->
            quiet = 0
            if (q.text("id") == question) return null
            question = q.text("id")
            val why = q.text("why").let { if (it.isEmpty()) "" else " " + ended(it) }
            // A password or a payment: the PC wants a finger, not a voice.
            return if (q.on("hands")) Say("I need your answer. ${ended(q.text("ask"))}$why Please tap it on the phone.", Kind.Asks)
            else Say("I need your answer. ${ended(q.text("ask"))}$why Should I?", Kind.Asks, true)
        }
        if (s.on("busy")) {
            quiet = 0
            val plan = (s["plan"] as? JsonArray).orEmpty().mapNotNull { it as? JsonObject }
            val i = plan.indexOfFirst { it.text("state") == "active" }
            if (plan.size > 1 && i >= 0 && plan[i].text("text") != part) {
                part = plan[i].text("text")
                taken = true
                return Say("Part ${i + 1} of ${plan.size}. ${ended(part)}", Kind.Part)
            }
            if (!taken && spoken && delivered && now - at > 1500) { taken = true; return Say("I am on it.", Kind.Taken) }
            return null
        }
        if (!delivered) return null
        val task = s.part("task")
        val late = now - at > 4000
        // Not begun yet, or in between.
        if ((seen(s) == old && !late) || (task != null && !task.on("ended") && !late)) { quiet = 0; return null }
        // The last words may come a moment after the end.
        if (quiet == 0L) { quiet = now; return null }
        if (now - quiet < 300) return null
        open = false
        return result(s, task)
    }

    private fun result(s: JsonObject, task: JsonObject?): Say? {
        val asks = s.text("asks")
        if (asks.isNotEmpty()) return Say(ended(asks), Kind.Result, true)
        val answer = s.text("answer")
        val trouble = s.text("trouble")
        if (task == null || !task.on("ended")) return answer.ifEmpty { trouble }.ifEmpty { s.text("note") }.takeIf { it.isNotEmpty() }?.let { Say(it, Kind.Result) }
        if (task.on("landed")) return Say(answer.ifEmpty { s.text("line").takeUnless { it in NOTHING_NEW } ?: "" }.ifEmpty { "Done." }, Kind.Result)
        val why = trouble.ifEmpty { task.text("problem") }
        if (why.isEmpty()) return Say("That did not work.", Kind.Result)
        return Say(if (why.startsWith("Stopped")) "Stopped." else if (why.startsWith("You took over")) "I stopped, because someone used the PC." else "That did not work. ${ended(why)}", Kind.Result)
    }

    private fun seen(s: JsonObject?) = if (s == null) "" else listOf(s.part("task")?.text("id").orEmpty(), s.text("answer"), s.text("asks"), s.text("trouble"), s.text("note")).joinToString("\u0000")

    companion object {
        /** The names of a state, not something that was done. */
        private val NOTHING_NEW = setOf("", "Done", "Ready", "Live", "Starting", "Not connected", "Off", "Listening", "Thinking", "Working", "Waiting for you", "Paused", "Needs a look")
        private const val LONG = 420
        private const val ON_SCREEN = "The rest is on the screen."

        private fun ended(t: String) = t.trim().let { if (it.isEmpty() || it.last() in ".?!…:") it else "$it." }

        /** The language of a text: "en", "ta" or "hi", or null for one the phone does not try to say. */
        fun language(t: String): String? {
            val letters = t.filter { it.isLetter() }
            val other = letters.count { it.code > 0x24F }
            if (other * 3 <= letters.length) return "en"
            return when {
                letters.count { it in '\u0B80'..'\u0BFF' } * 2 > other -> "ta"
                letters.count { it in '\u0900'..'\u097F' } * 2 > other -> "hi"
                else -> null
            }
        }

        /** As a person would read it out: no signs, no addresses, and not five minutes long. */
        fun speakable(text: String): String {
            var t = text.replace(Regex("""\[([^\]]*)]\([^)]*\)"""), "$1")
                .replace(Regex("""\b(?:https?://|www\.)\S+"""), "a link")
                .replace(Regex("""(?m)^\s*(?:#+|[-*•]|\d+[.)])\s+"""), "")
                .replace(Regex("""[*`_#|“”"«»]+"""), "")
                .replace("→", " to ").replace("&", " and ")
                .replace(Regex("(?i)\\bfreefall\\b"), "the app")
                .replace(Regex("""([^.?!:,;\s])\s*\n+\s*"""), "$1. ")
                .replace(Regex("""\s+"""), " ").trim()
            if (t.length <= LONG) return t
            val end = Regex("""[.?!।](?=\s)""").findAll(t.substring(0, LONG)).lastOrNull()?.range?.last
            t = if (end != null && end > LONG / 4) t.substring(0, end + 1) else t.substring(0, LONG).substringBeforeLast(' ') + "."
            return if (language(t) == "en") "$t $ON_SCREEN" else t
        }

        private val HEARD = mapOf("do it now" to listOf("டூ இட் நவ்", "டு இட் நவ்", "டூ இட் நௌ", "டு இட் நௌ", "डू इट नाउ"), "yes" to listOf("எஸ்", "யெஸ்", "ஓகே", "ஓக்கே", "यस", "ओके"), "no" to listOf("நோ", "नो"), "stop" to listOf("ஸ்டாப்", "स्टॉप"))
            .flatMap { (e, all) -> all.map { it to e } }.toMap()
        /** A phone that listens for Tamil writes English words in Tamil letters. These few are an answer. */
        fun heard(said: String) = HEARD[said.trim().trimEnd('.', '!')] ?: said
    }
}
