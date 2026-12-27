package run.freefall.phone

import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.jsonObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

/** The button that locks the PC for others. */
class LocksTest {
    private fun state(s: String) = Json.parseToJsonElement(s).jsonObject

    @Test fun oneButtonForBoth() {
        assertEquals(Locks(display = true, input = true), Locks().toggled())
        assertEquals(Locks(), Locks(display = true, input = true).toggled())
        assertEquals("half of it: the button opens", Locks(), Locks(display = true).toggled())
        assertEquals(Locks(), Locks(input = true).toggled())
    }

    @Test fun whatThePcSays() {
        assertNull("an older PC", Locks.of(state("""{"t":"state","locked":false}""")))
        assertNull(Locks.of(null))
        assertEquals(Locks(display = true), Locks.of(state("""{"lock":{"display":true,"input":false,"note":null}}""")))
        assertEquals(Locks(), Locks.of(state("""{"lock":{}}""")))
    }

    @Test fun whatThePhoneSays() = assertEquals("""{"display":true,"input":false,"n":17}""", JsonObject(Locks(display = true).message(17)).toString())

    @Test fun words() {
        assertEquals("Display, keyboard and mouse are locked", Locks(display = true, input = true).words())
        assertEquals("Not locked", Locks().words())
    }
}
