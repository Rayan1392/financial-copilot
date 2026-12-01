package ir.sapioai.android.ui

import android.net.Uri
import androidx.activity.compose.BackHandler
import androidx.compose.foundation.Image
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.platform.LocalSoftwareKeyboardController
import androidx.compose.ui.platform.LocalUriHandler
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.text.font.Font
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontVariation
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.text.style.TextDirection
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import ir.sapioai.android.BuildConfig
import ir.sapioai.android.R
import ir.sapioai.android.SapioViewModel
import ir.sapioai.android.Screen
import ir.sapioai.android.WorkspaceState
import ir.sapioai.android.data.AnalysisChoice
import ir.sapioai.android.data.AnalysisPrice
import ir.sapioai.android.data.Grounding
import ir.sapioai.android.data.Symbol
import ir.sapioai.android.data.objects
import ir.sapioai.android.data.text
import java.time.Instant
import org.json.JSONObject

private val sections = listOf(Screen.Chat, Screen.History, Screen.Market, Screen.Watchlist, Screen.Account)
private val spaces = Arrangement.spacedBy(12.dp)
private val webOrigin = BuildConfig.WEB_ORIGIN
private const val tahlilAppSapioUrl = "https://tahlilapp.com/sapio"

@OptIn(androidx.compose.ui.text.ExperimentalTextApi::class)
@Composable
internal fun SapioApp(model: SapioViewModel) {
    val value by model.state.collectAsStateWithLifecycle()
    val colors = if (isSystemInDarkTheme()) darkColorScheme(
        primary = Color(0xFF91D6B0), onPrimary = Color(0xFF123626), surface = Color(0xFF151D19),
        background = Color(0xFF101613), surfaceVariant = Color(0xFF283730),
    ) else lightColorScheme(
        primary = Color(0xFF21654B), onPrimary = Color.White, surface = Color(0xFFF9FCF9),
        background = Color(0xFFF3F7F2), surfaceVariant = Color(0xFFE2ECE5),
    )
    val fonts = remember {
        FontFamily(
            Font(R.font.dastkhat, FontWeight.Normal),
            Font(R.font.dastkhat, FontWeight.Bold, variationSettings = FontVariation.Settings(FontVariation.weight(700))),
        )
    }
    val type = Typography().let { type ->
        type.copy(headlineMedium = type.headlineMedium.copy(fontFamily = fonts),
            titleLarge = type.titleLarge.copy(fontFamily = fonts), titleMedium = type.titleMedium.copy(fontFamily = fonts),
            titleSmall = type.titleSmall.copy(fontFamily = fonts), bodyLarge = type.bodyLarge.copy(fontFamily = fonts),
            bodyMedium = type.bodyMedium.copy(fontFamily = fonts), bodySmall = type.bodySmall.copy(fontFamily = fonts),
            labelLarge = type.labelLarge.copy(fontFamily = fonts), labelMedium = type.labelMedium.copy(fontFamily = fonts),
            labelSmall = type.labelSmall.copy(fontFamily = fonts))
    }
    CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Rtl) {
        MaterialTheme(colorScheme = colors, typography = type) {
            Scaffold(containerColor = colors.background) { padding ->
                Column(Modifier.fillMaxSize().padding(padding).imePadding()) {
                    if (!value.online) StatusLine("اتصال اینترنت برقرار نیست")
                    when {
                        value.starting -> Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) { CircularProgressIndicator() }
                        value.actor == null -> SignIn(model, value)
                        else -> Workspace(model, value)
                    }
                }
            }
        }
    }
}

@Composable
private fun SignIn(model: SapioViewModel, value: WorkspaceState) {
    var email by rememberSaveable { mutableStateOf("") }
    var password by remember { mutableStateOf("") }
    var showPassword by remember { mutableStateOf(false) }
    val links = LocalUriHandler.current
    val keyboard = LocalSoftwareKeyboardController.current
    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(24.dp),
        verticalArrangement = Arrangement.spacedBy(20.dp, Alignment.CenterVertically),
        horizontalAlignment = Alignment.CenterHorizontally) {
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = spaces) {
            Image(painterResource(R.mipmap.ic_launcher), contentDescription = null, modifier = Modifier.size(44.dp))
            Text("ساپیو - دستیار هوشمند بازار", style = MaterialTheme.typography.titleLarge)
        }
        OutlinedCard(Modifier.widthIn(max = 400.dp).fillMaxWidth()) {
            Column(Modifier.padding(20.dp), verticalArrangement = spaces) {
                Text("ورود به حساب", style = MaterialTheme.typography.titleLarge)
                Text("برای دسترسی به تحلیل‌های هوشمند بازار", style = MaterialTheme.typography.bodySmall)
                val credentialsEnabled = model.configured && !value.authBusy
                OutlinedTextField(email, { email = it }, Modifier.fillMaxWidth(), label = { Text("ایمیل") }, singleLine = true,
                    textStyle = MaterialTheme.typography.bodyLarge.copy(textDirection = TextDirection.Ltr),
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Email), enabled = credentialsEnabled)
                OutlinedTextField(password, { password = it }, Modifier.fillMaxWidth(), label = { Text("گذرواژه") }, singleLine = true,
                    textStyle = MaterialTheme.typography.bodyLarge.copy(textDirection = TextDirection.Ltr),
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Password),
                    visualTransformation = if (showPassword) androidx.compose.ui.text.input.VisualTransformation.None else PasswordVisualTransformation(),
                    trailingIcon = {
                        TextButton(onClick = { showPassword = !showPassword }, enabled = credentialsEnabled) {
                            Text(if (showPassword) "پنهان کردن گذرواژه" else "نمایش گذرواژه")
                        }
                    }, enabled = credentialsEnabled)
                value.error?.let { StatusLine(it) }
                if (!model.configured) StatusLine("نشانی سرور برای این نسخه تنظیم نشده است.")
                Button(onClick = {
                    keyboard?.hide()
                    model.login(email, password)
                    password = ""
                }, enabled = email.isNotBlank() && password.isNotBlank() && model.configured && value.online && !value.authBusy,
                    modifier = Modifier.fillMaxWidth()) { Text(if (value.authBusy) "در حال ورود…" else "ورود") }
                if (webOrigin.isNotBlank()) {
                    TextButton(onClick = { runCatching { links.openUri("$webOrigin/forgot-password") } }, modifier = Modifier.align(Alignment.CenterHorizontally)) {
                        Text("گذرواژه را فراموش کرده‌اید؟")
                    }
                }
                LinkedText("هنوز حساب کاربری ندارید؟\nبرای ثبت‌نام و ورود به ساپیو، از طریق [تحلیل‌اپ]($tahlilAppSapioUrl) اقدام کنید.")
            }
        }
    }
}

@Composable
private fun ColumnScope.Workspace(model: SapioViewModel, state: WorkspaceState) {
    BackHandler(enabled = state.screen != Screen.Chat || state.conversationId != null) {
        when (state.screen) {
            Screen.Message -> model.navigate(Screen.Inbox)
            Screen.Inbox -> model.navigate(Screen.Account)
            Screen.Chat -> model.navigate(Screen.History)
            else -> model.navigate(Screen.Chat)
        }
    }
    Row(Modifier.fillMaxWidth().padding(horizontal = 12.dp), verticalAlignment = Alignment.CenterVertically) {
        Text(if (state.screen == Screen.Chat && state.conversationId == null) "ساپیو" else state.screen.title,
            Modifier.weight(1f), style = MaterialTheme.typography.titleLarge)
        if (state.screen == Screen.Chat || state.screen == Screen.History) {
            TextButton(onClick = model::newChat, enabled = !state.sending) { Text("گفت‌وگوی جدید") }
        }
        TextButton(onClick = model::refresh, enabled = state.online && !state.loading && !state.sending) { Text("به‌روزرسانی") }
    }
    if (state.loading) LinearProgressIndicator(Modifier.fillMaxWidth())
    state.error?.let { StatusLine(it) }
    HorizontalDivider()
    Box(Modifier.weight(1f).fillMaxWidth()) {
        when (state.screen) {
            Screen.Chat -> Chat(model, state)
            Screen.History -> History(model, state)
            Screen.Market -> Market(state.market)
            Screen.Watchlist -> Watchlist(model, state)
            Screen.Account -> Account(model, state)
            Screen.Inbox -> Inbox(model, state)
            Screen.Message -> InboxThread(model, state)
        }
    }
    if (WindowInsets.ime.getBottom(LocalDensity.current) == 0) NavigationBar {
        sections.forEach { screen ->
            val selected = state.screen == screen || (screen == Screen.Account && state.screen in listOf(Screen.Inbox, Screen.Message))
            NavigationBarItem(selected = selected, onClick = { model.navigate(screen) }, icon = {
                Text(when (screen) {
                    Screen.Chat -> "◌"
                    Screen.History -> "≡"
                    Screen.Market -> "↗"
                    Screen.Watchlist -> "☆"
                    else -> if (state.unread > 0) "●" else "○"
                }, style = MaterialTheme.typography.titleMedium)
            }, label = { Text(screen.title, maxLines = 1, overflow = TextOverflow.Ellipsis) })
        }
    }
}

@Composable
private fun Chat(model: SapioViewModel, state: WorkspaceState) {
    val list = rememberLazyListState()
    val keyboard = LocalSoftwareKeyboardController.current
    val handler = LocalUriHandler.current
    val currentMessage = state.messages.lastOrNull { it.assistant }
    val grounding = remember(currentMessage?.answer) { Grounding.decode(currentMessage?.answer) }
    val default = grounding?.prices?.firstOrNull { it.choice.depth == grounding.defaultDepth && it.choice.webSearch == grounding.defaultWebSearch }
    var selected by remember(currentMessage?.id, grounding) { mutableStateOf(default ?: grounding?.prices?.firstOrNull()) }
    val composer = state.draft
    val ownDraft = composer?.conversationId == state.conversationId
    val available = state.online && !state.sending && !state.loading && composer?.ambiguous != true
    val canSendSuggestion = available && composer?.text.isNullOrBlank()
    var starter by remember { mutableStateOf<Starter?>(null) }

    LaunchedEffect(state.messages.lastOrNull()?.id, state.conversationId) {
        if (state.messages.isNotEmpty()) list.scrollToItem(state.messages.lastIndex)
    }

    Column(Modifier.fillMaxSize()) {
        LazyColumn(Modifier.weight(1f).fillMaxWidth(), state = list, contentPadding = PaddingValues(14.dp), verticalArrangement = spaces) {
            items(state.messages, key = { it.id }) { AnswerCard(it) }
            if (state.messages.isEmpty() && state.conversationId == null && !state.sending) {
                item { Text("دربارهٔ بازار، نماد یا عملکرد شرکت‌ها بپرسید.", style = MaterialTheme.typography.titleLarge) }
                items(starters.filter { item -> item.capability == null || state.capabilities?.optBoolean(item.capability) == true }) { item ->
                    OutlinedButton(onClick = {
                        if (item.exampleSymbol == null) model.send(item.prompt) else starter = item
                    }, enabled = canSendSuggestion, modifier = Modifier.fillMaxWidth()) { Text(item.title) }
                }
            } else if (currentMessage != null && !state.sending) {
                val suggestions = currentMessage.answer?.objects("suggestedActions")?.filterNot { it.text("id")?.startsWith("ga1:") == true }.orEmpty()
                items(suggestions, key = { it.optString("id") }) { action ->
                    val id = action.text("id") ?: return@items
                    val message = action.text("message") ?: return@items
                    OutlinedButton(onClick = { model.send(message, id, selected?.choice) }, enabled = canSendSuggestion,
                        modifier = Modifier.fillMaxWidth()) { Text(action.text("label") ?: message) }
                }
                state.conversationId?.takeIf { webOrigin.isNotBlank() }?.let { id ->
                    item { TextButton(onClick = { runCatching { handler.openUri("$webOrigin/m/c/${Uri.encode(id)}") } }) { Text("باز کردن در وب") } }
                }
            }
        }
        if (composer?.ambiguous == true || (composer != null && !ownDraft)) {
            Card(Modifier.fillMaxWidth().padding(10.dp)) {
                Column(Modifier.padding(10.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                    Text(if (composer.ambiguous) "نتیجهٔ ارسال هنوز مشخص نیست. تاریخچه و اعتبار را بررسی کنید." else "پیش‌نویس به گفت‌وگوی دیگری تعلق دارد.")
                    Text(composer.text, maxLines = 3, overflow = TextOverflow.Ellipsis)
                    Row { TextButton(onClick = { model.navigate(Screen.History) }) { Text("تاریخچه") }
                        TextButton(onClick = model::clearDraft) { Text("کنار گذاشتن پیش‌نویس") } }
                }
            }
        } else {
            Column(Modifier.padding(horizontal = 12.dp, vertical = 6.dp)) {
                if (grounding != null) {
                    AnalysisSettings(grounding, selected, { selected = it }, canSendSuggestion, model)
                }
                OutlinedTextField(composer?.text.orEmpty(), model::editDraft, Modifier.fillMaxWidth(), label = { Text("سؤال شما") },
                    enabled = !state.sending, minLines = 1, maxLines = 4)
                Button(onClick = { keyboard?.hide(); model.send(choice = selected?.choice) },
                    enabled = available && composer?.text?.isNotBlank() == true, modifier = Modifier.align(Alignment.End)) {
                    Text(if (state.sending) "در حال ارسال…" else "ارسال")
                }
            }
        }
    }
    starter?.let { item ->
        SymbolPicker(model, state, item.exampleSymbol, onClose = { starter = null }, onChosen = { symbol ->
            starter = null
            model.send(item.prompt.replace("{symbol}", symbol))
        })
    }
}

@Composable
private fun AnalysisSettings(
    grounding: Grounding, selected: AnalysisPrice?, select: (AnalysisPrice) -> Unit, canSend: Boolean, model: SapioViewModel,
) {
    var expanded by remember { mutableStateOf(false) }
    Column {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text(when {
                grounding.unlimited -> "با اشتراک Max اعتباری کسر نمی‌شود."
                selected != null -> "هزینهٔ تحلیل ${localNumber(selected.credits.toPlainString())} اعتبار"
                else -> "هزینهٔ تحلیل در دسترس نیست."
            }, Modifier.weight(1f), style = MaterialTheme.typography.labelMedium)
            Box {
                TextButton(onClick = { expanded = true }) { Text("تنظیمات تحلیل") }
                DropdownMenu(expanded, onDismissRequest = { expanded = false }) {
                    grounding.prices.forEach { price ->
                        val depth = if (price.choice.depth == "simple") "ساده" else "عمیق"
                        val search = if (price.choice.webSearch) "با جست‌وجو" else "بدون جست‌وجو"
                        DropdownMenuItem(text = { Text("$depth، $search · ${localNumber(price.credits.toPlainString())} اعتبار") },
                            onClick = { select(price); expanded = false })
                    }
                }
            }
        }
        grounding.offer?.let { offer ->
            val default = grounding.prices.firstOrNull { it.choice.depth == grounding.defaultDepth && it.choice.webSearch == grounding.defaultWebSearch }
            val costAllowed = grounding.unlimited || offer.sufficientBalance ||
                (selected != null && default != null && selected.credits < default.credits)
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Button(onClick = { model.send("تحلیل کن", offer.confirmId, selected?.choice?.copy(priceVersion = null)) },
                    enabled = canSend && selected != null && costAllowed && offer.expiresAt?.isAfter(Instant.now()) == true) { Text("تأیید تحلیل") }
                TextButton(onClick = { model.send("انصراف", offer.cancelId) }, enabled = canSend) { Text("انصراف") }
            }
        }
    }
}

@Composable
private fun History(model: SapioViewModel, value: WorkspaceState) {
    var remove by remember { mutableStateOf<String?>(null) }
    LazyColumn(contentPadding = PaddingValues(14.dp), verticalArrangement = spaces) {
        if (value.conversations.isEmpty() && !value.loading) item { Text("گفت‌وگویی در تاریخچه نیست.") }
        items(value.conversations, key = { it.id }) { conversation ->
            Card(Modifier.fillMaxWidth()) {
                Row(Modifier.padding(8.dp), verticalAlignment = Alignment.CenterVertically) {
                    TextButton(onClick = { model.openChat(conversation.id) }, enabled = !value.sending, modifier = Modifier.weight(1f)) {
                        Column(Modifier.fillMaxWidth()) { Text(conversation.title); conversation.updatedAt?.let { Text(persianDate(it)) } }
                    }
                    TextButton(onClick = { remove = conversation.id }, enabled = value.online && !value.sending) { Text("حذف") }
                }
            }
        }
    }
    remove?.let { id -> AlertDialog(onDismissRequest = { remove = null }, title = { Text("حذف گفت‌وگو") },
        text = { Text("این گفت‌وگو از تاریخچهٔ ساپیو حذف می‌شود.") },
        confirmButton = { TextButton(onClick = { remove = null; model.deleteChat(id) }) { Text("حذف") } },
        dismissButton = { TextButton(onClick = { remove = null }) { Text("انصراف") } }) }
}

@Composable
private fun Market(data: JSONObject?) {
    if (data == null) return
    LazyColumn(contentPadding = PaddingValues(14.dp), verticalArrangement = spaces) {
        data.text("asOf")?.let { item { Text("آخرین به‌روزرسانی ${persianDate(it)}") } }
        item { Text("شاخص‌ها", style = MaterialTheme.typography.titleMedium) }
        items(data.objects("indices")) { Quote(it, "value") }
        item { Text("بیشترین رشد", style = MaterialTheme.typography.titleMedium) }
        items(data.objects("topGainers")) { Quote(it, "latestPrice") }
        item { Text("بیشترین افت", style = MaterialTheme.typography.titleMedium) }
        items(data.objects("topLosers")) { Quote(it, "latestPrice") }
    }
}

@Composable
private fun Watchlist(model: SapioViewModel, state: WorkspaceState) {
    var picker by remember { mutableStateOf(false) }
    val quotes = state.watchlist?.objects("symbols").orEmpty().associateBy { it.text("symbol") }
    LazyColumn(contentPadding = PaddingValues(14.dp), verticalArrangement = spaces) {
        item { Button(onClick = { picker = true }, enabled = state.online) { Text("افزودن نماد") } }
        state.watchlist?.text("asOf")?.let { item { Text("آخرین به‌روزرسانی ${persianDate(it)}") } }
        if (state.followed.isEmpty() && quotes.isEmpty() && !state.loading) item { Text("هنوز نمادی را دنبال نمی‌کنید.") }
        items(state.followed, key = { it.id }) { symbol ->
            Card(Modifier.fillMaxWidth()) {
                Column(Modifier.padding(12.dp)) {
                    Text(symbol.name, style = MaterialTheme.typography.titleMedium)
                    quotes[symbol.code]?.let { QuoteDetails(it, "latestPrice") }
                    TextButton(onClick = { model.follow(symbol, false) }, enabled = state.online) { Text("توقف دنبال‌کردن") }
                }
            }
        }
        items(quotes.filterKeys { code -> state.followed.none { it.code == code } }.values.toList()) { Quote(it, "latestPrice") }
    }
    if (picker) SymbolPicker(model, state, null, onClose = { picker = false }, onChosen = {}, onFollow = { symbol ->
        picker = false
        model.follow(symbol, true)
    })
}

@Composable
private fun Quote(data: JSONObject, metric: String) {
    Card(Modifier.fillMaxWidth()) {
        Column(Modifier.padding(12.dp)) {
            Text(data.text("name") ?: data.text("symbol").orEmpty(), style = MaterialTheme.typography.titleMedium)
            QuoteDetails(data, metric)
        }
    }
}

@Composable
private fun QuoteDetails(data: JSONObject, metric: String) {
    Text(listOf(data.number(metric), data.text("changePercent")?.let { "${localNumber(it)}٪" }.orEmpty()).filter(String::isNotBlank).joinToString(" · "))
    val date = data.text("tradingDate") ?: data.text("asOf")
    date?.let { Text(persianDate(it), style = MaterialTheme.typography.labelMedium) }
    if (data.optBoolean("isStale")) Text("دادهٔ به‌روز در دسترس نیست.", style = MaterialTheme.typography.labelMedium)
}

@Composable
private fun Account(model: SapioViewModel, value: WorkspaceState) {
    Column(Modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(14.dp), verticalArrangement = spaces) {
        value.profile?.text("displayName")?.let { Text(it, style = MaterialTheme.typography.titleLarge) }
        value.actor?.email?.let { Text(it, style = MaterialTheme.typography.bodyMedium.copy(textDirection = TextDirection.Ltr)) }
        value.usage?.let { usage ->
            Card(Modifier.fillMaxWidth()) {
                Column(Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                    Text("اشتراک ${usage.text("planName") ?: usage.text("planCode") ?: "–"}", style = MaterialTheme.typography.titleMedium)
                    Text("اعتبار هوش مصنوعی ${if (usage.text("creditQuotaMode") == "Unlimited") "نامحدود" else usage.number("availableSpendingCapacity")}")
                    usage.text("subscriptionExpiresAtUtc")?.let { Text("تا ${persianDate(it)}") }
                }
            }
        }
        OutlinedButton(onClick = { model.navigate(Screen.Inbox) }, modifier = Modifier.fillMaxWidth()) {
            val unread = if (value.unread > 0) " · ${if (value.unread >= 100) "۹۹+" else localNumber(value.unread.toString())} خوانده‌نشده" else ""
            Text("پیام‌ها$unread")
        }
        TextButton(onClick = model::logout) { Text("خروج از حساب") }
    }
}

@Composable
private fun Inbox(model: SapioViewModel, state: WorkspaceState) {
    LazyColumn(contentPadding = PaddingValues(14.dp), verticalArrangement = spaces) {
        if (state.inbox.isEmpty() && !state.loading) item { Text("پیامی در صندوق نیست.") }
        items(state.inbox, key = { it.optString("conversationId") }) { entry ->
            val id = entry.text("conversationId") ?: return@items
            Card(onClick = { model.openMessage(id) }, modifier = Modifier.fillMaxWidth()) {
                Column(Modifier.padding(12.dp)) {
                    Text(entry.text("subject") ?: "پیام", style = MaterialTheme.typography.titleMedium)
                    if (entry.optBoolean("unread")) Text("خوانده‌نشده", style = MaterialTheme.typography.labelMedium)
                    entry.text("latestActivityUtc")?.let { Text(persianDate(it), style = MaterialTheme.typography.labelMedium) }
                }
            }
        }
        if (state.inboxCursor != null) item { TextButton(onClick = model::moreInbox) { Text("پیام‌های بیشتر") } }
    }
}

@Composable
private fun InboxThread(model: SapioViewModel, state: WorkspaceState) {
    val list = rememberLazyListState()
    val messages = state.inboxMessages
    val unread = remember(messages) { messages.filter { it.optBoolean("fromStaff") && it.text("readAtUtc") == null }.mapNotNull { it.text("id") }.toSet() }
    LaunchedEffect(list, state.messageId, unread, state.online) {
        if (state.online) snapshotFlow { list.layoutInfo.visibleItemsInfo.mapNotNull { it.key as? String }.filter(unread::contains) }
            .collect { if (it.isNotEmpty()) model.acknowledgeDisplayed(it.take(50)) }
    }
    Column(Modifier.fillMaxSize().padding(14.dp), verticalArrangement = spaces) {
        TextButton(onClick = { model.navigate(Screen.Inbox) }) { Text("بازگشت به پیام‌ها") }
        state.inboxThread?.text("subject")?.let { Text(it, style = MaterialTheme.typography.titleLarge) }
        LazyColumn(Modifier.weight(1f), state = list, verticalArrangement = spaces) {
            if (state.inboxMessageCursor != null) item { TextButton(onClick = model::moreMessages) { Text("پیام‌های قدیمی‌تر") } }
            items(messages, key = { it.optString("id") }) { message ->
                Card(Modifier.fillMaxWidth()) {
                    Column(Modifier.padding(12.dp)) {
                        Text(if (message.optBoolean("fromStaff")) "تیم ساپیو" else "شما", style = MaterialTheme.typography.labelMedium)
                        Text(message.optString("body"))
                        message.text("sentAtUtc")?.let { Text(persianDate(it), style = MaterialTheme.typography.labelMedium) }
                    }
                }
            }
        }
        if (state.inboxThread?.optBoolean("repliesEnabled") == true) {
            OutlinedTextField(state.inboxReply, model::editReply, Modifier.fillMaxWidth(), label = { Text("پاسخ") }, maxLines = 4,
                enabled = !state.inboxSending)
            Button(onClick = model::reply, enabled = state.online && !state.inboxSending && state.inboxReply.isNotBlank()) { Text("ارسال پاسخ") }
        }
    }
}

@Composable
private fun SymbolPicker(
    model: SapioViewModel, state: WorkspaceState, example: String?, onClose: () -> Unit,
    onChosen: (String) -> Unit, onFollow: ((Symbol) -> Unit)? = null,
) {
    var search by remember { mutableStateOf("") }
    LaunchedEffect(search) { model.search(search) }
    AlertDialog(onDismissRequest = onClose, title = { Text("انتخاب نماد") },
        text = { Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
            OutlinedTextField(search, { search = it }, Modifier.fillMaxWidth(), label = { Text("جست‌وجوی نماد یا نام شرکت") }, singleLine = true)
            state.symbolSearchError?.let { StatusLine(it) }
            if (search.isBlank()) example?.let { TextButton(onClick = { onChosen(it) }) { Text("$it · نمونه") } }
            val candidates = if (search.isBlank() && onFollow == null) state.followed.take(8) else state.symbols
            LazyColumn(Modifier.heightIn(max = 260.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
                items(candidates, key = { it.id }) { symbol ->
                    TextButton(onClick = { if (onFollow != null) onFollow(symbol) else onChosen(symbol.code) }) {
                        Text("${symbol.code} · ${symbol.name}")
                    }
                }
            }
        } }, confirmButton = { TextButton(onClick = onClose) { Text("بستن") } })
}

@Composable
private fun StatusLine(message: String) {
    Surface(Modifier.fillMaxWidth(), color = MaterialTheme.colorScheme.errorContainer) {
        Text(message, Modifier.padding(horizontal = 12.dp, vertical = 8.dp), style = MaterialTheme.typography.bodySmall)
    }
}

private data class Starter(val title: String, val prompt: String, val exampleSymbol: String? = null, val capability: String? = null)

private val starters = listOf(
    Starter("گیج‌های ارزش‌گذاری نماد", "گیج‌های ارزش‌گذاری {symbol}", "گدنا", "valuationGaugeCards"),
    Starter("اختیار خرید نماد", "اختیار خرید {symbol}", "اخابر", "optionComparisonStarterCard"),
    Starter("ترکیب فروش محصولات کگهر · نمونه", "ترکیب فروش محصولات کگهر را بررسی کن"),
    Starter("روند فروش ماهانه نماد", "روند فروش ماهانه {symbol} را نشان بده", "کگهر"),
    Starter("روند فروش گندله کگهر · نمونه", "روند فروش گندله کگهر در ۱۲ ماهه اخیر چطور بوده؟"),
    Starter("رتبه‌بندی گزارش‌های ماهانه", "رتبه‌بندی گزارش‌های ماهانه را نشان بده"),
    Starter("مقایسه نماد با صنعت", "{symbol} را با صنعت خودش مقایسه کن", "شاراک"),
    Starter("عملکرد مالی فصلی نماد", "عملکرد مالی فصلی {symbol} را بررسی کن", "فولاد"),
    Starter("صورت وضعیت مالی نماد", "صورت وضعیت مالی {symbol} را بررسی کن", "فاذر"),
    Starter("جریان وجه نقد نماد", "جریان وجه نقد {symbol}", "اخابر"),
)
