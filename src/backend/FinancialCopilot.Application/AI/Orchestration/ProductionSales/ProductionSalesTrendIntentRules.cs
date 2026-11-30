using System.Globalization;
using FinancialCopilot.Application.FinancialData.ProductionSales;

namespace FinancialCopilot.Application.AI.Orchestration;

public static class ProductionSalesTrendCapability
{
    public const string Code = "production_sales_trend";
}

/// <summary>A question about the monthly production and sales quantities of one company.</summary>
/// <param name="CompanyText">Null when the question names no company.</param>
/// <param name="IsExplicit">
/// The text has a trend or chart word, or «تولید و فروش». A plain «تولید X» is a question of this kind only when X is
/// exactly one company.
/// </param>
/// <param name="NameText">«تولید» with the company words after it: some company names start with «تولید».</param>
/// <param name="LastMonths">1 to 12, when the question asks for the last months.</param>
/// <param name="MonthsNotSupported">The question asks for more than 12 months.</param>
public sealed record ProductionSalesTrendRequest(
    string? CompanyText,
    bool IsExplicit,
    string? NameText = null,
    int? LastMonths = null,
    bool MonthsNotSupported = false)
{
    private const string MonthsKey = "months=";
    private const string NotSupported = "over";
    private const string DefaultWindow = "window=default";

    /// <summary>The window as it travels in the task state, so a clarified symbol keeps it.</summary>
    public string SlotValue => MonthsNotSupported
        ? MonthsKey + NotSupported
        : LastMonths is { } count ? MonthsKey + count.ToString(CultureInfo.InvariantCulture) : DefaultWindow;

    public static (int? LastMonths, bool NotSupported) ParseSlot(string? value)
    {
        if (value?.StartsWith(MonthsKey, StringComparison.Ordinal) != true) return (null, false);
        var text = value[MonthsKey.Length..];
        if (text == NotSupported) return (null, true);
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var count) &&
               count is >= 1 and <= ProductionSalesQuantityPolicy.MaximumLastMonths
            ? (count, false)
            : (null, false);
    }
}

/// <summary>
/// Recognizes the production questions (design 3.4). Every word of the message must be known or part of the company
/// text; an unknown kind of question keeps its own route. Whether the company exists is the matcher's job.
/// </summary>
public static class ProductionSalesTrendIntentRules
{
    public const int MaxMessageLength = 120;
    private const int MaxCompanyTokens = 3;

    private static readonly HashSet<string> ProductionWords = new(StringComparer.Ordinal) { "تولید", "تولیدات", "production" };
    private static readonly HashSet<string> SalesWords = new(StringComparer.Ordinal) { "فروش", "sales" };
    private static readonly HashSet<string> AndWords = new(StringComparer.Ordinal) { "و", "and" };
    private static readonly HashSet<string> TrendWords = new(StringComparer.Ordinal) { "روند", "نمودار", "چارت", "trend", "chart" };
    private static readonly HashSet<string> MonthlyWords = new(StringComparer.Ordinal) { "ماهانه", "ماهیانه", "monthly" };

    /// <summary>Politeness, command and framing words removed around the company text.</summary>
    private static readonly HashSet<string> Fillers = new(StringComparer.Ordinal)
    {
        "نماد", "سهم", "شرکت", "برای", "را", "رو", "از", "به", "در", "of", "for", "the", "show", "me", "please",
        "نشان", "نشون", "نشانم", "نشونم", "نمایش", "بده", "بدهید", "بدین", "کن", "کنید", "بگو", "بگید", "ببینم", "بهم", "رسم", "بکش",
        "می", "میخواهم", "میخوام", "خواهم", "خوام", "لطفا", "لطفاً", "ی", "های", "ها"
    };

    /// <summary>Words that carry a period or a shape and are accepted only next to a trend word or «تولید و فروش».</summary>
    private static readonly HashSet<string> ExplicitFillers = new(StringComparer.Ordinal)
    {
        "سال", "جاری", "قبل", "گذشته", "امسال", "پارسال", "نسبت", "با", "طی", "گزارش", "آخرین", "اخیر",
        "مقدار", "مقداری", "میزان", "تناژ", "حجم", "چیست", "چیه", "چطور", "چگونه", "چقدر", "بود", "بوده", "است", "هست", "بررسی"
    };

    /// <summary>Words of another kind of question, which keeps its route.</summary>
    private static readonly HashSet<string> RejectWords = new(StringComparer.Ordinal)
    {
        // Interpretation and advice.
        "تفسیر", "تحلیل", "چرا", "چرایی", "دلیل", "علت", "تاثیر", "تأثیر", "اثر", "توصیه", "سیگنال", "پیشنهاد", "بخرم", "بفروشم",
        "بخریم", "بفروشیم", "why", "analyze", "analyse", "analysis", "interpret", "buy", "sell", "پیش", "بینی", "پیشبینی",
        // Several companies, rankings, screens and lists.
        "یا", "vs", "مقایسه", "مقایسهی", "مقابل", "compare", "comparison", "صنعت", "صنایع", "گروه", "بازار", "هایی", "سهام",
        "شرکتهایی", "سهمهایی", "نمادهایی", "که", "کدام", "چند", "همه", "تمام", "بهترین", "بدترین", "برتر", "ضعیفترین", "قویترین",
        "ترین", "بیشترین", "کمترین", "بالاترین", "پایینترین", "رتبه", "بندی", "رتبهبندی", "فهرست", "لیست", "منتشر", "اطلاعیه",
        "گزارشها", "گزارشهای", "ranking", "list", "top", "best", "worst", "رکورد", "باکیفیت", "کیفیت",
        // Numeric conditions and calculated figures.
        "رشد", "افزایش", "کاهش", "بیشتر", "کمتر", "بالای", "بالاتر", "پایینتر", "زیر", "درصد", "میانگین", "متوسط", "مجموع",
        "growth", "more", "less", "above", "below", "average", "سهمیه", "ظرفیت", "سرمایه", "رکود",
        // Another subject.
        "محصول", "محصولی", "محصولات", "محصولها", "product", "products", "نرخ", "قیمت", "مبلغ", "درآمد", "سود", "زیان", "حاشیه",
        "صورت", "مالی", "ترازنامه", "فصلی", "فصل", "سالانه", "روزانه", "هفتگی", "هزینه", "بهای", "تمام", "ترکیب", "سبد", "موجودی", "انبار",
        "صادرات", "صادراتی", "داخلی", "مصرف", "خرید", "rate", "price", "revenue", "profit", "quarterly", "annual",
        // One named month or quarter.
        "فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "امرداد", "شهریور", "مهر", "آبان", "ابان", "آذر", "اذر", "دی", "بهمن", "اسفند",
        "بهار", "تابستان", "پاییز", "زمستان", "اول", "دوم", "سوم", "چهارم", "تا", "امروز", "دیروز",
        // Alerts.
        "خبر", "خبرم", "هشدار", "وقتی", "هروقت", "اطلاع", "alert", "notify"
    };

    private static readonly Dictionary<string, int> NumberWords = new(StringComparer.Ordinal)
    {
        ["یک"] = 1, ["دو"] = 2, ["سه"] = 3, ["چهار"] = 4, ["پنج"] = 5, ["شش"] = 6, ["هفت"] = 7, ["هشت"] = 8, ["نه"] = 9,
        ["ده"] = 10, ["یازده"] = 11, ["دوازده"] = 12
    };

    public static ProductionSalesTrendRequest? TryMatch(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessageLength) return null;
        if (MonthlySalesQualityRankingIntentRules.LooksLikeMonthlySalesQualityRankingQuery(message) ||
            DisclosureListingIntentRules.LooksLikeDisclosureListingQuery(message) ||
            MonthlyProductComparisonIntentRules.LooksLikeMonthlyProductComparisonQuery(message) ||
            ProductRevenueMixIntentRules.LooksLikeProductRevenueMixQuery(message, isV2: true))
            return null;

        var tokens = OptionComparisonIntentRules.Tokens(message);
        var production = tokens.FindIndex(ProductionWords.Contains);
        if (production < 0 || tokens.Any(RejectWords.Contains)) return null;

        var consumed = new bool[tokens.Count];
        if (!TryReadWindow(tokens, consumed, out var lastMonths)) return null;
        var hasWindow = consumed.Any(item => item);
        if (!TryReadProductionAndSales(tokens, consumed)) return null;

        var hasSales = tokens.Any(SalesWords.Contains);
        var isExplicit = tokens.Any(TrendWords.Contains) || consumed[production];
        consumed[production] = true;
        // «فروش» next to «تولید» without a trend word and without «و» is not a question about both.
        if (!isExplicit && (hasSales || hasWindow)) return null;

        var company = tokens
            .Select((token, index) => (token, index))
            .Where(item => !consumed[item.index] && !IsVocabulary(item.token, isExplicit))
            .ToArray();
        // A stray number, a second «و» or a long rest is another kind of question.
        if (company.Length > MaxCompanyTokens ||
            company.Any(item => item.token.Any(char.IsAsciiDigit) || AndWords.Contains(item.token) || ProductionWords.Contains(item.token)) ||
            !isExplicit && company.Length == 0)
            return null;

        var nameText = company.Length > 0 && company[0].index == production + 1 &&
                       company[^1].index == production + company.Length && tokens[production] != "production"
            ? string.Join(' ', company.Select(item => item.token).Prepend(tokens[production]))
            : null;
        var supported = lastMonths is null or <= ProductionSalesQuantityPolicy.MaximumLastMonths;
        return new ProductionSalesTrendRequest(
            company.Length == 0 ? null : string.Join(' ', company.Select(item => item.token)),
            isExplicit,
            nameText,
            supported ? lastMonths : null,
            !supported);
    }

    public static QueryInterpretation BuildInterpretation(string message, ProductionSalesTrendRequest request, int registryVersion)
    {
        const decimal confidence = 1m;
        var evidence = new InterpretationEvidence(
            ProductionSalesTrendCapability.Code, "explicit-production-sales-trend", QueryValueProvenance.UserExplicit);
        var mentions = request.CompanyText is null
            ? Array.Empty<EntityMention>()
            : [new EntityMention(request.CompanyText, 0, request.CompanyText.Length)];
        return new QueryInterpretation(
            message,
            QueryNormalization.Normalize(message),
            message.Any(character => character is >= '؀' and <= 'ۿ') ? "fa" : "en",
            [new CapabilityCandidate(ProductionSalesTrendCapability.Code, registryVersion, confidence, [evidence])],
            mentions,
            [],
            null,
            null,
            null,
            [],
            [],
            confidence,
            [evidence],
            registryVersion,
            InterpretationConfidencePolicy.Band(confidence));
    }

    private static bool IsVocabulary(string token, bool isExplicit) =>
        Fillers.Contains(token) || MonthlyWords.Contains(token) ||
        isExplicit && (TrendWords.Contains(token) || SalesWords.Contains(token) || ExplicitFillers.Contains(token));

    /// <summary>
    /// Consumes «تولید و فروش» or «فروش و تولید». False when the sales word is joined to something else
    /// («روند فروش و مبلغ تولید»): the «و» then stays and rejects the message.
    /// </summary>
    private static bool TryReadProductionAndSales(IReadOnlyList<string> tokens, bool[] consumed)
    {
        for (var index = 0; index + 2 < tokens.Count; index++)
        {
            if (!AndWords.Contains(tokens[index + 1])) continue;
            if ((ProductionWords.Contains(tokens[index]) && SalesWords.Contains(tokens[index + 2])) ||
                (SalesWords.Contains(tokens[index]) && ProductionWords.Contains(tokens[index + 2])))
            {
                consumed[index] = consumed[index + 1] = consumed[index + 2] = true;
                return true;
            }
        }

        return !tokens.Any(AndWords.Contains);
    }

    /// <summary>
    /// Consumes «۶ ماه اخیر», «۶ماهه», «شش ماه گذشته», «یک سال اخیر». False for any other number, or a second window.
    /// </summary>
    private static bool TryReadWindow(IReadOnlyList<string> tokens, bool[] consumed, out int? lastMonths)
    {
        lastMonths = null;
        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index];
            var length = 0;
            var count = 0;
            if (index + 1 < tokens.Count && tokens[index + 1] is "ماه" or "ماهه" && ReadNumber(token) is { } months)
                (count, length) = (months, 2);
            else if (index + 2 < tokens.Count && tokens[index + 1] == "سال" && tokens[index + 2] is "اخیر" or "گذشته" && ReadNumber(token) is { } years)
                (count, length) = (years * 12, 2);
            else if (token.EndsWith("ماهه", StringComparison.Ordinal) && ReadNumber(token[..^4]) is { } joined)
                (count, length) = (joined, 1);
            else if (token.EndsWith("ماه", StringComparison.Ordinal) && ReadNumber(token[..^3]) is { } joinedShort)
                (count, length) = (joinedShort, 1);
            else if (token.Any(char.IsAsciiDigit))
                return false;

            if (length == 0) continue;
            if (lastMonths is not null || count < 1) return false;
            lastMonths = count;
            if (index + length < tokens.Count && tokens[index + length] is "اخیر" or "گذشته" or "آخر") length++;
            for (var offset = 0; offset < length; offset++) consumed[index + offset] = true;
            index += length - 1;
        }

        return true;
    }

    private static int? ReadNumber(string token) =>
        NumberWords.TryGetValue(token, out var word) ? word
        : token.Length is > 0 and <= 3 && token.All(char.IsAsciiDigit) ? int.Parse(token, CultureInfo.InvariantCulture)
        : null;
}

/// <summary>Whether a message goes to the production and sales quantity answer (V2 only).</summary>
public interface IProductionSalesTrendMatcher
{
    /// <summary>Null: the message keeps the route it has without this answer.</summary>
    Task<ProductionSalesTrendRequest?> MatchAsync(AiQueryRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// The one owner of the routing decision, so the dialogue gate, Report Discussion and the follow-up buttons agree.
/// </summary>
public sealed class ProductionSalesTrendMatcher(
    IChatCapabilityAvailability availability,
    ICanonicalQueryEntityResolver entityResolver) : IProductionSalesTrendMatcher
{
    public async Task<ProductionSalesTrendRequest?> MatchAsync(AiQueryRequest request, CancellationToken cancellationToken)
    {
        if (request.Context?.InsightEventId is not null ||
            !availability.EvaluateForV2(CapabilityExecutionRoutes.ProductionSalesTrend, ProductionSalesTrendCapability.Code).IsAvailable ||
            ProductionSalesTrendIntentRules.TryMatch(request.Message) is not { } match)
            return null;
        if (match.CompanyText is not { } company) return match;

        try
        {
            // «تولید نیروی برق آبادان» is the name of a company, not a question about production.
            if (match.NameText is { } name && await IsExactAsync(name, cancellationToken)) return null;
            if (await IsExactAsync(company, cancellationToken)) return match;
            if (!match.IsExplicit || MonthlyProductTrendIntentRules.LooksLikeMonthlyProductTrendQuery(request.Message)) return null;

            // «نمودار تولید گندله کگل»: words beside an exact company are a product, which keeps its own route.
            var words = company.Split(' ');
            if (words.Length > 1)
                foreach (var word in words)
                    if (await IsExactAsync(word, cancellationToken))
                        return null;
            return match;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The company catalog could not be read: the existing route reports that failure.
            return null;
        }
    }

    private async Task<bool> IsExactAsync(string mention, CancellationToken cancellationToken) =>
        await entityResolver.ResolveMentionAsync(mention, cancellationToken) switch
        {
            EntityResolutionResult.Resolved resolved => EntityResolutionMatchKinds.IsExact(resolved.Evidence.MatchKind),
            // Two companies with exactly this name: the existing clarification asks which one.
            EntityResolutionResult.Ambiguous ambiguous =>
                ambiguous.Candidates.Any(candidate => EntityResolutionMatchKinds.IsExact(candidate.MatchKind)),
            _ => false
        };
}
