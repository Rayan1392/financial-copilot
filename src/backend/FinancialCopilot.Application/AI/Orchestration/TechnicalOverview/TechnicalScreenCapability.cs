using FinancialCopilot.Domain.Financial.Metrics;
using FinancialCopilot.Application.FinancialData.GreenValueBuyers;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.FinancialData.FollowedSymbols;
using System.Globalization;
using FinancialCopilot.Application.FinancialData.Technical.Screen;
using FinancialCopilot.Application.Scanner;
using static FinancialCopilot.Application.AI.Orchestration.SemanticExecutionResultFactory;

using FinancialCopilot.Application.FinancialData.Technical.Chart;

namespace FinancialCopilot.Application.AI.Orchestration;

public static class TechnicalScreenCapability
{
    public const string Code = "technical_screen";

    public const string NoSnapshotReasonCode = "technical_screen_no_snapshot";
    public const string EmptyWatchlistReasonCode = "technical_screen_empty_watchlist";
    public const string NotUnderstoodReasonCode = "technical_screen_not_understood";
    public const string FundamentalNotUnderstoodReasonCode = "technical_screen_fundamental_not_understood";
    public const string OrNotSupportedReasonCode = "technical_screen_or_not_supported";
    public const string UnreadConditionReasonCode = "technical_screen_unread_condition";
    public const string ValuationUnavailableReasonCode = "technical_screen_valuation_unavailable";

    /// <summary>
    /// Feature 199 phase 1 G2: the interpretation of a fixed technical screen phrasing. The dialogue gate builds it only
    /// while <c>TechnicalAnalysis:ScreenerEnabled</c> is on; off, the message keeps today's route.
    /// </summary>
    public static QueryInterpretation BuildInterpretation(string message, int registryVersion)
    {
        const decimal confidence = 1m;
        var evidence = new InterpretationEvidence(Code, "technical-screen-phrase", QueryValueProvenance.UserExplicit);
        return new QueryInterpretation(
            message,
            QueryNormalization.Normalize(message),
            AiDialogueOutcomePolicy.DetectReplyLanguage(message),
            [new CapabilityCandidate(Code, registryVersion, confidence, [evidence])],
            [],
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
}

/// <summary>
/// Feature 199 phase 1 (F, G2): a technical screen over stored snapshots and crossings. No model call. Two credits for a
/// list (OQ-478); a question the rules cannot read, an empty watchlist or a store without snapshots gets one free
/// sentence. An empty list is still an answer (it tells which conditions found nothing).
/// </summary>
public sealed class TechnicalScreenCapabilityExecutor(
    TechnicalScreenQuery query,
    IGetMyFollowedSymbolsUseCase followedSymbols,
    IScannerQueryParser? scannerParser = null,
    IScannerExecutionService? scannerExecution = null,
    TimeProvider? timeProvider = null,
    IGreenValuationSourceReader? valuationRatios = null,
    // Change «first-answer-speed»: the admin log shows how long the valuation read took.
    FinancialCopilot.Application.AI.Orchestration.Timing.TurnStageTimer? stageTimer = null,
    StructureAccess? structure = null, ChartSettings? charts = null) : IConversationalCapabilityExecutor
{
    /// <summary>
    /// P/E and P/S come from the stored valuation gauges (Feature 148), not from the scanner's derived metrics, which hold
    /// no P/E rows in production (2026-12-15: every «P/E زیر X» combined screen came back empty).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, Func<GreenValuationSourceRow, decimal?>> GaugeRatios =
        new Dictionary<string, Func<GreenValuationSourceRow, decimal?>>(StringComparer.OrdinalIgnoreCase)
        {
            ["PE_TTM"] = row => row.PeToday,
            ["PS_TTM"] = row => row.PsToday
        };

    /// <summary>BUG-167: the reply when a condition the fixed rules do not read would otherwise be dropped silently.</summary>
    public static string UnreadConditionFa(string word) =>
        $"شرط «{word}…» این پرسش را نخواندم و فهرستی با شرط‌های ناقص نمی‌دهم. فیلتر تکنیکال RSI، میانگین‌های متحرک، " +
        "تقاطع‌ها، MACD و گیج‌های تکنیکال را می‌خواند؛ نمونه: «سهم‌های با RSI زیر ۳۰» یا «نمادهایی که امروز تقاطع طلایی داشته‌اند».";

    public const string OrNotSupportedFa =
        "فیلتر ترکیبی فعلاً فقط شرط‌های «و» را می‌خواند، نه «یا». هر بخش را جدا بپرسید؛ مثلاً «سهم‌های با P/E زیر ۸ و RSI زیر ۳۰» و بعد «سهم‌های با رشد فروش ماهانه بالای میانگین ۲۰۰ روزه».";

    /// <summary>Pages of 100 read from the general scanner for a combined screen (at most 1,000 symbols).</summary>
    public const int MaxFundamentalPages = 10;

    public const string FundamentalNotUnderstoodFa =
        "بخش بنیادی این فیلتر را نشناختم. نمونه: «سهم‌های با P/E زیر ۸ و RSI زیر ۳۰» یا «سهم‌های با رشد فروش ماهانه بالای میانگین ۲۰۰ روزه».";

    public const string NotUnderstoodFa =
        "این فیلتر تکنیکال را نشناختم. نمونه‌ها: «سهم‌های با RSI زیر ۳۰»، «نمادهایی که امروز تقاطع طلایی داشته‌اند»، «سهم‌های بالای میانگین ۲۰۰ روزه»، «نمادهای با تکنیکال مثبت قوی».";

    public const string NoSnapshotFa = "فیلتر تکنیکال هنوز داده‌ای ندارد؛ خلاصه‌های تکنیکال بعد از معاملات هر روز ساخته می‌شوند.";

    public const string EmptyWatchlistFa = "واچ‌لیست شما خالی است؛ اول چند نماد را دنبال کنید یا فیلتر را روی کل بازار بپرسید.";

    public string CapabilityCode => TechnicalScreenCapability.Code;

    public async Task<CapabilityExecutionResult> ExecuteAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        CancellationToken cancellationToken)
    {
        if (TechnicalScreenIntentRules.TryMatch(frame.Interpretation.OriginalText) is not { } ask)
            return TechnicalScreenIntentRules.UnreadMarketWord(frame.Interpretation.OriginalText) is { } unread &&
                   TechnicalScreenIntentRules.TryMatchIgnoringUnread(frame.Interpretation.OriginalText) is not null
                ? Text(frame, TechnicalScreenCapability.UnreadConditionReasonCode, UnreadConditionFa(unread))
                : Text(frame, TechnicalScreenCapability.NotUnderstoodReasonCode, NotUnderstoodFa);
        // A messenger chat does not provide the dashboard DataAdmin authorization policy.
        if (ask.Conditions.Any(c => c is ZoneCondition) &&
            (structure?.Audience != ChartAudience.All || charts?.Audience != ChartAudience.All))
            return Text(frame, TechnicalScreenCapability.NotUnderstoodReasonCode, "غربال ساختار قیمت برای این گفتگو فعال نیست.");
        if (TechnicalScreenIntentRules.HasOr(frame.Interpretation.OriginalText))
            return Text(frame, TechnicalScreenCapability.OrNotSupportedReasonCode, OrNotSupportedFa);

        IReadOnlyCollection<string>? symbols = null;
        if (ask.Watchlist)
        {
            var actor = new CurrentActor(context.ActorType, context.ActorId, context.TenantId, context.AuthenticationMode,
                context.UserId, context.ApiClientId);
            var followed = await followedSymbols.ExecuteAsync(new GetMyFollowedSymbolsQuery(actor), cancellationToken);
            symbols = followed.Select(item => item.Symbol).Where(symbol => !string.IsNullOrWhiteSpace(symbol)).ToList();
            if (symbols.Count == 0)
                return Text(frame, TechnicalScreenCapability.EmptyWatchlistReasonCode, EmptyWatchlistFa);
        }

        if (ask.IsValuationOnly)
            return await ValuationListAsync(frame, ask, symbols, RowsFor(context), cancellationToken);

        IReadOnlyList<string>? fundamental = null;
        if (scannerParser is not null && scannerExecution is not null &&
            TechnicalScreenIntentRules.HasFundamentalPart(frame.Interpretation.OriginalText))
        {
            var part = await FundamentalSymbolsAsync(frame, context, cancellationToken);
            if (part.Failure is { } failure)
                return failure;
            fundamental = part.Conditions;
            var passed = part.Symbols!;
            symbols = symbols is null
                ? passed
                : symbols.Where(symbol => passed.Contains(TechnicalScreenTitles.PersianLetters(symbol))).ToList();
            if (symbols.Count == 0)
            {
                // No symbol passed the fundamental part: an empty combined list (free), never a whole-market screen. A
                // scope that names no real symbol makes the screen return its as-of date and conditions with no rows.
                var empty = await query.ExecuteAsync(new TechnicalScreenRequest(ask.Conditions, ["\u0000"]), cancellationToken);
                return empty.Status == TechnicalScreenStatus.NoSnapshots
                    ? Text(frame, TechnicalScreenCapability.NoSnapshotReasonCode, NoSnapshotFa)
                    : Success(frame, TechnicalScreenCard.From(empty, ask.Watchlist, fundamental));
            }
        }

        var result = await query.ExecuteAsync(new TechnicalScreenRequest(ask.Conditions, symbols, Take: RowsFor(context)), cancellationToken);
        return result.Status switch
        {
            TechnicalScreenStatus.Ready => Success(frame, TechnicalScreenCard.From(result, ask.Watchlist, fundamental)),
            TechnicalScreenStatus.NoSnapshots => Text(frame, TechnicalScreenCapability.NoSnapshotReasonCode, NoSnapshotFa),
            _ => Text(frame, TechnicalScreenCapability.NotUnderstoodReasonCode, NotUnderstoodFa)
        };
    }

    /// <summary>
    /// Feature 210: the web chat asks for <see cref="ScreenPaging.ScreenPagingPolicy.MaxRows"/> rows and shows them ten at
    /// a time from the stored answer; every other caller keeps the screen's default.
    /// </summary>
    internal static int RowsFor(QueryExecutionContext context) =>
        context.PageSize >= ScreenPaging.ScreenPagingPolicy.MaxRows ? ScreenPaging.ScreenPagingPolicy.MaxRows : 30;

    public const string ValuationUnavailableFa =
        "دادهٔ P/E و P/S برای فهرست‌کردن سهم‌ها الان در دسترس نیست؛ کمی بعد دوباره بپرسید.";

    /// <summary>
    /// «سهم‌های با P/E زیر ۸» (owner 2026-12-15): the shares whose stored valuation gauge passes every ratio, listed with
    /// their ratio and technical summary. Only positive ratios pass (a loss-making share has no meaningful P/E). Two credits
    /// for a list; an empty list is free.
    /// </summary>
    private async Task<CapabilityExecutionResult> ValuationListAsync(
        ValidatedQueryFrame frame, TechnicalScreenAsk ask, IReadOnlyCollection<string>? watchlist, int take,
        CancellationToken cancellationToken)
    {
        if (valuationRatios is null)
            return Text(frame, TechnicalScreenCapability.ValuationUnavailableReasonCode, ValuationUnavailableFa);
        var set = await ReadValuationAsync(valuationRatios, cancellationToken);
        var notes = new Dictionary<string, string>(StringComparer.Ordinal);
        // Owner 2026-12-16: the list is ordered by its first ratio, smallest first for «زیر X», largest first for «بالای X».
        var order = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var row in set.Rows)
        {
            var values = new List<string>();
            var passes = true;
            foreach (var ratio in ask.Ratios!)
            {
                if (GaugeRatios[ratio.Metric](row) is not decimal value || value <= 0m ||
                    !(ratio.Below ? value < ratio.Level : value > ratio.Level))
                {
                    passes = false;
                    break;
                }

                values.Add($"{(ratio.Metric == "PE_TTM" ? "P/E" : "P/S")} {TechnicalScreenIntentRules.PersianNumber(Math.Round(value, 1))}");
            }

            if (passes)
            {
                var symbol = TechnicalScreenTitles.PersianLetters(row.Ticker);
                notes[symbol] = string.Join(" · ", values);
                var first = ask.Ratios![0];
                var key = GaugeRatios[first.Metric](row)!.Value;
                order[symbol] = first.Below ? key : -key;
            }
        }

        var lines = ask.Ratios!.Select(ratio => ratio.TitleFa).ToList();
        IReadOnlyCollection<string> scope = watchlist is null
            ? notes.Keys.ToList()
            : watchlist.Where(symbol => notes.ContainsKey(TechnicalScreenTitles.PersianLetters(symbol))).ToList();
        if (scope.Count == 0)
            scope = ["\u0000"]; // no share passed: an empty (free) list with its date and conditions
        var result = await query.ExecuteAsync(new TechnicalScreenRequest([], scope, Take: take, SymbolNotes: notes, SymbolOrder: order), cancellationToken);
        return result.Status switch
        {
            TechnicalScreenStatus.Ready => Success(frame, TechnicalScreenCard.From(result, ask.Watchlist, lines)),
            TechnicalScreenStatus.NoSnapshots => Text(frame, TechnicalScreenCapability.NoSnapshotReasonCode, NoSnapshotFa),
            _ => Text(frame, TechnicalScreenCapability.NotUnderstoodReasonCode, NotUnderstoodFa)
        };
    }

    private async Task<GreenValuationSourceSet> ReadValuationAsync(IGreenValuationSourceReader reader, CancellationToken cancellationToken)
    {
        using (stageTimer?.Measure(FinancialCopilot.Application.AI.Orchestration.Timing.TurnStages.ValuationRead))
            return await reader.ReadAsync(cancellationToken);
    }

    private sealed record FundamentalPart(
        IReadOnlyList<string>? Conditions, IReadOnlySet<string>? Symbols, CapabilityExecutionResult? Failure);

    /// <summary>
    /// FR-9 combined screen: the general scanner (007/008) reads the fundamental, valuation or Codal part of the question
    /// and returns the symbols that pass it; the technical part is read by the fixed rules. Terms the scanner could not
    /// resolve that are technical words are not asked about; any other unknown term gets one free sentence.
    /// </summary>
    private async Task<FundamentalPart> FundamentalSymbolsAsync(
        ValidatedQueryFrame frame, QueryExecutionContext context, CancellationToken cancellationToken)
    {
        var asOf = DateOnly.FromDateTime((timeProvider ?? TimeProvider.System).GetUtcNow().UtcDateTime);
        var parsed = await scannerParser!.ParseAsync(new ScannerParseRequest(
            frame.Interpretation.OriginalText, frame.Interpretation.ReplyLanguage, context.CorrelationId, context.TenantId, asOf),
            cancellationToken);
        var unknown = parsed.Plan.ClarificationItems
            .Where(item => !TechnicalScreenIntentRules.IsTechnicalTerm(item.UserTerminology))
            .ToList();
        // F1: the scanner may now read TA_* metrics too; the technical part stays with the technical screen's own rules.
        var fundamentalConditions = parsed.Plan.Conditions
            .Where(condition => !TechnicalMetricCatalog.IsTechnical(condition.MetricReference.MetricCode.Value))
            .ToList();
        if (!parsed.Succeeded || unknown.Count > 0 || (fundamentalConditions.Count == 0 && parsed.Plan.SalesGrowth is null))
            return new(null, null, Text(frame, TechnicalScreenCapability.FundamentalNotUnderstoodReasonCode, FundamentalNotUnderstoodFa));

        var plan = parsed.Plan with
        {
            Conditions = fundamentalConditions,
            ClarificationRequired = false,
            ClarificationMessage = null,
            ClarificationItems = []
        };
        var lines = FundamentalConditionText.Lines(plan);
        var ratioConditions = valuationRatios is null
            ? []
            : plan.Conditions.Where(condition => GaugeRatios.ContainsKey(condition.MetricReference.MetricCode.Value)).ToList();
        HashSet<string>? byRatio = null;
        if (ratioConditions.Count > 0)
        {
            var set = await ReadValuationAsync(valuationRatios!, cancellationToken);
            byRatio = set.Rows
                .Where(row => ratioConditions.All(condition =>
                    GaugeRatios[condition.MetricReference.MetricCode.Value](row) is decimal value && value > 0m &&
                    Passes(value, condition.Operator, condition.Threshold)))
                .Select(row => TechnicalScreenTitles.PersianLetters(row.Ticker))
                .ToHashSet(StringComparer.Ordinal);
            plan = plan with { Conditions = plan.Conditions.Except(ratioConditions).ToList() };
            if (plan.Conditions.Count == 0 && plan.SalesGrowth is null)
                return new(lines, byRatio, null);
        }

        var passed = new HashSet<string>(StringComparer.Ordinal);
        for (var page = 1; page <= MaxFundamentalPages; page++)
        {
            var table = await scannerExecution!.ExecuteAsync(
                new ScannerExecutionRequest(plan, asOf, page, 100, context.ActorId.ToString(), frame.Interpretation.OriginalText),
                cancellationToken);
            if (table.Issue is { } issue)
                return new(null, null, new CapabilityExecutionResult(frame.CapabilityCode, frame.RegistryVersion,
                    issue.Kind == ScannerExecutionIssueKind.ClarificationRequired
                        ? CapabilityExecutionStatus.ClarificationRequired
                        : CapabilityExecutionStatus.Unsupported,
                    issue.ReasonCode, issue.Message));
            foreach (var row in table.Rows)
                passed.Add(TechnicalScreenTitles.PersianLetters(row.SymbolCode));
            if (page >= table.ExecutionFacts.TotalPages || table.Rows.Count == 0)
                break;
        }

        if (byRatio is not null)
            passed.IntersectWith(byRatio);
        return new(lines, passed, null);
    }

    /// <summary>A loss-making share has no meaningful P/E, so only a positive ratio can pass (callers check that).</summary>
    private static bool Passes(decimal value, ConditionOperator op, decimal threshold) => op switch
    {
        ConditionOperator.GreaterThan => value > threshold,
        ConditionOperator.GreaterThanOrEqual => value >= threshold,
        ConditionOperator.LessThan => value < threshold,
        ConditionOperator.LessThanOrEqual => value <= threshold,
        ConditionOperator.Equal => value == threshold,
        _ => value != threshold
    };

    private static CapabilityExecutionResult Text(ValidatedQueryFrame frame, string reasonCode, string text) =>
        new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData, reasonCode, text);
}

/// <summary>Port-free check used by the gate: whether a message is a technical screen phrasing.</summary>
public static class TechnicalScreenGate
{
    /// <param name="expressionsEnabled">
    /// BUG-167: whether the chat screener reads Market Filter Expressions (<c>ChatScreener:ExpressionsEnabled</c>). On, a
    /// technical phrasing with a condition the rules do not read is left to it; off, the screen takes it and names the
    /// unread part. A message of indicator words only («rsi», «MACD») is always the screen's, never a symbol.
    /// </param>
    public static bool Matches(AiQueryRequest request, bool expressionsEnabled = false)
    {
        if (request.Context?.InsightEventId is not null)
            return false;
        if (TechnicalScreenIntentRules.TryMatch(request.Message) is not null || TechnicalScreenIntentRules.IsIndicatorOnly(request.Message))
            return true;
        return !expressionsEnabled &&
               TechnicalScreenIntentRules.UnreadMarketWord(request.Message) is not null &&
               TechnicalScreenIntentRules.TryMatchIgnoringUnread(request.Message) is not null;
    }
}

/// <summary>Persian lines of the fundamental conditions of a combined screen («P/E کمتر از ۸»).</summary>
public static class FundamentalConditionText
{
    public static IReadOnlyList<string> Lines(ScannerQueryPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var lines = plan.Conditions
            .Select(condition => $"{condition.MetricReference.OriginalUserTerminology.Trim()} {Operator(condition.Operator)} {Number(condition.Threshold)}")
            .ToList();
        if (plan.SalesGrowth is not null)
            lines.Add("رشد فروش ماهانه");
        return lines;
    }

    private static string Operator(ConditionOperator value) => value switch
    {
        ConditionOperator.GreaterThan => "بیشتر از",
        ConditionOperator.GreaterThanOrEqual => "دست‌کم",
        ConditionOperator.LessThan => "کمتر از",
        ConditionOperator.LessThanOrEqual => "حداکثر",
        ConditionOperator.Equal => "برابر",
        _ => "نابرابر با"
    };

    private static string Number(decimal value)
    {
        var text = value.ToString("0.##", CultureInfo.InvariantCulture);
        return string.Concat(text.Select(character => character switch
        {
            >= '0' and <= '9' => (char)('۰' + (character - '0')),
            '.' => '٫',
            '-' => '−',
            _ => character
        }));
    }
}

/// <summary>
/// Feature 199 (OQ-478): a combined technical and fundamental screen that lists a symbol costs three credits; a
/// technical-only list keeps the two-credit operation tariff, and an empty list or a question is free.
/// </summary>
public static class TechnicalScreenBillingPolicy
{
    public const decimal CombinedCreditsPerAnswer = 3m;
    public const decimal CreditsPerAnswer = 2m;
    public const string CombinedAnsweredStatus = "TechnicalScreenCombinedAnswered";

    /// <summary>
    /// A technical-only list with rows. Settled at its own fixed price, so a turn that reached the screen by the semantic
    /// route after a rewrite (held at the one-credit default) still costs two (owner test 2026-12-15 was charged one).
    /// </summary>
    public const string AnsweredStatus = "TechnicalScreenAnswered";

    public static decimal? FixedCredits(string? completionStatus) =>
        string.Equals(completionStatus, CombinedAnsweredStatus, StringComparison.OrdinalIgnoreCase) ? CombinedCreditsPerAnswer
        : string.Equals(completionStatus, AnsweredStatus, StringComparison.OrdinalIgnoreCase) ? CreditsPerAnswer
        : null;

    /// <summary>The hold before a screen runs, so a short balance gets the insufficient-credit outcome.</summary>
    public static decimal? RequiredCredits(ValidatedQueryFrame frame) =>
        frame.CapabilityCode != TechnicalScreenCapability.Code ? null
        : TechnicalScreenIntentRules.HasFundamentalPart(frame.Interpretation.OriginalText) ? CombinedCreditsPerAnswer
        : CreditsPerAnswer;
}
