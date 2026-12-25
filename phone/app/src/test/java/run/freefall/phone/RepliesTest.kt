package run.freefall.phone

import kotlinx.serialization.json.Json
import kotlinx.serialization.json.jsonObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

/** What the phone says, and what it must not say. */
class RepliesTest {
    private val r = Replies()
    init { Tongue.load(java.io.File("src/main/assets/tongues.txt").readLines()) }
    private var now = 1000L
    private fun state(s: String) = Json.parseToJsonElement(s).jsonObject
    /** The state stays like this for a while: everything that is said meanwhile. */
    private fun during(s: String, ms: Long = 1000, delivered: Boolean = true): List<Replies.Say> {
        val o = state(s)
        val all = mutableListOf<Replies.Say>()
        val end = now + ms
        while (now < end) { r.look(o, delivered, now)?.let { all += it }; now += 100 }
        return all
    }
    private fun ask(before: String = """{"busy":false,"line":"Ready"}""", spoken: Boolean = true) = r.asked(state(before), spoken, now)
    private fun words(all: List<Replies.Say>) = all.map { it.words }

    private val before = """{"busy":false,"line":"Done","task":{"id":"t1","ended":true,"landed":true},"answer":"Old news"}"""

    @Test fun aCommand() {
        ask(before)
        assertEquals(emptyList<String>(), words(during(before, 900)))
        assertEquals(listOf("Volume 40 %"), words(during("""{"busy":false,"line":"Volume 40 %","task":{"id":"t2","ended":true,"landed":true}}""")))
        assertFalse(r.open)
        assertEquals("once", emptyList<String>(), words(during("""{"busy":false,"line":"Ready","task":{"id":"t2","ended":true,"landed":true}}""")))
    }

    @Test fun aTaskWithAnAnswer() {
        ask()
        val busy = """{"busy":true,"line":"Thinking","task":{"id":"t2","ended":false,"landed":false}}"""
        assertEquals(listOf("I am on it."), words(during(busy, 6000)))
        // The answer comes a moment after the end
        assertEquals(emptyList<String>(), words(during("""{"busy":false,"line":"Done","task":{"id":"t2","ended":true,"landed":true}}""", 200)))
        assertEquals(listOf("There are 3 trains."), words(during("""{"busy":false,"line":"Done","answer":"There are 3 trains.","task":{"id":"t2","ended":true,"landed":true}}""")))
    }

    @Test fun typedNeedsNoIAmOnIt() {
        ask(spoken = false)
        assertEquals(emptyList<String>(), words(during("""{"busy":true,"task":{"id":"t2","ended":false}}""", 5000)))
        assertEquals(listOf("Done."), words(during("""{"busy":false,"line":"Done","task":{"id":"t2","ended":true,"landed":true}}""")))
    }

    @Test fun whatWentWrong() {
        for ((problem, said) in listOf("There is no single “safe” to click" to "That did not work. There is no single “safe” to click.", "Stopped by you" to "Stopped.", "You took over" to "I stopped, because someone used the PC.", "" to "That did not work.")) {
            ask()
            assertEquals(listOf(said), words(during("""{"busy":false,"line":"Needs a look","task":{"id":"t${now}","ended":true,"landed":false,"problem":"$problem"}}""")))
        }
    }

    /** Only "இப்பவே" of "இப்பவே பண்ணு" was heard: the question stays, and the phone asks for the answer once more. */
    @Test fun halfAnAnswer() {
        fun q(again: Int, id: String = "q1") = """{"busy":true,"lang":"ta","task":{"id":"t2","ended":false},"question":{"id":"$id","ask":"“Delete account” அழுத்தட்டுமா?","hands":false,"again":$again}}"""
        ask()
        assertEquals(1, during(q(2)).size)
        ask(q(2))
        val more = during(q(3), 3000)
        assertEquals(listOf(Tongue.say("I did not get that. Please say it again.", "ta")), words(more))
        assertTrue(more[0].listen && more[0].words[0].code in 0x0B80..0x0BFF)
        assertEquals("a PC that does not count", emptyList<String>(), words(during(q(3).replace(",\"again\":3", ""))))
        assertEquals("a new question is asked as ever", 1, during(q(3, "q2")).size)
    }

    private val asking = """{"busy":true,"line":"Waiting for you","task":{"id":"t2","ended":false},"question":{"id":"q1","ask":"Press “Delete account”?","why":"This cannot be undone","hands":false}}"""

    @Test fun aQuestion() {
        ask()
        val said = during(asking, 3000)
        assertEquals(1, said.size)
        assertEquals("I need your answer. Press “Delete account”? This cannot be undone. Should I?", said[0].words)
        assertTrue(said[0].listen)
        ask(asking) // "do it now" is no new request
        assertEquals("not again", emptyList<String>(), words(during(asking, 500)))
        assertEquals(listOf("The old account is gone."), words(during("""{"busy":false,"answer":"The old account is gone.","task":{"id":"t2","ended":true,"landed":true}}""")))
    }

    @Test fun aPasswordNeedsAFinger() {
        ask()
        val said = during(asking.replace("\"hands\":false", "\"hands\":true"))
        assertFalse(said.single().listen)
        assertTrue("tap it" in said.single().words)
    }

    @Test fun aQuestionOfTheModel() {
        ask()
        val said = during("""{"busy":false,"asks":"Which Anna do you mean?","task":{"id":"t2","ended":true,"landed":false}}""").single()
        assertEquals("Which Anna do you mean?", said.words)
        assertTrue(said.listen)
    }

    @Test fun thePartsOfALongTask() {
        ask()
        fun plan(a: String, b: String) = """{"busy":true,"task":{"id":"t2","ended":false},"plan":[{"text":"Open the mail","state":"$a"},{"text":"Write to Anna","state":"$b"}]}"""
        assertEquals(listOf("Part 1 of 2. Open the mail."), words(during(plan("active", "later"), 4000)))
        assertEquals(listOf("Part 2 of 2. Write to Anna."), words(during(plan("done", "active"), 4000)))
    }

    @Test fun nothingWithoutARequest() {
        assertEquals(emptyList<String>(), words(during("""{"busy":false,"answer":"Something the PC did by itself","task":{"id":"t9","ended":true,"landed":true}}""")))
        ask()
        assertEquals("not there yet", emptyList<String>(), words(during("""{"busy":false,"line":"Ready"}""", 8000, delivered = false)))
    }

    @Test fun theSameAnswerTwice() {
        val s = """{"busy":false,"answer":"I will remember: room 412"}"""
        ask(s)
        assertEquals(listOf("I will remember: room 412"), words(during(s, 6000)))
        ask("""{"busy":false}""")
        assertEquals("a note", listOf("The PC is locked."), words(during("""{"busy":false,"note":"The PC is locked."}""")))
    }

    /** Asked in Tamil, answered in Tamil. The PC sends its own words in that language already. */
    @Test fun inTheLanguageOfTheRequest() {
        fun ta(s: String) = s.replaceFirst("{", """{"lang":"ta",""")
        ask()
        assertEquals(listOf("இதோ, பார்க்கிறேன்."), words(during(ta("""{"busy":true,"line":"யோசிக்கிறேன்","news":false,"task":{"id":"t2","ended":false}}"""), 3000)))
        assertEquals("only the name of a state", listOf("முடிந்தது."), words(during(ta("""{"busy":false,"line":"முடிந்தது","news":false,"task":{"id":"t2","ended":true,"landed":true}}"""))))
        ask()
        assertEquals(listOf("ஒலி அளவு 40%"), words(during(ta("""{"busy":false,"line":"ஒலி அளவு 40%","news":true,"task":{"id":"t3","ended":true,"landed":true}}"""))))
        ask()
        val q = during(ta(asking.replace("Press “Delete account”?", "“Delete account” அழுத்தட்டுமா?").replace("This cannot be undone", "இதைத் திரும்பப் பெற முடியாது")), 500).single()
        assertEquals("உங்கள் பதில் வேண்டும். “Delete account” அழுத்தட்டுமா? இதைத் திரும்பப் பெற முடியாது. செய்யட்டுமா?", q.words)
        assertTrue(q.listen)
        r.drop()
        for ((end, problem, said) in listOf(Triple("stopped", "நீங்கள் நிறுத்திவிட்டீர்கள்", "நிறுத்திவிட்டேன்."), Triple("taken", "நீங்களே எடுத்தீர்கள்", "யாரோ கணினியைப் பயன்படுத்தியதால் நிறுத்திவிட்டேன்."), Triple("", "மாடலை அடைய முடியவில்லை", "அது வேலை செய்யவில்லை. மாடலை அடைய முடியவில்லை."), Triple("", "அது வேலை செய்யவில்லை", "அது வேலை செய்யவில்லை."))) {
            ask()
            assertEquals(listOf(said), words(during(ta("""{"busy":false,"news":true,"line":"x","task":{"id":"t${now}","ended":true,"landed":false,"problem":"$problem","end":"$end"}}"""))))
        }
        ask()
        assertEquals("the next one in English", listOf("Done."), words(during("""{"lang":"en","busy":false,"line":"Done","news":false,"task":{"id":"t99","ended":true,"landed":true}}""")))
    }

    @Test fun neverItsOwnYesInAnyLanguage() {
        for (n in Tongue.names) for (s in listOf("I am on it.", "I need your answer.", "Should I?", "Done.", "Stopped.", "I will do that next.", "I stopped listening.", "That did not work.")) {
            val t = Tongue.say(s, n.code)
            assertNull("${n.code}: $t", Tongue.answer(t))
            assertFalse("${n.code}: $t", Regex("(^|\\s)(ஆமா|சரி|பண்ணு|இப்பவே பண்ணு|yes|ok|okay|do it|do it now)([\\s.,?!]|$)", RegexOption.IGNORE_CASE).containsMatchIn(t))
        }
    }

    /** The PC may be in the same room, with a question open. */
    @Test fun neverItsOwnYes() {
        val yes = Regex("""(?i)\b(yes|ok|okay|do it|do it now|go ahead|freefall)\b""")
        val all = mutableListOf<String>()
        ask(); all += words(during(asking))
        ask(); r.drop(); ask(); all += words(during(asking.replace("\"hands\":false", "\"hands\":true").replace("q1", "q2")))
        r.drop(); ask(); all += words(during("""{"busy":true,"task":{"id":"t2","ended":false}}""", 3000))
        all += words(during("""{"busy":false,"answer":"Freefall is open.","task":{"id":"t2","ended":true,"landed":true}}"""))
        assertEquals(4, all.size)
        for (w in all) assertNull(w, yes.find(Replies.speakable(w)))
    }

    @Test fun asAPersonWouldSayIt() {
        assertEquals("Prices Bread is 40 rupees. Milk and tea: a link", Replies.speakable("## Prices\n- **Bread** is 40 rupees\n- Milk & tea: https://example.com/a?b=c").replace("Prices.", "Prices"))
        assertEquals("Press Save now", Replies.speakable("Press “Save” `now`"))
        val long = Replies.speakable("This is a sentence. ".repeat(60))
        assertTrue(long.length < 480 && long.endsWith("a sentence. The rest is on the screen."))
        assertTrue(Replies.speakable("word ".repeat(300)).length < 480)
        assertEquals("Version 1.2.3 is at 50%", Replies.speakable("Version 1.2.3 is at 50%"))
    }

    @Test fun languages() {
        assertEquals("en", Tongue.of("Chennai is the capital of தமிழ்நாடு state."))
        assertEquals("ta", Tongue.of("காலை வணக்கம்"))
        assertEquals("hi", Tongue.of("नमस्ते"))
        assertEquals("en", Tongue.of("42 %"))
        assertEquals("ta", Tongue.of("42 %", "ta"))
    }
}
