using System.Globalization;
using FinancialCopilot.Application.FinancialData.Ime;
using static FinancialCopilot.Application.AI.Orchestration.SemanticExecutionResultFactory;

namespace FinancialCopilot.Application.AI.Orchestration;

public static class ImeSalesPreviewCapability
{
    public const string Code = "ime_monthly_sales_preview";
}

/// <summary>A question about one company's sales on the commodity exchange this month (Feature 205 FR-9).</summary>
/// <param name="CompanyText">Null when the question names no company (the gate then asks which share).</param>
/// <param name="Month">A named Shamsi month (1–12), or null for the latest month.</param>
/// <param name="Year">A named Shamsi year with the month («آذر ۱۴۰۵»), or null.</param>
public sealed record ImeSalesPreviewRequest(string? CompanyText, int? Month = null, int? Year = null)
{
    private const string Key = "ime-month=";

    /// <summary>The month as it travels in the task state, so a clarified share keeps it.</summary>
    public string SlotValue => Month is { } month
        ? Key + (Year is { } year ? year.ToString("0000", CultureInfo.InvariantCulture) : "0000") + month.ToString("00", CultureInfo.InvariantCulture)
        : Key + "latest";

    public static (int? Month, int? Year) ParseSlot(string? value)
    {
        if (value?.StartsWith(Key, StringComparison.Ordinal) != true) return (null, null);
        var text = value[Key.Length..];
        if (text.Length != 6 || !int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number)) return (null, null);
        var month = number % 100;
        var year = number / 100;
        return month is >= 1 and <= 12 ? (month, year == 0 ? null : year) : (null, null);
    }

    /// <summary>
    /// The Shamsi yyyyMM the request names: a month without a year is the latest such month up to <paramref name="currentYearMonth"/>.
    /// </summary>
    public int? ResolveYearMonth(int currentYearMonth)
    {
        if (Month is not { } month) return null;
        if (Year is { } year) return year * 100 + month;
        var currentYear = currentYearMonth / 100;
        return month <= currentYearMonth % 100 ? currentYear * 100 + month : (currentYear - 1) * 100 + month;
    }
}

/// <summary>
/// Feature 205 FR-9. A message is an IME preview question when it names the commodity exchange («بورس کالا»), or asks to
/// predict a monthly report («پیش‌بینی گزارش ماهانه», «گزارش ماهانه آذر فولاد چطور میشه»). Every other word must be a known
/// sales, month, question or framing word, except at most four neighbouring words that name one share. A wording without
/// these anchors keeps its current route (Feature 113 non-regression), and so does an unknown kind of question.
/// </summary>
public static class ImeSalesPreviewIntentRules
{
    public const int MaxMessageLength = 120;
    private const int MaxCompanyTokens = 4;

    private static readonly HashSet<string> ExchangeTails = new(StringComparer.Ordinal) { "کالا", "کالای" };
    private static readonly HashSet<string> ForecastWords = new(StringComparer.Ordinal)
    {
        "پیشبینی", "پیشبینیه", "تخمین", "برآورد", "براورد", "forecast", "estimate", "predict", "prediction"
    };

    /// <summary>«چطور میشه» / «چقدر خواهد بود»: a future verb makes «گزارش ماهانه» a forecast question.</summary>
    private static readonly HashSet<string> FutureWords = new(StringComparer.Ordinal)
    {
        "میشه", "میشود", "بشه", "شه", "خواهد", "میاد", "میاید", "میآید", "will"
    };

    private static readonly HashSet<string> ReportWords = new(StringComparer.Ordinal) { "گزارش", "report" };
    private static readonly HashSet<string> MonthlyWords = new(StringComparer.Ordinal) { "ماهانه", "ماهیانه", "monthly" };
    private static readonly HashSet<string> SalesWords = new(StringComparer.Ordinal)
    {
        "فروش", "فروشش", "فروخته", "فروخت", "فروختن", "فروختند", "معاملات", "معامله", "عرضه", "sales", "sold"
    };

    private static readonly HashSet<string> Vocabulary = new(StringComparer.Ordinal)
    {
        "بورس", "ماه", "ماهه", "این", "جاری", "امسال", "فعلی", "تا", "الان", "امروز", "اکنون", "حالا", "داخلی", "صادراتی", "صادرات",
        "آمار", "اطلاعات", "وضعیت", "میزان", "مقدار", "رقم", "عدد", "چقدر", "چقد", "چند", "چطور", "چطوره", "چگونه", "چی", "چه", "چیه",
        "چیست", "چه", "قدر", "می", "شود", "شده", "بوده", "بود", "است", "هست", "داشته", "کرده", "داره", "دارد", "بدهد", "میده",
        "از", "در", "را", "رو", "به", "برای", "نماد", "سهم", "شرکت", "ی", "ها", "های", "مال", "طریق", "لطفا", "لطفاً", "نشان", "نشون",
        "بده", "بدهید", "بگو", "بگید", "کن", "کنید", "ببینم", "of", "on", "in", "the", "this", "month", "for", "how", "much", "what",
        "is", "ime", "exchange", "commodity", "پیش", "بینی", "کن", "میکنی", "میکنید"
    };

    /// <summary>Words of another kind of question, which keeps its route.</summary>
    private static readonly HashSet<string> RejectWords = new(StringComparer.Ordinal)
    {
        "و", "یا", "مقایسه", "صنعت", "گروه", "کدام", "کدوم", "همه", "بهترین", "بیشترین", "کمترین", "برترین", "رتبه", "فهرست", "لیست",
        "تحلیل", "تفسیر", "چرا", "دلیل", "علت", "بخرم", "بفروشم", "سیگنال", "توصیه", "قیمت", "سود", "زیان", "درآمد", "ترازنامه",
        "تولید", "محصول", "محصولات", "نمودار", "روند", "چارت", "سال", "سالانه", "فصل", "فصلی", "هفته", "روزانه", "کدال", "نفت",
        "طلا", "سکه", "ارز", "دلار", "شاخص"
    };

    private static readonly Dictionary<string, int> MonthNames = new(StringComparer.Ordinal)
    {
        ["فروردین"] = 1, ["اردیبهشت"] = 2, ["خرداد"] = 3, ["تیر"] = 4, ["مرداد"] = 5, ["امرداد"] = 5, ["شهریور"] = 6,
        ["مهر"] = 7, ["آبان"] = 8, ["ابان"] = 8, ["آذر"] = 9, ["اذر"] = 9, ["دی"] = 10, ["بهمن"] = 11, ["اسفند"] = 12
    };

    public static ImeSalesPreviewRequest? TryMatch(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessageLength) return null;
        var tokens = OptionComparisonIntentRules.Tokens(message);
        if (tokens.Count == 0 || tokens.Any(RejectWords.Contains)) return null;

        var consumed = new bool[tokens.Count];
        var exchange = ReadExchange(tokens, consumed);
        var forecast = ReadForecast(tokens);
        var report = tokens.Any(ReportWords.Contains) && tokens.Any(MonthlyWords.Contains);
        var future = tokens.Any(FutureWords.Contains);
        // FR-9 anchors: «بورس کالا», or a forecast of the monthly report / monthly sales.
        var monthlySales = tokens.Any(SalesWords.Contains) && (tokens.Any(MonthlyWords.Contains) || tokens.Contains("ماه"));
        if (!exchange && !(forecast && (report || monthlySales)) && !(report && future)) return null;

        int? month = null;
        int? year = null;
        for (var index = 0; index < tokens.Count; index++)
        {
            if (consumed[index] || !MonthNames.TryGetValue(tokens[index], out var named)) continue;
            if (month is not null && month != named) return null;
            month = named;
            consumed[index] = true;
            if (index + 1 < tokens.Count && tokens[index + 1].Length == 4 &&
                int.TryParse(tokens[index + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var namedYear) &&
                namedYear is >= 1390 and <= 1499)
            {
                year = namedYear;
                consumed[index + 1] = true;
            }
        }

        var company = new List<int>();
        for (var index = 0; index < tokens.Count; index++)
        {
            if (consumed[index]) continue;
            var token = tokens[index];
            if (IsVocabulary(token)) continue;
            // A stray number is another kind of question.
            if (token.All(char.IsAsciiDigit)) return null;
            company.Add(index);
        }

        if (company.Count > MaxCompanyTokens) return null;
        // The share's name is one run of words.
        if (company.Count > 0 && company[^1] - company[0] + 1 != company.Count) return null;
        // «بورس کالا چیست»: no share and no sales word is a question about the exchange itself.
        if (company.Count == 0 && !tokens.Any(SalesWords.Contains) && !forecast) return null;

        return new ImeSalesPreviewRequest(
            company.Count == 0 ? null : string.Join(' ', company.Select(index => tokens[index])), month, year);
    }

    public static QueryInterpretation BuildInterpretation(string message, ImeSalesPreviewRequest request, int registryVersion)
    {
        const decimal confidence = 1m;
        var evidence = new InterpretationEvidence(ImeSalesPreviewCapability.Code, "ime-sales-preview-rules", QueryValueProvenance.UserExplicit);
        return new QueryInterpretation(
            message,
            QueryNormalization.Normalize(message),
            message.Any(character => character is >= '؀' and <= 'ۿ') ? "fa" : "en",
            [new CapabilityCandidate(ImeSalesPreviewCapability.Code, registryVersion, confidence, [evidence])],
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

    /// <summary>Marks «بورس کالا» / «بورس کالای»; false when the message has none.</summary>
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

    /// <summary>«پیش‌بینی» arrives as «پیش» and «بینی» (half-space), «پیشبینی» as one word.</summary>
    private static bool ReadForecast(IReadOnlyList<string> tokens)
    {
        if (tokens.Any(ForecastWords.Contains)) return true;
        for (var index = 0; index + 1 < tokens.Count; index++)
            if (tokens[index] == "پیش" && tokens[index + 1] is "بینی" or "بینیه")
                return true;
        return false;
    }

    private static bool IsVocabulary(string token) =>
        Vocabulary.Contains(token) || ExchangeTails.Contains(token) || ForecastWords.Contains(token) || FutureWords.Contains(token) ||
        ReportWords.Contains(token) || MonthlyWords.Contains(token) || SalesWords.Contains(token) || PersianRequestWords.Contains(token);
}

/// <summary>Whether a message goes to the IME preview answer by the fixed rules (V2 only).</summary>
public interface IImeSalesPreviewMatcher
{
    /// <summary>Null: the message keeps the route it has without this answer (also when the switch is off, AC-10).</summary>
    Task<ImeSalesPreviewRequest?> MatchAsync(AiQueryRequest request, CancellationToken cancellationToken);
}

public sealed class ImeSalesPreviewMatcher(
    IChatCapabilityAvailability availability,
    ICanonicalQueryEntityResolver entityResolver) : IImeSalesPreviewMatcher
{
    public async Task<ImeSalesPreviewRequest?> MatchAsync(AiQueryRequest request, CancellationToken cancellationToken)
    {
        if (request.Context?.InsightEventId is not null ||
            !availability.EvaluateForV2(CapabilityExecutionRoutes.ImeSalesPreview, ImeSalesPreviewCapability.Code).IsAvailable ||
            ImeSalesPreviewIntentRules.TryMatch(request.Message) is not { } match)
            return null;
        if (match.CompanyText is not { } company) return match;

        try
        {
            return await entityResolver.ResolveMentionAsync(company, cancellationToken) switch
            {
                EntityResolutionResult.Resolved resolved when EntityResolutionMatchKinds.IsExact(resolved.Evidence.MatchKind) => match,
                // Two companies with exactly this name: the existing clarification asks which one.
                EntityResolutionResult.Ambiguous ambiguous when ambiguous.Candidates.Any(candidate => EntityResolutionMatchKinds.IsExact(candidate.MatchKind)) => match,
                _ => null
            };
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The company catalog could not be read: the message keeps its route.
            return null;
        }
    }
}

/// <summary>
/// Feature 205 Slice C: one company's month on the commodity exchange and the estimate of its next Codal monthly sales.
/// No model call. A share without IME sales gets one sentence and no charge; a card is billed as the monthly sales answer
/// (<see cref="AiQueryBillingOperationSelector.MonthlySalesTrendOperationCode"/>, 2 credits, OQ-529).
/// </summary>
public sealed class ImeSalesPreviewCapabilityExecutor(
    IGetImeSalesPreviewCardUseCase useCase,
    ICanonicalQueryEntityResolver entityResolver,
    TimeProvider timeProvider) : IConversationalCapabilityExecutor
{
    public const string NoImeSalesReasonCode = "ime_sales_preview_no_sales";

    public string CapabilityCode => ImeSalesPreviewCapability.Code;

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

        var (month, year) = ImeSalesPreviewRequest.ParseSlot(frame.Value(QuerySlotType.MetricSet));
        var current = ImeShamsiDate.YearMonthOf(ImeSchedule.TehranDate(timeProvider.GetUtcNow()));
        var yearMonth = new ImeSalesPreviewRequest(null, month, year).ResolveYearMonth(current);

        var result = await useCase.ExecuteAsync(symbol, yearMonth, cancellationToken);
        if (result.Card is { } card) return Success(frame, card);
        return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData, NoImeSalesReasonCode,
            ImeSalesPreviewTextComposer.NoImeSalesFa);
    }
}
