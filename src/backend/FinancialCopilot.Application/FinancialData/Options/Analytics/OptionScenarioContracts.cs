using System.Text.Json.Serialization;
using FinancialCopilot.Domain.Financial.Options.Analytics;

namespace FinancialCopilot.Application.FinancialData.Options.Analytics;

// ── Payload (Feature 171): persisted with the message inside OptionAnalytics version 2 ──

/// <summary>
/// One grid node, rounded: changes and shifts as fractions and points, prices in rial, P&amp;L whole rial rounded down,
/// percent as a fraction rounded down to 0.001 (one decimal of a percent; OQ-216).
/// </summary>
/// <param name="Feasible">Version 3: the daily band lets the share reach this price by this date.</param>
/// <param name="ProfitLossPercent">Version 3: the P&amp;L on the capital basis (<see cref="OptionScenarioCapitalView"/>).</param>
public sealed record OptionScenarioNodeView(
    decimal Move,
    int DayOffset,
    decimal VolatilityShift,
    decimal UnderlyingPrice,
    decimal OptionValue,
    decimal ProfitLoss,
    bool Exercised,
    bool Feasible = true,
    decimal? ProfitLossPercent = null);

/// <summary>
/// The minimum number of trading sessions after today an underlying change needs under the daily price band; 0 when
/// today's band already contains the price.
/// </summary>
public sealed record OptionScenarioReachView(decimal Move, int TradingDays);

/// <summary>Version 3: the prices the daily band lets the share reach by one valuation date (whole rial, inward).</summary>
/// <param name="Sessions">Trading sessions (Saturday to Wednesday) after today up to and including this date.</param>
public sealed record OptionScenarioReachRangeView(int DayOffset, DateOnly Date, int Sessions, decimal Lowest, decimal Highest);

/// <summary>Version 3: the lowest and highest feasible P&amp;L of one volatility shift.</summary>
public sealed record OptionScenarioExtremesView(decimal VolatilityShift, OptionScenarioNodeView Minimum, OptionScenarioNodeView Maximum);

/// <summary>Version 3: the underlying price at expiry beyond which the contract is not exercised.</summary>
/// <param name="Price">Whole rial: a call's threshold rounded down, a put's rounded up.</param>
/// <param name="Move">The threshold as a change from today's price.</param>
/// <param name="Direction"><c>at_or_below</c> (call) or <c>at_or_above</c> (put).</param>
/// <param name="Outcome"><c>full_loss</c> (long), <c>premium_kept</c> (short) or <c>not_exercised</c> (covered call).</param>
public sealed record OptionScenarioThresholdView(decimal Price, decimal Move, string Direction, string Outcome);

/// <summary>Version 3: what percent returns are measured on (OQ-215).</summary>
/// <param name="Basis"><c>total_paid</c>, <c>net_capital</c> or <c>premium_received</c>.</param>
/// <param name="Amount">Rial, whole.</param>
public sealed record OptionScenarioCapitalView(string Basis, decimal Amount);

/// <summary>Version 3: P&amp;L at <see cref="OptionScenarioAnalysis.CurveMoves"/> for one date and volatility shift.</summary>
public sealed record OptionScenarioCurveView(int DayOffset, decimal VolatilityShift, IReadOnlyList<decimal> ProfitLoss);

/// <summary>Version 3: one date of a direct-answer line, at the current volatility.</summary>
public sealed record OptionScenarioHeadlineEntryView(int DayOffset, DateOnly Date, decimal ProfitLoss, decimal ProfitLossPercent, bool Feasible);

/// <summary>
/// Version 3: one direct-answer line (design D5). <c>requested</c>: a change or target price the question asked for,
/// with expiry and every earlier date that is feasible or named; <c>no_change</c>: the result at expiry with no change.
/// </summary>
/// <param name="Kind"><c>requested</c> or <c>no_change</c>.</param>
/// <param name="MinimumSessions">Fewest sessions after today to reach the price; null when the band is unknown.</param>
public sealed record OptionScenarioHeadlineView(
    string Kind,
    decimal Move,
    decimal UnderlyingPrice,
    int? MinimumSessions,
    IReadOnlyList<OptionScenarioHeadlineEntryView> Entries);

/// <summary>The P&amp;L grid of one option position and its summary figures (Feature 171, requirements 3–8).</summary>
/// <param name="Stance"><c>long</c>, <c>short</c> or <c>covered</c>.</param>
/// <param name="Position"><c>long_call</c>, <c>short_call</c>, <c>long_put</c>, <c>short_put</c> or <c>covered_call</c>.</param>
/// <param name="EntryPriceSource"><c>user</c>, <c>ask_fill</c> or <c>bid_fill</c> (version 3: the order book's fill for
/// the quantity, whole rial) or <c>market_basis</c> (Feature 170's basis; version 3 rounds it to whole rial by side).</param>
/// <param name="MarketBasisKind">Feature 170's basis of the contract (<c>mid</c>, <c>last_trade</c>, <c>none</c>).</param>
/// <param name="VolatilitySource"><c>implied_at_basis</c>, <c>historical</c> or <c>not_needed</c> (only expiry is valued).</param>
/// <param name="ValuationDates">The calendar date of each day offset.</param>
/// <param name="RequestedMoves">The changes the question asked for (fractions), on the grid; empty for the defaults.</param>
/// <param name="RequestedDays">The day counts the question asked for; empty for the defaults.</param>
/// <param name="RequestedVolatilityShifts">The shifts the question asked for (points); empty for the defaults.</param>
/// <param name="DaysToReachMissing"><c>band_unknown</c> when no band is stored; null otherwise.</param>
/// <param name="Minimum">The lowest feasible P&amp;L at the current volatility (version 2: of the whole grid).</param>
/// <param name="Maximum">The highest feasible P&amp;L at the current volatility (version 2: of the whole grid).</param>
/// <param name="BandStatus">Version 3: <c>current</c>, <c>earlier_day</c> or <c>unknown</c>.</param>
/// <param name="CurveMoves">Version 3: changes of the dense curves (1% steps, the threshold and break-evens).</param>
/// <param name="RequestedTargetPrices">Version 5: the underlying prices the question asked for («اگر به ۳۰۰۰ برسد»), as asked;
/// <see cref="RequestedMoves"/> holds the changes they were turned into against <see cref="UnderlyingPrice"/>. Null when the
/// question named none, and in payloads before version 5, where only the changes were kept.</param>
public sealed record OptionScenarioAnalysis(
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
    string Stance,
    string Position,
    int Quantity,
    decimal EntryPrice,
    string EntryPriceSource,
    string MarketBasisKind,
    decimal? MarketBasisPrice,
    decimal? ShareEntryPrice,
    decimal Volatility,
    string VolatilitySource,
    IReadOnlyList<decimal> Moves,
    IReadOnlyList<int> DayOffsets,
    IReadOnlyList<DateOnly> ValuationDates,
    IReadOnlyList<decimal> VolatilityShifts,
    IReadOnlyList<decimal> RequestedMoves,
    IReadOnlyList<int> RequestedDays,
    IReadOnlyList<decimal> RequestedVolatilityShifts,
    IReadOnlyList<OptionScenarioNodeView> Nodes,
    IReadOnlyList<decimal> BreakEvens,
    OptionScenarioNodeView Minimum,
    OptionScenarioNodeView Maximum,
    decimal? BandWidth,
    string? DaysToReachMissing,
    IReadOnlyList<OptionScenarioReachView> DaysToReach,
    IReadOnlyList<string> Flags,
    OptionAnalyticsInputs Inputs,
    string? BandStatus = null,
    IReadOnlyList<OptionScenarioReachRangeView>? Reach = null,
    IReadOnlyList<OptionScenarioExtremesView>? Extremes = null,
    OptionScenarioThresholdView? Threshold = null,
    OptionScenarioCapitalView? Capital = null,
    IReadOnlyList<OptionScenarioHeadlineView>? Headline = null,
    IReadOnlyList<decimal>? CurveMoves = null,
    IReadOnlyList<OptionScenarioCurveView>? Curves = null,
    IReadOnlyList<decimal>? RequestedTargetPrices = null);

// ── Use case ─────────────────────────────────────────────────────────────────

/// <summary>A scenario question: the contract, the position and the axes the user asked for (all optional).</summary>
/// <param name="EntryPrice">The premium the user paid or received per share; null → the market price basis.</param>
/// <param name="Moves">Underlying changes as fractions (0.10 = +10%).</param>
/// <param name="TargetPrices">Underlying prices («اگر به ۳۰۰۰ برسد»), turned into changes against the latest price.</param>
/// <param name="Days">Calendar days from today («اگر ۲۰ روز بگذرد»).</param>
/// <param name="VolatilityShifts">Volatility shifts in points (10 = +10 points).</param>
public sealed record OptionScenarioQuery(
    string ContractSymbol,
    OptionStance Stance = OptionStance.Long,
    int Quantity = 1,
    decimal? EntryPrice = null,
    IReadOnlyList<decimal>? Moves = null,
    IReadOnlyList<decimal>? TargetPrices = null,
    IReadOnlyList<int>? Days = null,
    IReadOnlyList<decimal>? VolatilityShifts = null);

[JsonConverter(typeof(JsonStringEnumConverter<OptionScenarioFailure>))]
public enum OptionScenarioFailure
{
    None,
    UnknownContract,
    NoUnderlyingPrice,
    ContractExpired,

    /// <summary>No price was given and the contract has no market price basis: the answer asks for the entry price.</summary>
    NoEntryPrice,

    /// <summary>Neither an implied nor a historical volatility exists for a valuation before expiry.</summary>
    NoVolatility,

    NoRiskFreeRate,

    /// <summary>A covered call was asked for a put contract.</summary>
    PositionNotForContract,

    /// <summary>The axes exceed a cap; <see cref="OptionScenarioOutcome.Rejection"/> names it.</summary>
    AxesRejected
}

public sealed record OptionScenarioOutcome(
    OptionScenarioAnalysis? Analysis,
    OptionScenarioFailure Failure,
    ScenarioAxesRejection Rejection = ScenarioAxesRejection.None);

public interface IOptionScenarioUseCase
{
    Task<OptionScenarioOutcome> ExecuteAsync(OptionScenarioQuery query, CancellationToken cancellationToken);
}
