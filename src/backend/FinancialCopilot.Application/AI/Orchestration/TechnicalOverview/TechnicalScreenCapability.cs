using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.FinancialData.FollowedSymbols;
using FinancialCopilot.Application.FinancialData.Technical.Screen;
using static FinancialCopilot.Application.AI.Orchestration.SemanticExecutionResultFactory;

namespace FinancialCopilot.Application.AI.Orchestration;

public static class TechnicalScreenCapability
{
    public const string Code = "technical_screen";

    public const string NoSnapshotReasonCode = "technical_screen_no_snapshot";
    public const string EmptyWatchlistReasonCode = "technical_screen_empty_watchlist";
    public const string NotUnderstoodReasonCode = "technical_screen_not_understood";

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
    IGetMyFollowedSymbolsUseCase followedSymbols) : IConversationalCapabilityExecutor
{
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

        var result = await query.ExecuteAsync(new TechnicalScreenRequest(ask.Conditions, symbols), cancellationToken);
        return result.Status switch
        {
            TechnicalScreenStatus.Ready => Success(frame, TechnicalScreenCard.From(result, ask.Watchlist)),
            TechnicalScreenStatus.NoSnapshots => Text(frame, TechnicalScreenCapability.NoSnapshotReasonCode, NoSnapshotFa),
            _ => Text(frame, TechnicalScreenCapability.NotUnderstoodReasonCode, NotUnderstoodFa)
        };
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
