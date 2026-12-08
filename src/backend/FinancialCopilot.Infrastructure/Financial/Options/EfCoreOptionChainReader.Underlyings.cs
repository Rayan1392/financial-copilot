using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.Options;

/// <summary>
/// Feature 188 part A: the counts behind the list of underlyings with options. Five queries whatever the market size;
/// unexpired contracts are a few thousand rows, grouped in memory like <see cref="ListUnderlyingSymbolsAsync"/>.
/// </summary>
public sealed partial class EfCoreOptionChainReader : IOptionUnderlyingFactsReader
{
    public async Task<OptionUnderlyingFactsList> ListUnderlyingFactsAsync(CancellationToken cancellationToken)
    {
        var today = Today();
        var contracts = await dbContext.OptionContracts.AsNoTracking()
            .Where(row => row.ExpiryDate >= today)
            .Select(row => new { row.TradingInstrumentId, row.UnderlyingInstrumentId, row.Side, row.ExpiryDate, row.OpenInterest })
            .ToListAsync(cancellationToken);
        var orderBookObservedAt = await dbContext.StockMarketSyncStates.AsNoTracking()
            .Where(row => row.Dataset == OrderBookSyncState)
            .Select(row => row.Watermark)
            .SingleOrDefaultAsync(cancellationToken);
        if (contracts.Count == 0)
            return new OptionUnderlyingFactsList([], orderBookObservedAt);

        var underlyingIds = contracts.Select(row => row.UnderlyingInstrumentId).Distinct().ToArray();
        var underlyings = await (
                from instrument in dbContext.TradingInstruments.AsNoTracking()
                join company in dbContext.Companies.AsNoTracking()
                    on instrument.NormalizedCompanyId equals company.Id into companyRows
                from company in companyRows.DefaultIfEmpty()
                where underlyingIds.Contains(instrument.Id)
                select new
                {
                    instrument.Id,
                    instrument.Symbol,
                    instrument.InstrumentIsin,
                    instrument.IsActive,
                    TseSymbol = company == null ? null : company.TseSymbol
                })
            .ToDictionaryAsync(row => row.Id, cancellationToken);

        var putIds = contracts.Where(row => row.Side == nameof(OptionSide.Put)).Select(row => row.TradingInstrumentId).ToArray();
        var putsWithAsk = (await dbContext.OptionOrderBookLevels.AsNoTracking()
                .Where(row => putIds.Contains(row.TradingInstrumentId) && row.Level == OptionOrderBookLevel.MinLevel &&
                              row.AskPrice > 0 && row.AskVolume > 0)
                .Select(row => row.TradingInstrumentId)
                .ToListAsync(cancellationToken))
            .ToHashSet();
        // The latest quote per instrument, as the chain snapshot picks it (newest AsOf).
        var quotes = (await dbContext.LatestMarketQuotes.AsNoTracking()
                .Where(row => underlyingIds.Contains(row.TradingInstrumentId))
                .Select(row => new { row.TradingInstrumentId, row.TradingDate, row.LatestPrice, row.AsOf })
                .ToListAsync(cancellationToken))
            .GroupBy(row => row.TradingInstrumentId)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(row => row.AsOf).First());

        // The plain list's display symbol (the company's exchange symbol when known); rows of one symbol are merged.
        string DisplaySymbol(Guid id) =>
            underlyings.TryGetValue(id, out var row)
                ? string.IsNullOrWhiteSpace(row.TseSymbol) ? row.Symbol : row.TseSymbol!
                : string.Empty;

        var facts = contracts
            .GroupBy(row => DisplaySymbol(row.UnderlyingInstrumentId), StringComparer.Ordinal)
            .Where(group => !string.IsNullOrWhiteSpace(group.Key))
            .Select(group =>
            {
                var ids = group.Select(row => row.UnderlyingInstrumentId).Distinct().ToArray();
                var puts = group.Where(row => row.Side == nameof(OptionSide.Put)).ToArray();
                var isin = ids
                    .Select(id => underlyings.GetValueOrDefault(id))
                    .Where(row => row is not null && !string.IsNullOrEmpty(row.InstrumentIsin))
                    .OrderByDescending(row => row!.IsActive)
                    .Select(row => row!.InstrumentIsin)
                    .FirstOrDefault() ?? string.Empty;
                var quote = ids
                    .Select(id => quotes.GetValueOrDefault(id))
                    .Where(row => row is not null)
                    .OrderByDescending(row => row!.AsOf)
                    .FirstOrDefault();
                var session = quote?.TradingDate;
                return new OptionUnderlyingFacts(
                    group.Key,
                    isin,
                    session,
                    group.Count(row => row.Side == nameof(OptionSide.Call)),
                    puts.Length,
                    group.Min(row => row.ExpiryDate),
                    group.Max(row => row.ExpiryDate),
                    puts.Sum(row => row.OpenInterest),
                    puts.Count(row => putsWithAsk.Contains(row.TradingInstrumentId)),
                    quote?.LatestPrice);
            })
            .OrderBy(row => row.Symbol, StringComparer.Ordinal)
            .ToArray();
        return new OptionUnderlyingFactsList(facts, orderBookObservedAt);
    }
}
