package app.raptra.phone

import java.security.MessageDigest
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import org.junit.Assert.assertTrue
import org.junit.Assume.assumeNotNull
import org.junit.Test

/**
 * The phone's own code against a PC anywhere in the world, over the real relays: there runs `Raptra.Tests far <word> <minutes>`,
 * here the same word is in RAPTRA_FAR, or several with commas for several PCs. Each time as in a network that lets less through.
 */
class FarTest {
    @Test fun fromAnywhere() {
        val words = System.getenv("RAPTRA_FAR")
        assumeNotNull(words)
        val nets = listOf<Pair<String, (Int) -> Boolean>>("an open network" to { false }, "one without port 8883" to { it == 8883 }, "one that lets only web pages through" to { it != 443 }, "one that answers no names" to { false })
        val net = Names.network
        val said = StringBuilder()
        var all = true
        try {
            for ((n, word) in words!!.split(',').withIndex()) for ((name, blocks) in nets) {
                val secret = MessageDigest.getInstance("SHA-256").digest(word.toByteArray())
                swallowed = blocks
                if ("names" in name) Names.network = { throw java.net.UnknownHostException(it) }
                val began = System.nanoTime()
                fun ms() = (System.nanoTime() - began) / 1_000_000
                val here = CountDownLatch(1)
                val told = CountDownLatch(1)
                val done = CountDownLatch(1)
                var asked = false
                lateinit var link: Link
                link = Link(Pc("far", "TEST-PC", secret, ""), "Far", object : Link.Told {
                    override fun line(now: Link.Line) { if (now == Link.Line.Here) here.countDown() }
                    override fun arrived(id: String) = told.countDown()
                    override fun said(o: JsonObject) { if (asked && o.text("line") != "Did 0") done.countDown() }
                })
                val linked = here.await(45, TimeUnit.SECONDS)
                val a = ms()
                asked = true
                link.ask("do", mapOf("text" to JsonPrimitive("volume 40, $name")))
                val arrived = told.await(15, TimeUnit.SECONDS) && done.await(15, TimeUnit.SECONDS)
                val line = "PC ${n + 1}, phone on $name: linked $linked after $a ms, order there and answered $arrived after ${ms() - a} ms"
                println("FAR $line")
                said.appendLine(line)
                all = all && linked && arrived
                link.end()
                Thread.sleep(1500)
            }
        } finally { swallowed = null; Names.network = net }
        assertTrue(said.toString(), all)
    }
}
