package app.raptra.phone

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class NewerTest {
    private fun release(name: String, url: String) = """{"tag_name":"v0.13.0","name":"$name","assets":[{"name":"RaptraSetup.exe","size":5,"browser_download_url":"https://github.com/x"},{"name":"Raptra-Android.apk","size":43993843,"browser_download_url":"$url"}]}"""
    private val good = "https://github.com/mahasufwazeed/free-fall-windows-/releases/download/v0.13.0/Raptra-Android.apk"

    @Test fun whatGitHubSays() {
        val r = Newer.read(release("Raptra 0.13.0 and Raptra for Android 1.7.0", good))!!
        assertEquals("1.7.0 41 $good", "${r.version} ${r.megabytes} ${r.file}")
        val moved = good.replace("free-fall-windows-", "raptra")
        assertEquals("the address the project may move to", moved, Newer.read(release("Raptra 1.0.0 and Raptra for Android 2.0.0", moved))!!.file)
        assertNull("only for the PC", Newer.read(release("Raptra 0.13.1", good)))
        assertNull("a file from elsewhere", Newer.read(release("Raptra for Android 1.7.0", "https://example.com/Raptra-Android.apk")))
        assertNull(Newer.read("<html>"))
        assertNull(Newer.read("[]"))
    }

    @Test fun whichIsNewer() {
        assertTrue(Newer.after("1.7.0", "1.6.0"))
        assertTrue(Newer.after("1.10.0", "1.9.9"))
        assertTrue(Newer.after("2.0", "1.9.9"))
        assertFalse(Newer.after("1.6.0", "1.6.0"))
        assertFalse(Newer.after("1.5.9", "1.6.0"))
        assertFalse(Newer.after("next", "1.6.0"))
    }
}
