using FinancialCopilot.Application.FinancialData.ValuationGauges;
using FinancialCopilot.Domain.Financial.Valuation;

namespace FinancialCopilot.Application.FinancialData.GreenValueBuyers;

/// <summary>
/// Feature 184: one vendor ticker as stored by the gauge sync (Feature 148), with the share it stands for. Values are the
/// exact provider strings parsed to decimals; a gauge the vendor does not list for the ticker is null.
/// </summary>
/// <param name="Isin">The ticker's ISIN (the vendor's «enticker»), upper case.</param>
/// <param name="CompanyName">The company of the instrument with that ISIN; null when the catalog has none.</param>
/// <param name="GaugesFetchedAtUtc">The newest fetch time of the ticker's gauge rows.</param>
public sealed record GreenValuationSourceRow(
    string Ticker,
    string Isin,
    string? CompanyName,
    int? PeStatus,
    decimal? PeToday,
    decimal? PeMean,
    int? PsStatus,
    decimal? PsToday,
    decimal? PsMean,
    decimal? EquilibriumMedian,
    DateTimeOffset? GaugesFetchedAtUtc);

/// <summary>Feature 184 requirement 2: the stored gauges of every active vendor ticker matched to one share (read only).</summary>
public interface IGreenValuationSourceReader
{
    /// <returns>
    /// One row per active vendor ticker whose ISIN no other active ticker has; <see cref="GreenValuationSourceSet.Unmatched"/>
    /// counts the active tickers without an ISIN or with an ISIN shared by another ticker.
    /// </returns>
    Task<GreenValuationSourceSet> ReadAsync(CancellationToken cancellationToken);
}

public sealed record GreenValuationSourceSet(IReadOnlyList<GreenValuationSourceRow> Rows, int Unmatched);

/// <summary>Feature 184: today's canonical price of many shares at once, chosen as the equilibrium card chooses it.</summary>
public interface IValuationGaugeBulkQuoteReader
{
    /// <returns>A quote per ISIN that has one; ISINs without a positive price are left out.</returns>
    Task<IReadOnlyDictionary<string, ValuationGaugeQuote>> ReadManyAsync(
        IReadOnlyCollection<string> isins, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>One all-green share with the values that made it green.</summary>
/// <param name="PriceDate">The trading date of the price; null when the quote has none.</param>
public sealed record GreenValuationShare(
    string Symbol,
    string Isin,
    string CompanyName,
    decimal PeToday,
    decimal PeMean,
    decimal PsToday,
    decimal PsMean,
    decimal Price,
    DateOnly? PriceDate,
    decimal EquilibriumMedian,
    DateTimeOffset GaugesFetchedAtUtc);

/// <summary>
/// What the screen read (requirement 2). <see cref="Unmatched"/>: active tickers not matched to one share;
/// <see cref="MissingGauge"/>: matched shares without one of the three gauges; <see cref="NoPrice"/>: shares whose ratios are
/// green but whose price is missing or older than <see cref="GreenValuationScreen.MaximumPriceAgeDays"/> days;
/// <see cref="NotGreen"/>: shares with all three gauges where at least one is not green.
/// </summary>
public sealed record GreenValuationCoverage(int TickersRead, int Unmatched, int MissingGauge, int NoPrice, int NotGreen, int Green);

/// <param name="ValuedAtUtc">The time the screen was computed (the «today» of the answer).</param>
/// <param name="GaugesFetchedAtUtc">The newest gauge fetch time among the green shares; null when none is green.</param>
public sealed record GreenValuationScreenResult(
    IReadOnlyList<GreenValuationShare> Shares,
    GreenValuationCoverage Coverage,
    DateTimeOffset ValuedAtUtc,
    DateTimeOffset? GaugesFetchedAtUtc);

/// <summary>Feature 184 requirement 2: today's all-green shares, read from the stored gauges and prices only.</summary>
public interface IGreenValuationScreen
{
    Task<GreenValuationScreenResult> ReadAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Feature 184 requirement 2: today's all-green shares. The ratios are judged first; prices are read only for the shares
/// whose two ratios are green and which have an equilibrium range, in one bulk read. No vendor call.
/// </summary>
public sealed class GreenValuationScreen(
    IGreenValuationSourceReader sources,
    IValuationGaugeBulkQuoteReader quotes,
    TimeProvider timeProvider) : IGreenValuationScreen
{
    /// <summary>A price older than this many days counts as no price.</summary>
    public const int MaximumPriceAgeDays = 7;

    public async Task<GreenValuationScreenResult> ReadAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var set = await sources.ReadAsync(cancellationToken);
        var candidates = new List<GreenValuationSourceRow>();
        int missing = 0, notGreen = 0;
        foreach (var row in set.Rows)
        {
            var ratios = ValuationVerdict.Create(StatusOrNull(row.PeStatus, row.PeToday, row.PeMean),
                StatusOrNull(row.PsStatus, row.PsToday, row.PsMean), price: null, row.EquilibriumMedian);
            if (ratios.Pe == GaugeVerdict.Missing || ratios.Ps == GaugeVerdict.Missing || row.EquilibriumMedian is not > 0m)
                missing++;
            else if (ratios.Pe != GaugeVerdict.Green || ratios.Ps != GaugeVerdict.Green)
                notGreen++;
            else
                candidates.Add(row);
        }

        var prices = candidates.Count == 0
            ? new Dictionary<string, ValuationGaugeQuote>()
            : await quotes.ReadManyAsync(candidates.Select(row => row.Isin).ToArray(), now, cancellationToken);
        var today = DateOnly.FromDateTime(now.ToOffset(ValuationGaugeQuoteSelection.TehranOffset).DateTime);
        var shares = new List<GreenValuationShare>();
        var noPrice = 0;
        foreach (var row in candidates)
        {
            var quote = prices.GetValueOrDefault(row.Isin);
            var fresh = quote is not null && (quote.TradingDate is not { } date || date >= today.AddDays(-MaximumPriceAgeDays));
            var verdict = ValuationVerdict.Create(row.PeStatus, row.PsStatus, fresh ? quote!.Price : null, row.EquilibriumMedian);
            if (verdict.Equilibrium == GaugeVerdict.Missing) { noPrice++; continue; }
            if (!verdict.IsAllGreen) { notGreen++; continue; }
            shares.Add(new GreenValuationShare(
                row.Ticker, row.Isin, string.IsNullOrWhiteSpace(row.CompanyName) ? row.Ticker : row.CompanyName!,
                row.PeToday!.Value, row.PeMean!.Value, row.PsToday!.Value, row.PsMean!.Value,
                quote!.Price, quote.TradingDate, row.EquilibriumMedian!.Value, row.GaugesFetchedAtUtc ?? now));
        }

        return new GreenValuationScreenResult(
            shares.OrderBy(share => share.Symbol, StringComparer.Ordinal).ToArray(),
            new GreenValuationCoverage(set.Rows.Count + set.Unmatched, set.Unmatched, missing, noPrice, notGreen, shares.Count),
            now,
            shares.Count == 0 ? null : shares.Max(share => share.GaugesFetchedAtUtc));
    }

    /// <summary>A ratio with no current value or no mean cannot be shown, so it counts as missing whatever its status.</summary>
    private static int? StatusOrNull(int? status, decimal? today, decimal? mean) => today is null || mean is null ? null : status;
}
