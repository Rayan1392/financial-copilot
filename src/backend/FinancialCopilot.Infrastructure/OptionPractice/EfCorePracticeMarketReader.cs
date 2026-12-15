using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Application.OptionPractice;
using FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Services;
using FinancialCopilot.Domain.OptionPractice;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.Infrastructure.OptionPractice;

/// <summary>
/// Anti-corruption layer between the stored option market (Features 167–172) and the practice: rows and flags of the
/// market model become the practice's own terms here and nowhere else. Read-only.
/// </summary>
public sealed class EfCorePracticeMarketReader(
    FinancialIngestionDbContext dbContext,
    IOptionMarketSnapshotReader snapshots,
    IOptionContractAnalyticsUseCase analytics,
    IOptionChainAnalyticsUseCase chainAnalytics,
    IInstrumentTradingStateReader tradingStates,
    ILogger<EfCorePracticeMarketReader> logger) : IPracticeMarketReader
{
    private static readonly string[] HaltFlags = ["contract_halted", "underlying_halted"];

    public async Task<PracticeContractQuote?> FindContractAsync(string contractSymbol, CancellationToken cancellationToken)
    {
        if (await snapshots.FindContractAsync(contractSymbol, cancellationToken) is not { } reference) return null;
        var snapshot = await snapshots.GetAsync(reference.UnderlyingSymbol, reference.ExpiryDate, 1, cancellationToken);
        var contract = snapshot?.Contracts.FirstOrDefault(item => item.Symbol == reference.ContractSymbol);
        if (snapshot?.UnderlyingInstrumentId is not { } underlyingId || contract is not { InstrumentId: { } instrumentId }) return null;
        var level1 = contract.Levels.FirstOrDefault(level => level.Level == OptionOrderBookLevel.MinLevel);
        return new PracticeContractQuote(
            new PracticeContract(
                instrumentId, contract.Symbol, underlyingId, snapshot.UnderlyingSymbol,
                // An unknown class is taxed like a share, as everywhere else.
                OptionUnderlyingClassifier.FromIsin(snapshot.UnderlyingIsin) == OptionUnderlyingClass.FundUnit,
                contract.Side == OptionSide.Call ? PracticeOptionSide.Call : PracticeOptionSide.Put,
                contract.StrikePrice, contract.ContractSize, contract.ExpiryDate),
            new PracticeLevel(level1?.BidPrice, level1?.BidVolume, level1?.AskPrice, level1?.AskVolume),
            snapshot.OrderBookObservedAt, snapshot.Underlying?.LastPrice, snapshot.Underlying?.TradingDate);
    }

    public async Task<PracticeContractFigures> GetFiguresAsync(string contractSymbol, CancellationToken cancellationToken)
    {
        try
        {
            var outcome = await analytics.ExecuteAsync(new OptionContractAnalysisQuery(contractSymbol), cancellationToken);
            return new PracticeContractFigures(
                outcome.Analysis?.TheoreticalValue.Value,
                outcome.Analysis?.ImpliedVolatility.Value,
                outcome.Analysis?.Greeks?.PerShare.Delta);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Option practice could not compute the figures of {Contract}.", contractSymbol);
            return PracticeContractFigures.None;
        }
    }

    public async Task<decimal?> FindUnderlyingPriceAsync(Guid underlyingInstrumentId, CancellationToken cancellationToken) =>
        await dbContext.LatestMarketQuotes.AsNoTracking()
            .Where(row => row.TradingInstrumentId == underlyingInstrumentId && row.LatestPrice > 0)
            .OrderByDescending(row => row.AsOf)
            .Select(row => (decimal?)row.LatestPrice)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<DateOnly>> ListEndOfDayDatesAsync(
        DateOnly from, DateOnly through, CancellationToken cancellationToken) =>
        (await dbContext.OptionDailyAnalytics.AsNoTracking()
            .Where(row => row.Source == OptionDailyAnalyticsRow.EndOfDaySource && row.TradingDate >= from && row.TradingDate <= through)
            .GroupBy(row => row.TradingDate)
            .Select(group => new { Date = group.Key, LastComputedAt = group.Max(row => row.ComputedAt) })
            .OrderBy(item => item.Date)
            .ToListAsync(cancellationToken))
        .Where(item => PracticeClock.MomentOf(item.LastComputedAt).IsAtOrAfter(item.Date, PracticeCalendar.SessionCloseOn(item.Date)))
        .Select(item => item.Date)
        .ToArray();

    public Task<DateOnly?> FindNewestSnapshotDateAsync(CancellationToken cancellationToken) =>
        dbContext.OptionDailyAnalytics
            .Where(row => row.Source == OptionDailyAnalyticsRow.EndOfDaySource)
            .MaxAsync(row => (DateOnly?)row.TradingDate, cancellationToken);

    public async Task<PracticeDay> GetDayAsync(
        DateOnly date, IReadOnlyCollection<Guid> contractInstrumentIds, CancellationToken cancellationToken)
    {
        var contracts = contractInstrumentIds.ToArray();
        var rows = await dbContext.OptionDailyAnalytics.AsNoTracking()
            .Where(row => row.TradingDate == date && contracts.Contains(row.TradingInstrumentId))
            .Select(row => new
            {
                row.TradingInstrumentId, row.StrikePrice, row.ContractSize, row.ExpiryDate, row.Price, row.Bid, row.BidDepth,
                row.Ask, row.AskDepth, row.Flags, row.Source, row.ComputedAt
            })
            .ToListAsync(cancellationToken);
        // An expired contract has no row any more; its underlying's price comes from the rows of its other contracts.
        var prices = await dbContext.OptionDailyAnalytics.AsNoTracking()
            .Where(row => row.TradingDate == date)
            .Select(row => new { row.UnderlyingInstrumentId, row.UnderlyingPrice, row.Source, row.ComputedAt })
            .Distinct()
            .ToListAsync(cancellationToken);
        return new PracticeDay(
            date,
            rows.ToDictionary(row => row.TradingInstrumentId, row => new PracticeDayQuote(
                row.TradingInstrumentId, date, row.StrikePrice, row.ContractSize, row.ExpiryDate, row.Price,
                new PracticeLevel(row.Bid, row.BidDepth, row.Ask, row.AskDepth),
                row.Flags.Split(',').Intersect(HaltFlags, StringComparer.Ordinal).Any(),
                IsUsable(date, row.Source, row.ComputedAt))),
            prices.Where(row => row.UnderlyingPrice > 0 && IsUsable(date, row.Source, row.ComputedAt))
                .GroupBy(row => row.UnderlyingInstrumentId)
                .ToDictionary(group => group.Key, group => group.MaxBy(row => row.ComputedAt)!.UnderlyingPrice));
    }

    public async Task<IReadOnlyDictionary<Guid, PracticeBook>> GetBooksAsync(
        IReadOnlyCollection<Guid> contractInstrumentIds, DateOnly date, CancellationToken cancellationToken)
    {
        var ids = contractInstrumentIds.ToArray();
        var rows = await (
                from contract in dbContext.OptionContracts.AsNoTracking()
                join level in dbContext.OptionOrderBookLevels.AsNoTracking()
                    on contract.TradingInstrumentId equals level.TradingInstrumentId
                where ids.Contains(contract.TradingInstrumentId) && level.Level == OptionOrderBookLevel.MinLevel
                select new { Contract = contract, Level = level })
            .ToListAsync(cancellationToken);
        var underlyings = rows.Select(row => row.Contract.UnderlyingInstrumentId).Distinct().ToArray();
        var quotedOn = await dbContext.LatestMarketQuotes.AsNoTracking()
            .Where(row => underlyings.Contains(row.TradingInstrumentId))
            .GroupBy(row => row.TradingInstrumentId)
            .Select(group => new { Id = group.Key, Date = group.Max(row => row.TradingDate) })
            .ToDictionaryAsync(item => item.Id, item => item.Date, cancellationToken);
        var states = await tradingStates.GetOnDateAsync([.. ids, .. underlyings], date, cancellationToken);

        return rows.ToDictionary(row => row.Contract.TradingInstrumentId, row => new PracticeBook(
            row.Contract.TradingInstrumentId, row.Contract.StrikePrice, row.Contract.ContractSize, row.Contract.ExpiryDate,
            new PracticeLevel(row.Level.BidPrice, row.Level.BidVolume, row.Level.AskPrice, row.Level.AskVolume),
            PracticeClock.MomentOf(row.Level.ObservedAt), row.Level.ProviderTime,
            quotedOn.TryGetValue(row.Contract.UnderlyingInstrumentId, out var quoted) ? quoted : null,
            IsHalted(states, row.Contract.TradingInstrumentId) || IsHalted(states, row.Contract.UnderlyingInstrumentId)));
    }

    // ── Change 174 broker-style-terminal: the chain of the page ──────────────────

    /// <summary>Ranked candidates read for the suggested underlying; the first one that still has a listed option wins.</summary>
    private const int SuggestionCandidates = 20;

    public async Task<PracticeUnderlyings> ListUnderlyingsAsync(CancellationToken cancellationToken)
    {
        var symbols = await snapshots.ListUnderlyingSymbolsAsync(cancellationToken);
        if (symbols.Count == 0) return new PracticeUnderlyings(symbols, null, new Dictionary<string, string>());
        var companyNames = await NamesOfAsync(symbols, cancellationToken);
        if (await FindNewestSnapshotDateAsync(cancellationToken) is not { } newest)
            return new PracticeUnderlyings(symbols, null, companyNames);

        var ranked = await dbContext.OptionDailyAnalytics.AsNoTracking()
            .Where(row => row.TradingDate == newest && row.Source == OptionDailyAnalyticsRow.EndOfDaySource && row.TradeValue > 0)
            .GroupBy(row => row.UnderlyingInstrumentId)
            .Select(group => new { Id = group.Key, Value = group.Sum(row => row.TradeValue) })
            .OrderByDescending(item => item.Value)
            .Take(SuggestionCandidates)
            .Select(item => item.Id)
            .ToListAsync(cancellationToken);
        var names = await (
                from instrument in dbContext.TradingInstruments.AsNoTracking()
                join company in dbContext.Companies.AsNoTracking()
                    on instrument.NormalizedCompanyId equals company.Id into companyRows
                from company in companyRows.DefaultIfEmpty()
                where ranked.Contains(instrument.Id)
                select new { instrument.Id, instrument.Symbol, TseSymbol = company == null ? null : company.TseSymbol })
            .ToListAsync(cancellationToken);
        // Named as the listed symbols are: the company's exchange symbol when there is one (as the snapshot reader).
        var listed = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var symbol in symbols) listed.TryAdd(PersianSymbolNormalizer.Normalize(symbol), symbol);
        var suggested = ranked
            .Select(id => names.FirstOrDefault(name => name.Id == id))
            .Where(name => name is not null)
            .Select(name => listed.GetValueOrDefault(
                PersianSymbolNormalizer.Normalize(string.IsNullOrWhiteSpace(name!.TseSymbol) ? name.Symbol : name.TseSymbol)))
            .FirstOrDefault(symbol => symbol is not null);
        return new PracticeUnderlyings(symbols, suggested, companyNames);
    }

    /// <summary>
    /// The name of each listed symbol, for the search (change underlying-search-plain-balance-words). A symbol is named as
    /// the listed ones are: the company's exchange symbol when there is one, else the instrument's. The company's name
    /// comes first, then the instrument's; a symbol with neither is left out.
    /// </summary>
    private async Task<IReadOnlyDictionary<string, string>> NamesOfAsync(
        IReadOnlyList<string> symbols, CancellationToken cancellationToken)
    {
        var wanted = symbols.ToList();
        var rows = await (
                from instrument in dbContext.TradingInstruments.AsNoTracking()
                join company in dbContext.Companies.AsNoTracking()
                    on instrument.NormalizedCompanyId equals company.Id into companyRows
                from company in companyRows.DefaultIfEmpty()
                where wanted.Contains(instrument.Symbol) || (company != null && wanted.Contains(company.TseSymbol!))
                select new
                {
                    instrument.Symbol,
                    TseSymbol = company == null ? null : company.TseSymbol,
                    InstrumentName = instrument.Name,
                    CompanyName = company == null ? null : company.Name,
                })
            .ToListAsync(cancellationToken);
        var listed = symbols.ToHashSet(StringComparer.Ordinal);
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var row in rows
                     .Select(row => (
                         Symbol: string.IsNullOrWhiteSpace(row.TseSymbol) ? row.Symbol : row.TseSymbol!,
                         Name: !string.IsNullOrWhiteSpace(row.CompanyName) ? row.CompanyName!.Trim() : row.InstrumentName.Trim()))
                     .Where(row => listed.Contains(row.Symbol) && row.Name.Length > 0)
                     .OrderBy(row => row.Name, StringComparer.Ordinal))
            names.TryAdd(row.Symbol, row.Name);
        return names;
    }

    public async Task<PracticeChainMarket?> GetChainAsync(
        string underlyingSymbol, DateOnly? expiry, CancellationToken cancellationToken)
    {
        if (await snapshots.GetAsync(underlyingSymbol, expiry, 1, cancellationToken) is not { } snapshot) return null;
        var contracts = snapshot.Contracts.Where(contract => contract.InstrumentId is not null).ToArray();
        var chosen = expiry ?? (contracts.Length > 0 ? contracts.Min(contract => contract.ExpiryDate) : snapshot.AvailableExpiryDates[0]);
        var ids = contracts.Select(contract => contract.InstrumentId!.Value).ToList();
        if (snapshot.UnderlyingInstrumentId is { } underlyingId) ids.Add(underlyingId);
        var sessions = await SessionPricesAsync(ids, cancellationToken);

        return new PracticeChainMarket(
            snapshot.UnderlyingSymbol,
            snapshot.Underlying is { LastPrice: > 0 } underlying ? underlying.LastPrice : null,
            snapshot.Underlying?.TradingDate,
            snapshot.UnderlyingInstrumentId is { } id ? sessions.GetValueOrDefault(id) : null,
            chosen,
            snapshot.AvailableExpiryDates,
            contracts.Select(contract =>
            {
                var level1 = contract.Levels.FirstOrDefault(level => level.Level == OptionOrderBookLevel.MinLevel);
                return new PracticeChainContract(
                    contract.InstrumentId!.Value,
                    contract.Symbol,
                    contract.Side == OptionSide.Call ? PracticeOptionSide.Call : PracticeOptionSide.Put,
                    contract.StrikePrice,
                    contract.ContractSize,
                    new PracticeLevel(level1?.BidPrice, level1?.BidVolume, level1?.AskPrice, level1?.AskVolume),
                    sessions.GetValueOrDefault(contract.InstrumentId!.Value),
                    contract.OpenInterest);
            }).ToArray(),
            snapshot.OrderBookObservedAt);
    }

    public async Task<IReadOnlyDictionary<string, PracticeContractFigures>?> GetChainFiguresAsync(
        string underlyingSymbol, DateOnly expiry, CancellationToken cancellationToken)
    {
        try
        {
            var figures = new Dictionary<string, PracticeContractFigures>(StringComparer.Ordinal);
            // One side after the other: both use this unit of work's single database context.
            foreach (var side in (OptionSide[])[OptionSide.Call, OptionSide.Put])
            {
                var outcome = await chainAnalytics.ExecuteAsync(
                    new OptionChainAnalysisQuery(underlyingSymbol, expiry, side), cancellationToken);
                if (outcome.Analysis is null) return null;
                foreach (var row in outcome.Analysis.Rows)
                    figures[PersianSymbolNormalizer.Normalize(row.ContractSymbol)] = new PracticeContractFigures(
                        row.TheoreticalValue.Value, row.ImpliedVolatility.Value, row.Greeks?.PerShare.Delta);
            }

            return figures;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(
                exception, "Option practice could not compute the chain figures of {Underlying} {Expiry}.", underlyingSymbol, expiry);
            return null;
        }
    }

    public async Task<IReadOnlyDictionary<Guid, PracticeLatestPrice>> ListLatestPricesAsync(
        IReadOnlyCollection<Guid> contractInstrumentIds, CancellationToken cancellationToken)
    {
        var ids = contractInstrumentIds.Distinct().ToArray();
        if (ids.Length == 0) return new Dictionary<Guid, PracticeLatestPrice>();
        // A few quote rows per contract (one per source) for at most the account's open positions; the newest one counts.
        var rows = await dbContext.LatestMarketQuotes.AsNoTracking()
            .Where(row => ids.Contains(row.TradingInstrumentId) && row.LatestPrice > 0)
            .Select(row => new { row.TradingInstrumentId, row.LatestPrice, row.TradingDate, row.AsOf })
            .ToListAsync(cancellationToken);
        // A quote stored before its session was recorded has no date (the column's default); a price is never shown without one.
        return rows
            .Where(row => row.TradingDate != DateOnly.MinValue)
            .GroupBy(row => row.TradingInstrumentId)
            .ToDictionary(
                group => group.Key,
                group => group.OrderByDescending(row => row.AsOf).Select(row => new PracticeLatestPrice(row.LatestPrice, row.TradingDate)).First());
    }

    /// <summary>
    /// The stored session row of each instrument's latest quote: the daily row of that date when there is one, else the
    /// newest intraday row of that date. Scalar subqueries per quote row on the (instrument, date) and (instrument,
    /// received) indexes; one query for the whole chain.
    /// </summary>
    private async Task<Dictionary<Guid, PracticeSessionPrices>> SessionPricesAsync(
        IReadOnlyCollection<Guid> instrumentIds, CancellationToken cancellationToken)
    {
        var ids = instrumentIds.Distinct().ToArray();
        var rows = await dbContext.LatestMarketQuotes.AsNoTracking()
            .Where(quote => ids.Contains(quote.TradingInstrumentId))
            .Select(quote => new
            {
                quote.TradingInstrumentId,
                quote.TradingDate,
                quote.AsOf,
                DailyLast = dbContext.DailyInstrumentTrades
                    .Where(row => row.TradingInstrumentId == quote.TradingInstrumentId && row.TradingDate == quote.TradingDate)
                    .OrderByDescending(row => row.SourceInsertedAt).ThenByDescending(row => row.Id)
                    .Select(row => (decimal?)row.LastTradedPrice).FirstOrDefault(),
                DailyClosing = dbContext.DailyInstrumentTrades
                    .Where(row => row.TradingInstrumentId == quote.TradingInstrumentId && row.TradingDate == quote.TradingDate)
                    .OrderByDescending(row => row.SourceInsertedAt).ThenByDescending(row => row.Id)
                    .Select(row => (decimal?)row.ClosingPrice).FirstOrDefault(),
                DailyYesterday = dbContext.DailyInstrumentTrades
                    .Where(row => row.TradingInstrumentId == quote.TradingInstrumentId && row.TradingDate == quote.TradingDate)
                    .OrderByDescending(row => row.SourceInsertedAt).ThenByDescending(row => row.Id)
                    .Select(row => (decimal?)row.PriceYesterday).FirstOrDefault(),
                IntradayLast = dbContext.IntradayTradeSnapshots
                    .Where(row => row.TradingInstrumentId == quote.TradingInstrumentId && row.TradingDate == quote.TradingDate)
                    .OrderByDescending(row => row.ReceivedAt).ThenByDescending(row => row.Id)
                    .Select(row => (decimal?)row.LastTradedPrice).FirstOrDefault(),
                IntradayClosing = dbContext.IntradayTradeSnapshots
                    .Where(row => row.TradingInstrumentId == quote.TradingInstrumentId && row.TradingDate == quote.TradingDate)
                    .OrderByDescending(row => row.ReceivedAt).ThenByDescending(row => row.Id)
                    .Select(row => (decimal?)row.ClosingPrice).FirstOrDefault(),
                IntradayYesterday = dbContext.IntradayTradeSnapshots
                    .Where(row => row.TradingInstrumentId == quote.TradingInstrumentId && row.TradingDate == quote.TradingDate)
                    .OrderByDescending(row => row.ReceivedAt).ThenByDescending(row => row.Id)
                    .Select(row => (decimal?)row.PriceYesterday).FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        var prices = new Dictionary<Guid, PracticeSessionPrices>();
        foreach (var row in rows.GroupBy(row => row.TradingInstrumentId).Select(group => group.MaxBy(row => row.AsOf)!))
        {
            if (row.DailyLast is not null || row.DailyClosing is not null)
                prices[row.TradingInstrumentId] = Prices(row.TradingDate, row.DailyLast, row.DailyClosing, row.DailyYesterday);
            else if (row.IntradayLast is not null || row.IntradayClosing is not null)
                prices[row.TradingInstrumentId] = Prices(row.TradingDate, row.IntradayLast, row.IntradayClosing, row.IntradayYesterday);
        }

        return prices;

        // A provider stores 0 for a price it does not have.
        static PracticeSessionPrices Prices(DateOnly date, decimal? last, decimal? closing, decimal? yesterday) =>
            new(date, last is > 0 ? last : null, closing is > 0 ? closing : null, yesterday is > 0 ? yesterday : null);
    }

    /// <summary>As the flags of the stored rows: an unknown state is not a halt.</summary>
    private static bool IsHalted(IReadOnlyDictionary<Guid, InstrumentStateOnDate> states, Guid instrumentId) =>
        states.GetValueOrDefault(instrumentId)?.Status is { } status &&
        status != InstrumentTradingStatus.Unknown && !status.IsTradable();

    private static bool IsUsable(DateOnly date, string source, DateTimeOffset computedAt)
    {
        var computed = PracticeClock.MomentOf(computedAt);
        return source == OptionDailyAnalyticsRow.EndOfDaySource &&
               PracticeCalendar.IsComputedInItsWindow(date, computed.Date, computed.Time);
    }
}
