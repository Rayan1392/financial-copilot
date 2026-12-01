using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Application.OptionPractice;
using FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;
using FinancialCopilot.Domain.Financial.Options.Analytics;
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
        .Where(item => PracticeClock.MomentOf(item.LastComputedAt).IsAtOrAfter(item.Date, PracticeCalendar.SessionClose))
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
