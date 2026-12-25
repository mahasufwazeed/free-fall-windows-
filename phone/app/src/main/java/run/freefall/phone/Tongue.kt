package run.freefall.phone

import java.text.Normalizer

/** What one language made of a sentence. `sure`: 0 to 1, or less than 0 when the speech service does not say. */
class Heard(val tag: String, val text: String, val sure: Float)

/** Languages: which one somebody speaks, and Freefall's own sentences in it. The words come from the list the PC uses, too: tongues.txt. */
object Tongue {
    class Name(val code: String, val english: String, val own: String, val tag: String)
    private class Words { val whole = HashSet<String>(); val begins = ArrayList<String>() }

    var names = listOf<Name>()
        private set
    private var words = mapOf<String, Words>()
    private var latin = mapOf<String, Set<String>>()
    private var answers = mapOf<String, String>()
    private var said = mapOf<String, Map<String, String>>()
    private var first = mapOf<String, String>()

    fun load(lines: List<String>) {
        val n = mutableListOf<Name>()
        val w = mutableMapOf<String, Words>()
        val l = mutableMapOf<String, Set<String>>()
        val a = mutableMapOf<String, String>()
        val s = mutableMapOf<String, MutableMap<String, String>>()
        val f = mutableMapOf("nowta" to "இப்பவே பண்ணு", "nota" to "வேண்டாம்", "nowen" to "do it now", "noen" to "no")
        var of = mutableMapOf<String, String>()
        for (line in lines) {
            if (line.isBlank() || line[0] == '#') continue
            if (line.startsWith("= ")) { of = s.getOrPut(line.substring(2)) { mutableMapOf() }; continue }
            val p = line.split(' ').filter { it.isNotEmpty() }
            when (p[0]) {
                "name" -> n += Name(p[1], p[2], p[3].replace('_', ' '), p[4])
                "words" -> w.getOrPut(p[1]) { Words() }.let { to -> p.drop(2).forEach { x -> if (x.endsWith('*')) to.begins += low(x.dropLast(1)) else to.whole += low(x) } }
                "latin" -> l[p[1]] = p.drop(2).toSet()
                "answer" -> p.drop(3).joinToString(" ").split('|').forEachIndexed { i, x -> a.putIfAbsent(low(x), p[1]); if (i == 0) f[p[1] + p[2]] = x }
                else -> of[p[0]] = line.substring(p[0].length + 1)
            }
        }
        names = n; words = w; latin = l; answers = a; said = s; first = f
    }

    private fun low(s: String) = Normalizer.normalize(s, Normalizer.Form.NFC).lowercase().replace('’', '\'').replace("\u200c", "").replace("\u200d", "")
    private val WORD = Regex("""[\p{L}\p{M}]+(?:'[\p{L}\p{M}]+)*""")
    private fun split(s: String) = WORD.findAll(low(s)).map { it.value }.toList()
    private fun has(code: String, word: String) = words[code]?.let { l -> word in l.whole || l.begins.any { word.startsWith(it) } } == true

    fun code(tag: String) = tag.substringBefore('-').lowercase()
    fun name(code: String) = names.firstOrNull { it.code == code }
    fun tag(code: String) = name(code)?.tag ?: code

    /** One of Freefall's own sentences. `with` stands for {1} and {2}. */
    fun say(sentence: String, code: String, vararg with: Any): String {
        var t = said[sentence]?.get(code) ?: sentence
        with.forEachIndexed { i, x -> t = t.replace("{${i + 1}}", "$x") }
        return t
    }
    /** "हाँ", "nein": yes, no, now or stop. */
    fun answer(said: String) = answers[low(said).replace(Regex("""[\s,.!¡?¿।]+"""), " ").trim()]

    /** What to say for "now" or "no". */
    fun word(answer: String, code: String) = first[answer + code] ?: first[answer + "en"]!!

    private fun script(c: Char): String? = when (c) {
        in '\u0B80'..'\u0BFF' -> "ta"; in '\u0900'..'\u097F' -> "hi"; in '\u0C00'..'\u0C7F' -> "te"; in '\u0D00'..'\u0D7F' -> "ml"; in '\u0C80'..'\u0CFF' -> "kn"
        in '\u0980'..'\u09FF' -> "bn"; in '\u0A80'..'\u0AFF' -> "gu"; in '\u0A00'..'\u0A7F' -> "pa"; in '\u0D80'..'\u0DFF' -> "si"; in '\u0E00'..'\u0E7F' -> "th"
        in '\u0600'..'\u06FF', in '\u0750'..'\u077F', in '\uFB50'..'\uFEFC' -> "ar"; in '\u0400'..'\u04FF' -> "ru"; in '\u0590'..'\u05FF' -> "he"; in '\u0370'..'\u03FF' -> "el"
        in '\u3040'..'\u30FF' -> "ja"; in '\uAC00'..'\uD7AF', in '\u1100'..'\u11FF' -> "ko"; in '\u4E00'..'\u9FFF' -> "zh"
        else -> null
    }
    /** Languages that are written like another one. */
    private fun like(code: String) = when (code) { "mr" -> "hi"; "ur", "fa" -> "ar"; "uk" -> "ru"; else -> code }
    private val LATIN = listOf("es", "fr", "de", "it", "pt", "nl", "tr", "id", "vi", "pl")

    /** The language of a text, as the PC sees it, too. `before`: the language until now, for a word that could be any. */
    fun of(text: String, before: String = "en"): String {
        val s = low(text).replace(Regex("""[“"«][^”"»]*[”"»]|https?://\S+"""), " ")
        val all = split(s)
        if (all.isEmpty()) return before
        val native = all.mapNotNull { w -> w.firstNotNullOfOrNull { script(it) } }.groupingBy { it }.eachCount().maxByOrNull { it.value }
        val plain = all.filter { w -> w.all { script(it) == null } }
        val english = plain.count { has("en", it) }
        if (native != null) {
            val own = all.filter { w -> w.any { script(it) == native.key } }
            val code = when {
                all.any { w -> w.any { script(it) == "ja" } } -> "ja"
                native.key == like(before) -> before
                native.key == "hi" && own.count { has("mr", it) } > own.count { has("hi", it) } -> "mr"
                native.key == "ar" -> if (s.any { it in "ٹڈڑںےہھ" }) "ur" else if (s.any { it in "پچژگک" }) "fa" else "ar"
                native.key == "ru" && s.any { it in "іїєґ" } -> "uk"
                else -> native.key
            }
            return if (own.any { has(code, it) } || english < own.size) code else "en"
        }
        for ((code, list) in latin) { val n = plain.count { it in list }; if (n > 0 && n >= plain.count { has("en", it) && it !in list }) return code }
        val best = LATIN.map { c -> c to plain.count { has(c, it) } }.maxBy { it.second }
        if (best.second > english || best.second > 0 && best.second == english && s.any { it.code > 0x7F && it.isLetter() }) return best.first
        return if (english > 0 || plain.size > 2) "en" else before
    }

    /**
     * How well a sentence fits the language it was written down in. Measured: the speech service writes English words in Tamil
     * letters and Tamil words in Latin ones, and is as sure of the wrong one as of the right one. Real words tell them apart.
     */
    private fun fits(h: Heard, most: Int): Double {
        val code = code(h.tag)
        val all = split(h.text)
        if (all.isEmpty()) return -1.0
        val own = all.count { has(code, it) }.toDouble()
        // One real Tamil word between English ones is Tamil: “next song play பண்ணு”.
        // Between two that look alike, Tamil and Kannada for one, the service's own doubt decides.
        if (name(code) != null && code != "en" && code !in LATIN) return if (own == 0.0) 0.0 else own / all.size + if (h.sure in 0.01f..0.55f) 0.55 else 0.6
        val strange = all.count { w -> !has(code, w) && latin.any { w in it.value } }
        return (own - strange) / most
    }
    class Choice(val best: Heard, val clear: Boolean) {
        /** Not one known word in it, and the service is not sure either: a wrong guess. */
        val sure = if (clear) best.sure <= 0f || best.sure >= 0.4f else best.sure <= 0f || best.sure >= 0.6f
        /**
         * No need to ask one more language. Measured: Hindi written down in Tamil letters has real Tamil words in it now and
         * then, but the service is never surer of it than 0.57, and of real Tamil never less than 0.61. The English ear says
         * nothing here: it makes “in the window” of a Tamil sentence, and is sure of it.
         */
        val settled = clear && best.sure >= 0.6f && code(best.tag).let { it != "en" && it !in LATIN }
    }
    /** The one that fits best. When nothing speaks for either, the one that comes first in the list. */
    fun pick(all: List<Heard>): Choice? {
        val some = all.filter { it.text.isNotBlank() }
        val most = some.maxOfOrNull { split(it.text).size }?.coerceAtLeast(1) ?: return null
        val best = some.maxBy { fits(it, most) } // the first of equals
        return Choice(best, fits(best, most) >= 0.5)
    }
    /** The language to answer in. An English ear writes “notepad open pannu”: that is Tamil. */
    fun spoken(h: Heard) = code(h.tag).let { if (it == "en") of(h.text, "en") else it }

    /** At first: the phone's own languages and English; Tamil when that leaves room. */
    fun usual(phone: List<String>): List<String> = (phone.map { code(it) }.filter { name(it) != null }.distinct().take(2).let { if (it == listOf("en")) it + "ta" else it } + "en").distinct().take(3)
}
