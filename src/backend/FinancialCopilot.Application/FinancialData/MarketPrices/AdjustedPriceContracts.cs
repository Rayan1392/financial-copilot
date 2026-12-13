using FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;

namespace FinancialCopilot.Application.FinancialData.MarketPrices;

/// <summary>
/// Shared adjusted daily prices (Feature 169, design 5.6): raw stored closes adjusted backward as of a
/// date with the evaluated provider events. Every consumer (option HV, reports, backtests) reads prices
/// through this service so there is one adjustment rule.
/// </summary>
public interface IAdjustedPriceService
{
    Task<AdjustedPriceResult> GetDailySeriesAsync(AdjustedPriceRequest request, CancellationToken cancellationToken);
}

/// <param name="Symbol">Trading symbol (Persian letter forms are normalized); used when <paramref name="InsCode"/> is null.</param>
/// <param name="InsCode">Provider instrument code; takes precedence over the symbol.</param>
/// <param name="AsOf">No data or event after this day is used.</param>
/// <param name="TradingDays">Newest stored trading days on or before <paramref name="AsOf"/>, 1 to <see cref="AdjustedPriceService.MaxTradingDays"/>.</param>
public sealed record AdjustedPriceRequest(string? Symbol, long? InsCode, DateOnly AsOf, int TradingDays);

public enum AdjustedPriceFailure
{
    None,
    UnknownInstrument,
    NoPriceHistory
}

public sealed record AdjustedPriceResult(
    AdjustedPriceFailure Failure,
    long? InsCode,
    string? Symbol,
    AdjustedPriceSeries? Series);

/// <summary>An instrument found by symbol, identified by its provider code.</summary>
public sealed record PriceInstrument(long InsCode, string Symbol);

/// <summary>Raw stored daily prices, provider-agnostic (every catalog row of an instrument code).</summary>
public interface IRawDailyPriceReader
{
    Task<PriceInstrument?> FindBySymbolAsync(string symbol, CancellationToken cancellationToken);

    /// <summary>The newest <paramref name="tradingDays"/> stored days on or before <paramref name="asOf"/>, oldest first.</summary>
    Task<IReadOnlyList<DailyPricePoint>> GetDailyPricesAsync(
        long insCode, DateOnly asOf, int tradingDays, CancellationToken cancellationToken);
}

/// <summary>Evaluated adjustment events of an instrument.</summary>
public interface IPriceAdjustmentEventStore
{
    /// <summary>Applied events with an ex-date on or before <paramref name="asOf"/>; exact cross-flow duplicates once.</summary>
    Task<IReadOnlyList<AppliedPriceAdjustment>> GetAppliedAsync(
        long insCode, DateOnly asOf, CancellationToken cancellationToken);
}

public sealed class AdjustedPriceService(
    IRawDailyPriceReader prices,
    IPriceAdjustmentEventStore events) : IAdjustedPriceService
{
    /// <summary>
    /// Upper bound of one request. Feature 169 design 5.6 used about three years; Feature 199 B6 raised it to cover the
    /// approved history depth from 1395 (OQ-476, about 2,450 trading days to date) with room for the coming years.
    /// </summary>
    public const int MaxTradingDays = 3000;

    public async Task<AdjustedPriceResult> GetDailySeriesAsync(
        AdjustedPriceRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentOutOfRangeException.ThrowIfLessThan(request.TradingDays, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(request.TradingDays, MaxTradingDays);

        var instrument = request.InsCode is { } code
            ? new PriceInstrument(code, request.Symbol ?? string.Empty)
            : string.IsNullOrWhiteSpace(request.Symbol)
                ? null
                : await prices.FindBySymbolAsync(request.Symbol, cancellationToken);
        if (instrument is null)
            return new AdjustedPriceResult(AdjustedPriceFailure.UnknownInstrument, request.InsCode, request.Symbol, null);

        var raw = await prices.GetDailyPricesAsync(instrument.InsCode, request.AsOf, request.TradingDays, cancellationToken);
        if (raw.Count == 0)
            return new AdjustedPriceResult(AdjustedPriceFailure.NoPriceHistory, instrument.InsCode, instrument.Symbol, null);

        var applied = await events.GetAppliedAsync(instrument.InsCode, request.AsOf, cancellationToken);
        return new AdjustedPriceResult(
            AdjustedPriceFailure.None,
            instrument.InsCode,
            instrument.Symbol,
            BackwardAdjustment.Adjust(raw, applied, request.AsOf));
    }
}

/// <summary>
/// Evaluates every stored adjustment event against the stored trades (boundary rule, chains, conflicts,
/// verification, factor bounds) and stores status and ex-date. Idempotent; run after each sync.
/// </summary>
public interface IPriceAdjustmentEvaluator
{
    Task<PriceAdjustmentEvaluationResult> EvaluateAsync(CancellationToken cancellationToken);
}

/// <param name="RowsEvaluated">Stored rows with positive prices that are neither superseded nor missing.</param>
/// <param name="RowsChanged">Rows whose status, ex-date or note changed.</param>
/// <param name="StatusCounts">Rows per status after the run, over all stored rows.</param>
public sealed record PriceAdjustmentEvaluationResult(
    int InstrumentsEvaluated,
    int RowsEvaluated,
    int RowsChanged,
    IReadOnlyDictionary<string, int> StatusCounts,
    TimeSpan Duration);

/// <summary>Read side of stored events for administrators.</summary>
public interface IPriceAdjustmentEventQueries
{
    Task<PriceAdjustmentEventList> ListAsync(PriceAdjustmentEventQuery query, CancellationToken cancellationToken);
}

/// <param name="Status">One status, or null for every status except superseded.</param>
/// <param name="InsCode">One instrument, or null.</param>
/// <param name="Limit">1 to <see cref="MaxLimit"/>, newest source date first.</param>
public sealed record PriceAdjustmentEventQuery(PriceAdjustmentEventStatus? Status, long? InsCode, int Limit)
{
    public const int MaxLimit = 500;
}

public sealed record PriceAdjustmentEventList(
    IReadOnlyDictionary<string, int> StatusCounts,
    int Matching,
    IReadOnlyList<PriceAdjustmentEventView> Events);

public sealed record PriceAdjustmentEventView(
    Guid Id,
    short Flow,
    long InsCode,
    string? Symbol,
    DateOnly SourceDate,
    int GroupOrdinal,
    DateOnly? ExDate,
    decimal UnadjustedPrice,
    decimal AdjustedPrice,
    decimal? Factor,
    string Status,
    int Revision,
    string? VerificationNote,
    DateTimeOffset LastSeenAt);
