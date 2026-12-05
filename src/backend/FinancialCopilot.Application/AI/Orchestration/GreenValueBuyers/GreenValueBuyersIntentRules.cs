using System.Diagnostics;
using FinancialCopilot.Application.FinancialData.GreenValueBuyers;
using static FinancialCopilot.Application.AI.Orchestration.SemanticExecutionResultFactory;

namespace FinancialCopilot.Application.AI.Orchestration;

public static class GreenValueFundBuyersCapability
{
    public const string Code = "green_value_fund_buyers";
}

/// <summary>
/// Feature 184 requirement 11: the fixed rules of «which funds bought the all-green shares». The message is folded
/// (letters, digits, half-spaces and punctuation as <see cref="QueryNormalization"/> folds them) and its spaces dropped,
/// so «سه‌سبز», «سه سبز» and «سه‌ سبز» read alike. It matches when it has all of:
/// a fund word; a buy word; a green phrase («سه‌سبز», «سبز» with «عقربه» / «گیج», or «زیر میانگین» with «تعادلی»).
/// It does not match a message with a major-shareholder word (slice 2) or with a sell word and no buy word.
/// These words are specific enough that no other answer owns them; the rules run before every other fixed rule.
/// </summary>
public static class GreenValueBuyersIntentRules
{
    public const int MaxMessageLength = 220;

    private static readonly string[] FundWords = ["صندوق", "fund"];
    private static readonly string[] BuyWords = ["خرید", "خریدار", "واردشد", "واردشدند", "ورود", "افزایش", "اضافهکرد", "bought", "buy", "purchas"];
    private static readonly string[] HolderWords = ["سهامدار", "shareholder", "stockholder"];
    private static readonly string[] AllGreenWords = ["سهسبز", "سهتاسبز", "هرسهسبز", "allgreen", "threegreen", "allthreegreen"];
    private static readonly string[] GaugeWords = ["عقربه", "گیج", "gauge"];

    public static bool TryMatch(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessageLength) return false;
        var text = Fold(message);
        if (!FundWords.Any(text.Contains) || HolderWords.Any(text.Contains)) return false;
        if (!BuyWords.Any(text.Contains)) return false;
        return IsGreenPhrase(text);
    }

    /// <summary>«سه‌سبز», «هر سه عقربه سبز», «گیج‌های سبز», «زیر میانگین … قیمت تعادلی».</summary>
    internal static bool IsGreenPhrase(string folded) =>
        AllGreenWords.Any(folded.Contains) ||
        (folded.Contains("سبز", StringComparison.Ordinal) || folded.Contains("green", StringComparison.Ordinal)) && GaugeWords.Any(folded.Contains) ||
        folded.Contains("زیرمیانگین", StringComparison.Ordinal) && folded.Contains("تعادلی", StringComparison.Ordinal);

    internal static string Fold(string message) =>
        QueryNormalization.Normalize(message.Replace('ۀ', 'ه').Replace("ٔ", string.Empty, StringComparison.Ordinal)
                .Replace('أ', 'ا').Replace('آ', 'ا'))
            .Replace(" ", string.Empty, StringComparison.Ordinal);

    public static QueryInterpretation BuildInterpretation(string message, int registryVersion)
    {
        const decimal confidence = 1m;
        var evidence = new InterpretationEvidence(GreenValueFundBuyersCapability.Code, "green-value-buyers-rules", QueryValueProvenance.UserExplicit);
        return new QueryInterpretation(
            message,
            QueryNormalization.Normalize(message),
            message.Any(character => character is >= '؀' and <= 'ۿ') ? "fa" : "en",
            [new CapabilityCandidate(GreenValueFundBuyersCapability.Code, registryVersion, confidence, [evidence])],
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

/// <summary>Whether a message is the green-value fund buyers question by the fixed rules (V2 only, switch on).</summary>
public interface IGreenValueBuyersMatcher
{
    bool Match(AiQueryRequest request);
}

public sealed class GreenValueBuyersMatcher(IChatCapabilityAvailability availability) : IGreenValueBuyersMatcher
{
    public bool Match(AiQueryRequest request) =>
        request.Context?.InsightEventId is null &&
        GreenValueBuyersIntentRules.TryMatch(request.Message) &&
        availability.EvaluateForV2(CapabilityExecutionRoutes.GreenValueFundBuyers, GreenValueFundBuyersCapability.Code).IsAvailable;
}

/// <summary>
/// Feature 184 slice 1: funds that bought today's all-green shares in the latest report month. No model and no provider
/// call. Every answer without a card is one sentence and free (requirements 10, 13).
/// </summary>
public sealed class GreenValueFundBuyersCapabilityExecutor(
    IGetGreenValueFundBuyersCardUseCase useCase,
    IGreenValueBuyersObserver? observer = null) : IConversationalCapabilityExecutor
{
    public const string NoGreenSharesReasonCode = "green_value_buyers_no_green_shares";
    public const string NoReportsReasonCode = "green_value_buyers_no_reports";
    public const string NoBuyersReasonCode = "green_value_buyers_no_buyers";

    public string CapabilityCode => GreenValueFundBuyersCapability.Code;

    public async Task<CapabilityExecutionResult> ExecuteAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var result = await useCase.ExecuteAsync(cancellationToken);
        observer?.Answered(new GreenValueBuyersAnswerLog(
            GreenValueBuyerKinds.Funds,
            result.Card?.PeriodEndJalali ?? result.PeriodEndJalali,
            result.Screen?.Coverage.Green ?? 0,
            result.Card?.Tiles.Buyers ?? 0,
            (result.Card?.Shares.Count ?? 0) + (result.Card?.MoreShares ?? 0),
            result.Failure.ToString(),
            Stopwatch.GetElapsedTime(started).TotalMilliseconds,
            context.CorrelationId));

        return result switch
        {
            { Card: { } card } => Success(frame, card),
            { Failure: GreenValueBuyersFailure.NoGreenShares } =>
                NoDataText(frame, NoGreenSharesReasonCode, GreenValueBuyersTextComposer.NoGreenSharesText(result.Screen)),
            { Failure: GreenValueBuyersFailure.NoReports } =>
                NoDataText(frame, NoReportsReasonCode, GreenValueBuyersTextComposer.NoReportsText),
            _ => NoDataText(frame, NoBuyersReasonCode,
                GreenValueBuyersTextComposer.NoBuyersText(result.PeriodEndJalali, result.BuyersInPeriod, result.Screen?.Coverage.Green ?? 0))
        };
    }

    private static CapabilityExecutionResult NoDataText(ValidatedQueryFrame frame, string reasonCode, string text) =>
        new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData, reasonCode, text);
}

/// <summary>Feature 184 requirement 14: what one answer read; no user text.</summary>
public sealed record GreenValueBuyersAnswerLog(
    string Kind,
    string? Period,
    int GreenShares,
    int Buyers,
    int Rows,
    string Outcome,
    double DurationMs,
    string? CorrelationId);

/// <summary>The log of each answer (implemented in Infrastructure).</summary>
public interface IGreenValueBuyersObserver
{
    void Answered(GreenValueBuyersAnswerLog answer);
}

/// <summary>Feature 184 requirement 13: a card that lists a share settles at one credit; no data is free.</summary>
public static class GreenValueBuyersBillingPolicy
{
    public const decimal CreditsPerAnswer = 1m;
    public const string AnsweredStatus = "GreenValueBuyersAnswered";

    public static decimal? FixedCredits(string? completionStatus) =>
        string.Equals(completionStatus, AnsweredStatus, StringComparison.OrdinalIgnoreCase) ? CreditsPerAnswer : null;
}
