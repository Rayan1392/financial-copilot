using System.Globalization;
using FinancialCopilot.Application.FinancialData.Ime;
using static FinancialCopilot.Application.AI.Orchestration.SemanticExecutionResultFactory;

namespace FinancialCopilot.Application.AI.Orchestration;

public static class ImeProductPriceCapability
{
    public const string Code = "ime_product_price_trend";
}

/// <summary>A question about a company's product price on the commodity exchange (Feature 208 Slice B).</summary>
/// <param name="Words">The words that name the share and the product, in message order.</param>
/// <param name="CompanyText">Set by the matcher once the share is resolved; null asks which share.</param>
/// <param name="ProductText">The product («گندله»); null lists the company's products (free, OQ-543).</param>
/// <param name="Months">A named window in months, or null for 12 (OQ-544).</param>
/// <param name="ListOnly">«محصولات کگهر در بورس کالا»: the product list, never a trend.</param>
/// <param name="Days">Feature 214: a window named in days («۳۰ روز اخیر»), or null.</param>
public sealed record ImeProductPriceQuestion(
    IReadOnlyList<string> Words,
    string? CompanyText = null,
    string? ProductText = null,
    int? Months = null,
    bool ListOnly = false,
    int? Days = null)
{
    private const string Key = "ime-price=";
    private const string DaysKey = "|d";

    /// <summary>The window and the product as they travel in the task state, so a clarified share keeps them.</summary>
    public string SlotValue => Key + (Months ?? 0).ToString(CultureInfo.InvariantCulture) + "|" + (ProductText ?? string.Empty)
                               + (Days is { } days ? DaysKey + days.ToString(CultureInfo.InvariantCulture) : string.Empty);

    /// <summary>Feature 214: the window in days carried by <see cref="SlotValue"/>, or null.</summary>
    public static int? ParseDays(string? value)
    {
        if (value?.StartsWith(Key, StringComparison.Ordinal) != true) return null;
        var at = value.LastIndexOf(DaysKey, StringComparison.Ordinal);
        if (at < 0 || !int.TryParse(value[(at + DaysKey.Length)..], NumberStyles.None, CultureInfo.InvariantCulture, out var days)) return null;
        return days is >= 1 and <= GetImeCompanyProductsUseCase.MaxDays ? days : null;
    }

    public static (int? Months, string? Product) ParseSlot(string? value)
    {
        if (value?.StartsWith(Key, StringComparison.Ordinal) != true) return (null, null);
        var text = value[Key.Length..];
        var daysAt = text.LastIndexOf(DaysKey, StringComparison.Ordinal);
        if (daysAt >= 0 && text.IndexOf('|', StringComparison.Ordinal) < daysAt) text = text[..daysAt];
        var bar = text.IndexOf('|', StringComparison.Ordinal);
        if (bar < 0 || !int.TryParse(text[..bar], NumberStyles.None, CultureInfo.InvariantCulture, out var months)) return (null, null);
        var product = text[(bar + 1)..].Trim();
        return (months is >= 1 and <= GetImeProductPriceTrendUseCase.MaxMonths ? months : null, product.Length == 0 ? null : product);
    }
}

/// <summary>
/// Feature 208 B1. A message is a product price question when it names the commodity exchange («بورس کالا») and asks for
/// a price or rate («قیمت», «نرخ»), or for the company's products («محصولات»). Every other word must be a known price,
/// window, question or framing word, except at most six words that name the share and the product. Without «بورس کالا»
/// a wording keeps its current route: «قیمت فولاد» is the share price, «روند فروش گندله کگهر» the Codal product trend
/// (AC-8).
/// </summary>
public static class ImeProductPriceIntentRules
{
    public const int MaxMessageLength = 120;
    public const int MaxNameWords = 6;

    private static readonly HashSet<string> ExchangeTails = new(StringComparer.Ordinal) { "کالا", "کالای" };

    private static readonly HashSet<string> PriceWords = new(StringComparer.Ordinal)
    {
        "قیمت", "قیمتش", "قیمتهای", "قیمتها", "نرخ", "نرخش", "نرخهای", "price", "prices", "rate", "rates"
    };

    private static readonly HashSet<string> ListWords = new(StringComparer.Ordinal)
    {
        "محصولات", "محصولاتش", "کالاها", "کالاهای", "اقلام", "products"
    };

    private static readonly HashSet<string> Vocabulary = new(StringComparer.Ordinal)
    {
        "بورس", "روند", "تغییرات", "تغییر", "نمودار", "چارت", "تاریخچه", "سابقه", "فروش", "معاملات", "معامله", "عرضه", "هر", "تن", "تنی",
        "تناژی", "کیلو", "کیلوگرم", "محصول", "اخیر", "گذشته", "ماه", "ماهه", "ماهی", "سال", "ساله", "یک", "دو", "سه", "شش", "یکسال",
        "این", "امسال", "الان", "امروز", "فعلی", "آخرین", "اخرین", "آمار", "اطلاعات", "وضعیت", "میزان", "چقدر", "چقد", "چند", "چطور",
        "چطوره", "چگونه", "چی", "چه", "چیه", "چیست", "کدام", "کدوم", "بوده", "بود", "است", "هست", "شده", "رسیده", "میشه", "داره", "دارد",
        "از", "در", "را", "رو", "به", "برای", "با", "نماد", "سهم", "شرکت", "ی", "ها", "های", "مال", "طریق", "لطفا", "لطفاً", "نشان",
        "نشون", "بده", "بدهید", "بگو", "بگید", "کن", "کنید", "ببینم", "of", "on", "in", "at", "the", "for", "how", "what", "is", "ime",
        "exchange", "commodity", "trend", "chart", "last", "months", "month", "year", "per", "ton", "sales"
    };

    /// <summary>Words of another kind of question, which keeps its route.</summary>
    private static readonly HashSet<string> RejectWords = new(StringComparer.Ordinal)
    {
        "و", "یا", "مقایسه", "صنعت", "گروه", "همه", "بهترین", "بیشترین", "کمترین", "برترین", "رتبه", "فهرست", "لیست", "تحلیل", "تفسیر",
        "چرا", "دلیل", "علت", "بخرم", "بفروشم", "سیگنال", "توصیه", "سود", "زیان", "درآمد", "ترازنامه", "تولید", "کدال", "پیش", "پیشبینی",
        "تخمین", "هدف", "سهام", "شاخص", "دلار", "طلا", "سکه", "اختیار", "تکنیکال", "حمایت", "مقاومت"
    };

    /// <summary>Feature 214: list framing allowed beside a product-list word.</summary>
    private static readonly HashSet<string> ListFramingWords = new(StringComparer.Ordinal) { "فهرست", "لیست", "همه" };

    private static readonly Dictionary<string, int> NumberWords = new(StringComparer.Ordinal)
    {
        ["یک"] = 1, ["دو"] = 2, ["سه"] = 3, ["شش"] = 6
    };

    public static ImeProductPriceQuestion? TryMatch(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessageLength) return null;
        var tokens = OptionComparisonIntentRules.Tokens(message);
        // Feature 214: «فهرست/لیست محصولات X در بورس کالا» is the product list, not a ranking.
        var listed = tokens.Any(ListWords.Contains);
        if (tokens.Count == 0 || tokens.Any(token => RejectWords.Contains(token) && !(listed && ListFramingWords.Contains(token)))) return null;

        var consumed = new bool[tokens.Count];
        if (!ReadExchange(tokens, consumed)) return null;
        var price = tokens.Any(PriceWords.Contains);
        var list = tokens.Any(ListWords.Contains);
        if (!price && !list) return null;
        for (var index = 0; index < tokens.Count; index++)
            if (PriceWords.Contains(tokens[index]) || ListWords.Contains(tokens[index]) || (list && ListFramingWords.Contains(tokens[index])))
                consumed[index] = true;

        var (months, days) = ReadWindow(tokens, consumed);
        if (months == -1 || days == -1) return null;

        var words = new List<string>();
        for (var index = 0; index < tokens.Count; index++)
        {
            if (consumed[index]) continue;
            var token = tokens[index];
            if (IsVocabulary(token)) continue;
            // A stray number is another kind of question.
            if (token.All(char.IsAsciiDigit)) return null;
            words.Add(token);
        }

        if (words.Count > MaxNameWords) return null;
        return new ImeProductPriceQuestion(words, Months: months, ListOnly: list && !price, Days: days);
    }

    /// <summary>
    /// The ways the words split into a share (a run at the end, then at the start) and a product. Persian puts the
    /// product first («قیمت گندله کگهر»), so the end is tried first.
    /// </summary>
    public static IEnumerable<(string Company, string? Product)> Splits(IReadOnlyList<string> words)
    {
        for (var length = 1; length <= Math.Min(3, words.Count); length++)
            yield return (string.Join(' ', words.Skip(words.Count - length)), Join(words.Take(words.Count - length)));
        for (var length = 1; length < Math.Min(4, words.Count); length++)
            yield return (string.Join(' ', words.Take(length)), Join(words.Skip(length)));
    }

    public static QueryInterpretation BuildInterpretation(string message, ImeProductPriceQuestion request, int registryVersion)
    {
        const decimal confidence = 1m;
        var evidence = new InterpretationEvidence(ImeProductPriceCapability.Code, "ime-product-price-rules", QueryValueProvenance.UserExplicit);
        return new QueryInterpretation(
            message,
            QueryNormalization.Normalize(message),
            message.Any(character => character is >= '؀' and <= 'ۿ') ? "fa" : "en",
            [new CapabilityCandidate(ImeProductPriceCapability.Code, registryVersion, confidence, [evidence])],
            request.CompanyText is { } company ? [new EntityMention(company, 0, company.Length)] : [],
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

    private static string? Join(IEnumerable<string> words)
    {
        var text = string.Join(' ', words);
        return text.Length == 0 ? null : text;
    }

    private static bool ReadExchange(IReadOnlyList<string> tokens, bool[] consumed)
    {
        var found = false;
        for (var index = 0; index + 1 < tokens.Count; index++)
        {
            if (tokens[index] != "بورس" || !ExchangeTails.Contains(tokens[index + 1])) continue;
            consumed[index] = consumed[index + 1] = found = true;
        }

        for (var index = 0; index < tokens.Count; index++)
            if (tokens[index] is "ime")
                consumed[index] = found = true;
        return found;
    }

    /// <summary>
    /// «۶ ماه», «۱۲ ماهه», «۲ سال», «یک سال», «یکسال»: the window in months; «۳۰ روز», «۹۰ روزه» (Feature 214): in days.
    /// Null when none; -1 when out of range.
    /// </summary>
    private static (int? Months, int? Days) ReadWindow(IReadOnlyList<string> tokens, bool[] consumed)
    {
        int? months = null;
        int? days = null;
        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index];
            if (token == "یکسال")
            {
                months = 12;
                consumed[index] = true;
                continue;
            }

            if (index + 1 >= tokens.Count) continue;
            int count;
            if (token.All(char.IsAsciiDigit) && token.Length <= 3)
                count = int.Parse(token, NumberStyles.None, CultureInfo.InvariantCulture);
            else if (!NumberWords.TryGetValue(token, out count))
                continue;
            var unit = tokens[index + 1];
            if (unit is "روز" or "روزه" or "day" or "days")
            {
                if (count is < 1 or > GetImeCompanyProductsUseCase.MaxDays) return (null, -1);
                days = count;
                consumed[index] = consumed[index + 1] = true;
                continue;
            }

            var factor = unit is "ماه" or "ماهه" or "month" or "months" ? 1 : unit is "سال" or "ساله" or "year" or "years" ? 12 : 0;
            if (factor == 0) continue;
            var value = count * factor;
            if (value is < 1 or > GetImeProductPriceTrendUseCase.MaxMonths) return (-1, null);
            months = value;
            consumed[index] = consumed[index + 1] = true;
        }

        return (months, days);
    }

    private static bool IsVocabulary(string token) =>
        Vocabulary.Contains(token) || ExchangeTails.Contains(token) || PersianRequestWords.Contains(token);
}

/// <summary>Whether a message goes to the product price answer by the fixed rules (V2 only).</summary>
public interface IImeProductPriceMatcher
{
    /// <summary>Null: the message keeps the route it has without this answer (also when the switch is off, AC-6).</summary>
    Task<ImeProductPriceQuestion?> MatchAsync(AiQueryRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// Splits the name words into the share and the product: the share is the run that resolves exactly to one company
/// (or to an exact-name ambiguity the gate clarifies). No share among the words: the words are the product and the gate
/// asks which share.
/// </summary>
public sealed class ImeProductPriceMatcher(
    IChatCapabilityAvailability availability,
    ICanonicalQueryEntityResolver entityResolver) : IImeProductPriceMatcher
{
    public async Task<ImeProductPriceQuestion?> MatchAsync(AiQueryRequest request, CancellationToken cancellationToken)
    {
        if (request.Context?.InsightEventId is not null ||
            !availability.EvaluateForV2(CapabilityExecutionRoutes.ImeProductPrice, ImeProductPriceCapability.Code).IsAvailable ||
            ImeProductPriceIntentRules.TryMatch(request.Message) is not { } match)
            return null;
        if (match.Words.Count == 0) return match;

        try
        {
            foreach (var (company, product) in ImeProductPriceIntentRules.Splits(match.Words))
            {
                if (!await IsExactAsync(company, cancellationToken)) continue;
                // «محصولات کگهر در بورس کالا»: extra words there are not a product.
                if (match.ListOnly && product is not null) return null;
                return match with { CompanyText = company, ProductText = product };
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The company catalog could not be read: the message keeps its route.
            return null;
        }

        // No share named: the words are the product; the gate asks which share.
        return match.ListOnly ? null : match with { ProductText = string.Join(' ', match.Words) };
    }

    private async Task<bool> IsExactAsync(string text, CancellationToken cancellationToken) =>
        await entityResolver.ResolveMentionAsync(text, cancellationToken) switch
        {
            EntityResolutionResult.Resolved resolved => EntityResolutionMatchKinds.IsExact(resolved.Evidence.MatchKind),
            EntityResolutionResult.Ambiguous ambiguous => ambiguous.Candidates.Any(candidate => EntityResolutionMatchKinds.IsExact(candidate.MatchKind)),
            _ => false
        };
}

/// <summary>
/// Feature 208 Slice B: a company's product price trend on the commodity exchange, or its product list. No model call.
/// A trend card is billed as the monthly sales answer (2 credits, OQ-543); the product list and a share without IME
/// trades are free.
/// </summary>
public sealed class ImeProductPriceCapabilityExecutor(
    IGetImeProductPriceCardUseCase useCase,
    ICanonicalQueryEntityResolver entityResolver) : IConversationalCapabilityExecutor
{
    public const string NoImeTradesReasonCode = "ime_product_price_no_trades";
    public const string NoSalesReasonCode = "ime_product_price_no_sales";

    public string CapabilityCode => ImeProductPriceCapability.Code;

    public async Task<CapabilityExecutionResult> ExecuteAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        CancellationToken cancellationToken)
    {
        var symbolText = frame.Value(QuerySlotType.CompanyOrSymbol);
        if (symbolText is null) return Missing(frame, DialogueOutcomeReasonCodes.RequiredInputMissing);

        var entity = frame.Slots.FirstOrDefault(slot => slot.Type == QuerySlotType.CompanyOrSymbol)?.CanonicalEntity;
        if (entity is null && await entityResolver.ResolveMentionAsync(symbolText, cancellationToken) is EntityResolutionResult.Resolved resolved)
            entity = resolved.Entity;
        var symbol = entity?.DisplaySymbol ?? symbolText;

        var slot = frame.Value(QuerySlotType.MetricSet);
        var (months, product) = ImeProductPriceQuestion.ParseSlot(slot);
        var result = await useCase.ExecuteAsync(symbol, product, months, cancellationToken, ImeProductPriceQuestion.ParseDays(slot));
        if (result.Card is { } card) return Success(frame, card);
        return result.Failure == ImeProductPriceCardFailure.NoSales
            ? new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData, NoSalesReasonCode, ImeProductPriceTextComposer.NoSalesFa)
            : new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData, NoImeTradesReasonCode, ImeProductPriceTextComposer.NoImeTradesFa);
    }
}

/// <summary>Feature 214 (OQ-586): a company products card with rows settles at one credit; empty answers are free.</summary>
public static class ImeCompanyProductsBillingPolicy
{
    public const decimal CreditsPerAnswer = 1m;
    public const string AnsweredStatus = "ImeCompanyProductsAnswered";

    public static decimal? FixedCredits(string? completionStatus) =>
        string.Equals(completionStatus, AnsweredStatus, StringComparison.OrdinalIgnoreCase) ? CreditsPerAnswer : null;
}
