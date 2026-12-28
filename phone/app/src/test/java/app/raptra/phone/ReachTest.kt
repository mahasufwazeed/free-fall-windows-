package app.raptra.phone

import java.io.IOException
import java.net.InetAddress
import java.net.ServerSocket
import java.net.Socket
import org.junit.Assert.assertEquals
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test

class ReachTest {
    private val here = InetAddress.getByAddress(byteArrayOf(127, 0, 0, 1))
    /** Nobody listens there. */
    private val nobody = InetAddress.getByName("::1")
    private val nowhere = InetAddress.getByAddress(byteArrayOf(192.toByte(), 0, 2, 1))

    @Test fun `an address nobody listens at does not keep it from the other one`() {
        ServerSocket(0, 5, here).use { server ->
            val all = mutableListOf<Socket>()
            val t = System.nanoTime()
            reach(listOf(nobody, nowhere, here), server.localPort, 8000) { synchronized(all) { all.add(it) } }.use { s ->
                assertTrue(s.isConnected && !s.isClosed)
                assertEquals(here, s.inetAddress)
                assertTrue("only the one that is used stays open", all.filter { it !== s }.all { it.isClosed })
            }
            assertTrue("within a second", (System.nanoTime() - t) / 1_000_000 < 1500)
        }
    }

    @Test fun `nobody anywhere is said`() {
        val port = ServerSocket(0, 1, here).use { it.localPort }
        assertThrows(IOException::class.java) { reach(listOf(here), port, 3000) }
        assertThrows(IOException::class.java) { reach(emptyList(), port, 3000) }
        assertThrows(IOException::class.java) { reach(listOf(nowhere), port, 400) }
    }
}
