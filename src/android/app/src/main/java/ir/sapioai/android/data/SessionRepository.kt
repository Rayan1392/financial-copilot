package ir.sapioai.android.data

import java.io.IOException
import java.time.Instant
import java.util.UUID
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.NonCancellable
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext
import org.json.JSONObject

internal data class Actor(val userId: UUID, val tenantId: UUID, val email: String?) {
    val draftName: String get() = "draft-$tenantId-$userId"
    fun matches(other: Actor) = userId == other.userId && tenantId == other.tenantId
}

internal class Session(val actor: Actor, val accessToken: String, val accessExpiry: Instant, val refreshToken: String) {
    companion object {
        fun decode(json: JSONObject): Session {
            val user = json.getJSONObject("user")
            return Session(
                Actor(UUID.fromString(user.getString("userId")), UUID.fromString(user.getString("tenantId")), user.text("email")),
                json.getString("accessToken").requireNotBlank(), Instant.parse(json.getString("accessTokenExpiresAt")),
                json.getString("refreshToken").requireNotBlank(),
            )
        }

        private fun String.requireNotBlank(): String = takeIf(String::isNotBlank) ?: throw IOException("Missing token")
    }
}

internal class SessionEnded : IOException("Sign in required")

internal class SessionRepository(private val api: SapioApi, private val storage: PrivateStorage) {
    private val mutex = Mutex()
    private var current: Session? = null
    private val sessionFile = "native-session"

    suspend fun restore(waitUntilConnected: suspend () -> Unit): Actor? = mutex.withLock {
        val saved = try {
            withContext(Dispatchers.IO) { storage.read(sessionFile) }
        } catch (e: CancellationException) {
            throw e
        } catch (_: Exception) {
            withContext(Dispatchers.IO) { storage.delete(sessionFile) }
            return@withLock null
        } ?: return@withLock null

        waitUntilConnected()
        rotate(saved.getString("refreshToken"), saved.getString("userId"), saved.getString("tenantId")).actor
    }

    suspend fun login(email: String, password: String): Actor = mutex.withLock {
        val session = api.login(email, password)
        replace(session)
        session.actor
    }

    suspend fun token(actor: Actor, rejectedToken: String? = null): String = mutex.withLock {
        val session = current?.takeIf { it.actor.matches(actor) } ?: throw SessionEnded()
        if (session.accessToken != rejectedToken && session.accessExpiry.isAfter(Instant.now().plusSeconds(20))) {
            return@withLock session.accessToken
        }
        rotate(session.refreshToken, actor.userId.toString(), actor.tenantId.toString()).accessToken
    }

    suspend fun logout(actor: Actor, onLocalCleared: () -> Unit) {
        val refresh = mutex.withLock {
            val session = current?.takeIf { it.actor.matches(actor) }
            current = null
            withContext(NonCancellable + Dispatchers.IO) {
                storage.delete(sessionFile)
                storage.delete(actor.draftName)
            }
            session?.refreshToken
        }
        onLocalCleared()
        refresh?.let { api.logout(it) }
    }

    private suspend fun rotate(refresh: String, userId: String, tenantId: String): Session {
        // Remove the previous token before sending so a process restart never replays an ambiguous rotation.
        withContext(Dispatchers.IO) { storage.delete(sessionFile) }
        current = null
        val replacement = try {
            api.refresh(refresh)
        } catch (_: IOException) {
            throw SessionEnded()
        }
        if (replacement.actor.userId.toString() != userId || replacement.actor.tenantId.toString() != tenantId) {
            throw SessionEnded()
        }
        replace(replacement)
        return replacement
    }

    private suspend fun replace(session: Session) {
        withContext(Dispatchers.IO) {
            storage.write(sessionFile, JSONObject().put("refreshToken", session.refreshToken)
                .put("userId", session.actor.userId.toString()).put("tenantId", session.actor.tenantId.toString()))
        }
        current = session
    }
}
