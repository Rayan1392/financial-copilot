package ir.sapioai.android.data

import java.io.IOException
import java.util.UUID
import java.util.concurrent.TimeUnit
import kotlinx.coroutines.runBlocking
import okhttp3.mockwebserver.MockResponse
import okhttp3.mockwebserver.MockWebServer
import okhttp3.mockwebserver.SocketPolicy
import org.json.JSONObject
import org.junit.Assert.*
import org.junit.Test

class WorkspaceContractTest {
    @Test
    fun `chat uses shared request and retains correlation with one transmission`() = runBlocking {
        MockWebServer().use { server ->
            server.enqueue(MockResponse().setBody("""{"conversationId":"conversation","messageId":"user","assistantMessageId":"answer"}"""))
            val key = UUID.randomUUID()
            val api = SapioApi(server.url("/").toString())
            val result = api.chat("demo-token", "P/E فولاد", null, key)
            val request = checkNotNull(server.takeRequest(1, TimeUnit.SECONDS))
            val payload = JSONObject(request.body.readUtf8())
            assertEquals("/api/ai/v1/query", request.path)
            assertEquals("POST", request.method)
            assertEquals("Bearer demo-token", request.getHeader("Authorization"))
            assertEquals("fa-IR", request.getHeader("Accept-Language"))
            assertNotNull(request.getHeader("X-Correlation-Id"))
            assertEquals("P/E فولاد", payload.getString("message"))
            assertEquals(key.toString(), payload.getString("idempotencyKey"))
            assertEquals("conversation", result.getString("conversationId"))
            assertEquals(1, server.requestCount)
        }
    }

    @Test
    fun `chat never follows retry after service unavailable`() = runBlocking {
        MockWebServer().use { server ->
            server.enqueue(MockResponse().setResponseCode(503).setHeader("Retry-After", "0"))
            server.enqueue(MockResponse().setBody("{}"))
            val api = SapioApi(server.url("/").toString())
            val error = runCatching { api.chat("test", "سلام", null, UUID.randomUUID()) }.exceptionOrNull()
            assertEquals(503, (error as ApiFailure).status)
            assertEquals(1, server.requestCount)
        }
    }

    @Test
    fun `lost query response never resends the posted request`() = runBlocking {
        MockWebServer().use { server ->
            server.enqueue(MockResponse().setSocketPolicy(SocketPolicy.DISCONNECT_AFTER_REQUEST))
            server.enqueue(MockResponse().setBody("{}"))
            val api = SapioApi(server.url("/").toString())
            val error = runCatching { api.chat("test", "سلام", null, UUID.randomUUID()) }.exceptionOrNull()
            assertTrue(error is IOException && error !is ApiFailure)
            assertEquals(1, server.requestCount)
        }
    }

    @Test
    fun `history keeps old response text and current structured payload`() {
        val old = WorkspaceApi.decodeMessage(JSONObject("""{"messageId":"old","role":"Assistant","content":"پاسخ قدیمی"}"""))
        assertEquals("پاسخ قدیمی", old?.text)
        assertNull(old?.answer)
        val current = WorkspaceApi.decodeMessage(JSONObject(fixture("saved-answer.json")))
        assertEquals("فروش ماهانه فولاد", current?.text)
        assertTrue(current?.assistant == true)
        assertEquals("CyclicalWaves", current?.answer?.getJSONObject("monthlyActivityTrendResult")?.getString("sourceProviderName"))
        assertEquals("۱٬۲۳۴ میلیارد تومان", current?.answer?.getJSONObject("symbolLookupTable")?.objects("rows")?.first()
            ?.getJSONObject("cells")?.getJSONObject("sales")?.getString("formattedValue"))
        val selected = Grounding.decode(current?.answer)?.prices?.single()
        assertEquals("12.5", selected?.credits?.toPlainString())
        assertFalse(selected?.choice?.copy(priceVersion = null)?.encode()?.has("pricingVersion") ?: true)
    }

    @Test
    fun `encrypted draft payload represents uncertain first and follow up sends`() {
        val first = Draft("سؤال", null, ambiguous = true)
        val followUp = Draft("سؤال دوم", "thread-id")
        assertEquals(first, Draft.decode(first.encode()))
        assertEquals(followUp, Draft.decode(followUp.encode()))
    }

    private fun fixture(name: String): String = checkNotNull(javaClass.getResourceAsStream("/contracts/$name"))
        .bufferedReader(Charsets.UTF_8).use { it.readText() }
}
