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

    /// <summary>Thresholds of the investor verdict (change investor-centric-hedge-answer, OQ-428, OQ-433).</summary>
    public OptionHedgeEffectivenessOptions Effectiveness { get; init; } = new();

    /// <summary>Configuration errors, empty when valid.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        errors.AddRange(Effectiveness.Validate());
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

/// <summary>Thresholds of the investor verdict; fractions (0.30 = 30%). Defaults are the owner's OQ-428/OQ-433 answers.</summary>
public sealed class OptionHedgeEffectivenessOptions
{
    /// <summary>G1: covered shares ÷ holding.</summary>
    public decimal MinimumCoverage { get; init; } = 0.50m;

    /// <summary>G2: effective floor ÷ today's price.</summary>
    public decimal MinimumFloorRatio { get; init; } = 0.80m;

    /// <summary>G3: cost if the price does not move, per year, ÷ value.</summary>
    public decimal MaximumAnnualCost { get; init; } = 0.30m;

    /// <summary>G4: loss removed in the stress drop for «مؤثر».</summary>
    public decimal MinimumStressReduction { get; init; } = 0.60m;

    /// <summary>Loss removed in the stress drop still counted as «محدود».</summary>
    public decimal LimitedStressReduction { get; init; } = 0.30m;

    public decimal StressDrop { get; init; } = 0.30m;

    /// <summary>Drops of the scenario table.</summary>
    public decimal[] Drops { get; init; } = [0.10m, 0.20m, 0.30m, 0.50m];

    /// <summary>A used put with a relative bid–ask spread above this carries a warning.</summary>
    public decimal WideSpread { get; init; } = 0.15m;

    /// <summary>Change «hedge-cost-and-wording» D3 (OQ-541): effective floor ÷ today's price from which the price counts as locked.</summary>
    public decimal LockedFloorRatio { get; init; } = HedgeEffectivenessPolicy.DefaultLockedFloorRatio;

    /// <summary>Change «hedge-profiles-and-explainability» OQ-619: annual cost above which the cost reads «بسیار بالا».</summary>
    public decimal VeryHighAnnualCost { get; init; } = HedgeEffectivenessPolicy.DefaultVeryHighAnnualCost;

    /// <summary>OQ-618: share of the maximum stress reduction the balanced profile keeps.</summary>
    public decimal BalancedProtectionShare { get; init; } = HedgeEffectivenessPolicy.DefaultBalancedProtectionShare;

    /// <summary>OQ-620: a later expiry is named with at least this many times the days …</summary>
    public decimal LongerExpiryDaysFactor { get; init; } = HedgeEffectivenessPolicy.DefaultLongerExpiryDaysFactor;

    /// <summary>… and at most this many times the cost if unchanged.</summary>
    public decimal LongerExpiryCostFactor { get; init; } = HedgeEffectivenessPolicy.DefaultLongerExpiryCostFactor;

    public HedgeEffectivenessPolicy ToPolicy() => new(
        MinimumCoverage, MinimumFloorRatio, MaximumAnnualCost, MinimumStressReduction, LimitedStressReduction, StressDrop, Drops, LockedFloorRatio,
        VeryHighAnnualCost, BalancedProtectionShare, LongerExpiryDaysFactor, LongerExpiryCostFactor);

    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        try
        {
            _ = ToPolicy();
        }
        catch (ArgumentException exception)
        {
            errors.Add("OptionHedge:Effectiveness is invalid: " + exception.Message);
        }

        if (WideSpread is <= 0 or > 1) errors.Add("OptionHedge:Effectiveness:WideSpread must be in (0, 1].");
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
    OptionHedgeMetrics Metrics,
    OptionHedgeInsight? Insight = null)
{
    /// <summary>2: <see cref="Insight"/> (change investor-centric-hedge-answer); version-1 members unchanged.</summary>
    public const int CurrentVersion = 2;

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

/// <summary>One evaluated put. <see cref="Status"/>: <c>executable</c>, <c>stale_book</c>, <c>no_ask</c>, <c>implausible_ask</c>, <c>halted</c>.</summary>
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

// ── Version 2: the investor view (change investor-centric-hedge-answer, D1–D7) ─────────────────────────────

/// <summary>
/// What the investor reads first. <see cref="Verdict"/>: <c>effective</c>, <c>limited</c>, <c>not_effective</c> or
/// <c>none</c> (no hedge at all). <see cref="DisplayExpiry"/> follows OQ-429 and is null when no expiry is effective or
/// limited. Every figure is computed at expiry from the engine's own hedges; nothing here is a new optimum.
/// </summary>
public sealed record OptionHedgeInsight(
    string Verdict,
    DateOnly? DisplayExpiry,
    decimal HoldingValueRial,
    OptionHedgePolicyView Policy,
    IReadOnlyList<OptionHedgeExpiryInsight> Expiries,
    string? DisplayReason = null,
    int? MinimumDisplayDays = null,
    OptionHedgeTargetsView? Targets = null,
    OptionHedgeLongerExpiryView? LongerExpiry = null);

/// <summary>
/// Change «hedge-profiles-and-explainability» (OQ-620): a later expiry whose main plan gives many more days for about the
/// same cost if unchanged as the shown one. A fact beside the shown expiry, never a rank. Null in older answers.
/// </summary>
public sealed record OptionHedgeLongerExpiryView(DateOnly Expiry, int DaysToExpiry, decimal CostIfUnchangedRial, decimal CostIfUnchangedRatio, decimal CashRial);

/// <summary>
/// Change «hedge-profiles-and-explainability» (OQ-618): one distinct plan of an expiry with every profile it stands for:
/// <c>maximum_protection</c>, <c>balanced</c>, <c>cost_efficient</c> (in that order).
/// </summary>
public sealed record OptionHedgeProfileView(IReadOnlyList<string> Profiles, OptionHedgePlanView Plan);

/// <summary>Profile codes of <see cref="OptionHedgeProfileView"/>.</summary>
public static class OptionHedgeProfiles
{
    public const string MaximumProtection = "maximum_protection";
    public const string Balanced = "balanced";
    public const string CostEfficient = "cost_efficient";
}

/// <summary>
/// Change «hedge-targets» (BUG-131): the user's budget and maximum-loss target as read, with the baseline the loss is
/// measured from. <see cref="BaselineLossToday"/> is today's loss against the entry baseline (fraction), when positive.
/// </summary>
public sealed record OptionHedgeTargetsView(
    decimal? BudgetRial,
    decimal? LossPercent,
    decimal? LossAmountRial,
    string? LossBaseline,
    decimal? BaselinePriceRial,
    decimal? BaselineLossToday);

/// <summary>Change «hedge-targets» D4 per expiry. <see cref="Status"/>: <c>met</c>, <c>met_above_budget</c>, <c>unreachable</c>, <c>undetermined</c>, or null with only a budget.</summary>
public sealed record OptionHedgeTargetView(
    string? Status,
    OptionHedgePlanView? TargetPlan,
    OptionHedgePlanView? BudgetPlan,
    OptionHedgePlanView? LowestLossPlan);

/// <summary>Change «hedge-targets» D4 status codes.</summary>
public static class OptionHedgeTargetStatuses
{
    public const string Met = "met";
    public const string MetAboveBudget = "met_above_budget";
    public const string Unreachable = "unreachable";
    public const string Undetermined = "undetermined";
}

/// <summary>
/// Change «hedge-answer-clarity» D1: why <see cref="OptionHedgeInsight.DisplayExpiry"/> is shown first. Saved answers
/// before the change have no reason (null).
/// </summary>
public static class OptionHedgeDisplayReasons
{
    public const string NearestEffectiveWithMinimumDays = "nearest_effective_min_days";
    public const string NearestLimitedWithMinimumDays = "nearest_limited_min_days";
    public const string NearestEffective = "nearest_effective";
    public const string NearestLimited = "nearest_limited";

    /// <summary>Change «hedge-targets» D5.</summary>
    public const string NearestMeetingTarget = "nearest_meeting_target";
}

/// <summary>
/// Change «hedge-answer-clarity» D4: cash today against the loss if the price does not move, in rial, relative to
/// today's price and assuming successful exercise and settlement: premium + trade fee − (exercise value − exercise
/// costs) = cost if unchanged.
/// </summary>
public sealed record OptionHedgeCashBreakdownView(decimal PremiumRial, decimal TradeFeeRial, decimal ExerciseValueRial, decimal ExerciseCostsRial);

/// <summary>The thresholds in force, for the details section.</summary>
public sealed record OptionHedgePolicyView(
    decimal MinimumCoverage,
    decimal MinimumFloorRatio,
    decimal MaximumAnnualCost,
    decimal MinimumStressReduction,
    decimal LimitedStressReduction,
    decimal StressDrop,
    decimal WideSpread,
    decimal? VeryHighAnnualCost = null,
    decimal? BalancedProtectionShare = null);

/// <summary>
/// One expiry: its verdict with reasons, the main plan (null when not effective), the strongest result, at most two
/// alternatives, the meaningful cost–protection points (empty: no chart) and, with an entry price, the two entry answers.
/// </summary>
public sealed record OptionHedgeExpiryInsight(
    DateOnly Expiry,
    int DaysToExpiry,
    string Verdict,
    IReadOnlyList<OptionHedgeShortfallView> Shortfalls,
    OptionHedgePlanView? MainPlan,
    OptionHedgePlanView? Strongest,
    IReadOnlyList<OptionHedgePlanView> Alternatives,
    IReadOnlyList<OptionHedgePlanView> ParetoPoints,
    OptionHedgeEntryInsight? Entry,
    OptionHedgeTargetView? Target = null,
    IReadOnlyList<OptionHedgeProfileView>? Profiles = null);

/// <summary>A failed gate with the figure that failed it. <see cref="Code"/>: <c>illiquid</c>, <c>far_strike</c>, <c>expensive</c>, <c>weak_effect</c>.</summary>
public sealed record OptionHedgeShortfallView(string Code, decimal Value, decimal Threshold);

/// <summary>
/// One engine result, assessed. <see cref="Kind"/>: <c>maximum_protection</c>, <c>zero_loss</c>, <c>budget</c>,
/// <c>loss_limit</c>, <c>frontier</c>. Money is rial; ratios are fractions. <see cref="WorstCase"/> is the engine's
/// maximum net loss per baseline (the zero-price loss for a partial hedge); the main body shows it only for full cover.
/// <see cref="Scenarios"/> and <see cref="Payoff"/> are filled for the main plan, the strongest result and the alternatives.
/// <see cref="Reasons"/> (this plan's own failed gates with figures) and <see cref="CashBreakdown"/> come with change
/// «hedge-answer-clarity»; saved answers before it have neither. Change «hedge-cost-and-wording»: <see cref="Verdict"/> judges
/// protection only; <see cref="CostLevel"/> (<c>reasonable</c>/<c>high</c>), <see cref="FairPremiumRatio"/> (asks ÷ reference
/// value at <see cref="HistoricalVolatility"/>), <see cref="UpsideBreakevenRial"/>/<see cref="UpsideBreakevenRise"/> and
/// <see cref="PriceLocked"/> are null in answers saved before it.
/// </summary>
public sealed record OptionHedgePlanView(
    string Kind,
    string? Baseline,
    int? SamplePercent,
    string Status,
    string Verdict,
    IReadOnlyList<string> Shortfalls,
    IReadOnlyList<OptionHedgeLegView> Legs,
    long CoveredShares,
    decimal Coverage,
    decimal CashRial,
    decimal CostIfUnchangedRial,
    decimal CostIfUnchangedRatio,
    decimal AnnualCostRatio,
    decimal FloorPerShareRial,
    decimal FloorRatio,
    decimal? BreakevenDrop,
    decimal StressReduction,
    IReadOnlyList<OptionHedgeOutcomeView> WorstCase,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<OptionHedgeDropView>? Scenarios = null,
    IReadOnlyList<OptionHedgePayoffPoint>? Payoff = null,
    IReadOnlyList<OptionHedgeShortfallView>? Reasons = null,
    OptionHedgeCashBreakdownView? CashBreakdown = null,
    string? CostLevel = null,
    decimal? FairPremiumRatio = null,
    decimal? HistoricalVolatility = null,
    decimal? UpsideBreakevenRial = null,
    decimal? UpsideBreakevenRise = null,
    bool? PriceLocked = null,
    decimal? ExerciseFloorRial = null,
    decimal? TimeValueRial = null,
    decimal? ImpliedVolatility = null);

/// <summary>At expiry after a drop: P&amp;L in rial without and with the hedge, and the share of the loss removed.</summary>
public sealed record OptionHedgeDropView(decimal Drop, decimal PriceRial, decimal UnhedgedProfitLossRial, decimal HedgedProfitLossRial, decimal Reduction);

/// <summary>One point of the payoff chart at expiry (D7): share price and P&amp;L in rial against today's value.</summary>
public sealed record OptionHedgePayoffPoint(decimal PriceRial, decimal UnhedgedProfitLossRial, decimal HedgedProfitLossRial);

/// <summary>D5: with an entry price, capital preservation and today's profit, answered separately.</summary>
public sealed record OptionHedgeEntryInsight(
    OptionHedgeCapitalView Capital,
    OptionHedgeProfitView? Profit);

/// <summary>
/// Keeping the capital at the entry price. <see cref="Possible"/>: zero loss on the entry baseline (null when not
/// determined); <see cref="ByMainPlan"/>: the main plan alone keeps it; <see cref="Plan"/>: the cheapest such hedge;
/// <see cref="MinimumLossRial"/>: when impossible, the smallest worst-case loss under the entry price (null unless the
/// maximum protection covers the whole holding, AC-1).
/// </summary>
public sealed record OptionHedgeCapitalView(bool? Possible, bool ByMainPlan, OptionHedgePlanView? Plan, decimal? MinimumLossRial);

/// <summary>
/// Today's unrealised profit Q·(S − E), only when S &gt; E. <see cref="KeptByMainPlan"/>: the share the main plan keeps in
/// the worst case (null unless
/// the main plan covers the whole holding, AC-1); <see cref="FullPossible"/>: keeping all of it (zero loss on today's price); <see cref="Plan"/>: its hedge.
/// </summary>
public sealed record OptionHedgeProfitView(decimal ProfitRial, decimal? KeptByMainPlan, bool? FullPossible, OptionHedgePlanView? Plan);

public sealed record OptionHedgeMetrics(int Items, int Expiries, long NodesUsed, bool GuardFired, long DurationMilliseconds);

/// <summary>Verdict codes of <see cref="OptionHedgeInsight"/> and <see cref="OptionHedgeExpiryInsight"/>.</summary>
public static class OptionHedgeInsightCodes
{
    /// <summary>Change «hedge-cost-and-wording» D1: <see cref="OptionHedgePlanView.CostLevel"/> codes.</summary>
    public const string CostReasonable = "reasonable";
    public const string CostHigh = "high";

    /// <summary>Change «hedge-profiles-and-explainability» OQ-619.</summary>
    public const string CostVeryHigh = "very_high";

    public const string Effective = "effective";
    public const string Limited = "limited";
    public const string NotEffective = "not_effective";
    public const string None = "none";
}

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

    /// <summary>BUG-143: the puts' only offers are above the strike («قیمت عرضهٔ غیرعادی»), so nothing can be bought.</summary>
    public const string EmptinessOnlyImplausibleAsks = "only_implausible_asks";

    /// <summary>BUG-143: row state of a put whose every ask is above the strike.</summary>
    public const string RowImplausibleAsk = "implausible_ask";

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
