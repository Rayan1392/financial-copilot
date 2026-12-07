using System.Diagnostics;
using FinancialCopilot.Domain.Financial.Shareholders;
using FinancialCopilot.Application.FinancialData.GreenValueBuyers;
using static FinancialCopilot.Application.AI.Orchestration.SemanticExecutionResultFactory;

namespace FinancialCopilot.Application.AI.Orchestration;

public static class GreenValueFundBuyersCapability
{
    public const string Code = "green_value_fund_buyers";
}

public static class GreenValueMajorHolderBuyersCapability
{
    public const string Code = "green_value_major_holder_buyers";
}

/// <summary>
/// Feature 184 requirement 11: the fixed rules of «which funds bought the all-green shares». The message is folded
/// (letters, digits, half-spaces and punctuation as <see cref="QueryNormalization"/> folds them) and its spaces dropped,
/// so «سه‌سبز», «سه سبز» and «سه‌ سبز» read alike. It matches when it has all of:
/// a fund word; a buy word; a green phrase («سه‌سبز», «سبز» with «عقربه» / «گیج», or «زیر میانگین» with «تعادلی»).
/// Slice 2 (<see cref="TryMatchHolders"/>) is the same with a major-shareholder word instead of a fund word; a message
/// with both words is neither.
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

    /// <summary>
    /// Slice 2: «کدام سهامداران عمده سهام سه‌سبز خریدند؟». The window is the one the message names («۷ روز», «سه ماه»,
    /// «آخرین تغییر»), else 30 days (OQ-375). Null when the rules do not match.
    /// </summary>
    public static ShareholdingWindow? TryMatchHolders(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessageLength) return null;
        var text = Fold(message);
        if (!HolderWords.Any(text.Contains) || FundWords.Any(text.Contains)) return null;
        if (!BuyWords.Any(text.Contains) || !IsGreenPhrase(text)) return null;
        return WindowOf(message);
    }

    /// <summary>The window a holder question names; 30 days when it names none.</summary>
    public static ShareholdingWindow WindowOf(string message) =>
        Fold(message).Contains("اخرینتغییر", StringComparison.Ordinal)
            ? ShareholdingWindow.Latest
            : MajorShareholdersIntentRules.WindowNamed(message) ?? ShareholdingWindow.Days30;

    /// <summary>The capability a message goes to by the fixed rules, or null.</summary>
    public static string? CapabilityOf(string? message) =>
        TryMatch(message) ? GreenValueFundBuyersCapability.Code
        : TryMatchHolders(message) is not null ? GreenValueMajorHolderBuyersCapability.Code
        : null;

    public static bool TryMatch(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessageLength) return false;
        var text = Fold(message);
        if (!FundWords.Any(text.Contains) || HolderWords.Any(text.Contains)) return false;
        if (!BuyWords.Any(text.Contains)) return false;
        return IsGreenPhrase(text);
    }

    /// <summary>
    /// Feature 190: a buyer, fund or major-shareholder word; with any of them a green question belongs to the buyer
    /// answers above, never to the ranking.
    /// </summary>
    internal static bool HasBuyerOrOwnerWord(string folded) =>
        FundWords.Any(folded.Contains) || HolderWords.Any(folded.Contains) || BuyWords.Any(folded.Contains);

    /// <summary>«سه‌سبز», «هر سه عقربه سبز», «گیج‌های سبز», «زیر میانگین … قیمت تعادلی».</summary>
    internal static bool IsGreenPhrase(string folded) =>
        AllGreenWords.Any(folded.Contains) ||
        (folded.Contains("سبز", StringComparison.Ordinal) || folded.Contains("green", StringComparison.Ordinal)) && GaugeWords.Any(folded.Contains) ||
        folded.Contains("زیرمیانگین", StringComparison.Ordinal) && folded.Contains("تعادلی", StringComparison.Ordinal);

    internal static string Fold(string message) =>
        QueryNormalization.Normalize(message.Replace('ۀ', 'ه').Replace("ٔ", string.Empty, StringComparison.Ordinal)
                .Replace('أ', 'ا').Replace('آ', 'ا'))
            .Replace(" ", string.Empty, StringComparison.Ordinal);

    public static QueryInterpretation BuildInterpretation(string message, int registryVersion) =>
        BuildInterpretation(message, GreenValueFundBuyersCapability.Code, registryVersion);

    public static QueryInterpretation BuildInterpretation(string message, string capabilityCode, int registryVersion)
    {
        const decimal confidence = 1m;
        var evidence = new InterpretationEvidence(capabilityCode, "green-value-buyers-rules", QueryValueProvenance.UserExplicit);
        return new QueryInterpretation(
            message,
            QueryNormalization.Normalize(message),
            message.Any(character => character is >= '؀' and <= 'ۿ') ? "fa" : "en",
            [new CapabilityCandidate(capabilityCode, registryVersion, confidence, [evidence])],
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
/// Which green-value question a message is by the fixed rules (V2 only, its switch on): the two Feature 184 buyer
/// answers, or the Feature 190 ranking when the message has no buyer word.
/// </summary>
public interface IGreenValueBuyersMatcher
{
    /// <summary>The capability code, or null: the message keeps the route it has without these answers.</summary>
    string? Match(AiQueryRequest request);
}

public sealed class GreenValueBuyersMatcher(IChatCapabilityAvailability availability) : IGreenValueBuyersMatcher
{
    public string? Match(AiQueryRequest request)
    {
        if (request.Context?.InsightEventId is not null) return null;
        var code = GreenValueBuyersIntentRules.CapabilityOf(request.Message)
            ?? (GreenValuationRankingIntentRules.TryMatch(request.Message) is not null ? GreenValuationRankingCapability.Code : null);
        var route = code switch
        {
            GreenValueFundBuyersCapability.Code => CapabilityExecutionRoutes.GreenValueFundBuyers,
            GreenValueMajorHolderBuyersCapability.Code => CapabilityExecutionRoutes.GreenValueMajorHolderBuyers,
            GreenValuationRankingCapability.Code => CapabilityExecutionRoutes.GreenValuationRanking,
            _ => null
        };
        return route is not null && availability.EvaluateForV2(route, code!).IsAvailable ? code : null;
    }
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

/// <summary>
/// Feature 184 slice 2: major shareholders who entered or raised their holding of today's all-green shares over a window
/// (30 days unless the question names another). No model and no provider call; answers without a card are free.
/// </summary>
public sealed class GreenValueMajorHolderBuyersCapabilityExecutor(
    IGetGreenValueMajorHolderBuyersCardUseCase useCase,
    IGreenValueBuyersObserver? observer = null) : IConversationalCapabilityExecutor
{
    public const string NoListsReasonCode = "green_value_buyers_no_lists";

    public string CapabilityCode => GreenValueMajorHolderBuyersCapability.Code;

    public async Task<CapabilityExecutionResult> ExecuteAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        CancellationToken cancellationToken)
    {
        var window = GreenValueBuyersIntentRules.WindowOf(frame.Interpretation.OriginalText);
        var code = ShareholdingWindows.Code(window);
        var started = Stopwatch.GetTimestamp();
        var result = await useCase.ExecuteAsync(window, cancellationToken);
        observer?.Answered(new GreenValueBuyersAnswerLog(
            GreenValueBuyerKinds.MajorHolders,
            code,
            result.Screen?.Coverage.Green ?? 0,
            result.Card?.Tiles.Buyers ?? 0,
            (result.Card?.Shares.Count ?? 0) + (result.Card?.MoreShares ?? 0),
            result.Failure.ToString(),
            Stopwatch.GetElapsedTime(started).TotalMilliseconds,
            context.CorrelationId));

        return result switch
        {
            { Card: { } card } => Success(frame, card),
            { Failure: GreenValueBuyersFailure.NoGreenShares } => NoDataText(frame,
                GreenValueFundBuyersCapabilityExecutor.NoGreenSharesReasonCode, GreenValueBuyersTextComposer.NoGreenSharesText(result.Screen)),
            { Failure: GreenValueBuyersFailure.NoLists } =>
                NoDataText(frame, NoListsReasonCode, GreenValueBuyersTextComposer.NoListsText(result.Screen)),
            _ => NoDataText(frame, GreenValueFundBuyersCapabilityExecutor.NoBuyersReasonCode,
                GreenValueBuyersTextComposer.NoHolderBuyersText(code, result.BuyersInPeriod, result.Screen?.Coverage.Green ?? 0))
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

    /// <summary>
    /// Feature 185 (OQ-381): the funds answer settles with its own status so it counts toward the fund fair-use limit;
    /// the major-holders answer keeps <see cref="AnsweredStatus"/> and is not counted.
    /// </summary>
    public const string FundsAnsweredStatus = "GreenValueFundBuyersAnswered";

    public static string AnsweredStatusFor(string buyerKind) =>
        buyerKind == GreenValueBuyerKinds.Funds ? FundsAnsweredStatus : AnsweredStatus;

    public static decimal? FixedCredits(string? completionStatus) =>
        string.Equals(completionStatus, AnsweredStatus, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(completionStatus, FundsAnsweredStatus, StringComparison.OrdinalIgnoreCase)
            ? CreditsPerAnswer
            : null;
}
