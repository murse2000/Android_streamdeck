package dev.flow.deck

import java.io.IOException
import java.security.cert.CertificateException
import javax.net.ssl.SSLException
import javax.net.ssl.SSLHandshakeException
import javax.net.ssl.SSLPeerUnverifiedException
import org.junit.Assert.*
import org.junit.Test

class ConnectionTest {
    @Test fun retryAfterServerRestart() {
        assertFalse(authenticationFailed(SSLException("connection reset"),null))
        assertFalse(authenticationFailed(IOException(),503))
    }

    @Test fun stopOnInvalidCredentials() {
        assertTrue(authenticationFailed(IOException(),401))
        assertTrue(authenticationFailed(IOException(),403))
        assertTrue(authenticationFailed(SSLPeerUnverifiedException("peer"),null))
        val failure=SSLHandshakeException("handshake").initCause(CertificateException("certificate mismatch"))
        assertTrue(authenticationFailed(failure,null))
    }
}
