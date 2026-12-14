using FinancialCopilot.Application.FinancialData.Technical.Screen;
using static FinancialCopilot.Application.AI.Orchestration.SemanticExecutionResultFactory;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// Feature 199 phase 1 H2: «رادار تکنیکال بازار» / «تکنیکال بازار» / «technical radar». Distinct from the Feature 093
/// personal market radar: the word «تکنیکال» is required.
/// </summary>
public static class TechnicalRadarIntentRules
{
    private static readonly string[] Phrases = ["رادار تکنیکال", "تکنیکال بازار", "تکنیکال کل بازار", "technical radar", "market technicals"];

    public static bool Matches(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > TechnicalScreenIntentRules.MaxMessageLength)
            return false;
        var text = TechnicalScreenIntentRules.Fold(message);
        return Phrases.Any(text.Contains);
    }
}

public static class TechnicalRadarCapability
{
    public const string Code = "technical_radar";
    public const string NoSnapshotReasonCode = "technical_radar_no_snapshot";

    public static QueryInterpretation BuildInterpretation(string message, int registryVersion)
    {
        const decimal confidence = 1m;
        var evidence = new InterpretationEvidence(Code, "technical-radar-phrase", QueryValueProvenance.UserExplicit);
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

/// <summary>Feature 199 phase 1 H: the radar counts from stored snapshots and crossings; free (OQ-478), no model call.</summary>
public sealed class TechnicalRadarCapabilityExecutor(TechnicalMarketRadarQuery query) : IConversationalCapabilityExecutor
{
    public string CapabilityCode => TechnicalRadarCapability.Code;

    public async Task<CapabilityExecutionResult> ExecuteAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        CancellationToken cancellationToken) =>
        await query.GetAsync(cancellationToken) is { } card
            ? Success(frame, card)
            : new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData,
                TechnicalRadarCapability.NoSnapshotReasonCode, TechnicalScreenCapabilityExecutor.NoSnapshotFa);
}
