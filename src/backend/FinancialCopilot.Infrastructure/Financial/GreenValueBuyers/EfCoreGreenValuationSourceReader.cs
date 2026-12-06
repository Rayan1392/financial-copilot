using System.Globalization;
using FinancialCopilot.Application.FinancialData.GreenValueBuyers;
using FinancialCopilot.Application.FinancialData.ValuationGauges;
using FinancialCopilot.Domain.Financial.CyclicalWavesV2;
using FinancialCopilot.Infrastructure.Financial.Ingestion.CyclicalWavesV2;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Providers.StockMarketDb;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.GreenValueBuyers;

/// <summary>
/// Feature 184 requirement 2: the Feature 148 latest-state gauge tables for every active vendor ticker, in four bounded
/// reads (tickers, availability, P/E and P/S rows, equilibrium ranges) plus the company names. A ticker stands for one
/// share when its ISIN is set and no other active ticker has it — the reverse of <see cref="ValuationGaugeTickerMatcher"/>,
/// which matches a company to the unique active ticker with the company's ISIN. Read only.
/// </summary>
public sealed class EfCoreGreenValuationSourceReader(FinancialIngestionDbContext db) : IGreenValuationSourceReader
{
    public async Task<GreenValuationSourceSet> ReadAsync(CancellationToken cancellationToken)
    {
        var tickers = await db.CyclicalWavesV2Tickers.AsNoTracking()
            .Where(row => row.IsActive)
            .Select(row => new { row.Id, row.Ticker, row.Enticker })
            .ToListAsync(cancellationToken);
        var byIsin = tickers
            .Select(row => (row.Id, row.Ticker, Isin: ValuationGaugeSnapshotReader.NormalizeIsin(row.Enticker)))
            .Where(row => row.Isin.Length > 0)
            .GroupBy(row => row.Isin, StringComparer.Ordinal)
            .ToArray();
        var matched = byIsin.Where(group => group.Count() == 1).Select(group => group.Single()).ToArray();
        var unmatched = tickers.Count - matched.Length;

        var availability = await db.CyclicalWavesV2GaugeAvailability.AsNoTracking()
            .ToDictionaryAsync(row => row.TickerId, row => (row.HasPe, row.HasPs), cancellationToken);
        var details = (await db.CyclicalWavesV2GaugeDetails.AsNoTracking()
                .Where(row => row.GaugeType == "PE" || row.GaugeType == "PS")
                .ToListAsync(cancellationToken))
            .ToLookup(row => row.TickerId);
        var ranges = await db.CyclicalWavesV2EquilibriumRanges.AsNoTracking()
            .ToDictionaryAsync(row => row.TickerId, cancellationToken);

        var isins = matched.Select(row => row.Isin).ToArray();
        var names = (await (from instrument in db.TradingInstruments.AsNoTracking()
                    join company in db.Companies.AsNoTracking() on instrument.NormalizedCompanyId equals company.Id
                    where isins.Contains(instrument.InstrumentIsin.Trim().ToUpper())
                    select new { Isin = instrument.InstrumentIsin.Trim().ToUpper(), company.Name })
                .ToListAsync(cancellationToken))
            .Where(row => !string.IsNullOrWhiteSpace(row.Name))
            .GroupBy(row => row.Isin, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.OrderBy(row => row.Name, StringComparer.Ordinal).First().Name, StringComparer.Ordinal);

        var rows = matched.Select(ticker =>
        {
            var (hasPe, hasPs) = availability.GetValueOrDefault(ticker.Id);
            var pe = hasPe ? details[ticker.Id].FirstOrDefault(row => row.GaugeType == "PE") : null;
            var ps = hasPs ? details[ticker.Id].FirstOrDefault(row => row.GaugeType == "PS") : null;
            var range = ranges.GetValueOrDefault(ticker.Id);
            var fetched = new[] { pe?.FetchedAtUtc, ps?.FetchedAtUtc, range?.DetailsFetchedAtUtc }.Where(time => time is not null).Max();
            return new GreenValuationSourceRow(
                ticker.Ticker,
                ticker.Isin,
                names.GetValueOrDefault(ticker.Isin),
                pe?.Status, Number(pe?.Close), pe is null ? null : Number(pe.Avg),
                ps?.Status, Number(ps?.Close), ps is null ? null : Number(ps.Avg),
                range is { HasRange: true } ? Number(range.Avg) : null,
                fetched);
        }).ToArray();

        return new GreenValuationSourceSet(rows, unmatched);
    }

    internal static decimal? Number(ExactDecimal? value) =>
        value is { } exact && decimal.TryParse(exact.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;
}

/// <summary>
/// Feature 184: today's canonical price of many ISINs in three bounded reads (instruments, today's intraday snapshots,
/// the daily trades of the last <see cref="DailyLookbackDays"/> days), chosen per ISIN by
/// <see cref="ValuationGaugeQuoteSelection"/> exactly as <see cref="ValuationGaugeQuoteReader"/> chooses for one.
/// </summary>
public sealed class ValuationGaugeBulkQuoteReader(
    PersistedMarketDataProvider marketData,
    IOptions<ValuationGaugeCardsOptions> options) : IValuationGaugeBulkQuoteReader
{
    /// <summary>Older daily rows are not read: the screen counts a price older than a week as no price.</summary>
    public const int DailyLookbackDays = 14;

    public async Task<IReadOnlyDictionary<string, ValuationGaugeQuote>> ReadManyAsync(
        IReadOnlyCollection<string> isins, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var threshold = ValuationGaugeQuoteSelection.TryParseTehranTime(options.Value.DailyPriceReadyTehran, out var parsed)
            ? parsed
            : new TimeOnly(19, 0);
        var normalized = isins.Select(ValuationGaugeSnapshotReader.NormalizeIsin).Where(isin => isin.Length > 0)
            .Distinct(StringComparer.Ordinal).ToArray();
        var candidates = await marketData.GetSessionTradeCandidatesManyAsync(normalized, now, DailyLookbackDays, cancellationToken);
        var quotes = new Dictionary<string, ValuationGaugeQuote>(StringComparer.Ordinal);
        foreach (var (isin, (intraday, daily)) in candidates)
            if (ValuationGaugeQuoteSelection.Select(ValuationGaugeQuoteReader.Map(intraday), ValuationGaugeQuoteReader.Map(daily), now, threshold) is { } quote)
                quotes[isin] = quote;
        return quotes;
    }
}
