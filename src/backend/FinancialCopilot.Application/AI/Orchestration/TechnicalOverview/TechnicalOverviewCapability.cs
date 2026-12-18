using FinancialCopilot.Application.FinancialData.Technical.Overview;
using static FinancialCopilot.Application.AI.Orchestration.SemanticExecutionResultFactory;

using FinancialCopilot.Application.FinancialData.Technical.Chart;

namespace FinancialCopilot.Application.AI.Orchestration;

public static class TechnicalOverviewCapability
{
    public const string Code = "technical_overview";

    public const string NoSnapshotReasonCode = "technical_overview_no_snapshot";

    /// <summary>
    /// Feature 199 phase 1 D4 (OQ-479): the interpretation of «تحلیل/وضعیت تکنیکال X», «تکنیکال X» or «پیوت X» for one
    /// resolved symbol. The dialogue gate builds it only while <c>TechnicalAnalysis:OverviewEnabled</c> is on; off, the
    /// message keeps today's route (comprehensive analysis or the unavailable-topic reply).
    /// </summary>
    public static QueryInterpretation BuildInterpretation(string message, string symbol, int registryVersion)
    {
        const decimal confidence = 1m;
        var evidence = new InterpretationEvidence(Code, "technical-overview-topic", QueryValueProvenance.UserExplicit);
        var start = Math.Max(0, message.IndexOf(symbol, StringComparison.Ordinal));
        return new QueryInterpretation(
            message,
            QueryNormalization.Normalize(message),
            AiDialogueOutcomePolicy.DetectReplyLanguage(message),
            [new CapabilityCandidate(Code, registryVersion, confidence, [evidence])],
            [new EntityMention(symbol, start, symbol.Length)],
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
/// Feature 199 phase 1 D1/D4: the technical overview card of one symbol from stored snapshots. No model call. A symbol
/// without a snapshot (not in the analysed universe, or too new) gets one sentence and no charge; a card costs one
/// credit (OQ-478).
/// </summary>
public sealed class TechnicalOverviewCapabilityExecutor(
    TechnicalOverviewQuery query,
    ICanonicalQueryEntityResolver entityResolver,
    ChartSettings? settings = null, ChartBarsQuery? bars = null) : IConversationalCapabilityExecutor
{
    public const string NoSnapshotFa =
        "برای این نماد هنوز خلاصهٔ تکنیکال ساخته نشده است؛ خلاصه فقط برای سهام و صندوق‌های بازار عادی با سابقهٔ کافی ساخته می‌شود.";

    public string CapabilityCode => TechnicalOverviewCapability.Code;

    public async Task<CapabilityExecutionResult> ExecuteAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        CancellationToken cancellationToken)
    {
        var symbolText = frame.Value(QuerySlotType.CompanyOrSymbol);
        if (symbolText is null) return Missing(frame, DialogueOutcomeReasonCodes.RequiredInputMissing);

        // Change "index gauges": the gate puts an index name («شاخص کل», «شاخص خودرو») in the symbol slot only while
        // TechnicalAnalysis:IndexOverviewEnabled is on; no share symbol starts with «شاخص».
        if (frame.Slots.FirstOrDefault(slot => slot.Type == QuerySlotType.CompanyOrSymbol)?.CanonicalEntity is null &&
            TechnicalIndexIntentRules.Match(symbolText) is { } index)
            return Index(frame, await query.GetIndexAsync(index, cancellationToken));

        var entity = frame.Slots.FirstOrDefault(slot => slot.Type == QuerySlotType.CompanyOrSymbol)?.CanonicalEntity;
        if (entity is null && await entityResolver.ResolveMentionAsync(symbolText, cancellationToken) is EntityResolutionResult.Resolved resolved)
            entity = resolved.Entity;
        var symbol = entity?.DisplaySymbol ?? symbolText;

        if (BaseChartIntent.Parse(frame.Interpretation.OriginalText) is { } chart)
        {
            if (settings?.Audience != ChartAudience.All || bars is null)
                return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData,
                    "chart_unavailable", "نمایش نمودار در گفتگو فعال نیست.");
            var response = await bars.GetAsync(new(symbol, null, chart.Frame, ChartPriceBasis.Adjusted, null, 90), cancellationToken);
            if (response.Page is not { Bars.Count: > 0 } page)
                return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData,
                    "chart_empty", "برای این نماد دادهٔ نمودار در دسترس نیست.");
            return Success(frame, new BaseChartAnswer(page));
        }

        var result = await query.GetAsync(symbol, cancellationToken);
        if (result.Card is { } card) return Success(frame, card);
        return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData,
            TechnicalOverviewCapability.NoSnapshotReasonCode, NoSnapshotFa);
    }

    public const string IndexNoSnapshotFa = "برای این شاخص هنوز خلاصهٔ تکنیکال ساخته نشده است.";
    public const string UnknownIndexFa = "شاخصی با این نام پیدا نکردم. نام صنعت را مثل «شاخص خودرو» یا «شاخص فلزات اساسی» بنویسید.";

    private static CapabilityExecutionResult Index(ValidatedQueryFrame frame, TechnicalOverviewResult result)
    {
        if (result.Card is { } card) return Success(frame, card);
        var message = result.Status switch
        {
            TechnicalOverviewStatus.AmbiguousIndex =>
                "چند شاخص با این نام هست؛ کدام را می‌خواهید؟ " + string.Join("، ", result.Candidates ?? []) + ".",
            TechnicalOverviewStatus.UnknownSymbol => UnknownIndexFa,
            _ => IndexNoSnapshotFa
        };
        return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData,
            TechnicalOverviewCapability.NoSnapshotReasonCode, message);
    }
}
