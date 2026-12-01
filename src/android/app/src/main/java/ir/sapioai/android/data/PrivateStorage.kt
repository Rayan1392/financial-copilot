package ir.sapioai.android.data

import android.content.Context
import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import android.util.AtomicFile
import java.io.File
import java.io.FileNotFoundException
import java.io.IOException
import java.security.KeyStore
import javax.crypto.Cipher
import javax.crypto.KeyGenerator
import javax.crypto.SecretKey
import javax.crypto.spec.GCMParameterSpec
import org.json.JSONObject

internal class PrivateStorage(context: Context) {
    private val directory = context.noBackupFilesDir
    private val storageKey = "sapio-android-private-v1"

    @Synchronized
    fun read(name: String): JSONObject? {
        val bytes = try {
            file(name).readFully()
        } catch (_: FileNotFoundException) {
            return null
        }
        if (bytes.size < 29 || bytes[0] != 1.toByte()) throw IOException("Invalid private data")
        val cipher = Cipher.getInstance("AES/GCM/NoPadding")
        cipher.init(Cipher.DECRYPT_MODE, key(), GCMParameterSpec(128, bytes, 1, 12))
        cipher.updateAAD(name.encodeToByteArray())
        return JSONObject(cipher.doFinal(bytes, 13, bytes.size - 13).decodeToString())
    }

    @Synchronized
    fun write(name: String, json: JSONObject) {
        val cipher = Cipher.getInstance("AES/GCM/NoPadding")
        cipher.init(Cipher.ENCRYPT_MODE, key())
        cipher.updateAAD(name.encodeToByteArray())
        check(cipher.iv.size == 12)
        val data = byteArrayOf(1) + cipher.iv + cipher.doFinal(json.toString().encodeToByteArray())
        val file = file(name)
        val stream = file.startWrite()
        try {
            stream.write(data)
            file.finishWrite(stream)
        } catch (e: IOException) {
            file.failWrite(stream)
            throw e
        }
    }

    @Synchronized
    fun delete(name: String) = file(name).delete()

    @Synchronized
    fun keepOnlyDraft(name: String) {
        directory.list().orEmpty()
            .map { it.substringBefore('.') }
            .filter { it.startsWith("draft-") && it != name }
            .distinct()
            .forEach { file(it).delete() }
    }

    private fun file(name: String) = AtomicFile(File(directory, name))

    private fun key(): SecretKey {
        val store = KeyStore.getInstance("AndroidKeyStore").apply { load(null) }
        (store.getKey(storageKey, null) as? SecretKey)?.let { return it }
        return KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore").run {
            init(KeyGenParameterSpec.Builder(storageKey, KeyProperties.PURPOSE_ENCRYPT or KeyProperties.PURPOSE_DECRYPT)
                .setBlockModes(KeyProperties.BLOCK_MODE_GCM)
                .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
                .build())
            generateKey()
        }
    }
}
