package run.freefall.phone

import kotlinx.serialization.json.Json
import kotlinx.serialization.json.jsonObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

/** The apps of the PC on the first page. */
class ShortcutsTest {
    private val chrome = PcApp("0123456789abcdef", "Google Chrome")
    private val code = PcApp("1111111111111111", "Visual Studio Code")
    private val calc = PcApp("2222222222222222", "Calculator")
    private fun heard(s: String) = PcApp.all(Json.parseToJsonElement(s).jsonObject)

    @Test fun whatThePcHas() {
        assertEquals(listOf(chrome, calc), heard("""{"t":"apps","apps":[["0123456789abcdef","Google Chrome"],["2222222222222222","Calculator"]]}"""))
        assertEquals("only ids it can have made, and only with a name", listOf(calc), heard("""{"apps":[["../../x","Bad"],["0123456789ABCDEF","Bad"],["0123456789abcdef"," "],["0123456789abcdef"],"x",7,["2222222222222222","Calculator"],["2222222222222222","Twice"]]}"""))
        assertTrue(heard("""{"apps":null}""").isEmpty())
        assertTrue(heard("{}").isEmpty())
    }

    @Test fun keptOnThePhone() {
        val all = listOf(chrome, code, PcApp("3333333333333333", "“Notes” [new], ஆப்"))
        assertEquals(all, PcApp.read(PcApp.write(all)))
        assertTrue(PcApp.read("[]").isEmpty())
        assertTrue(PcApp.read("not that").isEmpty())
        assertTrue(PcApp.read("{}").isEmpty())
    }

    @Test fun finding() {
        val all = listOf(chrome, code, calc)
        assertEquals(all, PcApp.find(all, "  "))
        assertEquals(listOf(code), PcApp.find(all, "code vis"))
        assertEquals(listOf(chrome), PcApp.find(all, "CHROME"))
        assertTrue(PcApp.find(all, "chrome code").isEmpty())
    }

    @Test fun onAndOff() {
        assertEquals(listOf(chrome, calc), PcApp.toggled(listOf(chrome), calc))
        assertEquals("by its id, whatever it is called now", listOf(calc), PcApp.toggled(listOf(chrome, calc), chrome.copy(name = "Chrome")))
        val full = List(PcApp.MOST) { PcApp("%016x".format(it), "App $it") }
        assertNull("no room", PcApp.toggled(full, chrome))
        assertEquals("but one can still go", PcApp.MOST - 1, PcApp.toggled(full, full[3])?.size)
    }

    @Test fun aNewName() = assertEquals(listOf(chrome.copy(name = "Chrome 2"), code), PcApp.renamed(listOf(chrome, code), listOf(calc, chrome.copy(name = "Chrome 2"))))
}
