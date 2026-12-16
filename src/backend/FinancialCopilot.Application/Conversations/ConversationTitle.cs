using FinancialCopilot.Application.AI.Orchestration;

namespace FinancialCopilot.Application.Conversations;

/// <summary>Feature 213: what a conversation is about, shown as an icon in the conversation list.</summary>
public enum ConversationKind
{
    Symbol,
    Fund,
    Screener,
    Statements,
    Options,
    Market,
    Help,
    General
}

/// <summary>The title, kind and list visibility one exchange gives its conversation.</summary>
/// <param name="IsSubstantive">False for greetings and "what can you do" questions, which are hidden from the list.</param>
public sealed record ConversationLabel(string Title, ConversationKind Kind, bool IsSubstantive);

/// <summary>
/// Feature 213 FR-17/18: the one rule for a conversation's title and kind, replacing the two copies that stored the
/// first 80 characters of the raw question. A symbol answer reads «‹موضوع› · ‹نماد›», a screener «فیلتر: ‹پرسش›», and
/// anything else is the question cut at a word boundary. A greeting or capability question (the F121 assistant-help
/// route) is not substantive: the next real question titles the conversation instead.
/// </summary>
public static class ConversationTitle
{
    /// <summary>Longest title kept from a question; the column holds 160.</summary>
    public const int MaxQuestionLength = 60;

    public static ConversationLabel For(
        string question,
        DetectedIntent intent,
        string? outcomeReasonCode,
        string? symbol)
    {
        var text = Normalize(question);
        if (outcomeReasonCode == DialogueOutcomeReasonCodes.AssistantHelp || AssistantHelpIntentRules.IsMatch(question))
            return new ConversationLabel(Trim(text), ConversationKind.Help, IsSubstantive: false);

        var kind = KindOf(intent);
        var subject = string.IsNullOrWhiteSpace(symbol) ? null : symbol.Trim();
        var title = kind switch
        {
            ConversationKind.Screener => Trim("فیلتر: " + text),
            _ when subject is not null && TopicOf(intent) is { } topic => $"{topic} · {subject}",
            _ => Trim(text),
        };
        return new ConversationLabel(title, kind, IsSubstantive: true);
    }

    public static ConversationKind KindOf(DetectedIntent intent) => intent switch
    {
        DetectedIntent.FinancialStatementPeriodAnalysis or DetectedIntent.FinancialStatementTableLookup or
            DetectedIntent.FinancialStatementValueSearch => ConversationKind.Statements,
        DetectedIntent.FundPortfolio or DetectedIntent.FundHolders or DetectedIntent.FundCategoryList =>
            ConversationKind.Fund,
        DetectedIntent.Scanner or DetectedIntent.MonthlySalesQualityRanking or DetectedIntent.GreenValuationRanking or
            DetectedIntent.GreenValueFundBuyers or DetectedIntent.GreenValueMajorHolderBuyers or
            DetectedIntent.TechnicalScreen => ConversationKind.Screener,
        DetectedIntent.OptionComparison or DetectedIntent.OptionContractAnalysis or DetectedIntent.OptionVolatility or
            DetectedIntent.OptionScenario or DetectedIntent.OptionScreen or DetectedIntent.OptionUnderlyings or
            DetectedIntent.OptionHedge or DetectedIntent.OptionSelection => ConversationKind.Options,
        DetectedIntent.TechnicalRadar or DetectedIntent.ShareholderHoldings => ConversationKind.Market,
        DetectedIntent.Clarification or DetectedIntent.Unknown or DetectedIntent.PersonalizedInsightExplanation =>
            ConversationKind.General,
        _ => ConversationKind.Symbol,
    };

    /// <summary>The topic word of a symbol title; null where the question itself says it better.</summary>
    private static string? TopicOf(DetectedIntent intent) => intent switch
    {
        DetectedIntent.SymbolLookup or DetectedIntent.SymbolSnapshot => "قیمت و وضعیت",
        DetectedIntent.ComprehensiveAnalysis => "تحلیل جامع",
        DetectedIntent.FinancialStatementPeriodAnalysis or DetectedIntent.FinancialStatementTableLookup or
            DetectedIntent.FinancialStatementValueSearch => "صورت‌های مالی",
        DetectedIntent.ProductRevenueMix => "ترکیب درآمد",
        DetectedIntent.MonthlyActivityTrend => "فروش ماهانه",
        DetectedIntent.MonthlyProductComparison or DetectedIntent.MonthlyProductTrend => "فروش محصولات",
        DetectedIntent.ProductionSalesTrend => "تولید و فروش",
        DetectedIntent.DisclosureListing => "اطلاعیه‌ها",
        DetectedIntent.PsGaugeVisualization or DetectedIntent.ValuationGauges => "ارزش‌گذاری",
        DetectedIntent.MajorShareholders => "سهامداران عمده",
        DetectedIntent.TechnicalOverview => "تحلیل تکنیکال",
        DetectedIntent.ImeSalesPreview or DetectedIntent.ImeProductPrice => "بورس کالا",
        DetectedIntent.OptionContractAnalysis or DetectedIntent.OptionComparison or DetectedIntent.OptionVolatility or
            DetectedIntent.OptionScenario or DetectedIntent.OptionSelection => "اختیار معامله",
        DetectedIntent.OptionHedge => "پوشش ریسک",
        _ => null,
    };

    private static string Normalize(string question) =>
        string.Join(' ', (question ?? string.Empty).Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));

    /// <summary>At most <see cref="MaxQuestionLength"/> characters, cut at a word boundary with «…».</summary>
    internal static string Trim(string text)
    {
        if (text.Length <= MaxQuestionLength) return text;
        var cut = text[..MaxQuestionLength];
        var space = cut.LastIndexOf(' ');
        if (space > MaxQuestionLength / 2) cut = cut[..space];
        return cut.TrimEnd(' ', '،', ',', '.', ':') + "…";
    }
}
