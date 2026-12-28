package app.raptra.phone

import android.content.Context
import android.os.LocaleList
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
    private val p = context.getSharedPreferences("raptra", Context.MODE_PRIVATE)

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
            if (v == null) { p.edit().remove("secret").remove("id").remove("name").remove("relays").remove("recent").remove("shortcuts").apply(); return }
            val c = Cipher.getInstance("AES/GCM/NoPadding").apply { init(Cipher.ENCRYPT_MODE, key()) }
            p.edit().putString("secret", Base64.encodeToString(c.iv + c.doFinal(v.secret), Base64.NO_WRAP)).putString("id", v.id).putString("name", v.name).putString("relays", v.relays).apply()
        }

    /** What the user speaks, up to three: "en", "ta". */
    var languages: List<String>
        get() = p.getString("languages", null)?.split(',')?.filter { Tongue.name(it) != null }?.takeIf { it.isNotEmpty() }
            ?: (listOfNotNull(p.getString("language", null)?.takeIf { it.isNotEmpty() }?.let { Tongue.code(it) }) + Tongue.usual(LocaleList.getDefault().let { l -> List(l.size()) { l[it].toLanguageTag() } })).distinct().take(3)
        set(v) = p.edit().putString("languages", v.joinToString(",")).apply()
    /** The language spoken last. */
    var tongue: String
        get() = p.getString("tongue", null) ?: languages.first()
        set(v) { if (v != tongue) p.edit().putString("tongue", v).apply() }
    /** For the speech service, the last one first. */
    val tags: List<String> get() = languages.sortedByDescending { it == tongue }.map { if (it == "en") "en-$accent" else Tongue.tag(it) }
    /** The PC said that it is online through a phone itself. */
    var hotspot: Boolean
        get() = p.getBoolean("hotspot", false)
        set(v) { if (v != hotspot) p.edit().putBoolean("hotspot", v).apply() }
    /** On the live page the Live model of the PC listens, when it has one. Off: only commands and requests, as on the first page. */
    var agent: Boolean
        get() = p.getBoolean("agent", true)
        set(v) = p.edit().putBoolean("agent", v).apply()
    /** Raptra talks on this phone. */
    var talk: Boolean
        get() = p.getBoolean("talk", true)
        set(v) = p.edit().putBoolean("talk", v).apply()
    /** Also to what was typed. */
    var talkTyped: Boolean
        get() = p.getBoolean("talkTyped", true)
        set(v) = p.edit().putBoolean("talkTyped", v).apply()
    /** Also out loud when the app is not on the screen. With headphones it always does. */
    var talkAway: Boolean
        get() = p.getBoolean("talkAway", false)
        set(v) = p.edit().putBoolean("talkAway", v).apply()
    /** Opens the microphone after a question. */
    var listens: Boolean
        get() = p.getBoolean("listens", true)
        set(v) = p.edit().putBoolean("listens", v).apply()
    /** “Hey Raptra”: with the app open; also when it is closed; also when the phone is locked. */
    var hey: Boolean
        get() = p.getBoolean("hey", false)
        set(v) = p.edit().putBoolean("hey", v).apply()
    var heyAway: Boolean
        get() = p.getBoolean("heyAway", false)
        set(v) = p.edit().putBoolean("heyAway", v).apply()
    var heyLocked: Boolean
        get() = p.getBoolean("heyLocked", false)
        set(v) = p.edit().putBoolean("heyLocked", v).apply()
    /** The English of the voice: a country. */
    var accent: String
        get() = p.getString("accent", null) ?: "IN"
        set(v) = p.edit().putString("accent", v).apply()
    var speed: Float
        get() = p.getFloat("speed", 1f)
        set(v) = p.edit().putFloat("speed", v).apply()
    var recent: List<String>
        get() = try { JSONArray(p.getString("recent", "[]")).let { a -> List(a.length()) { a.getString(it) } } } catch (_: org.json.JSONException) { emptyList() }
        set(v) = p.edit().putString("recent", JSONArray(v.distinct().take(6)).toString()).apply()

    /** The apps of the PC on the first page, as text. */
    var shortcuts: String
        get() = p.getString("shortcuts", null) ?: "[]"
        set(v) = p.edit().putString("shortcuts", v).apply()

    private companion object { const val NAME = "raptra-pc" }
}
