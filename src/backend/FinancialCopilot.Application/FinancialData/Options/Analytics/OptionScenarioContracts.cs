using System.Text.Json.Serialization;
using FinancialCopilot.Domain.Financial.Options.Analytics;

namespace FinancialCopilot.Application.FinancialData.Options.Analytics;

// ── Payload (Feature 171): persisted with the message inside OptionAnalytics version 2 ──

/// <summary>One grid node, rounded: changes and shifts as fractions and points, prices in rial, P&amp;L whole rial.</summary>
public sealed record OptionScenarioNodeView(
    decimal Move,
    int DayOffset,
    decimal VolatilityShift,
    decimal UnderlyingPrice,
    decimal OptionValue,
    decimal ProfitLoss,
    bool Exercised);

/// <summary>The minimum number of trading days an underlying change needs under the daily price band.</summary>
public sealed record OptionScenarioReachView(decimal Move, int TradingDays);

/// <summary>The P&amp;L grid of one option position and its summary figures (Feature 171, requirements 3–8).</summary>
/// <param name="Stance"><c>long</c>, <c>short</c> or <c>covered</c>.</param>
/// <param name="Position"><c>long_call</c>, <c>short_call</c>, <c>long_put</c>, <c>short_put</c> or <c>covered_call</c>.</param>
/// <param name="EntryPriceSource"><c>user</c> or <c>market_basis</c>.</param>
/// <param name="MarketBasisKind">Feature 170's basis of the contract (<c>mid</c>, <c>last_trade</c>, <c>none</c>).</param>
/// <param name="VolatilitySource"><c>implied_at_basis</c>, <c>historical</c> or <c>not_needed</c> (only expiry is valued).</param>
/// <param name="ValuationDates">The calendar date of each day offset.</param>
/// <param name="RequestedMoves">The changes the question asked for (fractions), on the grid; empty for the defaults.</param>
/// <param name="RequestedDays">The day counts the question asked for; empty for the defaults.</param>
/// <param name="RequestedVolatilityShifts">The shifts the question asked for (points); empty for the defaults.</param>
/// <param name="DaysToReachMissing"><c>band_unknown</c> when no band is stored; null otherwise.</param>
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
    OptionAnalyticsInputs Inputs);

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
