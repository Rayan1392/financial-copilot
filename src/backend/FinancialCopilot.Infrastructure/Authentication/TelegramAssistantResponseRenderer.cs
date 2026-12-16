using System.Globalization;
using System.Text;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Application.Telegram;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.Authentication;

public sealed class TelegramAssistantResponseRenderer(
    ITelegramMonthlyTrendChartRenderer monthlyTrendChartRenderer,
    ILogger<TelegramAssistantResponseRenderer> logger,
    IOptions<ComprehensiveAnalysisPresentationOptions>? comprehensiveAnalysisPresentation = null,
    // Feature 173: the options guide address added as the last line of option answers; null or empty adds none.
    IOptions<FinancialCopilot.Application.FinancialData.Options.OptionAnswersOptions>? optionAnswers = null,
    // Feature 191: the web download picture of a statement answer; null sends the readable text instead.
    ITelegramFinancialStatementImageRenderer? statementImageRenderer = null,
    // Changes «valuation-gauge-images» and «answer-card-images»: the web share picture of an answer card; null sends
    // the card's text instead.
    ITelegramAnswerPictureRenderer? answerPictureRenderer = null) : ITelegramAssistantResponseRenderer
{
    private string? OptionGuideUrl => optionAnswers?.Value.GuideUrl;

    private const int TelegramMessageLimit = 3900;
    private const int TelegramPhotoCaptionLimit = 1024;
    private const int MonthlyProductComparisonRowLimit = 20;

    public string Version => "telegram-render-v3";

    public IReadOnlyList<TelegramAssistantRenderedMessage> Render(
        AiQueryResponse response,
        string locale) =>
        WithGroundedAnalysis(WithEntityCorrection(RenderCore(response, locale), response), response.GroundedAnalysis);

    /// <summary>Feature 178 slices 1 and 2: the correction line first, then how the question was understood.</summary>
    private static string? UnderstandingNotice(AiQueryResponse response)
    {
        var lines = new List<string>();
        if (response.EntityCorrection is { } correction)
            lines.Add(AiDialogueOutcomePolicy.ComposeEntityCorrectionNotice(correction, response.ReplyLanguage));
        if (response.QuestionRewrite is { } rewrite)
            lines.Add(AiDialogueOutcomePolicy.ComposeQuestionRewriteNotice(rewrite, response.ReplyLanguage));
        return lines.Count == 0 ? null : string.Join("\n", lines);
    }

    /// <summary>
    /// Feature 178: when the answer's symbol was read from a mistyped word, the first part says so before the
    /// answer. A first part with no room for the line is preceded by one more part.
    /// </summary>
    private static IReadOnlyList<TelegramAssistantRenderedMessage> WithEntityCorrection(
        IReadOnlyList<TelegramAssistantRenderedMessage> messages,
        AiQueryResponse response)
    {
        if (UnderstandingNotice(response) is not { } line || messages.Count == 0) return messages;

        var notice = EscapeMarkdownV2(line);
        var first = messages[0];
        var limit = first.Media is null ? TelegramMessageLimit + 150 : TelegramPhotoCaptionLimit;
        if (notice.Length + 2 + first.Text.Length <= limit)
            return [first with { Text = $"{notice}\n\n{first.Text}" }, .. messages.Skip(1)];

        var total = messages.Count + 1;
        return
        [
            new TelegramAssistantRenderedMessage(1, total, notice),
            .. messages.Select(message => message with { PartNumber = message.PartNumber + 1, TotalParts = total })
        ];
    }

    /// <summary>
    /// Change «sol-deep-analysis-web-search» (T13): the price line under a discussable report, or a 163 offer's note and
    /// tier buttons, on the last part of every rendering. A part that has no room for the line is followed by one more.
    /// </summary>
    private static IReadOnlyList<TelegramAssistantRenderedMessage> WithGroundedAnalysis(
        IReadOnlyList<TelegramAssistantRenderedMessage> messages,
        FinancialCopilot.Application.AI.GroundedAnalysis.GroundedAnalysisHint? hint)
    {
        var (note, actions) = TelegramGroundedAnalysis.Offer(hint);
        var line = note ?? TelegramGroundedAnalysis.PriceLine(hint);
        if ((line is null && actions.Count == 0) || messages.Count == 0) return messages;

        var last = messages[^1];
        var escaped = line is null ? null : EscapeMarkdownV2(line);
        var limit = last.Media is null ? TelegramMessageLimit + 150 : TelegramPhotoCaptionLimit;
        IReadOnlyList<TelegramAssistantAction>? combined =
            actions.Count == 0 ? last.Actions : [.. last.Actions ?? [], .. actions];
        if (escaped is null || last.Text.Length + 2 + escaped.Length <= limit)
        {
            var text = escaped is null ? last.Text : $"{last.Text}\n\n{escaped}";
            return [.. messages.Take(messages.Count - 1), last with { Text = text, Actions = combined }];
        }

        var total = messages.Count + 1;
        return
        [
            .. messages.Select(message => message with { TotalParts = total }),
            new TelegramAssistantRenderedMessage(total, total, escaped, Actions: actions.Count == 0 ? null : actions)
        ];
    }

    private IReadOnlyList<TelegramAssistantRenderedMessage> RenderCore(
        AiQueryResponse response,
        string locale)
    {
        if (response.DisclosureListingResult is not null)
        {
            return RenderDisclosureListing(response, response.DisclosureListingResult);
        }

        // Feature 168: the option comparison as text (asked view, nearest expiry); no image.
        if (response.OptionComparison is { } optionComparison)
        {
            var optionText = new StringBuilder(OptionGuideLine.Append(
                OptionComparisonTextComposer.Compose(optionComparison), OptionGuideUrl, OptionGuideLine.ComparisonAnchor)).AppendLine();
            AppendUsage(optionText, response);
            AppendSuggestedActions(optionText, response);
            return Split(EscapeMarkdownV2(optionText.ToString().Trim()));
        }

        // Feature 170: contract analytics or underlying volatility as text; no image.
        if (response.OptionAnalytics is { } optionAnalytics)
        {
            var analyticsBody = OptionAnalyticsTextComposer.Compose(optionAnalytics);
            // Change 188 hedge-guide: the hedge answer points to «راهنمای پوشش ریسک», the others to the options guide.
            var analyticsText = new StringBuilder(optionAnalytics.Kind == FinancialCopilot.Application.FinancialData.Options.Analytics.OptionAnalyticsKind.Hedge
                ? OptionGuideLine.AppendHedge(analyticsBody, OptionGuideUrl)
                : OptionGuideLine.Append(analyticsBody, OptionGuideUrl, OptionGuideLine.AnchorFor(optionAnalytics.Kind))).AppendLine();
            AppendUsage(analyticsText, response);
            AppendSuggestedActions(analyticsText, response);
            return Split(EscapeMarkdownV2(analyticsText.ToString().Trim()));
        }

        // Feature 191 changes «valuation-gauge-images» and «answer-card-images»: an answer the web shows as a card with
        // a share picture goes out as that picture; on any failure the text paths below run unchanged.
        if (!response.ClarificationRequired &&
            AnswerPicture.Select(response) is { } answerPicture &&
            RenderAnswerPicture(answerPicture) is { } answerMedia)
        {
            var caption = new StringBuilder(TelegramAnswerPictureCaption.Compose(answerPicture)).AppendLine();
            AppendUsage(caption, response);
            AppendSuggestedActions(caption, response);
            var captionParts = SplitText(EscapeMarkdownV2(caption.ToString().Trim()), TelegramPhotoCaptionLimit);
            return captionParts
                .Select((part, index) => new TelegramAssistantRenderedMessage(
                    index + 1, captionParts.Count, part, Media: index == 0 ? answerMedia : null))
                .ToArray();
        }

        // Feature 159 change «standalone-valuation-gauge-cards»: the same typed facts as the web cards, as text.
        if (response.ValuationGaugeCards is { } valuationGauges)
        {
            var gaugeText = new StringBuilder(ValuationGaugeTextComposer.Compose(valuationGauges)).AppendLine();
            AppendUsage(gaugeText, response);
            AppendSuggestedActions(gaugeText, response);
            return Split(EscapeMarkdownV2(gaugeText.ToString().Trim()));
        }

        if (response.ProductionSalesTrendResult is { } productionSales)
        {
            return RenderProductionSalesTrend(response, productionSales);
        }

        if (response.MonthlyProductTrendResult is not null)
        {
            return RenderMonthlyProductTrend(response.MonthlyProductTrendResult);
        }

        if (response.MonthlyActivityTrendResult is not null)
        {
            return RenderMonthlyTrend(response, response.MonthlyActivityTrendResult);
        }

        if (response.ProductRevenueMixResult is not null)
        {
            return RenderProductRevenueMix(response, response.ProductRevenueMixResult);
        }

        if (response.MonthlyProductComparisonResult is not null)
        {
            return RenderMonthlyProductComparison(response.MonthlyProductComparisonResult);
        }

        if (response.ScannerTable?.SalesGrowthMetadata is not null)
        {
            return RenderSalesGrowthScanner(response, response.ScannerTable);
        }

        // Feature 191: a statement answer the web shows as a card goes out as the card's download picture.
        if (FinancialStatementImageSelection.Select(response.FinancialStatementTableResult) is { } statementKind &&
            !response.ClarificationRequired)
        {
            return RenderFinancialStatement(response, response.FinancialStatementTableResult!, statementKind);
        }

        var builder = new StringBuilder();
        var isSingleSymbolLookup = response.SymbolLookupTable is { Rows.Count: 1 } &&
                                   response.ScannerTable is null;
        // Feature 159: the text answer of an analysis turn is the markdown card; Telegram renders the plain card once
        // instead, also after a single-symbol stock card.
        var isAnalysisTurn = response.ComprehensiveAnalysisResult is not null &&
                             response.SemanticCapabilityCode == CapabilityExecutionRoutes.ComprehensiveAnalysis;

        if (response.ClarificationRequired && !string.IsNullOrWhiteSpace(response.ClarificationMessage))
        {
            builder.AppendLine(response.ClarificationMessage);
        }
        // Feature 150 change (BUG-007): the stock card shows no "no value" sentence, so a NoData lookup prints it.
        else if ((!isSingleSymbolLookup || response.Outcome == DialogueOutcome.NoData) && !isAnalysisTurn &&
                 !string.IsNullOrWhiteSpace(response.TextAnswer))
        {
            if (TryFormatIndustryComparison(response.TextAnswer, out var comparison))
            {
                TelegramAssistantMediaAttachment? media = null;
                try
                {
                    media = monthlyTrendChartRenderer.RenderIndustryComparison(response.TextAnswer);
                }
                catch (Exception exception)
                {
                    logger.LogWarning(exception, "Telegram industry comparison image rendering failed; returning the text fallback.");
                }

                if (media is not null)
                {
                    var imageCaption = string.Join(Environment.NewLine,
                        comparison.Split(Environment.NewLine).Take(2));
                    var captionWithActions = new StringBuilder(imageCaption);
                    AppendSuggestedActions(captionWithActions, response);
                    var escapedCaption = EscapeMarkdownV2(captionWithActions.ToString().Trim());
                    if (escapedCaption.Length <= TelegramPhotoCaptionLimit)
                        return [new TelegramAssistantRenderedMessage(1, 1, escapedCaption, Media: media)];

                    if (response.SuggestedActions is { Count: > 0 })
                    {
                        var actions = new StringBuilder();
                        AppendSuggestedActions(actions, response);
                        var parts = Split(EscapeMarkdownV2(actions.ToString().Trim()));
                        var totalParts = parts.Count + 1;
                        return [
                            new TelegramAssistantRenderedMessage(1, totalParts, EscapeMarkdownV2(imageCaption.Trim()), Media: media),
                            .. parts.Select((part, index) => part with { PartNumber = index + 2, TotalParts = totalParts })
                        ];
                    }

                    return [new TelegramAssistantRenderedMessage(
                        1, 1, EscapeMarkdownV2(imageCaption.Trim()), Media: media)];

                    #if false
                    var captionBuilder = new StringBuilder(comparison);
                    AppendUsage(captionBuilder, response);
                    var caption = EscapeMarkdownV2(captionBuilder.ToString().Trim());
                    if (caption.Length <= TelegramPhotoCaptionLimit)
                        return [new TelegramAssistantRenderedMessage(1, 1, caption, Media: media)];

                    var conciseCaption = new StringBuilder(comparison.Split(Environment.NewLine)[0]);
                    var groupSize = comparison.Split(Environment.NewLine)
                        .FirstOrDefault(line => line.StartsWith("اندازه گروه:", StringComparison.Ordinal));
                    if (!string.IsNullOrWhiteSpace(groupSize))
                        conciseCaption.AppendLine().Append(groupSize);
                    AppendUsage(conciseCaption, response);
                    var overflow = Split(EscapeMarkdownV2(comparison));
                    var messages = new List<TelegramAssistantRenderedMessage>
                    {
                        new(1, overflow.Count + 1, EscapeMarkdownV2(conciseCaption.ToString().Trim()), Media: media)
                    };
                    messages.AddRange(overflow.Select((part, index) =>
                        part with { PartNumber = index + 2, TotalParts = overflow.Count + 1 }));
                    return messages;
                    #endif
                }

                builder.AppendLine(comparison);
            }
            else
            {
                builder.AppendLine(response.TextAnswer);
            }
        }

        if (isSingleSymbolLookup)
        {
            AppendStockCard(builder, response.SymbolLookupTable!.Rows.Single(), response.SymbolLookupTable.Columns);
        }
        else
        {
            if (!isAnalysisTurn)
            {
                AppendAnalysis(builder, response);
            }

            AppendLookupRows(builder, response.SymbolLookupTable);
            AppendScannerRows(builder, response.ScannerTable);
        }

        if (isAnalysisTurn)
        {
            AppendAnalysisCard(builder, response.ComprehensiveAnalysisResult!);
        }

        AppendConfidence(builder, response);
        AppendUsage(builder, response);
        AppendCitations(builder, response);
        AppendSuggestedActions(builder, response);

        var text = builder.ToString().Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            text = "پاسخ دستیار آماده شد، اما متن قابل نمایش برای تلگرام تولید نشد.";
        }

        return Split(EscapeMarkdownV2WithBold(text));
    }

    private static IReadOnlyList<TelegramAssistantRenderedMessage> RenderMonthlyProductComparison(MonthlyProductComparisonResponse result)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"مقایسه فروش محصولات: {result.CompanyText}");
        sb.AppendLine($"دوره جاری: {result.CurrentPeriod?.ToString() ?? "—"} | دوره مقایسه: {result.ComparisonPeriod?.ToString() ?? "—"}");
        if (!string.IsNullOrWhiteSpace(result.ClarificationMessage)) sb.AppendLine(result.ClarificationMessage);
        if (result.Totals is not null)
        {
            sb.AppendLine($"فروش جاری: {result.Totals.Current:N2} | مقایسه: {result.Totals.Comparison:N2}");
            sb.AppendLine($"تغییر: {result.Totals.Change:N2} | درصد: {(result.Totals.ChangePercent.HasValue ? result.Totals.ChangePercent.Value.ToString("N2") + "٪" : "—")}");
        }
        if (result.Products.Count > 0)
        {
            sb.AppendLine("محصولات:");
            foreach (var product in result.Products.Take(MonthlyProductComparisonRowLimit))
            {
                sb.AppendLine(
                    $"- {product.DisplayTitle} | جاری: {FormatProductComparisonDecimal(product.Current?.SalesAmount)} | " +
                    $"مقایسه: {FormatProductComparisonDecimal(product.Comparison?.SalesAmount)} | " +
                    $"تغییر: {FormatProductComparisonDecimal(product.SalesChange)} | واحد: {product.RawUnit ?? product.Current?.Unit ?? product.Comparison?.Unit ?? "—"}");

                if (product.Warnings.Count > 0)
                    sb.AppendLine($"  هشدار محصول: {string.Join("، ", product.Warnings)}");

                if (product.ProductionSalesDifference.HasValue)
                    sb.AppendLine($"  اختلاف استنباطی تولید و فروش: {FormatProductComparisonDecimal(product.ProductionSalesDifference)}");
            }
        }
        if (result.Warnings.Count > 0) sb.AppendLine($"هشدار: {string.Join("، ", result.Warnings)}");
        if (result.Evidence.Count > 0) sb.AppendLine("منبع: نوآوران امین");
        return Split(EscapeMarkdownV2(sb.ToString().Trim()));
    }

    private static IReadOnlyList<TelegramAssistantRenderedMessage> RenderMonthlyProductTrend(MonthlyProductTrendResult result)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"روند فروش {result.ProductTitle ?? "محصول"} {result.CompanySymbol ?? result.CompanyText}");
        if (result.ResolutionState == MonthlyProductTrendResolutionState.Ambiguous)
        {
            sb.AppendLine(result.Message ?? "محصول مبهم است.");
            foreach (var candidate in result.Candidates.Take(8))
                sb.AppendLine($"- {candidate.DisplayTitle} | واحد: {candidate.Unit ?? "—"} | کلید: {candidate.ProductKey}");
            return Split(EscapeMarkdownV2(sb.ToString().Trim()));
        }
        if (result.ResolutionState != MonthlyProductTrendResolutionState.Resolved)
            sb.AppendLine(result.Message ?? "داده‌ای برای محصول یافت نشد.");
        else
            sb.AppendLine($"واحد محصول: {result.ProductUnit ?? "—"} | نرخ فروش: تومان/{result.ProductUnit ?? "واحد محصول"} | مبلغ فروش: میلیارد تومان");
        return Split(EscapeMarkdownV2(sb.ToString().Trim()));
    }

    private IReadOnlyList<TelegramAssistantRenderedMessage> RenderProductRevenueMix(
        AiQueryResponse response,
        ProductRevenueMixResponse result)
    {
        var company = string.IsNullOrWhiteSpace(result.CompanyName)
            ? result.CompanySymbol
            : $"{result.CompanyName} ({result.CompanySymbol})";
        var captionBuilder = new StringBuilder()
            .AppendLine($"ترکیب درآمد محصولات — {company}")
            .AppendLine($"دوره: {ToPersianDigits($"{result.ReportYear}/{result.ReportMonth:00}")}");
        AppendUsage(captionBuilder, response);

        TelegramAssistantMediaAttachment? media = null;
        try
        {
            media = monthlyTrendChartRenderer.Render(result);
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Telegram product revenue mix image rendering failed for symbol {Symbol}; returning the table text fallback.",
                result.CompanySymbol);
        }

        if (media is null)
        {
            var fallback = BuildProductRevenueMixFallback(response, result);
            return Split(EscapeMarkdownV2(fallback));
        }

        var caption = EscapeMarkdownV2(captionBuilder.ToString().Trim());
        return [new TelegramAssistantRenderedMessage(1, 1, caption, Media: media)];
    }

    private static string BuildProductRevenueMixFallback(
        AiQueryResponse response,
        ProductRevenueMixResponse result)
    {
        var sb = new StringBuilder();
        var company = string.IsNullOrWhiteSpace(result.CompanyName)
            ? result.CompanySymbol
            : $"{result.CompanyName} ({result.CompanySymbol})";
        sb.AppendLine($"ترکیب درآمد محصولات — {company}");
        sb.AppendLine($"دوره: {ToPersianDigits($"{result.ReportYear}/{result.ReportMonth:00}")}");
        sb.AppendLine();
        sb.AppendLine("| ردیف | محصول | فروش (تومان) | سهم (٪) | غالب |");
        sb.AppendLine("|------|-------|--------------:|--------:|------|");
        foreach (var product in result.Products.Take(MonthlyProductComparisonRowLimit))
        {
            sb.AppendLine($"| {product.Rank} | {product.ProductName} | {(product.SalesAmount * 100_000m):N0} | {product.RevenueSharePercentage:F1}٪ | {(product.IsDominantProduct ? "✓" : string.Empty)} |");
        }
        AppendUsage(sb, response);
        return sb.ToString().Trim();
    }

    private static string FormatProductComparisonDecimal(decimal? value) =>
        value.HasValue ? value.Value.ToString("N2", CultureInfo.InvariantCulture) : "—";

    private static bool TryFormatIndustryComparison(string text, out string formatted)
    {
        formatted = string.Empty;
        if (!text.Contains("مقایسه نماد با صنعت", StringComparison.Ordinal) || !text.Contains('|'))
            return false;

        var lines = text.Split(["\r\n", "\n"], StringSplitOptions.None)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0)
            .ToList();
        var tableStart = lines.FindIndex(line => line.StartsWith('|'));
        if (tableStart < 0 || tableStart + 2 >= lines.Count)
            return false;

        var headers = SplitTableLine(lines[tableStart]);
        if (headers.Length < 2 || !headers[0].Equals("نماد", StringComparison.Ordinal))
            return false;

        var rows = new List<(string Symbol, string[] Values)>();
        for (var index = tableStart + 2; index < lines.Count; index++)
        {
            var cells = SplitTableLine(lines[index]);
            if (cells.Length != headers.Length)
                continue;
            if (cells[0].Equals("میانگین صنعت", StringComparison.Ordinal))
            {
                var benchmark = cells.Skip(1).ToArray();
                var cards = rows.Select(row => FormatIndustryCard(row.Symbol, row.Values, headers, benchmark));
                var averageCard = FormatIndustryAverageCard(cells[0], benchmark, headers);
                var prefix = lines.Take(tableStart)
                    .Where(line => !line.StartsWith("###", StringComparison.Ordinal))
                    .Select(line => line
                        .Replace("**", string.Empty, StringComparison.Ordinal)
                        .Replace("گروه صنعتی:", "گروه:", StringComparison.Ordinal));
                formatted = string.Join(Environment.NewLine, prefix.Append(string.Empty).Concat(cards).Append(averageCard));
                return true;
            }

            rows.Add((cells[0], cells.Skip(1).ToArray()));
        }

        return false;
    }

    private static string FormatIndustryCard(string symbol, string[] values, IReadOnlyList<string> headers, string[] benchmark)
    {
        var builder = new StringBuilder($"📌 {symbol}");
        for (var index = 0; index < values.Length && index + 1 < headers.Count; index++)
        {
            var value = values[index];
            var comparison = CompareIndustryValues(value, benchmark.ElementAtOrDefault(index));
            builder.AppendLine();
            builder.Append($"{TelegramIndustryMetricLabel(headers[index + 1])}: {value} {comparison}");
        }
        return builder.ToString();
    }

    private static string FormatIndustryAverageCard(string symbol, string[] values, IReadOnlyList<string> headers)
    {
        var builder = new StringBuilder($"📌 {symbol}");
        for (var index = 0; index < values.Length && index + 1 < headers.Count; index++)
        {
            builder.AppendLine();
            builder.Append($"{TelegramIndustryMetricLabel(headers[index + 1])}: {values[index]}");
        }
        return builder.ToString();
    }

    private static string CompareIndustryValues(string value, string? benchmark)
    {
        if (!TryParsePersianPercent(value, out var current) || !TryParsePersianPercent(benchmark, out var industry))
            return "⚪ قابل مقایسه نیست";
        if (current == industry)
            return "⚪ برابر با میانگین صنعت";
        return current < industry ? "🟢" : "🔴";
    }

    private static string TelegramIndustryMetricLabel(string header) => header switch
    {
        "P/E" => "نسبت قیمت به سود",
        "P/S" => "نسبت قیمت به فروش",
        "قیمت به تعادلی" => "نسبت قیمت به تعادلی",
        _ => header
    };

    private static bool TryParsePersianPercent(string? value, out decimal result)
    {
        result = 0;
        if (string.IsNullOrWhiteSpace(value)) return false;
        var normalized = value.Trim().TrimEnd('٪', '%')
            .Replace('۰', '0').Replace('۱', '1').Replace('۲', '2').Replace('۳', '3').Replace('۴', '4')
            .Replace('۵', '5').Replace('۶', '6').Replace('۷', '7').Replace('۸', '8').Replace('۹', '9')
            .Replace('٫', '.').Replace(',', '.');
        return decimal.TryParse(normalized, NumberStyles.Number, CultureInfo.InvariantCulture, out result);
    }

    private static string[] SplitTableLine(string line) =>
        line.Trim().Trim('|').Split('|', StringSplitOptions.None).Select(cell => cell.Trim()).ToArray();

    private IReadOnlyList<TelegramAssistantRenderedMessage> RenderMonthlyTrend(
        AiQueryResponse response,
        MonthlyActivityTrendResponse trend)
    {
        var builder = new StringBuilder();
        const string captionUnit = "میلیون ریال";
        var company = string.IsNullOrWhiteSpace(trend.CompanyName)
            ? trend.CompanySymbol
            : $"{trend.CompanyName} ({trend.CompanySymbol})";

        builder.AppendLine($"📊 روند فروش ماهانه — {company}");
        builder.AppendLine($"آخرین دوره: {ToPersianDigits($"{trend.LatestReportYear}/{trend.LatestReportMonth:00}")} | واحد: {captionUnit}");
        builder.AppendLine();
        builder.AppendLine($"فروش آخرین ماه: {FormatMillionRial(trend.LatestMonthlySalesAmount)} {captionUnit}");
        builder.AppendLine($"نسبت به ماه مشابه سال قبل: {FormatPercent(trend.SalesAmountYoYGrowthPercent)}");
        builder.AppendLine($"نسبت به میانگین ۱۲ ماهه: {FormatPercent(trend.SalesVsAverage12MonthPercent)}");
        builder.AppendLine();
        builder.AppendLine($"منبع: {ProviderSources.GetDisplayName(trend.SourceProviderName)} | محاسبه: {ToPersianDigits(ShamsiMonthCalculator.FormatJalaliDate(trend.CalculatedAtUtc))}");
        AppendUsage(builder, response);

        var caption = EscapeMarkdownV2(builder.ToString().Trim());
        TelegramAssistantMediaAttachment? media = null;
        try
        {
            media = monthlyTrendChartRenderer.Render(trend);
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Telegram monthly trend image rendering failed for symbol {Symbol}; returning the concise text fallback.",
                trend.CompanySymbol);
        }

        var parts = SplitText(caption, TelegramPhotoCaptionLimit);
        return parts
            .Select((part, index) => new TelegramAssistantRenderedMessage(
                index + 1,
                parts.Count,
                part,
                Media: index == 0 ? media : null))
            .ToArray();
    }

    private TelegramAssistantMediaAttachment? RenderAnswerPicture(AnswerPicture picture)
    {
        if (answerPictureRenderer is null) return null;
        try
        {
            return answerPictureRenderer.Render(picture);
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Telegram {AnswerPictureKind} answer picture rendering failed ({FailureType}); returning the text answer.",
                picture.Kind,
                exception.GetType().Name);
            return null;
        }
    }

    /// <summary>
    /// Feature 191: the web «دانلود تصویر» picture with a caption of title, period and unit (then usage and
    /// suggestions); when the picture cannot be made, the text answer without markdown tables or `<br>`.
    /// </summary>
    private IReadOnlyList<TelegramAssistantRenderedMessage> RenderFinancialStatement(
        AiQueryResponse response,
        FinancialStatementTableResult result,
        FinancialStatementImageKind kind)
    {
        TelegramAssistantMediaAttachment? media = null;
        if (statementImageRenderer is not null)
        {
            try
            {
                media = statementImageRenderer.Render(result, kind);
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    exception,
                    "Telegram {StatementKind} statement image rendering failed ({FailureType}); returning the text fallback.",
                    kind,
                    exception.GetType().Name);
            }
        }

        var builder = new StringBuilder(media is null
            ? TelegramFinancialStatementText.PlainText(response.TextAnswer ?? result.RenderedAnswer)
            : TelegramFinancialStatementText.Caption(result, kind)).AppendLine();
        AppendUsage(builder, response);
        AppendSuggestedActions(builder, response);

        var parts = SplitText(EscapeMarkdownV2(builder.ToString().Trim()),
            media is null ? TelegramMessageLimit : TelegramPhotoCaptionLimit);
        return parts
            .Select((part, index) => new TelegramAssistantRenderedMessage(
                index + 1, parts.Count, part, Media: index == 0 ? media : null))
            .ToArray();
    }

    /// <summary>Change 077 «production-sales-quantity-chart»: the composed text under a picture of the default view.</summary>
    private IReadOnlyList<TelegramAssistantRenderedMessage> RenderProductionSalesTrend(
        AiQueryResponse response,
        FinancialCopilot.Application.FinancialData.ProductionSales.ProductionSalesTrendResult result)
    {
        var builder = new StringBuilder(FinancialCopilot.Application.FinancialData.ProductionSales.ProductionSalesTrendTextComposer.Compose(result))
            .AppendLine();
        AppendUsage(builder, response);
        AppendSuggestedActions(builder, response);

        TelegramAssistantMediaAttachment? media = null;
        try
        {
            media = monthlyTrendChartRenderer.Render(result);
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Telegram production and sales image rendering failed for symbol {Symbol}; returning the text only.",
                result.CompanySymbol);
        }

        var parts = SplitText(EscapeMarkdownV2(builder.ToString().Trim()),
            media is null ? TelegramMessageLimit : TelegramPhotoCaptionLimit);
        return parts
            .Select((part, index) => new TelegramAssistantRenderedMessage(
                index + 1, parts.Count, part, Media: index == 0 ? media : null))
            .ToArray();
    }

    private static IReadOnlyList<TelegramAssistantRenderedMessage> RenderDisclosureListing(
        AiQueryResponse response,
        DisclosureListingResult result)
    {
        var builder = new StringBuilder();
        builder.AppendLine("فهرست اطلاعیه‌های منتشرشده");
        if (result.Items.Count == 0)
        {
            builder.AppendLine("اطلاعیه‌ای با فیلترهای درخواستی یافت نشد.");
        }
        else
        {
            foreach (var (item, index) in result.Items.Select((item, index) => (item, index)))
            {
                var company = item.Symbol ?? item.CompanyName ?? "—";
                var published = item.PublishedAt is null ? "نامشخص" : FormatJalaliDateOnly(item.PublishedAt.Value);
                var received = FormatJalaliReceipt(item.ReceivedAt);
                var qualifiers = string.Join("، ", new[]
                {
                    item.IsRevised ? "اصلاحی" : null,
                    item.IsComposing ? "تلفیقی" : null
                }.Where(value => value is not null));
                builder.AppendLine($"{ToPersianDigits((index + 1).ToString(CultureInfo.InvariantCulture))}. {company}");
                builder.AppendLine($"{DisclosureTypeLabel(item.Type)} — {item.Title}");
                builder.AppendLine($"انتشار: {published} | دریافت: {received}{(qualifiers.Length > 0 ? $" | {qualifiers}" : string.Empty)}");
                builder.AppendLine($"منبع: {ProviderSources.GetDisplayName(item.ProviderName)}");
            }
        }

        if (result.CoverageStatus != DisclosureCoverageStatus.Complete)
            builder.AppendLine("هشدار پوشش: بخشی از اطلاعیه‌ها هنوز به شرکت یا نماد نگاشت نشده‌اند.");
        if (result.FreshnessReasonCode.Contains("stale", StringComparison.OrdinalIgnoreCase))
            builder.AppendLine("هشدار تازگی: بخشی از داده‌ها ممکن است به‌روز نباشند.");
        builder.AppendLine($"صفحه {ToPersianDigits(result.Page.ToString(CultureInfo.InvariantCulture))} از {ToPersianDigits(Math.Max(result.TotalPages, 1).ToString(CultureInfo.InvariantCulture))}");
        if (result.HasNextPage)
            builder.AppendLine("نتایج بیشتری وجود دارد.");
        builder.AppendLine("این فهرست صرفاً اطلاع‌رسانی است و توصیهٔ خرید یا فروش نیست.");

        AppendUsage(builder, response);
        return Split(EscapeMarkdownV2(builder.ToString().Trim()));
    }

    private static string DisclosureTypeLabel(CompanyDisclosureType type) => type switch
    {
        CompanyDisclosureType.MonthlyProductionSales => "تولید و فروش ماهانه",
        CompanyDisclosureType.IncomeStatement => "صورت سود و زیان",
        CompanyDisclosureType.BalanceSheet => "ترازنامه",
        CompanyDisclosureType.CashFlowStatement => "جریان وجه نقد",
        _ => type.ToString()
    };

    // Date-only overload: a midnight-Tehran instant converted in UTC printed the previous day.
    private static string FormatJalaliDateOnly(DateOnly value) => ShamsiMonthCalculator.FormatJalaliDate(value);

    private static string FormatJalaliReceipt(DateTimeOffset value)
    {
        var tehran = value.ToOffset(TimeSpan.FromHours(3.5));
        return $"{ShamsiMonthCalculator.FormatJalaliDate(tehran)} {ToPersianDigits(tehran.ToString("HH:mm", CultureInfo.InvariantCulture))} (تهران)";
    }

    private static void AppendStockCard(
        StringBuilder builder,
        ScannerTableRow row,
        IReadOnlyCollection<ScannerTableColumn> columns)
    {
        builder.AppendLine($"📈 {row.SymbolCode}{(string.IsNullOrWhiteSpace(row.CompanyName) ? string.Empty : $" — {row.CompanyName}")}");
        builder.AppendLine();

        foreach (var column in columns.Where(column =>
                     column.ColumnType is not ScannerColumnType.Symbol and not ScannerColumnType.CompanyName))
        {
            if (!row.Cells.TryGetValue(column.Identifier, out var cell))
            {
                continue;
            }

            builder.AppendLine($"{GetLabel(column)}: {FormatCell(cell, column)}");
        }

        var evidenceCell = FindEvidenceCell(row, columns);
        if (evidenceCell is not null)
        {
            var evidence = new List<string>();
            if (!string.IsNullOrWhiteSpace(evidenceCell.TradingDatePersian))
            {
                evidence.Add($"تاریخ معامله: {ToPersianDigits(evidenceCell.TradingDatePersian)}");
            }
            else if (evidenceCell.TradingDate is not null)
            {
                evidence.Add($"تاریخ معامله: {ToPersianDigits(evidenceCell.TradingDate.Value.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture))}");
            }

            if (!string.IsNullOrWhiteSpace(evidenceCell.SourceLabel))
            {
                evidence.Add($"منبع: {GetFriendlySource(evidenceCell.SourceLabel)}");
            }
            evidence.Add($"تازگی: {GetFreshnessLabel(evidenceCell.FreshnessStatus)}");

            if (evidence.Count > 0)
            {
                builder.AppendLine();
                builder.AppendLine(string.Join(" | ", evidence));
            }
        }
    }

    private static void AppendLookupRows(StringBuilder builder, SymbolLookupTableResult? table)
    {
        if (table is null || table.Rows.Count == 0)
        {
            return;
        }

        builder.AppendLine();
        builder.AppendLine("📊 نمادها:");
        foreach (var row in table.Rows)
        {
            AppendCompactRow(builder, row, table.Columns);
        }
    }

    private static void AppendScannerRows(StringBuilder builder, ScannerTableResult? table)
    {
        if (table is null || table.Rows.Count == 0)
        {
            return;
        }

        builder.AppendLine();
        builder.AppendLine("📊 نتایج فیلتر:");
        foreach (var row in table.Rows.Take(8))
        {
            builder.AppendLine($"{row.SymbolCode}{(string.IsNullOrWhiteSpace(row.CompanyName) ? string.Empty : $" — {row.CompanyName}")}");
            AppendCells(builder, row, table.Columns);
        }

        if (table.ExecutionFacts.TotalPages > table.ExecutionFacts.Page)
        {
            builder.AppendLine($"صفحه {table.ExecutionFacts.Page} از {table.ExecutionFacts.TotalPages}؛ برای ادامه، نتیجه کامل را در وب مشاهده کنید.");
        }
    }

    private static void AppendSuggestedActions(StringBuilder builder, AiQueryResponse response)
    {
        // Change «capability-questions»: opening the web question catalog is not a message, so Telegram and Bale skip it.
        var actions = (response.SuggestedActions ?? [])
            .Where(action => action.Kind != SuggestedActionKind.OpenQuestionCatalog)
            .Take(response.SymbolSnapshotResult is not null
                ? FollowUpSuggestionPipeline.MaximumSymbolSnapshotActions
                : response.SymbolComparisonCard is not null
                ? FollowUpSuggestionPipeline.MaximumSymbolComparisonActions
                : FollowUpSuggestionPipeline.MaximumPresentedActionsWithImePrices)
            .ToArray();
        if (actions.Length == 0) return;
        builder.AppendLine();
        builder.AppendLine(response.ReplyLanguage == "fa" ? "پیشنهادها:" : "Suggestions:");
        var index = 1;
        foreach (var action in actions)
            builder.AppendLine($"{index++}. {action.LocalizedLabel} — {action.Message}");
    }

    private static IReadOnlyList<TelegramAssistantRenderedMessage> RenderSalesGrowthScanner(
        AiQueryResponse response,
        ScannerTableResult table)
    {
        var metadata = table.SalesGrowthMetadata!;
        var builder = new StringBuilder();
        builder.AppendLine("📈 نتایج رشد فروش ماهانه:");
        builder.AppendLine($"دوره هدف: {FormatPeriod(metadata.TargetCommonPeriod)} | پوشش: {ToPersianDigits($"{metadata.CoverageNumerator}/{metadata.CoverageDenominator}")} ({ToPersianDigits(metadata.CoveragePercent.ToString("0.##", CultureInfo.InvariantCulture))}٪)");

        foreach (var row in table.Rows)
        {
            builder.AppendLine();
            builder.AppendLine($"{row.SymbolCode}{(string.IsNullOrWhiteSpace(row.CompanyName) ? string.Empty : $" — {row.CompanyName}")}");
            AppendSalesGrowthCells(builder, row, table.Columns);
        }

        var firstMetadata = table.Rows.Select(row => row.SalesGrowthMetadata).FirstOrDefault(value => value is not null);
        if (firstMetadata is not null)
        {
            var baseline = firstMetadata.BaselinePeriod is not null
                ? FormatPeriod(firstMetadata.BaselinePeriod.Value)
                : firstMetadata.BaselineWindow.Count > 0
                    ? $"{FormatPeriod(firstMetadata.BaselineWindow.First())} تا {FormatPeriod(firstMetadata.BaselineWindow.Last())}"
                    : "نامشخص";
            builder.AppendLine();
            builder.AppendLine($"مقایسه با: {baseline} | منبع تازگی: {firstMetadata.FreshnessSource ?? "ذخیره‌شده"}");
            if (firstMetadata.LatestObservedAtUtc is not null)
                builder.AppendLine($"آخرین مشاهده: {FormatPeriod(firstMetadata.LatestObservedAtUtc.Value)}");
        }

        builder.AppendLine();
        builder.AppendLine($"وضعیت داده: {SalesGrowthStatusLabel(metadata.SelectionStatus)} | صفحه {ToPersianDigits(metadata.CoverageDenominator > 0 ? table.ExecutionFacts.Page.ToString(CultureInfo.InvariantCulture) : "1")} از {ToPersianDigits(Math.Max(table.ExecutionFacts.TotalPages, 1).ToString(CultureInfo.InvariantCulture))}");
        if (response.ConversationId != Guid.Empty)
            builder.AppendLine($"جدول کامل در وب: /c/{response.ConversationId:N}");
        foreach (var warning in table.MissingDataWarnings.Take(3))
            builder.AppendLine($"هشدار: {warning}");
        if (table.ExecutionFacts.TotalPages > table.ExecutionFacts.Page)
            builder.AppendLine("صفحه بعدی با همان فیلتر و تازه‌سازی شواهد قابل دریافت است.");

        AppendUsage(builder, response);
        return Split(EscapeMarkdownV2(builder.ToString().Trim()));
    }

    private static void AppendSalesGrowthCells(
        StringBuilder builder,
        ScannerTableRow row,
        IReadOnlyCollection<ScannerTableColumn> columns)
    {
        var ordered = new[]
        {
            "MONTHLY_SALES",
            "MONTHLY_SALES_BASELINE_PREVIOUS_MONTH",
            "MONTHLY_SALES_BASELINE_SAME_MONTH_PREVIOUS_YEAR",
            "MONTHLY_SALES_BASELINE_AVERAGE_PREVIOUS_12_MONTHS",
            "MONTHLY_SALES_GROWTH_PERCENT",
            "MONTHLY_SALES_GROWTH_MULTIPLE"
        };

        foreach (var identifier in ordered)
        {
            var column = columns.FirstOrDefault(item =>
                string.Equals(item.Identifier, identifier, StringComparison.OrdinalIgnoreCase));
            if (column is null || !row.Cells.TryGetValue(column.Identifier, out var cell))
                continue;

            builder.AppendLine($"{SalesGrowthLabel(identifier)}: {FormatSalesGrowthCell(cell, identifier)}");
        }
    }

    private static string SalesGrowthLabel(string identifier) => identifier switch
    {
        "MONTHLY_SALES" => "فروش فعلی",
        "MONTHLY_SALES_BASELINE_PREVIOUS_MONTH" => "فروش ماه قبل",
        "MONTHLY_SALES_BASELINE_SAME_MONTH_PREVIOUS_YEAR" => "فروش ماه مشابه سال قبل",
        "MONTHLY_SALES_BASELINE_AVERAGE_PREVIOUS_12_MONTHS" => "میانگین فروش ۱۲ ماه قبل",
        "MONTHLY_SALES_GROWTH_PERCENT" => "درصد رشد",
        "MONTHLY_SALES_GROWTH_MULTIPLE" => "نسبت فروش",
        _ => identifier
    };

    private static string FormatSalesGrowthCell(ScannerTableCell cell, string identifier)
    {
        if (cell.FreshnessStatus == CellFreshnessStatus.Missing)
            return "در دسترس نیست";

        var value = cell.FormattedValue is not null
            ? ToPersianDigits(cell.FormattedValue)
            : ToPersianDigits(cell.Value?.ToString("0.##", CultureInfo.InvariantCulture) ?? "—");
        return identifier is "MONTHLY_SALES_GROWTH_PERCENT" ? $"{value}٪" : value;
    }

    private static string FormatPeriod(DateOnly period) =>
        ToPersianDigits($"{period.Year:0000}/{period.Month:00}");

    private static string FormatPeriod(DateTimeOffset timestamp) =>
        ToPersianDigits(timestamp.ToOffset(TimeSpan.FromHours(3.5)).ToString("yyyy/MM/dd", CultureInfo.InvariantCulture));

    private static string SalesGrowthStatusLabel(SalesGrowthCommonPeriodSelectionStatus status) => status switch
    {
        SalesGrowthCommonPeriodSelectionStatus.Available => "قابل استفاده",
        SalesGrowthCommonPeriodSelectionStatus.Partial => "ناقص",
        _ => "در دسترس نیست"
    };

    private static void AppendCompactRow(
        StringBuilder builder,
        ScannerTableRow row,
        IReadOnlyCollection<ScannerTableColumn> columns)
    {
        builder.AppendLine($"• {row.SymbolCode}{(string.IsNullOrWhiteSpace(row.CompanyName) ? string.Empty : $" — {row.CompanyName}")}");
        AppendCells(builder, row, columns);
    }

    private static void AppendCells(
        StringBuilder builder,
        ScannerTableRow row,
        IReadOnlyCollection<ScannerTableColumn> columns)
    {
        var values = columns
            .Where(column => column.ColumnType is not ScannerColumnType.Symbol and not ScannerColumnType.CompanyName)
            .Where(column => row.Cells.ContainsKey(column.Identifier))
            .Take(8)
            .Select(column => $"{GetLabel(column)}: {FormatCell(row.Cells[column.Identifier], column)}");
        builder.AppendLine($"  {string.Join(" | ", values)}");
    }

    private static void AppendAnalysis(StringBuilder builder, AiQueryResponse response)
    {
        var items = response.ComprehensiveAnalysisResult?.Items;
        if (items is null || items.Count == 0)
        {
            return;
        }

        builder.AppendLine();
        builder.AppendLine("تحلیل‌های یافت‌شده:");
        foreach (var item in items.Take(3))
        {
            builder.AppendLine($"{item.Title} — {item.PersianCreatedAt}");
            builder.AppendLine(item.PlainTextSummary);
            builder.AppendLine($"منبع: ComprehensiveAnalyses | نویسنده: {item.AuthorName}");
            builder.AppendLine();
        }
    }

    private void AppendAnalysisCard(StringBuilder builder, ComprehensiveAnalysisQueryResponse analysis)
    {
        var analysesUrl = comprehensiveAnalysisPresentation?.Value.TahlilAppAnalysesUrl
                          ?? ComprehensiveAnalysisPresentationOptions.DefaultTahlilAppAnalysesUrl;
        builder.AppendLine();
        // Change «max-plan-full-analysis-text»: a whole-text card is cut to one Telegram message (link kept).
        builder.AppendLine(ComprehensiveAnalysisCardComposer.ComposePlainText(
            analysis.Items.Take(3).ToList(), analysis.UnresolvedSymbols, analysesUrl, analysis.TechnicalAnalysisNotFoundSymbols,
            analysis.FullTextIncluded, TelegramMessageLimit, analysis.RecentWindowDays));
    }

    private static void AppendConfidence(StringBuilder builder, AiQueryResponse response)
    {
        if (response.ConfidenceScore is not null)
        {
            builder.AppendLine();
            builder.AppendLine($"اطمینان پاسخ: {response.ConfidenceScore.Score:P0}");
        }
    }

    private static void AppendUsage(StringBuilder builder, AiQueryResponse response)
    {
        if (response.Usage is not null)
        {
            builder.AppendLine();
            builder.AppendLine($"اعتبار: {FormatDecimal(response.Usage.CreditsCharged)} مصرف شد | {FormatDecimal(response.Usage.RemainingSpendingCapacity)} باقی‌مانده");
            // Feature 185: the fund fair-use line, on its own line under the usage line.
            if (!string.IsNullOrWhiteSpace(response.Usage.FundFairUseNote))
                builder.AppendLine(response.Usage.FundFairUseNote);
        }
    }

    private static void AppendCitations(StringBuilder builder, AiQueryResponse response)
    {
        var citations = response.ExplainableAnswer?.DataCitations;
        if (citations is null || citations.Count == 0)
        {
            return;
        }

        builder.AppendLine();
        builder.AppendLine("استناد داده:");
        foreach (var citation in citations.Take(5))
        {
            builder.AppendLine($"- {citation.SymbolCode} / {GetMetricLabel(citation.MetricCode)}: {GetFriendlySource(citation.SourceProvider)}؛ {citation.FreshnessStatus}");
        }
    }

    private static ScannerTableCell? FindEvidenceCell(
        ScannerTableRow row,
        IReadOnlyCollection<ScannerTableColumn> columns)
    {
        foreach (var column in columns.OrderBy(column => column.ColumnType == ScannerColumnType.LatestPrice ? 0 : 1))
        {
            if (row.Cells.TryGetValue(column.Identifier, out var cell) &&
                (cell.TradingDate is not null ||
                 !string.IsNullOrWhiteSpace(cell.TradingDatePersian) ||
                 !string.IsNullOrWhiteSpace(cell.SourceLabel)))
            {
                return cell;
            }
        }

        return row.Cells.Values.FirstOrDefault();
    }

    private static string GetLabel(ScannerTableColumn column)
    {
        if (!string.IsNullOrWhiteSpace(column.MetricCode))
        {
            return GetMetricLabel(column.MetricCode);
        }

        if (column.ColumnType == ScannerColumnType.LatestPrice)
        {
            return "آخرین قیمت";
        }

        if (column.ColumnType == ScannerColumnType.DailyChangePercent)
        {
            return "تغییر روزانه";
        }

        return column.DisplayName switch
        {
            "SYMBOL" => "نماد",
            "COMPANY_NAME" => "شرکت",
            "LATEST_PRICE" => "آخرین قیمت",
            "DAILY_CHANGE_PCT" => "تغییر روزانه",
            _ => column.DisplayName
        };
    }

    private static string GetMetricLabel(string metricCode) => metricCode switch
    {
        "LATEST_PRICE" => "آخرین قیمت",
        "DAILY_CHANGE_PCT" => "تغییر روزانه",
        "PE_TTM" => "P/E",
        "PS_TTM" => "P/S",
        "EPS" => "EPS",
        "MONTHLY_SALES" => "فروش ماهانه",
        "MONTHLY_SALES_GROWTH_YOY" => "رشد فروش ماهانه نسبت به سال قبل",
        "MONTHLY_PRODUCTION_QUANTITY" => "تولید ماهانه",
        "MONTHLY_SALES_PRIOR_FISCAL_YEAR_SAME_MONTH" => "فروش ماه مشابه سال قبل",
        "AVG_12M_MONTHLY_SALES" => "متوسط فروش ۱۲ ماهه",
        "MONTHLY_SALES_YTD" => "فروش تجمیعی از ابتدای سال",
        "MONTHLY_SALES_YTD_PREVIOUS_MONTH" => "فروش تجمیعی تا ماه قبل",
        _ => metricCode
    };

    private static string FormatCell(ScannerTableCell cell, ScannerTableColumn column)
    {
        var value = cell.FormattedValue is not null
            ? ToPersianDigits(cell.FormattedValue)
            : ToPersianDigits(cell.Value?.ToString("0.##", CultureInfo.InvariantCulture) ?? "—");

        return IsMonthlySalesMonetaryMetric(column) ? $"{value} میلیون ریال" : value;
    }

    private static bool IsMonthlySalesMonetaryMetric(ScannerTableColumn column)
    {
        var metricCode = column.MetricCode ?? column.Identifier;
        return metricCode is "MONTHLY_SALES"
            or "AVG_12M_MONTHLY_SALES"
            or "MONTHLY_SALES_PRIOR_FISCAL_YEAR_SAME_MONTH"
            or "MONTHLY_SALES_YTD"
            or "MONTHLY_SALES_YTD_PREVIOUS_MONTH";
    }

    private static string GetFreshnessLabel(CellFreshnessStatus status) => status switch
    {
        CellFreshnessStatus.Live => "زنده",
        CellFreshnessStatus.PreviousTradingDay => "آخرین روز معاملاتی",
        CellFreshnessStatus.Persisted => "ذخیره‌شده",
        CellFreshnessStatus.Missing => "در دسترس نیست",
        _ => status.ToString()
    };

    private static string GetFriendlySource(string? provider) => provider switch
    {
        null or "" => "منبع ثبت‌شده",
        "IntradayToday" => "معاملات روزانه",
        _ => ProviderSources.GetDisplayName(provider)
    };

    private static IReadOnlyList<TelegramAssistantRenderedMessage> Split(string text)
    {
        var parts = SplitText(text, TelegramMessageLimit).ToList();

        if (parts.Count == 0)
        {
            parts.Add(EscapeMarkdownV2("پاسخی برای نمایش وجود ندارد."));
        }

        return parts
            .Select((part, index) => new TelegramAssistantRenderedMessage(
                index + 1,
                parts.Count,
                parts.Count == 1 ? part : EscapeMarkdownV2($"بخش {index + 1}/{parts.Count}") + "\n" + part))
            .ToArray();
    }

    private static IReadOnlyList<string> SplitText(string text, int limit)
    {
        var parts = new List<string>();
        var remaining = text;
        while (remaining.Length > limit)
        {
            var splitAt = remaining.LastIndexOf('\n', limit);
            if (splitAt < limit / 2)
            {
                splitAt = limit;
            }

            if (splitAt > 0 && remaining[splitAt - 1] == '\\')
            {
                splitAt--;
            }

            parts.Add(remaining[..splitAt].Trim());
            remaining = remaining[splitAt..].Trim();
        }

        if (!string.IsNullOrWhiteSpace(remaining))
        {
            parts.Add(remaining);
        }

        return parts;
    }

    /// <summary>
    /// Feature 163 change «answer-readability»: the generic text path shows a balanced «**…**» on one line as Telegram bold
    /// and a «- » list item as «• ». A line with an unbalanced marker is escaped as before, so a malformed answer can never
    /// break the MarkdownV2 send.
    /// </summary>
    internal static string EscapeMarkdownV2WithBold(string value)
    {
        var lines = value.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var builder = new StringBuilder(value.Length + 16);
        for (var index = 0; index < lines.Length; index++)
        {
            if (index > 0) builder.Append('\n');
            var line = lines[index];
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("- ", StringComparison.Ordinal))
                line = "• " + trimmed[2..];

            var segments = line.Split("**");
            if (segments.Length < 3 || segments.Length % 2 == 0)
            {
                builder.Append(EscapeMarkdownV2(line));
                continue;
            }

            for (var segment = 0; segment < segments.Length; segment++)
            {
                var escaped = EscapeMarkdownV2(segments[segment]);
                var bold = segment % 2 == 1 && segments[segment].Trim().Length > 0;
                builder.Append(bold ? "*" + escaped + "*" : escaped);
            }
        }

        return builder.ToString();
    }

    private static string EscapeMarkdownV2(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            if (ch is '_' or '*' or '[' or ']' or '(' or ')' or '~' or '`' or '>' or '#' or '+' or '-' or '=' or '|' or '{' or '}' or '.' or '!')
            {
                builder.Append('\\');
            }

            builder.Append(ch);
        }

        return builder.ToString();
    }

    private static string FormatDecimal(decimal value) =>
        ToPersianDigits(value.ToString("0.##", CultureInfo.InvariantCulture));

    private static string FormatNullableDecimal(decimal? value) =>
        value is null
            ? "—"
            : ToPersianDigits(value.Value.ToString("N3", CultureInfo.InvariantCulture).TrimEnd('0').TrimEnd('.'));

    private static string FormatMillionRial(decimal? billionTooman) =>
        billionTooman is null
            ? "—"
            : ToPersianDigits((billionTooman.Value * 10_000m)
                .ToString("N0", CultureInfo.InvariantCulture));

    private static string FormatPercent(decimal? value)
    {
        if (value is null)
        {
            return "—";
        }

        var sign = value.Value > 0 ? "+" : string.Empty;
        return ToPersianDigits($"{sign}{value.Value.ToString("0.#", CultureInfo.InvariantCulture)}٪");
    }

    private static string ToPersianDigits(string value) =>
        value
            .Replace(',', '٬')
            .Replace('.', '٫')
            .Replace('0', '۰')
            .Replace('1', '۱')
            .Replace('2', '۲')
            .Replace('3', '۳')
            .Replace('4', '۴')
            .Replace('5', '۵')
            .Replace('6', '۶')
            .Replace('7', '۷')
            .Replace('8', '۸')
            .Replace('9', '۹');
}
