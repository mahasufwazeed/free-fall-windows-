package run.freefall.phone

import android.content.Context
import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import android.util.Base64
import java.security.GeneralSecurityException
import java.security.KeyStore
import javax.crypto.Cipher
import javax.crypto.KeyGenerator
import javax.crypto.SecretKey
import javax.crypto.spec.GCMParameterSpec
import org.json.JSONArray

/** What the phone keeps: the PC with its secret, sealed with a key that never leaves the phone's own keystore, and a few choices. */
class Store(context: Context) {
    private val p = context.getSharedPreferences("freefall", Context.MODE_PRIVATE)

    private fun key(): SecretKey {
        val ks = KeyStore.getInstance("AndroidKeyStore").apply { load(null) }
        (ks.getKey(NAME, null) as? SecretKey)?.let { return it }
        return KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore").run {
            init(KeyGenParameterSpec.Builder(NAME, KeyProperties.PURPOSE_ENCRYPT or KeyProperties.PURPOSE_DECRYPT).setBlockModes(KeyProperties.BLOCK_MODE_GCM).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE).setKeySize(256).build())
            generateKey()
        }
    }

    var pc: Pc?
        get() {
            val box = p.getString("secret", null)?.let { Base64.decode(it, Base64.NO_WRAP) } ?: return null
            val secret = try {
                Cipher.getInstance("AES/GCM/NoPadding").run { init(Cipher.DECRYPT_MODE, key(), GCMParameterSpec(128, box, 0, 12)); doFinal(box, 12, box.size - 12) }
            } catch (_: GeneralSecurityException) { return null }
            return Pc(p.getString("id", "")!!, p.getString("name", "")!!, secret, p.getString("relays", "")!!)
        }
        set(v) {
            if (v == null) { p.edit().remove("secret").remove("id").remove("name").remove("relays").remove("recent").apply(); return }
            val c = Cipher.getInstance("AES/GCM/NoPadding").apply { init(Cipher.ENCRYPT_MODE, key()) }
            p.edit().putString("secret", Base64.encodeToString(c.iv + c.doFinal(v.secret), Base64.NO_WRAP)).putString("id", v.id).putString("name", v.name).putString("relays", v.relays).apply()
        }

    /** What is spoken: a language tag, or "" for the phone's own. */
    var language: String
        get() = p.getString("language", null) ?: ""
        set(v) = p.edit().putString("language", v).apply()
    var aloud: Boolean
        get() = p.getBoolean("aloud", false)
        set(v) = p.edit().putBoolean("aloud", v).apply()
    var recent: List<String>
        get() = try { JSONArray(p.getString("recent", "[]")).let { a -> List(a.length()) { a.getString(it) } } } catch (_: org.json.JSONException) { emptyList() }
        set(v) = p.edit().putString("recent", JSONArray(v.distinct().take(6)).toString()).apply()

    private companion object { const val NAME = "freefall-pc" }
}
