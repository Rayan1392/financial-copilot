using FinancialCopilot.Application.FinancialData.MarketPrices;
using FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;
using FinancialCopilot.Domain.Financial.Services;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.MarketPrices;

/// <summary>
/// Raw stored daily prices for the shared adjusted-price service (Feature 169). Provider-agnostic: an
/// instrument is its code, and every catalog row with that code contributes (spec 054); when two sources
/// store the same day, the higher value is used, which only matters if they disagree.
/// </summary>
public sealed class EfCoreRawDailyPriceReader(FinancialIngestionDbContext dbContext) : IRawDailyPriceReader
{
    public async Task<PriceInstrument?> FindBySymbolAsync(string symbol, CancellationToken cancellationToken)
    {
        var wanted = PersianSymbolNormalizer.Normalize(symbol);
        if (wanted.Length == 0) return null;

        // Stored symbols use Arabic letter forms and spaces; compare in a normalized form. The database
        // narrows the candidates, the in-memory normalizer has the final word.
        var candidates = await (
                from instrument in dbContext.TradingInstruments.AsNoTracking()
                join company in dbContext.Companies.AsNoTracking()
                    on instrument.NormalizedCompanyId equals company.Id into companyRows
                from company in companyRows.DefaultIfEmpty()
                let instrumentKey = instrument.Symbol.Replace("ي", "ی").Replace("ك", "ک").Replace(" ", "").Replace("‌", "")
                let companyKey = company == null || company.TseSymbol == null
                    ? null
                    : company.TseSymbol.Replace("ي", "ی").Replace("ك", "ک").Replace(" ", "").Replace("‌", "")
                where instrumentKey == wanted || companyKey == wanted
                select new
                {
                    instrument.InstrumentCode,
                    instrument.Symbol,
                    TseSymbol = company == null ? null : company.TseSymbol,
                    instrument.IsActive,
                    instrument.LastSynchronizedAt
                })
            .ToListAsync(cancellationToken);

        var match = candidates
            .Where(row => PersianSymbolNormalizer.Normalize(row.Symbol) == wanted ||
                          PersianSymbolNormalizer.Normalize(row.TseSymbol) == wanted)
            .OrderByDescending(row => row.IsActive)
            .ThenByDescending(row => row.LastSynchronizedAt)
            .FirstOrDefault();
        return match is null
            ? null
            : new PriceInstrument(match.InstrumentCode, string.IsNullOrWhiteSpace(match.TseSymbol) ? match.Symbol : match.TseSymbol);
    }

    public async Task<IReadOnlyList<DailyPricePoint>> GetDailyPricesAsync(
        long insCode,
        DateOnly asOf,
        int tradingDays,
        CancellationToken cancellationToken)
    {
        if (tradingDays < 1) return [];

        // At most a few rows per day (one per source); newest first, bounded by the window.
        var rows = await (
                from trade in dbContext.DailyInstrumentTrades.AsNoTracking()
                join instrument in dbContext.TradingInstruments.AsNoTracking()
                    on trade.TradingInstrumentId equals instrument.Id
                where instrument.InstrumentCode == insCode && trade.ClosingPrice > 0 && trade.TradingDate <= asOf
                orderby trade.TradingDate descending
                select new { trade.TradingDate, trade.ClosingPrice, trade.PriceYesterday })
            .Take(tradingDays * 3)
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(row => row.TradingDate)
            .OrderByDescending(group => group.Key)
            .Take(tradingDays)
            .Select(group => new DailyPricePoint(
                group.Key,
                group.Max(row => row.ClosingPrice),
                group.Max(row => row.PriceYesterday) is var basePrice && basePrice > 0 ? (decimal?)basePrice : null))
            .Reverse()
            .ToArray();
    }
}

/// <summary>Evaluated adjustment events (Feature 169): applied events for reads, and an administrator list.</summary>
public sealed class EfCorePriceAdjustmentEventStore(FinancialIngestionDbContext dbContext)
    : IPriceAdjustmentEventStore, IPriceAdjustmentEventQueries
{
    private static readonly string[] AppliedStatuses =
    [
        nameof(PriceAdjustmentEventStatus.Verified),
        nameof(PriceAdjustmentEventStatus.PartiallyVerified),
        nameof(PriceAdjustmentEventStatus.Unverified)
    ];

    public async Task<IReadOnlyList<AppliedPriceAdjustment>> GetAppliedAsync(
        long insCode,
        DateOnly asOf,
        CancellationToken cancellationToken)
    {
        var rows = await dbContext.PriceAdjustmentEvents.AsNoTracking()
            .Where(row => row.InsCode == insCode && AppliedStatuses.Contains(row.Status) &&
                          row.ExDate != null && row.ExDate <= asOf && row.Factor != null)
            .Select(row => new { row.SourceDate, row.ExDate, row.AdjustedPrice, row.UnadjustedPrice, row.Factor, row.Status })
            .ToListAsync(cancellationToken);

        // An instrument reported by two flows has the same row twice; it is one event.
        return rows
            .GroupBy(row => (row.SourceDate, row.AdjustedPrice, row.UnadjustedPrice))
            .Select(group => group.First())
            .OrderBy(row => row.ExDate)
            .ThenBy(row => row.SourceDate)
            .Select(row => new AppliedPriceAdjustment(
                row.SourceDate, row.ExDate!.Value, row.Factor!.Value, Enum.Parse<PriceAdjustmentEventStatus>(row.Status)))
            .ToArray();
    }

    public async Task<PriceAdjustmentEventList> ListAsync(PriceAdjustmentEventQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentOutOfRangeException.ThrowIfLessThan(query.Limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(query.Limit, PriceAdjustmentEventQuery.MaxLimit);

        var counts = await dbContext.PriceAdjustmentEvents.AsNoTracking()
            .Where(row => query.InsCode == null || row.InsCode == query.InsCode)
            .GroupBy(row => row.Status)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Key, group => group.Count, cancellationToken);

        var superseded = nameof(PriceAdjustmentEventStatus.Superseded);
        var status = query.Status?.ToString();
        var filtered = dbContext.PriceAdjustmentEvents.AsNoTracking()
            .Where(row => query.InsCode == null || row.InsCode == query.InsCode)
            .Where(row => status == null ? row.Status != superseded : row.Status == status);
        var matching = await filtered.CountAsync(cancellationToken);
        var rows = await filtered
            .OrderByDescending(row => row.SourceDate)
            .ThenBy(row => row.InsCode)
            .ThenBy(row => row.Flow)
            .ThenBy(row => row.GroupOrdinal)
            .Take(query.Limit)
            .ToListAsync(cancellationToken);

        var codes = rows.Select(row => row.InsCode).Distinct().ToArray();
        var symbols = (await dbContext.TradingInstruments.AsNoTracking()
                .Where(row => codes.Contains(row.InstrumentCode))
                .Select(row => new { row.InstrumentCode, row.Symbol, row.LastSynchronizedAt })
                .ToListAsync(cancellationToken))
            .GroupBy(row => row.InstrumentCode)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(row => row.LastSynchronizedAt).First().Symbol);

        return new PriceAdjustmentEventList(
            counts,
            matching,
            rows.Select(row => new PriceAdjustmentEventView(
                    row.Id, row.Flow, row.InsCode, symbols.GetValueOrDefault(row.InsCode), row.SourceDate, row.GroupOrdinal,
                    row.ExDate, row.UnadjustedPrice, row.AdjustedPrice, row.Factor, row.Status, row.Revision,
                    row.VerificationNote, row.LastSeenAt))
                .ToArray());
    }
}
