package ir.sapioai.android.ui

import android.icu.text.DateFormat
import android.icu.util.TimeZone
import android.icu.util.ULocale
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.material3.Card
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.platform.LocalUriHandler
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.LinkAnnotation
import androidx.compose.ui.text.SpanStyle
import androidx.compose.ui.text.TextLinkStyles
import androidx.compose.ui.text.buildAnnotatedString
import androidx.compose.ui.text.font.Font
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.style.TextDecoration
import androidx.compose.ui.text.style.TextDirection
import androidx.compose.ui.text.withLink
import androidx.compose.ui.unit.dp
import ir.sapioai.android.R
import ir.sapioai.android.data.ChatMessage
import ir.sapioai.android.data.objects
import ir.sapioai.android.data.text
import java.net.URI
import java.time.Instant
import java.time.LocalDate
import java.time.ZoneId
import java.util.Date
import org.json.JSONObject

private val linkPattern = Regex("\\[([^\\]\\n]+)]\\((https://[^\\s)]+)\\)")

@Composable
internal fun AnswerCard(message: ChatMessage) {
    Card(Modifier.fillMaxWidth()) {
        Column(Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(9.dp)) {
            Text(if (message.assistant) "ساپیو" else "شما", style = MaterialTheme.typography.labelLarge)
            if (message.text.isNotBlank()) LinkedText(message.text)
            val answer = message.answer ?: return@Column
            val hasBody = answer.optJSONObject("scannerTable") != null || answer.optJSONObject("symbolLookupTable") != null ||
                answer.optJSONObject("monthlyActivityTrendResult") != null || answer.optJSONObject("financialStatementTableResult") != null ||
                answer.optJSONObject("financialStatementAnalysisResult") != null || answer.optJSONObject("comprehensiveAnalysisResult") != null
            if (message.text.isBlank() && !hasBody) Text("این پاسخ در تاریخچهٔ وب در دسترس است.")
            answer.optJSONObject("scannerTable")?.let { QuoteTable(it) }
            answer.optJSONObject("symbolLookupTable")?.let { QuoteTable(it) }
            answer.optJSONObject("monthlyActivityTrendResult")?.let { MonthlyTrend(it) }
            answer.optJSONObject("financialStatementTableResult")?.let { StatementTable(it) }
            answer.optJSONObject("financialStatementAnalysisResult")?.let { StatementAnalysis(it) }
            if (message.text.isBlank()) answer.optJSONObject("comprehensiveAnalysisResult")?.objects("items")?.forEach { item ->
                item.text("title")?.let { Text(it, style = MaterialTheme.typography.titleMedium) }
                item.text("persianCreatedAt")?.let { Text(it, style = MaterialTheme.typography.labelMedium) }
                item.text("plainTextSummary")?.let { LinkedText(it) }
                item.text("authorName")?.let { Text(it, style = MaterialTheme.typography.labelMedium) }
            }
            answer.objects("sources").forEach { source ->
                val url = source.text("url")?.takeIf(::safeLink) ?: return@forEach
                SourceLink(source.text("title") ?: url, url)
                source.text("publishedAt")?.let { Text(persianDate(it), style = MaterialTheme.typography.labelMedium) }
            }
            answer.optJSONObject("explainableAnswer")?.objects("dataCitations")?.forEach { citation ->
                val label = listOfNotNull(citation.text("symbolCode"), citation.text("sourceProvider"),
                    citation.text("observedAt")?.let(::persianDate)).joinToString(" · ")
                if (label.isNotBlank()) Text(label, style = MaterialTheme.typography.labelMedium)
            }
            answer.optJSONObject("confidenceScore")?.let { confidence ->
                val score = (confidence.text("overallScore") ?: confidence.text("score"))?.toBigDecimalOrNull()
                score?.let { Text("اطمینان ${localNumber(it.multiply(java.math.BigDecimal(100)).stripTrailingZeros().toPlainString())}٪",
                    style = MaterialTheme.typography.labelMedium) }
            }
        }
    }
}

@Composable
private fun QuoteTable(table: JSONObject) {
    val columns = table.objects("columns")
    val rows = table.objects("rows")
    if (columns.isEmpty() || rows.isEmpty()) return
    val visible = columns.filter { it.text("identifier") != null && !it.text("columnType").equals("symbol", true) }
    Grid(listOf("نماد") + visible.map { it.text("displayName").orEmpty() }, rows.map { row ->
        val cells = row.optJSONObject("cells")
        listOf(row.text("symbolCode").orEmpty()) + visible.map { col ->
            val cell = cells?.optJSONObject(col.optString("identifier"))
            val amount = cell?.text("formattedValue") ?: cell?.text("value")?.let(::localNumber) ?: "–"
            val date = cell?.text("tradingDatePersian") ?: cell?.text("sourceTimestamp")?.let(::persianDate)
            listOfNotNull(amount, date, cell?.text("sourceLabel")).joinToString("\n")
        }
    })
}

@Composable
private fun MonthlyTrend(trend: JSONObject) {
    val points = trend.objects("chartPoints")
    if (points.isEmpty()) return
    Text(listOfNotNull(trend.text("companySymbol"), trend.text("unitLabelFa")).joinToString(" · "), style = MaterialTheme.typography.titleSmall)
    val values = points.map { it.text("currentFiscalYearSalesAmount")?.toDoubleOrNull()?.takeIf(Double::isFinite) }
    val min = minOf(values.filterNotNull().minOrNull() ?: 0.0, 0.0)
    val max = maxOf(values.filterNotNull().maxOrNull() ?: 1.0, 0.0)
    val range = (max - min).takeIf { it.isFinite() && it > 0 } ?: 1.0
    val color = MaterialTheme.colorScheme.primary
    if (values.any { it != null }) {
        Canvas(Modifier.fillMaxWidth().height(116.dp).semantics { contentDescription = "نمودار روند فروش ماهانه. جدول اعداد در ادامه است." }) {
            val dx = size.width / (values.size + 1)
            val baseline = ((max / range) * size.height).toFloat().coerceIn(0f, size.height)
            values.forEachIndexed { index, value ->
                if (value == null) return@forEachIndexed
                val x = size.width - (index + 1) * dx
                val y = ((max - value) / range * size.height).toFloat().coerceIn(0f, size.height)
                drawLine(color, Offset(x, baseline), Offset(x, y), strokeWidth = dx * .6f)
            }
        }
    }
    var expanded by remember(trend) { mutableStateOf(false) }
    TextButton(onClick = { expanded = !expanded }) { Text(if (expanded) "بستن جدول اعداد" else "جدول اعداد") }
    if (expanded) Grid(listOf("ماه مالی", "سال جاری", "سال گذشته", "میانگین ۱۲ ماه"), points.map { point ->
        listOf(point.text("fiscalMonthNameFa").orEmpty(), point.number("currentFiscalYearSalesAmount"),
            point.number("previousFiscalYearSalesAmount"), point.number("average12MonthSalesAmount"))
    })
    trend.objects("insights").forEach { it.text("textFa")?.let { text -> Text(text) } }
    val source = listOfNotNull(trend.text("sourceProviderName"), trend.text("calculatedAtUtc")?.let(::persianDate)).joinToString(" · ")
    if (source.isNotBlank()) Text(source, style = MaterialTheme.typography.labelMedium)
}

@Composable
private fun StatementTable(report: JSONObject) {
    report.optJSONObject("quarterlyResult")?.let { QuarterlyReport(it); return }
    report.optJSONObject("balanceSheetReport")?.let { BalanceSheet(it); return }
    report.optJSONObject("cashFlowReport")?.let { CashFlow(it); return }
    val source = report.optJSONObject("source")
    val detail = listOfNotNull(source?.text("companySymbol"), source?.text("jalaliPeriodEnd"), source?.text("unit"),
        source?.text("providerName")).joinToString(" · ")
    if (detail.isNotEmpty()) Text(detail, style = MaterialTheme.typography.titleSmall)
    val direct = report.objects("lineItems")
    val rows = direct.ifEmpty { report.objects("balanceSheetRows").flatMap { row ->
        listOfNotNull(row.optJSONObject("asset"), row.optJSONObject("liabilityOrEquity"))
    } }
    if (rows.isNotEmpty()) Grid(listOf("شرح", "مقدار", "واحد"), rows.map { item ->
        listOf(item.text("titleFa") ?: item.text("titleEn").orEmpty(), item.text("formattedValue") ?: item.number("value"),
            item.text("unit") ?: source?.text("unit").orEmpty())
    })
    report.strings("warnings").forEach { Text(it, style = MaterialTheme.typography.labelMedium) }
}

@Composable
private fun QuarterlyReport(report: JSONObject) {
    val title = listOfNotNull(report.text("companySymbol"), report.text("providerName"),
        report.text("freshestSourceAt")?.let(::persianDate)).joinToString(" · ")
    if (title.isNotBlank()) Text(title, style = MaterialTheme.typography.titleSmall)
    val periods = report.objects("periodsNewestFirst")
    val labels = periods.map { it.text("label").orEmpty() }
    val rows = report.objects("rows")
    if (labels.isEmpty() || rows.isEmpty()) return
    val dates = periods.map { it.text("end")?.let(::persianDate) ?: it.text("label").orEmpty() }
    Grid(listOf("شرح", "واحد") + dates, rows.map { row ->
        val cells = row.optJSONObject("cells")
        listOf(row.text("labelFa").orEmpty(), row.text("unit").orEmpty()) + labels.map { label ->
            val cell = cells?.optJSONObject(label)
            val value = cell?.text("value")
            if (value == null || (cell?.optBoolean("renderZeroAsDash") == true && value.toBigDecimalOrNull()?.signum() == 0)) {
                "–"
            } else {
                localNumber(value)
            }
        }
    })
}

@Composable
private fun BalanceSheet(report: JSONObject) {
    report.text("title")?.let { Text(it, style = MaterialTheme.typography.titleSmall) }
    report.text("outcomeMessage")?.let { Text(it) }
    val snapshot = report.text("anchorStatementId")?.let { report.optJSONObject("snapshots")?.optJSONObject(it) } ?: return
    val source = snapshot.optJSONObject("statement")
    Text(listOfNotNull(report.optJSONObject("company")?.text("providerName"), source?.text("jalaliPeriodEnd"), source?.text("unit"))
        .joinToString(" · "), style = MaterialTheme.typography.labelMedium)
    snapshot.objects("sections").forEach { section ->
        section.text("label")?.let { Text(it, style = MaterialTheme.typography.titleSmall) }
        val rows = section.objects("groups").flatMap { group -> group.objects("rows") + listOfNotNull(group.optJSONObject("subtotal")) } +
            listOfNotNull(section.optJSONObject("total"))
        if (rows.isNotEmpty()) Grid(listOf("شرح", "مقدار", "واحد"), rows.map { row ->
            listOf(row.text("label").orEmpty(), row.optJSONObject("cell")?.number("value") ?: "–", row.text("unit") ?: source?.text("unit").orEmpty())
        })
    }
}

@Composable
private fun CashFlow(report: JSONObject) {
    report.text("message")?.let { Text(it) }
    val metadata = report.optJSONObject("metadata")
    val unit = metadata?.text("unit")
    Text(listOfNotNull(metadata?.text("providerName") ?: report.optJSONObject("company")?.text("providerName"), unit)
        .joinToString(" · "), style = MaterialTheme.typography.labelMedium)
    val columns = report.objects("columns")
    if (columns.isEmpty()) return
    report.objects("sections").forEach { section ->
        section.text("label")?.let { Text(it, style = MaterialTheme.typography.titleSmall) }
        Grid(listOf("شرح") + columns.map { it.text("label").orEmpty() }, section.objects("rows").map { row ->
            val cells = row.optJSONObject("cells")
            listOf(row.text("label").orEmpty()) + columns.map { column -> cells?.optJSONObject(column.optString("columnId"))?.number("value") ?: "–" }
        })
    }
    report.objects("warnings").forEach { it.text("message")?.let { message -> Text(message, style = MaterialTheme.typography.labelMedium) } }
}

@Composable
private fun StatementAnalysis(report: JSONObject) {
    report.strings("summaryBullets").forEach { Text(it) }
    report.objects("sections").forEach { section ->
        section.text("titleFa")?.let { Text(it, style = MaterialTheme.typography.titleSmall) }
        section.strings("summaryBullets").forEach { Text(it) }
        val metrics = section.objects("metrics")
        if (metrics.isNotEmpty()) Grid(listOf("شاخص", "دورهٔ جاری", "دورهٔ قبلی"), metrics.map { item ->
            listOf(item.text("labelFa").orEmpty(), item.text("currentFormattedValue") ?: item.number("currentValue"),
                item.text("previousFormattedValue") ?: item.number("previousValue"))
        })
    }
    report.objects("sourceReferences").forEach { source ->
        Text(listOfNotNull(source.text("providerName"), source.text("jalaliPeriodEnd"), source.text("jalaliAnnouncementDate"))
            .joinToString(" · "), style = MaterialTheme.typography.labelMedium)
    }
}

@Composable
private fun Grid(headers: List<String>, rows: List<List<String>>) {
    val numberFont = remember { FontFamily(Font(R.font.dastkhat_fanum)) }
    Column(Modifier.horizontalScroll(rememberScrollState())) {
        Row { headers.forEach { Text(it, Modifier.width(112.dp).padding(5.dp), style = MaterialTheme.typography.labelLarge) } }
        HorizontalDivider()
        rows.forEach { cells ->
            Row { cells.forEachIndexed { index, text ->
                val type = MaterialTheme.typography.bodySmall
                Text(text, Modifier.width(112.dp).padding(5.dp),
                    style = if (index > 0) type.copy(fontFamily = numberFont) else type)
            } }
            HorizontalDivider()
        }
    }
}

@Composable
internal fun LinkedText(value: String) {
    val uriHandler = LocalUriHandler.current
    val primary = MaterialTheme.colorScheme.primary
    val rendered = buildAnnotatedString {
        var index = 0
        linkPattern.findAll(value).forEach { link ->
            if (!safeLink(link.groupValues[2])) return@forEach
            append(value.substring(index, link.range.first))
            val url = link.groupValues[2]
            withLink(LinkAnnotation.Url(url, TextLinkStyles(style = SpanStyle(color = primary, textDecoration = TextDecoration.Underline))) {
                runCatching { uriHandler.openUri(url) }
            }) { append(link.groupValues[1]) }
            index = link.range.last + 1
        }
        append(value.substring(index))
    }
    Text(rendered, style = MaterialTheme.typography.bodyMedium.copy(textDirection = TextDirection.Content))
}

@Composable
private fun SourceLink(title: String, url: String) {
    val handler = LocalUriHandler.current
    TextButton(onClick = { runCatching { handler.openUri(url) } }) { Text(title) }
}

private fun safeLink(url: String): Boolean = runCatching {
    URI(url).let { it.scheme.equals("https", true) && it.host != null && it.userInfo == null }
}.getOrDefault(false)

internal fun JSONObject.number(key: String) = text(key)?.let(::localNumber) ?: "–"

private fun JSONObject.strings(key: String): List<String> = optJSONArray(key)?.let { array ->
    (0 until array.length()).mapNotNull { array.opt(it) as? String }
}.orEmpty()

internal fun localNumber(value: String): String = value.map { char ->
    when (char) {
        in '0'..'9' -> ('۰'.code + char.digitToInt()).toChar()
        '.' -> '٫'
        ',' -> '٬'
        else -> char
    }
}.joinToString("")

internal fun persianDate(raw: String): String = runCatching {
    val hasTime = raw.contains('T')
    val instant = if (hasTime) Instant.parse(raw) else LocalDate.parse(raw).atStartOfDay(ZoneId.of("Asia/Tehran")).toInstant()
    val locale = ULocale("fa_IR@calendar=persian")
    val format = if (hasTime) DateFormat.getDateTimeInstance(DateFormat.SHORT, DateFormat.SHORT, locale)
        else DateFormat.getDateInstance(DateFormat.SHORT, locale)
    format.timeZone = TimeZone.getTimeZone("Asia/Tehran")
    format.format(Date.from(instant))
}.getOrDefault(raw)
