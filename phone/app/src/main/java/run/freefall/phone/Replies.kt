package run.freefall.phone

import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject

/**
 * What the phone says to a request that was made on it, in the language of the request. Only decides the words: Talk.kt says them.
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
    private var again = 0
    private var part = ""
    private var taken = false
    private var quiet = 0L

    fun asked(state: JsonObject?, spoken: Boolean, now: Long) {
        this.spoken = spoken
        // An answer to a question, or a new wish in the middle: what is old stays old.
        if (open && state?.part("question") != null) return
        if (!open) { old = seen(state); question = state?.part("question")?.text("id").orEmpty(); again = state?.part("question").again() }
        open = true
        at = now
        part = ""
        taken = false
        quiet = 0
    }
    fun drop() { open = false }
    private var lang = "en"
    private fun my(sentence: String, vararg with: Any) = Tongue.say(sentence, lang, *with)

    /** Called with every news from the PC, and a few times a second while something is open. */
    fun look(s: JsonObject?, delivered: Boolean, now: Long): Say? {
        if (!open || s == null) return null
        lang = s.text("lang").ifEmpty { "en" }
        s.part("question")?.let { q ->
            quiet = 0
            if (q.text("id") == question) {
                // The PC heard no clear answer: the question is still open.
                if (q.again() <= again) return null
                again = q.again()
                return Say(my("I did not get that. Please say it again."), Kind.Asks, true)
            }
            question = q.text("id")
            again = q.again()
            return asks(q, lang)
        }
        if (s.on("busy")) {
            quiet = 0
            val plan = (s["plan"] as? JsonArray).orEmpty().mapNotNull { it as? JsonObject }
            val i = plan.indexOfFirst { it.text("state") == "active" }
            if (plan.size > 1 && i >= 0 && plan[i].text("text") != part) {
                part = plan[i].text("text")
                taken = true
                return Say("${my("Part {1} of {2}.", i + 1, plan.size)} ${ended(part)}", Kind.Part)
            }
            if (!taken && spoken && delivered && now - at > 1500) { taken = true; return Say(my("I am on it."), Kind.Taken) }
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
        if (task.on("landed")) return Say(answer.ifEmpty { s.text("line").takeIf { if ("news" in s) s.on("news") else it !in NOTHING_NEW } ?: "" }.ifEmpty { my("Done.") }, Kind.Result)
        val why = trouble.ifEmpty { task.text("problem") }
        if (why.isEmpty()) return Say(my("That did not work."), Kind.Result)
        // A PC from before this says it only in English words.
        val end = task.text("end").ifEmpty { if (why.startsWith("Stopped")) "stopped" else if (why.startsWith("You took over")) "taken" else "" }
        return Say(when (end) { "stopped" -> my("Stopped."); "taken" -> my("I stopped, because someone used the PC."); else -> my("That did not work.").let { if (why.startsWith(it.trimEnd('.', '।'))) ended(why) else "$it ${ended(why)}" } }, Kind.Result)
    }

    private fun JsonObject?.again() = this?.number("again")?.toInt() ?: 0
    private fun seen(s: JsonObject?) = if (s == null) "" else listOf(s.part("task")?.text("id").orEmpty(), s.text("answer"), s.text("asks"), s.text("trouble"), s.text("note")).joinToString("\u0000")

    companion object {
        /** The names of a state, not something that was done. */
        private val NOTHING_NEW = setOf("", "Done", "Ready", "Live", "Live on your phone", "Live, from your phone", "Starting", "Not connected", "Off", "Listening", "Thinking", "Working", "Waiting for you", "Paused", "Needs a look")
        private const val LONG = 420
        private const val ON_SCREEN = "The rest is on the screen."

        /** A question of the PC, read out. */
        fun asks(q: JsonObject, lang: String): Say {
            fun my(sentence: String) = Tongue.say(sentence, lang)
            val why = q.text("why").let { if (it.isEmpty()) "" else " " + ended(it) }
            // A password or a payment: the PC wants a finger, not a voice.
            return if (q.on("hands")) Say("${my("I need your answer.")} ${ended(q.text("ask"))}$why ${my("Please tap it on the phone.")}", Kind.Asks)
            else Say("${my("I need your answer.")} ${ended(q.text("ask"))}$why ${my("Should I?")}", Kind.Asks, true)
        }

        private fun ended(t: String) = t.trim().let { if (it.isEmpty() || it.last() in ".?!…:।؟。？！") it else "$it." }

        /** As a person would read it out: no signs, no addresses, and not five minutes long. */
        fun speakable(text: String, lang: String = "en"): String {
            var t = text.replace(Regex("""\[([^\]]*)]\([^)]*\)"""), "$1")
                .replace(Regex("""\b(?:https?://|www\.)\S+"""), Tongue.say("a link", lang))
                .replace(Regex("""(?m)^\s*(?:#+|[-*•]|\d+[.)])\s+"""), "")
                .replace(Regex("""[*`_#|“”"«»]+"""), "")
                .replace("→", if (lang == "en") " to " else ", ").replace("&", if (lang == "en") " and " else ", ")
                .replace(Regex("(?i)\\bfreefall\\b"), if (lang == "en") "the app" else "app")
                .replace(Regex("""([^.?!:,;\s])\s*\n+\s*"""), "$1. ")
                .replace(Regex("""\s+"""), " ").trim()
            if (t.length <= LONG) return t
            val end = Regex("""[.?!।](?=\s)""").findAll(t.substring(0, LONG)).lastOrNull()?.range?.last
            t = if (end != null && end > LONG / 4) t.substring(0, end + 1) else t.substring(0, LONG).substringBeforeLast(' ') + "."
            return "$t ${Tongue.say(ON_SCREEN, lang)}"
        }

        private val HEARD = mapOf("do it now" to listOf("டூ இட் நவ்", "டு இட் நவ்", "டூ இட் நௌ", "டு இட் நௌ", "डू इट नाउ"), "yes" to listOf("எஸ்", "யெஸ்", "ஓகே", "ஓக்கே", "यस", "ओके"), "no" to listOf("நோ", "नो"), "stop" to listOf("ஸ்டாப்", "स्टॉप"))
            .flatMap { (e, all) -> all.map { it to e } }.toMap()
        /** A phone that listens for Tamil writes English words in Tamil letters. These few are an answer. */
        fun heard(said: String) = HEARD[said.trim().trimEnd('.', '!')] ?: said
    }
}
