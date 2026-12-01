package ir.sapioai.android.data

import java.io.IOException
import java.math.BigDecimal
import java.time.Instant
import java.util.UUID
import org.json.JSONArray
import org.json.JSONObject

internal data class Conversation(val id: String, val title: String, val updatedAt: String?)
internal data class ChatMessage(val id: String, val assistant: Boolean, val text: String, val answer: JSONObject? = null)
internal data class ChatTurn(val conversationId: String, val messages: List<ChatMessage>)
internal data class Draft(val text: String, val conversationId: String?, val ambiguous: Boolean = false) {
    fun encode(): JSONObject = JSONObject().put("text", text).put("conversationId", conversationId).put("ambiguous", ambiguous)

    companion object {
        fun decode(json: JSONObject): Draft = Draft(json.getString("text"), json.text("conversationId"), json.optBoolean("ambiguous"))
    }
}

internal data class AnalysisChoice(val depth: String, val webSearch: Boolean, val priceVersion: String?) {
    fun encode(): JSONObject = JSONObject().put("depth", depth).put("webSearch", webSearch).put("pricingVersion", priceVersion)
}

internal data class AnalysisPrice(val choice: AnalysisChoice, val credits: BigDecimal)
internal data class AnalysisOffer(
    val symbol: String, val expiresAt: Instant?, val sufficientBalance: Boolean, val confirmId: String, val cancelId: String,
)

internal data class Grounding(
    val prices: List<AnalysisPrice>, val defaultDepth: String, val defaultWebSearch: Boolean,
    val unlimited: Boolean, val offer: AnalysisOffer?,
) {
    companion object {
        fun decode(answer: JSONObject?): Grounding? {
            val json = answer?.optJSONObject("groundedAnalysis") ?: return null
            if (!json.optBoolean("available")) return null
            val version = json.text("pricingVersion") ?: return null
            val prices = json.objects("prices").mapNotNull { price ->
                val depth = price.text("depth")?.takeIf { it == "simple" || it == "deep" } ?: return@mapNotNull null
                val credits = price.text("credits")?.toBigDecimalOrNull() ?: return@mapNotNull null
                AnalysisPrice(AnalysisChoice(depth, price.optBoolean("webSearch"), version), credits)
            }
            val offer = json.optJSONObject("offer")?.let {
                val confirm = it.text("confirmActionId") ?: return@let null
                val cancel = it.text("cancelActionId") ?: return@let null
                AnalysisOffer(it.text("symbol").orEmpty(), it.text("expiresAt")?.let { date ->
                    runCatching { Instant.parse(date) }.getOrNull()
                }, it.optBoolean("sufficientBalance"), confirm, cancel)
            }
            return Grounding(prices, json.optString("defaultDepth"), json.optBoolean("defaultWebSearch"), json.optBoolean("unlimited"), offer)
        }
    }
}

internal data class Symbol(val id: String, val code: String, val name: String) {
    companion object {
        fun decode(json: JSONObject): Symbol? {
            val id = json.text("externalCompanyId") ?: return null
            val code = json.text("symbol") ?: json.text("symbolCode") ?: return null
            return Symbol(id, code, json.text("companyName") ?: code)
        }
    }
}

internal class WorkspaceApi(private val api: SapioApi, private val sessions: SessionRepository) {
    suspend fun conversations(actor: Actor): List<Conversation> = read(actor, "api/ai/v1/conversations", mapOf("limit" to "100"))
        .objects("items").mapNotNull { row ->
            row.text("conversationId")?.let { Conversation(it, row.text("title") ?: "گفت‌وگو", row.text("updatedAt")) }
        }

    suspend fun messages(actor: Actor, id: String): List<ChatMessage> =
        read(actor, "api/ai/v1/conversations/$id/messages").objects("messages").mapNotNull(::decodeMessage)

    suspend fun deleteConversation(actor: Actor, id: String) {
        api.delete("api/ai/v1/conversations/$id", sessions.token(actor))
    }

    suspend fun token(actor: Actor): String = sessions.token(actor)

    suspend fun send(bearer: String, draft: Draft, actionId: String?, choice: AnalysisChoice?): ChatTurn {
        val result = api.chat(bearer, draft.text, draft.conversationId, UUID.randomUUID(), actionId, choice?.encode())
        val id = result.text("conversationId") ?: throw IOException("Missing conversation ID")
        val userId = result.text("messageId") ?: throw IOException("Missing user message ID")
        val assistantId = result.text("assistantMessageId") ?: throw IOException("Missing assistant message ID")
        return ChatTurn(id, listOf(ChatMessage(userId, false, draft.text), ChatMessage(assistantId, true, answerText(result), result)))
    }

    suspend fun market(actor: Actor): JSONObject = read(actor, "api/v1/market/summary")
    suspend fun capabilities(actor: Actor): JSONObject = read(actor, "api/ai/v1/capabilities/availability")
    suspend fun watchlist(actor: Actor): JSONObject = read(actor, "api/v1/watchlists/me")
    suspend fun followed(actor: Actor): List<Symbol> = read(actor, "api/v1/followed-symbols/me").objects("symbols").mapNotNull(Symbol::decode)
    suspend fun symbols(actor: Actor, search: String): List<Symbol> = read(
        actor, "api/ai/v1/metadata/symbols", mapOf("search" to search, "limit" to "20"),
    ).objects("items").mapNotNull(Symbol::decode)

    suspend fun follow(actor: Actor, symbol: Symbol, shouldFollow: Boolean) {
        val path = "api/v1/followed-symbols/me/${symbol.id}"
        val token = sessions.token(actor)
        if (shouldFollow) api.post(path, JSONObject(), token) else api.delete(path, token)
    }

    suspend fun profile(actor: Actor): JSONObject = read(actor, "api/auth/v1/profile")
    suspend fun usage(actor: Actor): JSONObject = read(actor, "api/v1/usage/me")
    suspend fun unread(actor: Actor): Int = read(actor, "$inboxPath/summary").optInt("unreadCount")
    suspend fun inbox(actor: Actor, cursor: String?): JSONObject = read(actor, inboxPath, cursorParameters(cursor))
    suspend fun inboxMessages(actor: Actor, id: String, cursor: String?): JSONObject = read(actor, "$inboxPath/$id", cursorParameters(cursor))

    suspend fun acknowledge(actor: Actor, id: String, messages: List<String>) {
        if (messages.isEmpty()) return
        api.put("$inboxPath/$id/read", JSONObject().put("messageIds", JSONArray(messages)), sessions.token(actor))
    }

    suspend fun reply(actor: Actor, id: String, body: String, idempotencyKey: UUID) {
        api.post("$inboxPath/$id/replies", JSONObject().put("body", body).put("idempotencyKey", idempotencyKey.toString()), sessions.token(actor))
    }

    private suspend fun read(actor: Actor, path: String, query: Map<String, String> = emptyMap()): JSONObject {
        val token = sessions.token(actor)
        return try {
            api.get(path, token, query)
        } catch (error: ApiFailure) {
            if (error.status != 401) throw error
            api.get(path, sessions.token(actor, rejectedToken = token), query)
        }
    }

    private fun cursorParameters(cursor: String?) = cursor?.let { mapOf("cursor" to it) }.orEmpty()

    companion object {
        private const val inboxPath = "api/v1/in-app-messages/me"

        fun decodeMessage(row: JSONObject): ChatMessage? {
            val id = row.text("messageId") ?: return null
            val assistant = row.text("role").equals("assistant", ignoreCase = true)
            val answer = row.optJSONObject("assistantContent")?.takeIf { assistant }
            return ChatMessage(id, assistant, answerText(answer, row.text("content").orEmpty()), answer)
        }

        private fun answerText(answer: JSONObject?, fallback: String = ""): String =
            answer?.text("textAnswer") ?: answer?.text("clarificationMessage") ?: fallback
    }
}
