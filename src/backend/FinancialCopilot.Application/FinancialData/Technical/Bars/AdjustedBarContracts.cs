using FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;

namespace FinancialCopilot.Application.FinancialData.Technical.Bars;

/// <summary>Everything one instrument's adjusted-bar build reads (Feature 199 B5).</summary>
/// <param name="Bars">One raw bar per trading date, oldest first.</param>
/// <param name="StoredBands">Band limits stored since Feature 169, by trading date.</param>
/// <param name="MarketTradingDays">Dates on which the market traded (any index value stored), oldest first.</param>
/// <param name="ShareCountChangedExDates">Ex-dates with a known share-count change; empty until a share-count history exists.</param>
/// <param name="MarketBandPeriods">Band periods applied for the instrument's market (B13); empty → the configured periods.</param>
public sealed record AdjustedBarInputs(
    long InsCode,
    IReadOnlyList<RawDailyBar> Bars,
    IReadOnlyList<AppliedPriceAdjustment> Events,
    IReadOnlyDictionary<DateOnly, DailyPriceBand> StoredBands,
    IReadOnlyList<DateOnly> MarketTradingDays,
    IReadOnlySet<DateOnly> ShareCountChangedExDates,
    decimal? BaseVolume = null,
    IReadOnlyList<PriceBandPeriod>? MarketBandPeriods = null,
    string? Source = null)
{
    /// <summary>Change "index gauges": bars built from stored index values (no open, no volume, factor 1).</summary>
    public const string IndexValuesSource = "index-values";
}

/// <summary>The price-relevant part of a stored bar, compared to decide between appending and a new generation.</summary>
public sealed record StoredBarKey(
    DateOnly TradingDate,
    decimal? Open,
    decimal? High,
    decimal? Low,
    decimal Close,
    decimal? Last,
    decimal? Yesterday,
    long Volume,
    decimal Factor,
    decimal VolumeFactor);

public sealed record StoredBarGeneration(int Generation, string DataVersion, DateOnly AsOf, IReadOnlyList<StoredBarKey> Bars);

/// <summary>Reads the inputs of a build. Implemented over the ingestion tables.</summary>
public interface IAdjustedBarInputs
{
    Task<AdjustedBarInputs> LoadAsync(long insCode, DateOnly asOf, CancellationToken cancellationToken);

    /// <summary>Instrument codes with at least <paramref name="minimumBars"/> stored days, ascending.</summary>
    Task<IReadOnlyList<long>> ListInstrumentCodesAsync(int minimumBars, CancellationToken cancellationToken);
}

/// <summary>
/// Stored adjusted bars by generation. A generation is never edited once superseded; the current one may only grow at
/// its end (new days with identical earlier days).
/// </summary>
public interface IAdjustedBarStore
{
    Task<StoredBarGeneration?> GetCurrentAsync(long insCode, CancellationToken cancellationToken);

    /// <summary>Adds <paramref name="bars"/> to the current generation and moves its as-of date.</summary>
    Task AppendAsync(long insCode, int generation, DateOnly asOf, IReadOnlyList<AdjustedDailyBar> bars, CancellationToken cancellationToken);

    /// <summary>Stores a new current generation and marks the previous one superseded, in one transaction.</summary>
    Task<int> SaveGenerationAsync(long insCode, string dataVersion, DateOnly asOf, string? reason, IReadOnlyList<AdjustedDailyBar> bars, CancellationToken cancellationToken);

    /// <summary>Current bars of an instrument, newest <paramref name="days"/> first-to-last (oldest first).</summary>
    Task<IReadOnlyList<AdjustedDailyBarView>> ReadCurrentAsync(long insCode, int days, CancellationToken cancellationToken);

    Task<AdjustedBarStoreSummary> SummaryAsync(CancellationToken cancellationToken);
}

public sealed record AdjustedDailyBarView(
    DateOnly TradingDate,
    int Generation,
    decimal? Open,
    decimal? High,
    decimal? Low,
    decimal Close,
    decimal? Last,
    long Volume,
    decimal Factor,
    decimal? RawOpen,
    decimal? RawHigh,
    decimal? RawLow,
    decimal RawClose,
    decimal? RawLast,
    long RawVolume,
    string Facts,
    string Defects);

public sealed record AdjustedBarStoreSummary(
    int Instruments,
    long CurrentBars,
    int Generations,
    int SupersededGenerations,
    DateTimeOffset? LastBuiltAt,
    IReadOnlyDictionary<string, long> DefectCounts,
    IReadOnlyDictionary<string, long> FactCounts);

public enum AdjustedBarRefreshOutcome
{
    NoBars,
    Unchanged,
    Appended,
    NewGeneration
}

public sealed record AdjustedBarRefreshResult(long InsCode, AdjustedBarRefreshOutcome Outcome, int Generation, int BarsWritten, string? Reason);

/// <summary>Band history and flag thresholds, from configuration.</summary>
/// <param name="DerivedAdjustments">BUG-158: factors from the base-price chain (<c>TechnicalBars:DerivedAdjustments</c>, default off).</param>
public sealed record AdjustedBarSettings(IReadOnlyList<PriceBandPeriod> BandPeriods, BarFlagSettings Flags, bool DerivedAdjustments = false)
{
    public static readonly AdjustedBarSettings Default = new([], BarFlagSettings.Default);
}
