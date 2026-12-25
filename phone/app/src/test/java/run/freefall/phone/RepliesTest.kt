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
        assertEquals("en", Replies.language("Chennai is the capital of தமிழ்நாடு state."))
        assertEquals("ta", Replies.language("காலை வணக்கம்"))
        assertEquals("hi", Replies.language("नमस्ते"))
        assertNull(Replies.language("こんにちは"))
        assertEquals("en", Replies.language("42 %"))
        assertEquals("do it now", Replies.heard("டூ இட் நவ்"))
        assertEquals("இப்பவே பண்ணு", Replies.heard("இப்பவே பண்ணு"))
    }
}
