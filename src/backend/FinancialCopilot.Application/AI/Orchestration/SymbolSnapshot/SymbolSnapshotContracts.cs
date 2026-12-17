using System.Text.Json.Serialization;
using FinancialCopilot.Application.FinancialData.Technical.Overview;
using FinancialCopilot.Application.FinancialData.ValuationGauges;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>Feature 156: the default card shown when a message is only an eligible ticker.</summary>
public sealed class SymbolSnapshotOptions
{
    public const string SectionName = "SymbolSnapshot";

    public bool Enabled { get; set; }
    public int SectionTimeoutMilliseconds { get; set; } = 2000;
    public int TurnBudgetMilliseconds { get; set; } = 4000;

    /// <summary>Feature 212: two or three bare tickers get the comparison card. Needs <see cref="Enabled"/> too.</summary>
    public bool ComparisonEnabled { get; set; } = true;
}

public static class SymbolSnapshotCapability
{
    public const string Code = "symbol_snapshot";
}

public sealed record EligibleSymbol(
    string Symbol, string CompanyName, string? MarketName, string? GroupName, Guid? CompanyId = null);

/// <summary>
/// Change «market-value»: the share count of the company's main instrument (TSETMC market watch, Feature 177), or null
/// when there is no single positive count. Never throws for missing data; a failed read returns null.
/// </summary>
public interface ISymbolShareCountReader
{
    Task<decimal?> FindAsync(Guid companyId, CancellationToken cancellationToken);
}

public interface IEligibleSymbolResolver
{
    /// <summary>
    /// Finds the eligible company with this compact key. Returns null when no company or more than one company
    /// has the key, and when the lookup fails, so that a bare-ticker turn falls back to the normal flow.
    /// </summary>
    Task<EligibleSymbol?> ResolveAsync(string compactKey, CancellationToken cancellationToken);
}

public interface ISymbolSnapshotUseCase
{
    Task<SymbolSnapshotResult?> ExecuteAsync(string symbol, string correlationId, CancellationToken cancellationToken);
}

public interface ISymbolSnapshotSectionObserver
{
    void Record(string correlationId, string section, SymbolSnapshotSectionStatus status, TimeSpan elapsed, Exception? failure);
}

/// <summary>Stored in persisted conversation JSON, so it is written by name.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SymbolSnapshotSectionStatus>))]
public enum SymbolSnapshotSectionStatus
{
    Available,
    NoData,
    Unavailable,
    UnavailableForProvider
}

public sealed record SymbolSnapshotPrice(
    SymbolSnapshotSectionStatus Status,
    string? NoticeFa,
    decimal? LatestPrice = null,
    decimal? DailyChangePercent = null,
    string? TradingDateJalali = null,
    decimal? MarketValueRials = null)
{
    /// <summary>Change «market-value»: rial ÷ 10 (toman) ÷ 10⁹, rounded to whole billions.</summary>
    [JsonIgnore]
    public decimal? MarketValueBillionToman =>
        MarketValueRials is { } rials ? Math.Round(rials / 10_000_000_000m, 0, MidpointRounding.AwayFromZero) : null;
}

public sealed record SymbolSnapshotMonthlySales(
    SymbolSnapshotSectionStatus Status,
    string? NoticeFa,
    string? PeriodLabelFa = null,
    string? UnitLabelFa = null,
    decimal? SalesAmount = null,
    decimal? MonthOverMonthPercent = null,
    decimal? YearOverYearPercent = null);

/// <param name="ItemId">
/// Feature 212: the statement item (143 net profit, 160 EPS, …), so the comparison card can pick rows by meaning.
/// Null on rows stored before it.
/// </param>
public sealed record SymbolSnapshotQuarterlyRow(
    string LabelFa,
    string UnitLabelFa,
    decimal? Value,
    decimal? YearOverYearPercent,
    int? ItemId = null);

public sealed record SymbolSnapshotQuarterlyReport(
    SymbolSnapshotSectionStatus Status,
    string? NoticeFa,
    string? PeriodLabelFa = null,
    bool? IsAudited = null,
    IReadOnlyList<SymbolSnapshotQuarterlyRow>? Rows = null);

/// <summary>
/// Change «symbol-card-enrich»: the three daily technical gauges of the newest stored snapshot (Feature 199), the same
/// values the full technical card shows for that day. Only an Available section is shown; the card never charges for it.
/// </summary>
/// <param name="TradingDateJalali">The evaluated daily bar, for example 1405/09/25.</param>
public sealed record SymbolSnapshotTechnical(
    SymbolSnapshotSectionStatus Status,
    string? TradingDateJalali = null,
    TechnicalOverviewGauge? Summary = null,
    TechnicalOverviewGauge? Oscillators = null,
    TechnicalOverviewGauge? MovingAverages = null);

/// <summary>
/// Change «card-v2»: one ratio of the valuation section (P/E or P/S): today's value and its distance to the company's
/// own historical average, from the same stored gauge snapshot the gauge card reads. Values are invariant strings.
/// </summary>
public sealed record SymbolSnapshotRatio(
    string Current,
    string? DistanceToAveragePercent = null,
    ValuationRatioPosition? Position = null);

/// <summary>Change «card-v2»: the equilibrium price range in rials and where the market price sits in it.</summary>
public sealed record SymbolSnapshotEquilibrium(
    string Lower,
    string Midpoint,
    string Upper,
    ValuationEquilibriumPosition? Position = null);

/// <summary>
/// Change «card-v2» (owner, 2026-12-16): P/E, P/S and the equilibrium range, read in one gauge read. Available when at
/// least one of them is there; a missing one is null and its line is hidden. Not part of HasData/IsComplete.
/// </summary>
public sealed record SymbolSnapshotValuation(
    SymbolSnapshotSectionStatus Status,
    SymbolSnapshotRatio? Pe = null,
    SymbolSnapshotRatio? Ps = null,
    SymbolSnapshotEquilibrium? Equilibrium = null);

public sealed record SymbolSnapshotResult(
    string Symbol,
    string CompanyName,
    string? MarketName,
    string? GroupName,
    string IntroFa,
    SymbolSnapshotPrice Price,
    SymbolSnapshotMonthlySales MonthlySales,
    SymbolSnapshotQuarterlyReport QuarterlyReport,
    // Change «symbol-card-enrich»: optional, so answers stored before it still read; not part of HasData/IsComplete.
    SymbolSnapshotTechnical? Technical = null,
    // Change «card-v2»: optional for the same reason.
    SymbolSnapshotValuation? Valuation = null)
{
    public bool HasData() =>
        Price.Status == SymbolSnapshotSectionStatus.Available ||
        MonthlySales.Status == SymbolSnapshotSectionStatus.Available ||
        QuarterlyReport.Status == SymbolSnapshotSectionStatus.Available;

    /// <summary>A section the active data source cannot provide does not make the answer partial.</summary>
    public bool IsComplete() =>
        IsComplete(Price.Status) && IsComplete(MonthlySales.Status) && IsComplete(QuarterlyReport.Status);

    private static bool IsComplete(SymbolSnapshotSectionStatus status) =>
        status is SymbolSnapshotSectionStatus.Available or SymbolSnapshotSectionStatus.UnavailableForProvider;
}
