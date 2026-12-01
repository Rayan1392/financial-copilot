package ir.sapioai.android

import android.app.Application
import android.net.ConnectivityManager
import android.net.Network
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import ir.sapioai.android.data.*
import java.io.IOException
import java.util.UUID
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import org.json.JSONObject

internal enum class Screen(val title: String) {
    Chat("گفت‌وگو"), History("تاریخچه"), Market("بازار"), Watchlist("دیده‌بان"), Account("حساب"), Inbox("پیام‌ها"), Message("پیام"),
}

internal data class WorkspaceState(
    val starting: Boolean = true,
    val authBusy: Boolean = false,
    val actor: Actor? = null,
    val screen: Screen = Screen.Chat,
    val online: Boolean = true,
    val loading: Boolean = false,
    val sending: Boolean = false,
    val error: String? = null,
    val conversationId: String? = null,
    val draft: Draft? = null,
    val messages: List<ChatMessage> = emptyList(),
    val capabilities: JSONObject? = null,
    val conversations: List<Conversation> = emptyList(),
    val market: JSONObject? = null,
    val watchlist: JSONObject? = null,
    val followed: List<Symbol> = emptyList(),
    val profile: JSONObject? = null,
    val usage: JSONObject? = null,
    val unread: Int = 0,
    val inbox: List<JSONObject> = emptyList(),
    val inboxCursor: String? = null,
    val messageId: String? = null,
    val inboxThread: JSONObject? = null,
    val inboxMessages: List<JSONObject> = emptyList(),
    val inboxMessageCursor: String? = null,
    val inboxReply: String = "",
    val inboxSending: Boolean = false,
    val symbols: List<Symbol> = emptyList(),
    val symbolSearchError: String? = null,
)

internal class SapioViewModel(application: Application) : AndroidViewModel(application) {
    private val api = SapioApi(BuildConfig.API_ORIGIN)
    private val storage = PrivateStorage(application)
    private val sessions = SessionRepository(api, storage)
    private val workspace = WorkspaceApi(api, sessions)
    private val connectivity = requireNotNull(application.getSystemService(ConnectivityManager::class.java))
    private val mutable = MutableStateFlow(WorkspaceState(online = connectivity.activeNetwork != null))
    val state = mutable.asStateFlow()
    val configured = api.configured
    private var generation = 0
    private var readRequest = 0
    private var readJob: Job? = null
    private var sendJob: Job? = null
    private var draftJob: Job? = null
    private var searchJob: Job? = null
    private var mutationJob: Job? = null
    private var replyAttempt: Pair<String, UUID>? = null
    private val networkCallback = object : ConnectivityManager.NetworkCallback() {
        override fun onAvailable(network: Network) {
            viewModelScope.launch {
                mutable.update { it.copy(online = true) }
                refresh()
            }
        }

        override fun onLost(network: Network) {
            viewModelScope.launch { mutable.update { it.copy(online = connectivity.activeNetwork != null) } }
        }
    }

    init {
        connectivity.registerDefaultNetworkCallback(networkCallback)
        viewModelScope.launch {
            try {
                if (configured) sessions.restore { state.first { it.online } }?.let { enter(it) }
            } catch (e: CancellationException) {
                throw e
            } catch (_: Exception) {
                mutable.update { it.copy(error = "نشست را دوباره برقرار کنید.") }
            } finally {
                mutable.update { it.copy(starting = false) }
            }
        }
        viewModelScope.launch {
            while (true) {
                delay(60_000)
                val value = state.value
                if (value.online && value.actor != null && !value.sending && !value.loading && visible) refreshUnread()
            }
        }
    }

    private var visible = false

    fun resumed(isVisible: Boolean) {
        visible = isVisible
        if (isVisible) refresh()
    }

    fun login(email: String, password: String) {
        if (state.value.authBusy || state.value.actor != null || !configured) return
        mutable.update { it.copy(authBusy = true, error = null) }
        viewModelScope.launch {
            try {
                enter(sessions.login(email.trim(), password))
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                val message = if (e is ApiFailure && e.status == 404) {
                    "ورود از اپ اندروید در این سرور فعال نیست."
                } else {
                    failureText(e)
                }
                mutable.update { it.copy(error = message) }
            } finally {
                mutable.update { it.copy(authBusy = false) }
            }
        }
    }

    private suspend fun enter(actor: Actor) {
        val saved = try {
            withContext(Dispatchers.IO) {
                storage.keepOnlyDraft(actor.draftName)
                storage.read(actor.draftName)?.let(Draft::decode)
            }
        } catch (e: CancellationException) {
            throw e
        } catch (_: Exception) {
            null
        }
        generation++
        mutable.update { WorkspaceState(starting = false, actor = actor, online = it.online, conversationId = saved?.conversationId, draft = saved) }
        refresh()
        refreshUnread()
    }

    fun logout() {
        val actor = state.value.actor ?: return
        leave(authBusy = true)
        viewModelScope.launch {
            try {
                // Account navigation is available as soon as device data is cleared. Remote revocation may take longer.
                sessions.logout(actor) { mutable.update { it.copy(authBusy = false) } }
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                mutable.update { current ->
                    if (current.actor == null) current.copy(error = "خروج انجام شد. لغو نشست در سرور تأیید نشد.") else current
                }
            } finally {
                mutable.update { if (it.actor == null) it.copy(authBusy = false) else it }
            }
        }
    }

    private fun leave(authBusy: Boolean = false, expired: Boolean = false) {
        generation++
        listOf(readJob, sendJob, draftJob, searchJob, mutationJob).forEach { it?.cancel() }
        replyAttempt = null
        mutable.update {
            WorkspaceState(starting = false, authBusy = authBusy, online = it.online,
                error = if (expired) "نشست پایان یافت. دوباره وارد شوید." else null)
        }
    }

    fun navigate(screen: Screen) {
        if (state.value.actor == null) return
        mutable.update { it.copy(screen = screen, error = null) }
        refresh()
    }

    fun newChat() {
        if (state.value.sending) return
        mutable.update { it.copy(screen = Screen.Chat, conversationId = null, messages = emptyList(), error = null) }
        refresh()
    }

    fun openChat(id: String) {
        if (state.value.sending) return
        mutable.update { it.copy(screen = Screen.Chat, conversationId = id, messages = emptyList(), error = null) }
        refresh()
    }

    fun deleteChat(id: String) = mutate { actor ->
        workspace.deleteConversation(actor, id)
        if (state.value.actor?.matches(actor) == true) {
            if (state.value.draft?.conversationId == id) clearDraft()
            if (state.value.conversationId == id) {
                mutable.update { it.copy(conversationId = null, messages = emptyList()) }
            }
        }
    }

    fun editDraft(text: String) {
        val value = state.value
        val actor = value.actor ?: return
        if (value.sending || value.draft?.ambiguous == true || (value.draft != null && value.draft.conversationId != value.conversationId)) return
        val draft = Draft(text.take(2000), value.conversationId)
        mutable.update { it.copy(draft = draft) }
        draftJob?.cancel()
        draftJob = viewModelScope.launch {
            try {
                persistDraft(actor, draft)
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                if (state.value.actor?.matches(actor) == true) mutable.update { it.copy(error = failureText(e)) }
            }
        }
    }

    fun clearDraft() {
        val actor = state.value.actor ?: return
        if (state.value.sending) return
        draftJob?.cancel()
        mutable.update { it.copy(draft = null) }
        draftJob = viewModelScope.launch { withContext(Dispatchers.IO) { storage.delete(actor.draftName) } }
    }

    fun send(message: String? = null, actionId: String? = null, choice: AnalysisChoice? = null) {
        val value = state.value
        val actor = value.actor ?: return
        val draft = value.draft
        val text = (message ?: draft?.text).orEmpty().trim()
        if (value.sending || !value.online || text.isBlank() || text.length > 2000 || draft?.ambiguous == true ||
            (draft != null && draft.conversationId != value.conversationId) || (message != null && !draft?.text.isNullOrBlank())) return
        val outgoing = Draft(text, value.conversationId)
        val revision = generation
        mutable.update { it.copy(draft = outgoing, sending = true, error = null) }
        val pendingDraft = draftJob
        pendingDraft?.cancel()
        sendJob = viewModelScope.launch {
            var dispatched = false
            try {
                pendingDraft?.join()
                persistDraft(actor, outgoing)
                val bearer = workspace.token(actor)
                val unresolved = outgoing.copy(ambiguous = true)
                persistDraft(actor, unresolved)
                dispatched = true
                val result = workspace.send(bearer, outgoing, actionId, choice)
                if (revision == generation) {
                    mutable.update { current -> current.copy(conversationId = result.conversationId,
                        messages = (current.messages + result.messages).distinctBy(ChatMessage::id), draft = null) }
                    withContext(Dispatchers.IO) { storage.delete(actor.draftName) }
                }
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                if (revision == generation) {
                    val ambiguous = dispatched && !definiteRejection(e)
                    val remaining = outgoing.copy(ambiguous = ambiguous)
                    mutable.update { it.copy(draft = remaining, error = if (ambiguous) null else failureText(e)) }
                    if (!ambiguous && dispatched) persistDraft(actor, remaining)
                    if (e is SessionEnded) leave(expired = true)
                }
            } finally {
                if (revision == generation) {
                    mutable.update { it.copy(sending = false) }
                    refresh()
                }
            }
        }
    }

    private fun definiteRejection(error: Exception): Boolean = error is ApiFailure &&
        error.status in setOf(401, 402, 403, 429)

    private suspend fun persistDraft(actor: Actor, draft: Draft) = withContext(Dispatchers.IO) {
        if (draft.text.isEmpty()) storage.delete(actor.draftName) else storage.write(actor.draftName, draft.encode())
    }

    fun refresh() {
        val value = state.value
        val actor = value.actor ?: return
        if (!value.online || value.sending) return
        val request = ++readRequest
        readJob?.cancel()
        val revision = generation
        fun stillCurrent() = revision == generation && request == readRequest
        readJob = viewModelScope.launch {
            mutable.update { it.copy(loading = true) }
            try {
                when (value.screen) {
                    Screen.Chat -> {
                        val messages = value.conversationId?.let { workspace.messages(actor, it) }
                        val history = if (value.draft?.ambiguous == true && value.conversationId == null) workspace.conversations(actor) else null
                        if (stillCurrent()) mutable.update { it.copy(messages = messages ?: it.messages,
                            conversations = history ?: it.conversations) }
                        val usage = workspace.usage(actor)
                        if (stillCurrent()) mutable.update { it.copy(usage = usage) }
                        if (value.capabilities == null) {
                            val capabilities = workspace.capabilities(actor)
                            if (stillCurrent()) mutable.update { it.copy(capabilities = capabilities) }
                            val followed = workspace.followed(actor)
                            if (stillCurrent()) mutable.update { it.copy(followed = followed) }
                        }
                    }
                    Screen.History -> {
                        val history = workspace.conversations(actor)
                        if (stillCurrent()) mutable.update { it.copy(conversations = history) }
                    }
                    Screen.Market -> {
                        val data = workspace.market(actor)
                        if (stillCurrent()) mutable.update { it.copy(market = data) }
                    }
                    Screen.Watchlist -> {
                        val quotes = workspace.watchlist(actor)
                        val followed = workspace.followed(actor)
                        if (stillCurrent()) mutable.update { it.copy(watchlist = quotes, followed = followed) }
                    }
                    Screen.Account -> {
                        val profile = workspace.profile(actor)
                        val usage = workspace.usage(actor)
                        val unread = workspace.unread(actor)
                        if (stillCurrent()) mutable.update { it.copy(profile = profile, usage = usage, unread = unread) }
                    }
                    Screen.Inbox -> updateInbox(actor, null)
                    Screen.Message -> value.messageId?.let { updateInboxThread(actor, it, null) }
                }
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                if (stillCurrent()) fail(e)
            } finally {
                if (stillCurrent()) mutable.update { it.copy(loading = false) }
            }
        }
    }

    fun search(query: String) {
        searchJob?.cancel()
        val actor = state.value.actor ?: return
        val revision = generation
        mutable.update { it.copy(symbols = emptyList(), symbolSearchError = null) }
        if (query.isBlank()) return
        searchJob = viewModelScope.launch {
            delay(300)
            try {
                val matches = workspace.symbols(actor, query.trim().take(100))
                if (revision == generation) mutable.update { it.copy(symbols = matches) }
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                if (revision == generation) {
                    if (e is SessionEnded) fail(e) else mutable.update { it.copy(symbolSearchError = failureText(e)) }
                }
            }
        }
    }

    fun follow(symbol: Symbol, shouldFollow: Boolean) = mutate { actor -> workspace.follow(actor, symbol, shouldFollow) }

    fun openMessage(id: String) {
        replyAttempt = null
        mutable.update { it.copy(screen = Screen.Message, messageId = id, inboxThread = null, inboxMessages = emptyList(),
            inboxMessageCursor = null, inboxReply = "", error = null) }
        refresh()
    }

    fun moreInbox() = mutate(refreshAfter = false) { actor ->
        state.value.inboxCursor?.let { updateInbox(actor, it) }
    }

    fun moreMessages() = mutate(refreshAfter = false) { actor ->
        val value = state.value
        if (value.messageId != null && value.inboxMessageCursor != null) updateInboxThread(actor, value.messageId, value.inboxMessageCursor)
    }

    fun acknowledgeDisplayed(ids: List<String>) = mutate(refreshAfter = false) { actor ->
        val id = state.value.messageId ?: return@mutate
        workspace.acknowledge(actor, id, ids)
        val unread = workspace.unread(actor)
        if (state.value.actor?.matches(actor) == true) mutable.update { it.copy(unread = unread) }
    }

    fun editReply(text: String) = mutable.update { it.copy(inboxReply = text.take(2000)) }

    fun reply() = mutate { actor ->
        val value = state.value
        val id = value.messageId ?: return@mutate
        val body = value.inboxReply.trim()
        if (body.isBlank()) return@mutate
        val key = replyAttempt?.takeIf { it.first == body }?.second ?: UUID.randomUUID()
        replyAttempt = body to key
        mutable.update { it.copy(inboxSending = true) }
        try {
            workspace.reply(actor, id, body, key)
            if (state.value.actor?.matches(actor) == true && state.value.messageId == id) {
                mutable.update { it.copy(inboxReply = "") }
                replyAttempt = null
            }
        } finally {
            mutable.update { it.copy(inboxSending = false) }
        }
    }

    private suspend fun updateInbox(actor: Actor, cursor: String?) {
        val page = workspace.inbox(actor, cursor)
        if (state.value.actor?.matches(actor) != true) return
        mutable.update { current -> current.copy(inbox = ((if (cursor == null) emptyList() else current.inbox) + page.objects("items"))
            .distinctBy { it.text("conversationId") }, inboxCursor = page.text("nextCursor")) }
    }

    private suspend fun updateInboxThread(actor: Actor, id: String, cursor: String?) {
        val detail = workspace.inboxMessages(actor, id, cursor)
        val page = detail.optJSONObject("messages") ?: return
        if (state.value.actor?.matches(actor) != true || state.value.messageId != id) return
        mutable.update { current -> current.copy(inboxThread = detail.optJSONObject("conversation"),
            inboxMessages = (page.objects("items") + if (cursor == null) emptyList() else current.inboxMessages).distinctBy { it.text("id") },
            inboxMessageCursor = page.text("nextCursor")) }
    }

    private fun refreshUnread() {
        val actor = state.value.actor ?: return
        val revision = generation
        viewModelScope.launch {
            try {
                val unread = workspace.unread(actor)
                if (revision == generation) mutable.update { it.copy(unread = unread) }
            } catch (e: CancellationException) {
                throw e
            } catch (error: SessionEnded) {
                if (revision == generation) fail(error)
            } catch (_: IOException) {
                // The last successful unread count remains visible until another refresh succeeds.
            }
        }
    }

    private fun mutate(refreshAfter: Boolean = true, block: suspend (Actor) -> Unit) {
        val actor = state.value.actor ?: return
        if (!state.value.online || mutationJob?.isActive == true) return
        val revision = generation
        mutationJob = viewModelScope.launch {
            mutable.update { it.copy(error = null) }
            try {
                block(actor)
                if (refreshAfter && revision == generation) refresh()
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                if (revision == generation) fail(e)
            }
        }
    }

    private fun fail(error: Exception) {
        if (error is SessionEnded) leave(expired = true) else mutable.update { it.copy(error = failureText(error)) }
    }

    override fun onCleared() {
        connectivity.unregisterNetworkCallback(networkCallback)
    }
}

private fun failureText(error: Exception): String = when (error) {
    is SessionEnded -> "نشست پایان یافت. دوباره وارد شوید."
    is ApiFailure -> when {
        error.code == "email-not-verified" -> "ابتدا ایمیل خود را تأیید کنید."
        error.status == 401 -> "ورود تأیید نشد. اطلاعات حساب را بررسی کنید."
        error.status == 402 -> "اعتبار کافی نیست."
        error.status == 403 -> "این قابلیت برای حساب شما در دسترس نیست."
        error.status == 423 -> "حساب شما موقتاً قفل شده است."
        error.status == 429 -> "درخواست‌ها زیاد است. کمی بعد دوباره امتحان کنید."
        else -> "درخواست انجام نشد."
    }
    is IOException -> "ارتباط با ساپیو برقرار نشد."
    else -> "عملیات انجام نشد. دوباره امتحان کنید."
}
