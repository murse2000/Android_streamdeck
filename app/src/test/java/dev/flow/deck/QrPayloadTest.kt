package dev.flow.deck

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.util.Base64

class QrPayloadTest {
    private val pin = "a".repeat(64)
    private val token = "b".repeat(64)

    @Test
    fun acceptsPcPayload() {
        val endpoint = parseQrPayload("flowdeck://connect?v=1&address=192.168.1.17:8765&pin=$pin&token=$token")
        assertNotNull(endpoint)
        assertEquals("192.168.1.17:8765", endpoint!!.address)
        assertEquals(pin, endpoint.pin)
        assertEquals(token, endpoint.token)
    }

    @Test
    fun rejectsInvalidPayloads() {
        assertNull(parseQrPayload(null))
        assertNull(parseQrPayload("https://example.com/?v=1&address=192.168.1.17:8765&pin=$pin&token=$token"))
        assertNull(parseQrPayload("flowdeck://connect?v=2&address=192.168.1.17:8765&pin=$pin&token=$token"))
        assertNull(parseQrPayload("flowdeck://connect?v=1&address=192.168.1.17&pin=$pin&token=$token"))
        assertNull(parseQrPayload("flowdeck://connect?v=1&address=192.168.1.17:8765&pin=abc&token=$token"))
        assertNull(parseQrPayload("flowdeck://connect?v=1&address=192.168.1.17:8765&pin=$pin&token=short"))
    }

    @Test
    fun validatesIconImages() {
        val png = Base64.getEncoder().encodeToString(byteArrayOf(0x89.toByte(), 0x50, 0x4E, 0x47, 13, 10, 26, 10))
        assertTrue(validIconImage(png))
        assertTrue(validIconImage(""))
        assertFalse(validIconImage("AAAA"))
        assertFalse(validIconImage("not base64!!"))
        assertFalse(validIconImage("A".repeat(9000)))
    }
}
