package app.raptra.phone

import java.math.BigInteger
import java.nio.ByteBuffer
import java.security.AlgorithmParameters
import java.security.GeneralSecurityException
import java.security.KeyFactory
import java.security.KeyPair
import java.security.KeyPairGenerator
import java.security.MessageDigest
import java.security.SecureRandom
import java.security.interfaces.ECPublicKey
import java.security.spec.ECGenParameterSpec
import java.security.spec.ECParameterSpec
import java.security.spec.ECPoint
import java.security.spec.ECPublicKeySpec
import javax.crypto.Cipher
import javax.crypto.KeyAgreement
import javax.crypto.Mac
import javax.crypto.spec.GCMParameterSpec
import javax.crypto.spec.SecretKeySpec

/**
 * What travels between this phone and the PC. The same as Core/PhoneCrypto.cs on the PC, where the packets are described.
 * The relay in the middle sees who posts how much and when, never what.
 */
object Crypto {
    const val SECRET = 32
    private const val KEY = 65
    private const val HELLO: Byte = 1
    private const val WELCOME: Byte = 2
    const val DATA: Byte = 3
    private const val NOTE: Byte = 4
    private val random = SecureRandom()

    fun random(n: Int) = ByteArray(n).also { random.nextBytes(it) }

    fun hmac(key: ByteArray, data: ByteArray): ByteArray = Mac.getInstance("HmacSHA256").run {
        init(SecretKeySpec(if (key.isEmpty()) ByteArray(32) else key, algorithm))
        doFinal(data)
    }

    fun topic(secret: ByteArray, side: String) = "freefall/" + hmac(secret, "freefall topic $side".toByteArray()).copyOf(16).joinToString("") { "%02x".format(it) }

    /** HKDF with SHA-256. */
    fun derive(ikm: ByteArray, salt: ByteArray, info: ByteArray, length: Int): ByteArray {
        val prk = hmac(salt, ikm)
        var out = ByteArray(0)
        var last = ByteArray(0)
        var i = 1
        while (out.size < length) {
            last = hmac(prk, last + info + i.toByte())
            out += last
            i++
        }
        return out.copyOf(length)
    }

    fun seal(key: ByteArray, nonce: ByteArray, plain: ByteArray, bound: ByteArray): ByteArray = gcm(Cipher.ENCRYPT_MODE, key, nonce, bound).doFinal(plain)

    fun open(key: ByteArray, nonce: ByteArray, box: ByteArray, bound: ByteArray): ByteArray? =
        try { gcm(Cipher.DECRYPT_MODE, key, nonce, bound).doFinal(box) } catch (_: GeneralSecurityException) { null }

    private fun gcm(mode: Int, key: ByteArray, nonce: ByteArray, bound: ByteArray) = Cipher.getInstance("AES/GCM/NoPadding").apply {
        init(mode, SecretKeySpec(key, "AES"), GCMParameterSpec(128, nonce))
        updateAAD(bound)
    }

    private fun fixed(n: BigInteger): ByteArray = n.toByteArray().let { b -> if (b.size >= 32) b.copyOfRange(b.size - 32, b.size) else ByteArray(32 - b.size) + b }

    private fun public(pair: KeyPair) = (pair.public as ECPublicKey).w.let { byteArrayOf(4) + fixed(it.affineX) + fixed(it.affineY) }

    private fun agree(mine: KeyPair, theirs: ByteArray): ByteArray {
        if (theirs.size != KEY || theirs[0] != 4.toByte()) throw GeneralSecurityException("not a key")
        val curve = (mine.public as ECPublicKey).params
        val point = ECPoint(BigInteger(1, theirs.copyOfRange(1, 33)), BigInteger(1, theirs.copyOfRange(33, 65)))
        if (!onCurve(point, curve)) throw GeneralSecurityException("not on the curve")
        return KeyAgreement.getInstance("ECDH").run {
            init(mine.private)
            doPhase(KeyFactory.getInstance("EC").generatePublic(ECPublicKeySpec(point, curve)), true)
            generateSecret()
        }
    }

    private fun onCurve(p: ECPoint, c: ECParameterSpec): Boolean {
        val m = (c.curve.field as java.security.spec.ECFieldFp).p
        if (p.affineX >= m || p.affineY >= m) return false
        return p.affineY.pow(2).mod(m) == (p.affineX.pow(3) + c.curve.a * p.affineX + c.curve.b).mod(m)
    }

    class Hello(val packet: ByteArray, val pair: KeyPair)

    fun hello(secret: ByteArray, about: ByteArray): Hello {
        val spec = AlgorithmParameters.getInstance("EC").run { init(ECGenParameterSpec("secp256r1")); getParameterSpec(ECParameterSpec::class.java) }
        val pair = KeyPairGenerator.getInstance("EC").run { initialize(spec, random); generateKeyPair() }
        val head = byteArrayOf(HELLO) + public(pair)
        val nonce = random(12)
        return Hello(head + nonce + seal(derive(secret, ByteArray(0), "freefall hello".toByteArray(), 32), nonce, about, head), pair)
    }

    fun isWelcome(p: ByteArray) = p.isNotEmpty() && p[0] == WELCOME

    fun isNote(p: ByteArray) = p.isNotEmpty() && p[0] == NOTE

    /** What the PC left at the relays for whoever comes while it is not there. */
    fun note(secret: ByteArray, p: ByteArray): ByteArray? =
        if (p.size < 1 + 12 + 16 || !isNote(p)) null else open(derive(secret, ByteArray(0), "freefall note".toByteArray(), 32), p.copyOfRange(1, 13), p.copyOfRange(13, p.size), byteArrayOf(NOTE))

    /** The PC's answer: null when it is not one to this hello, or not from this PC. */
    fun welcomed(secret: ByteArray, mine: Hello, p: ByteArray): Pair<Session, ByteArray>? {
        val at = 1 + 8 + KEY
        if (p.size < at + 12 + 16 || !isWelcome(p)) return null
        val phone = public(mine.pair)
        val pc = p.copyOfRange(9, at)
        val said = open(derive(secret, ByteArray(0), "freefall welcome".toByteArray(), 32), p.copyOfRange(at, at + 12), p.copyOfRange(at + 12, p.size), p.copyOf(at) + phone) ?: return null
        return try {
            val keys = derive(agree(mine.pair, pc), secret, "freefall session".toByteArray() + phone + pc, 64)
            val id = MessageDigest.getInstance("SHA-256").digest(phone + pc).copyOf(8)
            if (!id.contentEquals(p.copyOfRange(1, 9))) null else Session(id, keys.copyOf(32), keys.copyOfRange(32, 64)) to said
        } catch (_: GeneralSecurityException) { null }
    }

    /** The PC shows the same four digits. */
    fun digits(s: Session): String {
        val h = MessageDigest.getInstance("SHA-256").digest("freefall digits".toByteArray() + s.id)
        return "%04d".format((ByteBuffer.wrap(h).int.toLong() and 0xFFFFFFFFL) % 10000)
    }
}

/** One conversation. Each packet has a number that is used once: a copy that somebody sends again does not open. */
class Session(val id: ByteArray, private val send: ByteArray, private val receive: ByteArray) {
    private var next = 0L
    private var highest = 0L
    /** Those of the last WINDOW that came. Two relays deliver out of order, and a piece of a file lets hundreds of pieces of sound go first. */
    private val seen = java.util.BitSet(WINDOW)

    private fun nonce(n: Long): ByteArray = ByteBuffer.allocate(12).putInt(0).putLong(n).array()

    @Synchronized
    fun pack(plain: ByteArray): ByteArray {
        val n = ++next
        val head = ByteBuffer.allocate(17).put(Crypto.DATA).put(id).putLong(n).array()
        return head + Crypto.seal(send, nonce(n), plain, head)
    }

    @Synchronized
    fun unpack(p: ByteArray): ByteArray? {
        if (p.size < 17 + 16 || p[0] != Crypto.DATA || !p.copyOfRange(1, 9).contentEquals(id)) return null
        val n = ByteBuffer.wrap(p, 9, 8).long
        if (n <= 0 || known(n)) return null
        val plain = Crypto.open(receive, nonce(n), p.copyOfRange(17, p.size), p.copyOf(17)) ?: return null
        if (n > highest) {
            if (n - highest >= WINDOW) seen.clear() else for (i in highest + 1..n) seen.clear((i % WINDOW).toInt())
            highest = n
        }
        seen.set((n % WINDOW).toInt())
        return plain
    }

    private fun known(n: Long) = n <= highest && (highest - n >= WINDOW || seen[(n % WINDOW).toInt()])

    private companion object { const val WINDOW = 1024 }
}
