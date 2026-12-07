using System.Text.Json.Serialization;
using FinancialCopilot.Domain.Financial.Options.Hedging;

namespace FinancialCopilot.Application.FinancialData.Options.Hedging;

/// <summary>
/// Computation budget of the hedge optimizer (Feature 188 design B.4.5) and the optional aggregate position limit (B.5).
/// The chat and API switch is <c>OptionAnalytics:HedgeEnabled</c>.
/// </summary>
public sealed class OptionHedgeOptions
{
    public const string SectionName = "OptionHedge";

    /// <summary>Nodes shared by every problem of one request.</summary>
    public long RequestNodeBudget { get; init; } = 200_000;

    /// <summary>Cap of one problem within the request budget.</summary>
    public long MaxSearchNodes { get; init; } = 20_000;

    /// <summary>Wall-clock guard of one request (item building, bounds and search).</summary>
    public int RequestTimeBudgetMilliseconds { get; init; } = 250;

    /// <summary>Configured limit on the total contracts of one put across its book levels; null = not checked.</summary>
    public long? PositionLimitContracts { get; init; }

    /// <summary>
    /// Base address of the separate CP-SAT solver service (OQ-412), for example <c>http://hedge-solver:8080</c>. Empty =
    /// plan in process with the custom solver only. When set, an unreachable, slow or invalid service falls back to the
    /// in-process planner with its own <see cref="RequestTimeBudgetMilliseconds"/>.
    /// </summary>
    public string? SolverServiceUrl { get; init; }

    /// <summary>Time budget of one plan in the solver service; the call's timeout adds <see cref="SolverServiceTimeoutMarginMilliseconds"/>.</summary>
    public int SolverServiceTimeBudgetMilliseconds { get; init; } = 2_000;

    /// <summary>Transport margin on top of the service's time budget before the call is abandoned.</summary>
    public int SolverServiceTimeoutMarginMilliseconds { get; init; } = 1_000;

    /// <summary>Configuration errors, empty when valid.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (RequestNodeBudget is < 1 or > 10_000_000) errors.Add("OptionHedge:RequestNodeBudget must be 1–10,000,000.");
        if (MaxSearchNodes < 1 || MaxSearchNodes > RequestNodeBudget) errors.Add("OptionHedge:MaxSearchNodes must be 1–RequestNodeBudget.");
        if (RequestTimeBudgetMilliseconds is < 10 or > 10_000) errors.Add("OptionHedge:RequestTimeBudgetMilliseconds must be 10–10,000.");
        if (PositionLimitContracts is < 1) errors.Add("OptionHedge:PositionLimitContracts must be positive when set.");
        if (!string.IsNullOrWhiteSpace(SolverServiceUrl)
            && (!Uri.TryCreate(SolverServiceUrl, UriKind.Absolute, out var url) || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps)))
        {
            errors.Add("OptionHedge:SolverServiceUrl must be an absolute http(s) address when set.");
        }

        if (SolverServiceTimeBudgetMilliseconds is < 100 or > 10_000) errors.Add("OptionHedge:SolverServiceTimeBudgetMilliseconds must be 100–10,000.");
        if (SolverServiceTimeoutMarginMilliseconds is < 100 or > 10_000) errors.Add("OptionHedge:SolverServiceTimeoutMarginMilliseconds must be 100–10,000.");
        return errors;
    }
}

/// <summary>How a holding amount was read (OQ-409).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<OptionHedgeAmountReading>))]
public enum OptionHedgeAmountReading
{
    /// <summary>Q = ⌊A ÷ S⌋.</summary>
    MarketValue,

    /// <summary>Q = ⌊A ÷ E⌋; needs the entry price.</summary>
    AcquisitionCost
}

/// <summary>The holding: shares, or an amount in rial with its reading (null reading = decide by B.1).</summary>
public sealed record OptionHedgeHolding(long? Shares, long? AmountRial = null, OptionHedgeAmountReading? Reading = null)
{
    /// <summary>Redacted: a holding is personal and never reaches a log (B.8).</summary>
    public override string ToString() => nameof(OptionHedgeHolding) + " { redacted }";
}

/// <summary>An acceptable loss: a percent or an amount, on a baseline.</summary>
public sealed record OptionHedgeLossLimitInput(decimal? Percent, long? AmountRial, HedgeBaseline Baseline)
{
    public override string ToString() => nameof(OptionHedgeLossLimitInput) + " { redacted }";
}

/// <summary>What the caller asked. Only the underlying and the holding are required (AC-B01).</summary>
public sealed record OptionHedgeQuery(
    string UnderlyingSymbol,
    OptionHedgeHolding Holding,
    long? EntryPriceRial = null,
    long? BudgetRial = null,
    OptionHedgeLossLimitInput? MaxLoss = null,
    IReadOnlyList<DateOnly>? Expiries = null,
    bool EntryPriceUnitless = false,
    IReadOnlyList<int>? JalaliExpiryMonths = null)
{
    // EntryPriceUnitless (chat, OQ-403): EntryPriceRial holds the number as written; it is read as rial or toman when
    // exactly one reading lies in [0.5 S, 2 S], otherwise one free question. JalaliExpiryMonths (chat horizon): only
    // expiries in these Jalali months are optimized.

    /// <summary>Redacted: only the underlying, which the route already carries.</summary>
    public override string ToString() => $"{nameof(OptionHedgeQuery)} {{ UnderlyingSymbol = {UnderlyingSymbol}, redacted }}";
}

public enum OptionHedgeFailure
{
    None,

    /// <summary>The symbol is unknown or has no unexpired listed option.</summary>
    NoOptionContracts,

    NoUnderlyingPrice,

    /// <summary>An amount with an entry price more than 2% from today's price and no basis word: one free question (OQ-409).</summary>
    AmountReadingNeeded,

    /// <summary>The holding or a constraint is outside the accepted range.</summary>
    InvalidInput,

    /// <summary>A unitless entry price with no single reading in [0.5 S, 2 S]: one free question (OQ-403).</summary>
    EntryPriceUnitNeeded,

    /// <summary>The asked horizon has no unexpired put; the answer names the listed expiries.</summary>
    NoExpiryInHorizon
}

public sealed record OptionHedgeOutcome(OptionHedgeAnalysis? Analysis, OptionHedgeFailure Failure);

public interface IProtectivePutHedgeUseCase
{
    Task<OptionHedgeOutcome> ExecuteAsync(OptionHedgeQuery query, CancellationToken cancellationToken);
}

// ── Payload: persisted with the message (OptionAnalytics kind Hedge) and returned by the API ──────────────

/// <summary>
/// The hedge answer (Feature 188 part B). Codes are snake_case; clients own the Persian text. Money is rial; a signed
/// loss is positive for a loss and negative for a gain (B.3). This JSON is a compatibility contract: bump
/// <see cref="Version"/> and add only optional members.
/// </summary>
public sealed record OptionHedgeAnalysis(
    int Version,
    string UnderlyingSymbol,
    OptionUnderlyingClass UnderlyingClass,
    decimal UnderlyingPrice,
    DateOnly TradingDate,
    DateTimeOffset UnderlyingObservedAt,
    bool OrderBookIsCurrent,
    DateTimeOffset? OrderBookObservedAt,
    OptionHedgeHoldingView Holding,
    IReadOnlyList<OptionHedgeOutcomeView> Unhedged,
    string Emptiness,
    IReadOnlyList<OptionHedgeExpiryView> Expiries,
    DateOnly? OpenExpiry,
    IReadOnlyList<OptionHedgeContractRow> Contracts,
    string PositionLimit,
    IReadOnlyList<string> Notes,
    OptionHedgeMetrics Metrics)
{
    public const int CurrentVersion = 1;

    /// <summary>Credit rule (B.4.7): a maximum-protection hedge with contracts, Optimal or WithinGap, in some expiry.</summary>
    public bool IsChargeable => Emptiness == OptionHedgeCodes.EmptinessNone && Expiries.Any(expiry =>
        expiry.MaximumProtection is { Legs.Count: > 0, Status: OptionHedgeCodes.Optimal or OptionHedgeCodes.WithinGap });
}

/// <param name="Reading"><c>shares</c>, <c>market_value</c> or <c>acquisition_cost</c>.</param>
public sealed record OptionHedgeHoldingView(
    long Shares,
    long? AmountRial,
    string Reading,
    long? EntryPriceRial,
    long? BudgetRial,
    decimal? MaxLossPercent,
    long? MaxLossAmountRial,
    string? MaxLossBaseline);

/// <summary>The outcome of a hedge on one baseline (B.3 display rule).</summary>
/// <param name="Baseline"><c>current</c> or <c>entry</c>.</param>
/// <param name="MaxNetLossRial">Signed: &gt; 0 loss, 0 break-even, &lt; 0 gain.</param>
/// <param name="Outcome"><c>loss</c>, <c>break_even</c> or <c>gain</c>.</param>
/// <param name="AmountRial">|MaxNetLossRial|, for display.</param>
public sealed record OptionHedgeOutcomeView(string Baseline, decimal MaxNetLossRial, string Outcome, decimal AmountRial, decimal PercentOfBaseline);

public sealed record OptionHedgeLegView(string ContractSymbol, int Level, long StrikeRial, long Contracts, long PriceRial, long ContractSize);

public sealed record OptionHedgeExecutionView(string BookFillability, string PositionLimit, IReadOnlyList<string> SettlementConditions);

/// <summary>One scenario node of a result: hedged and unhedged P&amp;L from today's price.</summary>
public sealed record OptionHedgeScenarioNode(decimal Move, int DayOffset, decimal HedgedProfitLossRial, decimal UnhedgedProfitLossRial, bool IsModelValue);

/// <summary>One result (B.8). <see cref="Status"/>: <c>optimal</c>, <c>within_gap</c>, <c>undetermined</c>, <c>infeasible</c>.</summary>
/// <param name="GapRial">Direction-specific gap rounded up; null when 0 or no hedge.</param>
/// <param name="GapKind"><c>cost</c> (minimum cost may be lower) or <c>protection</c> (minimum loss may be lower).</param>
/// <param name="MinimumLossRial">Infeasible zero loss: the minimum loss (from P1); with <see cref="MinimumLossUpperRial"/> a range.</param>
public sealed record OptionHedgeResultView(
    string Status,
    decimal? GapRial,
    string? GapKind,
    IReadOnlyList<OptionHedgeLegView> Legs,
    long CoveredShares,
    decimal Coverage,
    decimal RequiredBudgetRial,
    IReadOnlyList<OptionHedgeOutcomeView> Outcomes,
    OptionHedgeExecutionView? Execution,
    decimal? MinimumLossRial = null,
    decimal? MinimumLossUpperRial = null,
    IReadOnlyList<OptionHedgeScenarioNode>? Scenario = null);

public sealed record OptionHedgeZeroLossView(string Baseline, OptionHedgeResultView Result);

/// <param name="SamplePercent">Loss allowed on today's value, in whole percent; the maximum-protection sample carries its own loss.</param>
public sealed record OptionHedgeFrontierPoint(
    int SamplePercent,
    bool IsMaximumProtectionSample,
    bool CertifiedParetoOptimal,
    decimal? CostGapRial,
    decimal? LossGapRial,
    OptionHedgeResultView Result);

public sealed record OptionHedgeExpiryView(
    DateOnly Expiry,
    int DaysToExpiry,
    int Evaluated,
    int Executable,
    bool IsOpen,
    OptionHedgeResultView MaximumProtection,
    IReadOnlyList<OptionHedgeZeroLossView> ZeroLoss,
    IReadOnlyList<OptionHedgeFrontierPoint> SampledFrontier,
    int UndeterminedSamples,
    OptionHedgeResultView? BudgetResult,
    OptionHedgeResultView? LossLimitResult);

/// <summary>One evaluated put. <see cref="Status"/>: <c>executable</c>, <c>stale_book</c>, <c>no_ask</c>, <c>halted</c>.</summary>
public sealed record OptionHedgeContractRow(
    string ContractSymbol,
    DateOnly Expiry,
    long StrikeRial,
    int ContractSize,
    long OpenInterest,
    string Status,
    decimal? BestAskRial,
    long AskDepth,
    decimal? BestBidRial,
    decimal? RelativeSpread,
    decimal? EffectiveSalePriceRial,
    decimal? LastPriceRial,
    decimal? ImpliedVolatility,
    decimal? ImpliedToHistorical90);

public sealed record OptionHedgeMetrics(int Items, int Expiries, long NodesUsed, bool GuardFired, long DurationMilliseconds);

/// <summary>Codes of the hedge payload.</summary>
public static class OptionHedgeCodes
{
    public const string Optimal = "optimal";
    public const string WithinGap = "within_gap";
    public const string Undetermined = "undetermined";
    public const string Infeasible = "infeasible";

    public const string EmptinessNone = "none";
    public const string EmptinessNoPut = "no_put";
    public const string EmptinessNoCurrentBook = "no_current_book";
    public const string EmptinessHoldingBelowOneContract = "holding_below_one_contract";
    public const string EmptinessNoPutLowersLoss = "no_put_lowers_loss";

    public const string Loss = "loss";
    public const string BreakEven = "break_even";
    public const string Gain = "gain";

    public const string Current = "current";
    public const string Entry = "entry";

    public const string FillableFromBook = "fillable_from_book";
    public const string PositionLimitNotChecked = "not_checked";
    public const string PositionLimitWithinConfigured = "within_configured_limit";

    /// <summary>Settlement conditions (B.5), fixed list.</summary>
    public static readonly IReadOnlyList<string> SettlementConditions =
        ["exercise_request_at_expiry", "shares_held_and_free_for_delivery", "writer_default_not_modelled", "cash_settlement_not_modelled"];

    public static string Of(HedgeSolveStatus status) => status switch
    {
        HedgeSolveStatus.Optimal => Optimal,
        HedgeSolveStatus.WithinGap => WithinGap,
        HedgeSolveStatus.Infeasible => Infeasible,
        _ => Undetermined
    };

    public static string Of(HedgeBaseline baseline) => baseline == HedgeBaseline.Entry ? Entry : Current;
}
