using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.FinancialData.FollowedSymbols;
using System.Globalization;
using FinancialCopilot.Application.FinancialData.Technical.Screen;
using FinancialCopilot.Application.Scanner;
using static FinancialCopilot.Application.AI.Orchestration.SemanticExecutionResultFactory;

namespace FinancialCopilot.Application.AI.Orchestration;

public static class TechnicalScreenCapability
{
    public const string Code = "technical_screen";

    public const string NoSnapshotReasonCode = "technical_screen_no_snapshot";
    public const string EmptyWatchlistReasonCode = "technical_screen_empty_watchlist";
    public const string NotUnderstoodReasonCode = "technical_screen_not_understood";
    public const string FundamentalNotUnderstoodReasonCode = "technical_screen_fundamental_not_understood";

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
    TimeProvider? timeProvider = null) : IConversationalCapabilityExecutor
{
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
            return Text(frame, TechnicalScreenCapability.NotUnderstoodReasonCode, NotUnderstoodFa);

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

        var result = await query.ExecuteAsync(new TechnicalScreenRequest(ask.Conditions, symbols), cancellationToken);
        return result.Status switch
        {
            TechnicalScreenStatus.Ready => Success(frame, TechnicalScreenCard.From(result, ask.Watchlist, fundamental)),
            TechnicalScreenStatus.NoSnapshots => Text(frame, TechnicalScreenCapability.NoSnapshotReasonCode, NoSnapshotFa),
            _ => Text(frame, TechnicalScreenCapability.NotUnderstoodReasonCode, NotUnderstoodFa)
        };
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
        if (!parsed.Succeeded || unknown.Count > 0 || (parsed.Plan.Conditions.Count == 0 && parsed.Plan.SalesGrowth is null))
            return new(null, null, Text(frame, TechnicalScreenCapability.FundamentalNotUnderstoodReasonCode, FundamentalNotUnderstoodFa));

        var plan = parsed.Plan with
        {
            ClarificationRequired = false,
            ClarificationMessage = null,
            ClarificationItems = []
        };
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

        return new(FundamentalConditionText.Lines(plan), passed, null);
    }

    private static CapabilityExecutionResult Text(ValidatedQueryFrame frame, string reasonCode, string text) =>
        new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData, reasonCode, text);
}

/// <summary>Port-free check used by the gate: whether a message is a technical screen phrasing.</summary>
public static class TechnicalScreenGate
{
    public static bool Matches(AiQueryRequest request) =>
        request.Context?.InsightEventId is null && TechnicalScreenIntentRules.TryMatch(request.Message) is not null;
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
    public const string CombinedAnsweredStatus = "TechnicalScreenCombinedAnswered";

    public static decimal? FixedCredits(string? completionStatus) =>
        string.Equals(completionStatus, CombinedAnsweredStatus, StringComparison.OrdinalIgnoreCase) ? CombinedCreditsPerAnswer : null;

    /// <summary>The hold before a combined screen runs, so a short balance gets the insufficient-credit outcome.</summary>
    public static decimal? RequiredCredits(ValidatedQueryFrame frame) =>
        frame.CapabilityCode == TechnicalScreenCapability.Code &&
        TechnicalScreenIntentRules.HasFundamentalPart(frame.Interpretation.OriginalText)
            ? CombinedCreditsPerAnswer
            : null;
}
