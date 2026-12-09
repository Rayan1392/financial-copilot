using System.Text.Json.Serialization;
using FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;
using FinancialCopilot.Domain.Financial.Options.Analytics;

namespace FinancialCopilot.Application.FinancialData.Options.Analytics;

/// <summary>
/// Switches of the option analytics answers (Feature 170). Both off by default; each hides its chat capability
/// and its API routes while off. Fees and the fallback rate come from <see cref="OptionAnswersOptions"/>.
/// </summary>
public sealed class OptionAnalyticsOptions
{
    public const string SectionName = "OptionAnalytics";

    /// <summary>«تحلیل ضمخا۹۰۲۱»: one contract's figures, and the chain analytics route.</summary>
    public bool ContractAnalysisEnabled { get; init; }

    /// <summary>«نوسان ضمنی و تاریخی اخابر»: HV 30/60/90 and ATM IV per expiry of an underlying.</summary>
    public bool VolatilityEnabled { get; init; }

    /// <summary>«اگر اخابر ۱۰٪ بالا برود ضمخا۹۰۲۱ چقدر سود می‌دهد؟»: the scenario grid of a position (Feature 171).</summary>
    public bool ScenarioEnabled { get; init; }

    /// <summary>
    /// «اختیار خریدهای اخابر با اسپرد کمتر از ۵٪ و دلتای بالای ۰٫۵»: the screener (Feature 172), its chat capability and
    /// its API route. Needs the daily snapshot job (<c>TsetmcPolling:OptionAnalyticsSnapshotEnabled</c>).
    /// </summary>
    public bool ScreenEnabled { get; init; }

    /// <summary>
    /// Lets a model propose the filters of a screen question the deterministic rules could not read. The proposal is
    /// checked against the filter catalogue before anything runs, and no figure comes from the model. Off by default
    /// and separate from <see cref="ScreenEnabled"/>, because it adds a model call to such questions.
    /// </summary>
    public bool ScreenModelFiltersEnabled { get; init; }

    /// <summary>
    /// «پوشش ریسک اخابر»: the protective put hedge optimizer (Feature 188 part B), its chat capability, its API route and
    /// the «پوشش ریسک X» symbol menu. Off by default; computation limits are under <c>OptionHedge</c>.
    /// </summary>
    public bool HedgeEnabled { get; init; }
}

/// <summary>Stored trading state of instruments (Feature 169 sync), read by the option analytics.</summary>
public interface IInstrumentTradingStateReader
{
    /// <summary>
    /// Status and band of each instrument on <paramref name="tradingDate"/>. An instrument without a stored row is
    /// absent from the result (status unknown).
    /// </summary>
    Task<IReadOnlyDictionary<Guid, InstrumentStateOnDate>> GetOnDateAsync(
        IReadOnlyCollection<Guid> instrumentIds, DateOnly tradingDate, CancellationToken cancellationToken);

    /// <summary>Stored price bands of one instrument between two dates (inclusive); days without a band are absent.</summary>
    Task<IReadOnlyDictionary<DateOnly, DailyPriceBand>> GetBandsAsync(
        Guid instrumentId, DateOnly from, DateOnly to, CancellationToken cancellationToken);
}

// ── Payload: persisted with the message and returned by the API ──────────────

[JsonConverter(typeof(JsonStringEnumConverter<OptionAnalyticsKind>))]
public enum OptionAnalyticsKind
{
    ContractAnalysis,
    Volatility,

    /// <summary>The P&amp;L grid of one option position (Feature 171).</summary>
    Scenario,

    /// <summary>Contracts filtered and ordered across underlyings (Feature 172).</summary>
    Screen,

    /// <summary>The underlyings that have listed options, with their counts (Feature 188 part A). Free.</summary>
    Underlyings,

    /// <summary>The protective put hedge optimizer's results for one holding (Feature 188 part B).</summary>
    Hedge,

    /// <summary>Contract selection and sizing over one underlying's chain (Feature 196 S2).</summary>
    Selection
}

/// <summary>
/// The structured option analytics answer (Feature 170). Persisted with the message and replayed from history, so
/// this JSON is a compatibility contract: bump <see cref="Version"/> and add only optional members. Codes (reasons,
/// flags, labels) are snake_case names from <see cref="OptionAnalyticsCodes"/>; the clients own the Persian text.
/// </summary>
/// <remarks>
/// Version 2 (Feature 171) adds the optional <see cref="Scenario"/>; version 3 (change 171
/// <c>scenario-direct-answer-and-feasibility</c>) adds optional scenario members (feasibility, percent, threshold,
/// headline, curves); version 4 (Feature 172) adds the optional <see cref="Screen"/> and the optional implied
/// volatility history of <see cref="OptionVolatilityAnalysis"/>; version 5 (change 168 <c>option-answer-refresh</c>) adds
/// the optional asked target prices of <see cref="OptionScenarioAnalysis"/>; version 6 (Feature 188 part A) adds the optional
/// <see cref="Underlyings"/>; version 7 (Feature 188 part B) adds the optional <see cref="Hedge"/>; version 8 (Feature 196 S2) adds the optional
/// <see cref="Selection"/>. Older payloads still read.
/// </remarks>
public sealed record OptionAnalytics(
    int Version,
    OptionAnalyticsKind Kind,
    OptionContractAnalysis? Contract = null,
    OptionVolatilityAnalysis? Volatility = null,
    OptionScenarioAnalysis? Scenario = null,
    OptionScreenAnalysis? Screen = null,
    OptionUnderlyingsAnalysis? Underlyings = null,
    FinancialCopilot.Application.FinancialData.Options.Hedging.OptionHedgeAnalysis? Hedge = null,
    FinancialCopilot.Application.FinancialData.Options.Selection.OptionSelectionAnalysis? Selection = null)
{
    public const int CurrentVersion = 8;

    /// <summary>An answer is charged only when it carries figures (OQ-196).</summary>
    public bool HasFigures() => Kind switch
    {
        OptionAnalyticsKind.ContractAnalysis => Contract is not null,
        OptionAnalyticsKind.Volatility => Volatility is not null &&
            (Volatility.HistoricalVolatility.Any(window => window.Volatility is not null) ||
             Volatility.AtTheMoney.Any(row => row.ImpliedVolatility.Value is not null)),
        OptionAnalyticsKind.Scenario => Scenario is { Nodes.Count: > 0 },
        OptionAnalyticsKind.Screen => Screen is { Rows.Count: > 0 },
        OptionAnalyticsKind.Underlyings => Underlyings is { Rows.Count: > 0 },
        // Feature 188 B.4.7: only a maximum-protection hedge with contracts, Optimal or WithinGap, is charged.
        OptionAnalyticsKind.Hedge => Hedge is { IsChargeable: true },
        // Feature 196 §10: a selection answer with at least one compared contract.
        OptionAnalyticsKind.Selection => Selection is { HasComparedContracts: true },
        _ => false
    };
}

/// <summary>A figure, or the code of the reason it has none (never a zero in its place).</summary>
/// <param name="Missing">Snake_case reason (for example <c>no_risk_free_rate</c>); null when there is a value.</param>
/// <param name="SolverFailure">The implied volatility solver's reason (for example <c>below_intrinsic</c>).</param>
public sealed record OptionFigure(decimal? Value, string? Missing = null, string? SolverFailure = null);

/// <param name="Kind"><c>mid</c>, <c>last_trade</c> or <c>none</c>.</param>
/// <param name="Book"><c>two_sided</c>, <c>one_sided</c>, <c>empty</c> or <c>not_current</c>.</param>
public sealed record OptionPriceBasisView(
    string Kind,
    decimal? Price,
    string Book,
    decimal? Bid,
    decimal? Ask,
    decimal? RelativeSpread,
    bool TradedOnTradingDate);

/// <summary>Greeks in display units: Θ per calendar day, ν per volatility point, ρ per rate point.</summary>
public sealed record OptionGreeksValues(decimal Delta, decimal Gamma, decimal ThetaPerDay, decimal VegaPerPoint, decimal RhoPerPoint);

/// <param name="VolatilitySource"><c>implied_at_basis</c> or <c>historical</c>.</param>
public sealed record OptionGreeksView(
    OptionGreeksValues PerShare,
    OptionGreeksValues PerContract,
    OptionGreeksValues Position,
    decimal Volatility,
    string VolatilitySource);

/// <param name="Missing">Snake_case HV flag (for example <c>insufficient_history</c>); null with a figure.</param>
/// <param name="LimitHitShare">Share of limit-hit days over the days with a stored band; null when none is stored.</param>
/// <param name="LimitHitNote">The share is above 20%: HV is likely biased low.</param>
public sealed record OptionHistoricalVolatilityView(
    int WindowReturns,
    decimal? Volatility,
    int ReturnsUsed,
    string? Missing,
    decimal? LimitHitShare,
    int DaysWithBand,
    bool LimitHitNote,
    int AdjustmentDays,
    bool ProvisionalAdjustment);

/// <summary>What every answer was computed from (requirement 5).</summary>
/// <param name="RiskFreeEffectiveFrom">Effective date of the governed rate; null when the configured fallback rate was used.</param>
/// <param name="ModelVolatilityWindow">HV window the theoretical value used (90, else the longest complete one).</param>
public sealed record OptionAnalyticsInputs(
    decimal? RiskFreeAnnualRate,
    DateOnly? RiskFreeEffectiveFrom,
    int? ModelVolatilityWindow,
    decimal? ModelVolatility,
    string Model,
    int ModelVersion,
    OptionFeeRates Fees,
    OptionUnderlyingClass UnderlyingClass,
    DateTimeOffset? OrderBookObservedAt);

/// <summary>Every figure of one contract (Feature 170 requirement 2), rounded once here.</summary>
/// <param name="PriceSource"><c>market_basis</c> or <c>theoretical</c>: the price of break-even, leverages and position value.</param>
/// <param name="Moneyness"><c>in_the_money</c>, <c>at_the_money</c> or <c>out_of_the_money</c>.</param>
/// <param name="Flags">Snake_case data-quality flags, in a fixed order.</param>
public sealed record OptionContractAnalysis(
    string ContractSymbol,
    string UnderlyingSymbol,
    OptionSide Side,
    decimal StrikePrice,
    DateOnly ExpiryDate,
    int DaysToExpiry,
    int ContractSize,
    decimal UnderlyingPrice,
    DateOnly UnderlyingTradingDate,
    DateTimeOffset UnderlyingObservedAt,
    OptionPriceBasisView PriceBasis,
    OptionFigure TheoreticalValue,
    OptionFigure DifferenceFromMarket,
    OptionFigure ImpliedVolatility,
    OptionFigure ImpliedVolatilityAtBid,
    OptionFigure ImpliedVolatilityAtAsk,
    OptionGreeksView? Greeks,
    string? GreeksMissing,
    decimal IntrinsicValue,
    OptionFigure TimeValueAtMarket,
    OptionFigure TimeValueAtTheoretical,
    string? PriceSource,
    OptionFigure BreakEven,
    OptionFigure BreakEvenDistance,
    OptionFigure SimpleLeverage,
    OptionFigure EffectiveLeverage,
    decimal MoneynessRatio,
    string Moneyness,
    int Quantity,
    OptionFigure PositionValue,
    IReadOnlyList<OptionHistoricalVolatilityView> HistoricalVolatility,
    IReadOnlyList<string> Flags,
    OptionAnalyticsInputs Inputs);

/// <summary>ATM implied volatility of one expiry and side: the contract whose strike is nearest the price.</summary>
public sealed record OptionAtTheMoneyVolatility(
    DateOnly ExpiryDate,
    int DaysToExpiry,
    OptionSide Side,
    string ContractSymbol,
    decimal StrikePrice,
    string BasisKind,
    OptionFigure ImpliedVolatility,
    IReadOnlyList<string> Flags);

/// <summary>
/// The implied volatility of an underlying against its own past, for calls or for puts (Feature 172; OQ-212,
/// OQ-221). The value of a day is the implied volatility of one contract of the daily snapshot: the nearest expiry at
/// least 14 days away, the strike nearest the price and within 10% of it.
/// </summary>
/// <param name="Latest">The most recent value of the window, with its date and contract; null when there is none.</param>
/// <param name="Rank">(latest − min) ÷ (max − min), 0–1; missing: <c>insufficient_history</c>, <c>flat_range</c> or <c>no_history</c>.</param>
/// <param name="Percentile">Share of the window values strictly below the latest, 0–1; missing as for the rank.</param>
/// <param name="Observations">Days of the window that have a value.</param>
/// <param name="BackfilledObservations">Of those, the days computed later from closing prices.</param>
/// <param name="BackfilledThrough">Latest date whose value is computed from closing prices; null when none is.</param>
public sealed record OptionImpliedVolatilityHistoryView(
    OptionSide Side,
    decimal? Latest,
    DateOnly? LatestDate,
    string? LatestContractSymbol,
    decimal? Minimum,
    decimal? Maximum,
    OptionFigure Rank,
    OptionFigure Percentile,
    int Observations,
    int MinimumObservations,
    int WindowTradingDays,
    DateOnly? WindowFrom,
    DateOnly? WindowTo,
    int BackfilledObservations,
    DateOnly? BackfilledThrough);

/// <summary>Volatility of one underlying (Feature 170 requirement 3).</summary>
/// <param name="Flags">Underlying-level flags (halt, unknown status, band limit, HV window incomplete).</param>
/// <param name="ImpliedVolatilityHistory">
/// Feature 172: calls first, then puts; null while the underlying has no daily snapshot (and in payloads before version 4).
/// </param>
public sealed record OptionVolatilityAnalysis(
    string UnderlyingSymbol,
    decimal UnderlyingPrice,
    DateOnly UnderlyingTradingDate,
    DateTimeOffset UnderlyingObservedAt,
    IReadOnlyList<OptionHistoricalVolatilityView> HistoricalVolatility,
    IReadOnlyList<OptionAtTheMoneyVolatility> AtTheMoney,
    IReadOnlyList<string> Flags,
    OptionAnalyticsInputs Inputs,
    IReadOnlyList<OptionImpliedVolatilityHistoryView>? ImpliedVolatilityHistory = null);

/// <summary>Analytics rows of one chain (one expiry and side); API only.</summary>
/// <remarks>Its own contract version (<see cref="CurrentVersion"/>), independent of the chat payload's.</remarks>
public sealed record OptionChainAnalysis(
    int Version,
    string UnderlyingSymbol,
    DateOnly ExpiryDate,
    OptionSide Side,
    IReadOnlyList<DateOnly> AvailableExpiryDates,
    IReadOnlyList<OptionContractAnalysis> Rows)
{
    public const int CurrentVersion = 1;
}

// ── Use cases ────────────────────────────────────────────────────────────────

public enum OptionAnalyticsFailure
{
    None,

    /// <summary>The symbol is not an unexpired listed option contract.</summary>
    UnknownContract,

    /// <summary>The underlying is unknown or has no unexpired listed option.</summary>
    NoOptionContracts,

    /// <summary>The requested expiry is not listed; the listed ones are returned.</summary>
    ExpiryNotListed,

    NoUnderlyingPrice,

    /// <summary>The contract expired before the underlying's trading date.</summary>
    ContractExpired
}

public sealed record OptionContractAnalysisQuery(string ContractSymbol, int Quantity = 1);

public sealed record OptionChainAnalysisQuery(string UnderlyingSymbol, DateOnly? ExpiryDate, OptionSide Side);

public sealed record OptionContractAnalysisOutcome(OptionContractAnalysis? Analysis, OptionAnalyticsFailure Failure);

public sealed record OptionChainAnalysisOutcome(
    OptionChainAnalysis? Analysis, OptionAnalyticsFailure Failure, IReadOnlyList<DateOnly> ListedExpiryDates);

public sealed record OptionVolatilityOutcome(OptionVolatilityAnalysis? Analysis, OptionAnalyticsFailure Failure);

public interface IOptionContractAnalyticsUseCase
{
    Task<OptionContractAnalysisOutcome> ExecuteAsync(OptionContractAnalysisQuery query, CancellationToken cancellationToken);
}

public interface IOptionChainAnalyticsUseCase
{
    Task<OptionChainAnalysisOutcome> ExecuteAsync(OptionChainAnalysisQuery query, CancellationToken cancellationToken);
}

public interface IUnderlyingVolatilityUseCase
{
    Task<OptionVolatilityOutcome> ExecuteAsync(string underlyingSymbol, CancellationToken cancellationToken);
}
