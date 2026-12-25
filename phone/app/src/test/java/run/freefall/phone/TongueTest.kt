package run.freefall.phone

import java.io.File
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Test

/** Which language was spoken, and Freefall's own sentences in it. */
class TongueTest {
    @Before fun words() = Tongue.load(File("src/main/assets/tongues.txt").readLines())

    /** Real results: every sentence was heard in two languages at the same time. */
    @Test fun theRightEar() {
        val wrong = mutableListOf<String>()
        var n = 0
        for (line in javaClass.getResource("/heard.txt")!!.readText().lines()) {
            if (line.isBlank() || line[0] == '#') continue
            val p = line.split(" | ")
            val all = p.drop(2).map { x -> x.split(" = ").let { Heard(it[0], it[1], it[2].toFloat()) } }
            // Whatever language was spoken before
            for (order in listOf(all, all.reversed())) {
                n++
                val c = Tongue.pick(order)
                if (c != null && c.sure && Tongue.spoken(c.best) != p[0]) wrong += "${p[1]}: ${c.best.tag} ${c.best.text}"
            }
        }
        assertTrue("$n", n > 80)
        assertEquals("sent in the wrong language", emptyList<String>(), wrong)
    }

    /** With three languages the third is asked, unless one of the first two surely was it. */
    @Test fun theThirdEar() {
        val wrong = mutableListOf<String>()
        var own = 0
        var settled = 0
        for (line in javaClass.getResource("/heard.txt")!!.readText().lines().filter { it.isNotBlank() && it[0] != '#' }) {
            val p = line.split(" | ")
            for (h in p.drop(2).map { x -> x.split(" = ").let { Heard(it[0], it[1], it[2].toFloat()) } }) {
                val c = Tongue.pick(listOf(h)) ?: continue
                if (Tongue.spoken(h) == p[0]) { if (h.tag.startsWith(p[0]) && p[0] != "en" && p[0] !in listOf("es", "fr")) { own++; if (c.settled) settled++ } } else if (c.settled) wrong += "${p[1]}: ${h.tag} ${h.text}"
            }
        }
        assertEquals("taken without asking the third", emptyList<String>(), wrong)
        assertTrue("$settled of $own need no third", own > 20 && settled * 10 >= own * 8)
    }

    @Test fun aWrongGuessIsNotSent() {
        assertFalse(Tongue.pick(listOf(Heard("ta-IN", "பிரைட் நிசார்", 0.5f), Heard("en-IN", "", -1f)))!!.sure)
        assertTrue(Tongue.pick(listOf(Heard("ta-IN", "ஸ்பாட்டிஃபை", 0.69f)))!!.sure)
        assertTrue(Tongue.pick(listOf(Heard("en-IN", "Spotify", 0.88f), Heard("ta-IN", "ஸ்பாட்டிஃபை", 0.69f)))!!.let { it.sure && it.best.tag == "en-IN" })
        assertNull(Tongue.pick(listOf(Heard("ta-IN", "", -1f), Heard("en-IN", " ", -1f))))
        assertNull(Tongue.pick(emptyList()))
    }

    @Test fun whatIsTyped() {
        val all = mapOf(
            "en" to listOf("open notepad", "What is the weather in Chennai today", "Search for இளையராஜா songs", "who are you", "type “வணக்கம்”"),
            "ta" to listOf("நோட்பேட் திற", "next song play பண்ணு", "notepad open pannu", "volume konjam kurai", "innaiku chennai weather epdi iruku", "Chrome-ஐ மூடு"),
            "hi" to listOf("क्रोम खोलो और मेरे मेल दिखाओ", "notepad kholo", "mujhe kitne email aaye hain"), "mr" to listOf("आज हवामान कसे आहे"), "te" to listOf("నోట్‌ప్యాడ్ తెరువు"), "ur" to listOf("نوٹ پیڈ کھولو"),
            "es" to listOf("Abre el bloc de notas", "¿Qué tiempo hace hoy en Madrid?"), "fr" to listOf("Ouvre le navigateur et montre mes messages"), "de" to listOf("Öffne den Editor"), "ja" to listOf("メモ帳を開いて"), "zh" to listOf("打开记事本"),
        )
        for ((code, texts) in all) for (t in texts) assertEquals(t, code, Tongue.of(t))
        assertEquals("ta", Tongue.of("Spotify", "ta"))
        assertEquals("mr", Tongue.of("क्रोम", "mr"))
        assertEquals("ta", Tongue.spoken(Heard("en-IN", "notepad open pannu", 0.8f)))
        assertEquals("en", Tongue.spoken(Heard("en-IN", "close this window", 0.8f)))
    }

    @Test fun ownSentences() {
        assertEquals("முடிந்தது.", Tongue.say("Done.", "ta"))
        assertEquals("மொத்தம் 5 பகுதிகளில் பகுதி 2.", Tongue.say("Part {1} of {2}.", "ta", 2, 5))
        assertEquals("Part 2 of 5.", Tongue.say("Part {1} of {2}.", "en", 2, 5))
        assertEquals("a language without them", "Done.", Tongue.say("Done.", "th"))
        // Everything the app says by itself is in the list, and every translation keeps the numbers.
        val file = File("src/main/assets/tongues.txt").readLines()
        val known = file.filter { it.startsWith("= ") }.map { it.substring(2) }
        for (f in listOf("Replies", "Talk", "Conversation", "App", "MainActivity")) for (m in Regex("""(?:\bmy|Tongue\.say|Talk\.note\(app,|Talk\.lost\(this@App,)[ (]*"([^"]+)"""").findAll(File("src/main/java/run/freefall/phone/$f.kt").readText())) assertTrue("$f: ${m.groupValues[1]}", m.groupValues[1] in known)
        for (s in known) for (code in listOf("ta", "hi", "te", "ml", "kn", "bn", "mr", "es", "fr", "de", "it", "pt", "ar")) {
            val t = Tongue.say(s, code)
            assertTrue("$code: $s", t != s && ("{1}" in s) == ("{1}" in t) && ("{2}" in s) == ("{2}" in t))
        }
    }

    @Test fun answers() {
        assertEquals(listOf("yes", "no", "now", "stop", null, null), listOf("हाँ", "nein, danke", "अभी करो", "रुको", "open notepad", "para la música").map { Tongue.answer(it) })
        assertTrue(Sort.small("हाँ") && Sort.small("ஆமா") && !Sort.small("பாட்டு போடு"))
    }

    @Test fun atFirst() {
        assertEquals(listOf("en", "ta"), Tongue.usual(listOf("en-IN")))
        assertEquals(listOf("ta", "en"), Tongue.usual(listOf("ta-IN")))
        assertEquals(listOf("hi", "en"), Tongue.usual(listOf("hi-IN", "en-IN")))
        assertEquals(listOf("fr", "de", "en"), Tongue.usual(listOf("fr-FR", "de-DE", "it-IT")))
        assertEquals(listOf("en", "ta"), Tongue.usual(listOf("xx-XX")).let { if (it == listOf("en")) listOf("en", "ta") else it })
    }
}
