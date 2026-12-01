package ir.sapioai.android.data

import java.io.IOException
import java.util.UUID
import java.util.concurrent.TimeUnit
import kotlin.coroutines.resume
import kotlin.coroutines.resumeWithException
import kotlinx.coroutines.suspendCancellableCoroutine
import okhttp3.Call
import okhttp3.Callback
import okhttp3.HttpUrl.Companion.toHttpUrlOrNull
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.RequestBody
import okhttp3.RequestBody.Companion.toRequestBody
import okhttp3.Response
import okio.BufferedSink
import org.json.JSONException
import org.json.JSONObject

internal class ApiFailure(val status: Int, val code: String?) : IOException("HTTP $status")

internal class SapioApi(baseUrl: String) {
    private val origin = baseUrl.toHttpUrlOrNull()
    private val client = OkHttpClient.Builder()
        .retryOnConnectionFailure(false)
        .followRedirects(false)
        .followSslRedirects(false)
        .connectTimeout(12, TimeUnit.SECONDS)
        .readTimeout(100, TimeUnit.SECONDS)
        .callTimeout(110, TimeUnit.SECONDS)
        .build()

    val configured: Boolean get() = origin != null

    suspend fun login(email: String, password: String): Session = session(
        post("api/auth/mobile/v1/login", JSONObject().put("email", email).put("password", password)),
    )

    suspend fun refresh(refreshToken: String): Session = session(
        post("api/auth/mobile/v1/refresh", JSONObject().put("refreshToken", refreshToken)),
    )

    suspend fun logout(refreshToken: String) {
        post("api/auth/mobile/v1/logout", JSONObject().put("refreshToken", refreshToken))
    }

    suspend fun chat(
        bearer: String, message: String, conversationId: String?,
        key: UUID, actionId: String? = null, analysisOptions: JSONObject? = null,
    ): JSONObject = post(
        "api/ai/v1/query",
        JSONObject().put("message", message).put("conversationId", conversationId)
            .put("idempotencyKey", key.toString()).put("suggestedActionId", actionId)
            .put("analysisOptions", analysisOptions),
        bearer,
    )

    suspend fun get(path: String, bearer: String, query: Map<String, String> = emptyMap()): JSONObject =
        request("GET", path, bearer, null, query)

    suspend fun post(path: String, body: JSONObject, bearer: String? = null): JSONObject =
        request("POST", path, bearer, body)

    suspend fun put(path: String, body: JSONObject, bearer: String): JSONObject =
        request("PUT", path, bearer, body)

    suspend fun delete(path: String, bearer: String): JSONObject = request("DELETE", path, bearer, null)

    private suspend fun request(
        method: String, path: String, bearer: String?, body: JSONObject?, query: Map<String, String> = emptyMap(),
    ): JSONObject {
        val url = (origin ?: throw IOException("API is not configured")).newBuilder().apply {
            path.split('/').forEach(::addPathSegment)
            query.forEach { (name, value) -> addQueryParameter(name, value) }
        }.build()
        val request = Request.Builder().url(url)
            .header("Accept", "application/json")
            .header("Accept-Language", "fa-IR")
            .header("X-Correlation-Id", UUID.randomUUID().toString())
            .method(method, body?.toString()?.toRequestBody("application/json".toMediaType())?.let(::SingleAttemptBody))
            .apply { bearer?.let { header("Authorization", "Bearer $it") } }
            .build()
        return suspendCancellableCoroutine { continuation ->
            val call = client.newCall(request)
            continuation.invokeOnCancellation { call.cancel() }
            call.enqueue(object : Callback {
                override fun onFailure(call: Call, e: IOException) {
                    continuation.resumeWithException(e)
                }

                override fun onResponse(call: Call, response: Response) {
                    try {
                        continuation.resume(response.use(::decode))
                    } catch (e: IOException) {
                        continuation.resumeWithException(e)
                    }
                }
            })
        }
    }

    private fun decode(response: Response): JSONObject {
        val source = response.body?.source()
        if (source?.request(8L * 1024 * 1024 + 1) == true) throw IOException("Response exceeds limit")
        val text = source?.readUtf8().orEmpty()
        if (!response.isSuccessful) {
            val code = runCatching { JSONObject(text).text("type")?.substringAfterLast('/') }.getOrNull()
            throw ApiFailure(response.code, code)
        }
        return try {
            when {
                text.isBlank() -> JSONObject()
                text.trimStart().startsWith('[') -> JSONObject().put("items", org.json.JSONArray(text))
                else -> JSONObject(text)
            }
        } catch (_: JSONException) {
            throw IOException("Invalid API response")
        }
    }

    private fun session(json: JSONObject): Session = try {
        Session.decode(json)
    } catch (e: JSONException) {
        throw IOException("Invalid session response", e)
    } catch (e: IllegalArgumentException) {
        throw IOException("Invalid session identity", e)
    } catch (e: java.time.DateTimeException) {
        throw IOException("Invalid session expiry", e)
    }
}

private class SingleAttemptBody(private val delegate: RequestBody) : RequestBody() {
    override fun contentType() = delegate.contentType()
    override fun contentLength() = delegate.contentLength()
    override fun isOneShot() = true
    override fun writeTo(sink: BufferedSink) = delegate.writeTo(sink)
}

internal fun JSONObject.text(key: String): String? =
    if (isNull(key)) null else optString(key).takeIf(String::isNotBlank)

internal fun JSONObject.objects(key: String): List<JSONObject> = optJSONArray(key)?.let { array ->
    (0 until array.length()).mapNotNull(array::optJSONObject)
}.orEmpty()
