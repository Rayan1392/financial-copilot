using System.Diagnostics;
using FinancialCopilot.Application.FinancialData.MarketPrices;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.RiskFreeRates;

namespace FinancialCopilot.Application.FinancialData.Options.Analytics;

/// <summary>Maps one contract's Feature 170 figures to the stored daily row. No figure is computed here.</summary>
internal static class OptionDailySnapshotMapper
{
    public const string MarketBasisPriceSource = "market_basis";

    public static OptionDailySnapshot From(
        OptionContractAnalysis analysis,
        Guid contractInstrumentId,
        Guid underlyingInstrumentId,
        long? bidDepth,
        long? askDepth,
        long? openInterest,
        OptionDailyTrade? trade,
        OptionSnapshotSource source)
    {
        var greeks = analysis.Greeks?.PerShare;
        return new OptionDailySnapshot(
            contractInstrumentId,
            underlyingInstrumentId,
            analysis.UnderlyingTradingDate,
            analysis.Side,
            analysis.StrikePrice,
            analysis.ContractSize,
            analysis.ExpiryDate,
            analysis.UnderlyingPrice,
            analysis.PriceBasis.Kind,
            analysis.PriceBasis.Price,
            analysis.PriceBasis.Bid,
            analysis.PriceBasis.Ask,
            analysis.PriceBasis.RelativeSpread,
            bidDepth,
            askDepth,
            openInterest,
            trade?.Volume,
            trade?.TradeValue,
            analysis.TheoreticalValue.Value,
            analysis.TheoreticalValue.Missing,
            analysis.DifferenceFromMarket.Value,
            analysis.ImpliedVolatility.Value,
            MissingCode(analysis.ImpliedVolatility),
            analysis.ImpliedVolatilityAtBid.Value,
            analysis.ImpliedVolatilityAtAsk.Value,
            Window(analysis, 30),
            Window(analysis, 60),
            Window(analysis, 90),
            greeks?.Delta,
            greeks?.Gamma,
            greeks?.ThetaPerDay,
            greeks?.VegaPerPoint,
            greeks?.RhoPerPoint,
            analysis.GreeksMissing,
            // The screener's leverage is the market one; a leverage at the theoretical price would rank contracts
            // nobody quoted.
            analysis.PriceSource == MarketBasisPriceSource ? analysis.EffectiveLeverage.Value : null,
            analysis.Inputs.RiskFreeAnnualRate,
            analysis.Inputs.RiskFreeEffectiveFrom,
            analysis.Flags,
            analysis.Inputs.ModelVersion,
            source);
    }

    /// <summary>The reason code, with the solver's own reason after a colon when it ran.</summary>
    public static string? MissingCode(OptionFigure figure) =>
        figure.Value is not null ? null : figure.SolverFailure is { Length: > 0 } solver ? $"{figure.Missing}:{solver}" : figure.Missing;

    /// <summary>The figure a stored value and reason code stand for.</summary>
    public static OptionFigure Figure(decimal? value, string? missing)
    {
        if (value is not null) return new OptionFigure(value);
        var separator = missing?.IndexOf(':') ?? -1;
        return separator > 0
            ? new OptionFigure(null, missing![..separator], missing[(separator + 1)..])
            : new OptionFigure(null, missing);
    }

    private static decimal? Window(OptionContractAnalysis analysis, int returns) =>
        analysis.HistoricalVolatility.FirstOrDefault(window => window.WindowReturns == returns)?.Volatility;
}

/// <summary>
/// Use case: the daily analytics snapshot (Feature 172). One underlying per batch and transaction through the Feature
/// 170 calculator, so no formula is repeated; a failed underlying is counted and reported and does not stop the
/// others. Rerunning the latest date with unchanged inputs changes nothing. Retention is bounded per run.
/// </summary>
public sealed class OptionDailyAnalyticsSnapshotUseCase(
    IOptionMarketSnapshotReader reader,
    IOptionAnalyticsHistoryReader history,
    IOptionDailyAnalyticsStore store,
    OptionAnalyticsCalculator calculator,
    IOptionDailyAnalyticsBackfillUseCase backfill,
    TimeProvider timeProvider) : IOptionDailyAnalyticsSnapshotUseCase
{
    /// <summary>Every listed expiry of an underlying is read; the exchange lists far fewer than this.</summary>
    public const int MaxExpiries = 64;

    public const int RetentionYears = 3;

    /// <summary>Rows deleted by one run at most, so cleanup never becomes one long transaction.</summary>
    public const int RetentionBatch = 5000;

    public const int MaxReportedFailures = 20;

    public async Task<OptionSnapshotRunResult> ExecuteAsync(DateOnly? tradingDate, CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();
        var latest = await history.GetLatestUnderlyingTradingDateAsync(cancellationToken);
        if (latest is not { } date)
            return OptionSnapshotRunResult.Empty(null, OptionSnapshotSource.EndOfDay, watch.Elapsed);
        if (tradingDate is { } requested && requested > date)
            throw new ArgumentOutOfRangeException(nameof(tradingDate), "No market data is stored for a date after the latest trading date.");
        if (tradingDate is { } past && past < date)
            return await RunPastDateAsync(past, watch, cancellationToken);

        var computedAt = timeProvider.GetUtcNow();
        var written = OptionSnapshotWriteResult.None;
        int underlyings = 0, skipped = 0, contracts = 0, withoutImplied = 0;
        var failures = new List<OptionSnapshotFailure>();
        foreach (var symbol in await reader.ListUnderlyingSymbolsAsync(cancellationToken))
        {
            try
            {
                var market = await reader.GetAsync(symbol, null, MaxExpiries, cancellationToken);
                // An underlying that did not trade on the date (halted, or not synced yet) gets no row for it: its
                // price is not that date's, and the screener's universe excludes it anyway.
                if (market is not { Underlying: { LastPrice: > 0 } quote, UnderlyingInstrumentId: { } underlyingId } ||
                    quote.TradingDate != date)
                {
                    skipped++;
                    continue;
                }

                var live = market.Contracts
                    .Where(contract => contract.InstrumentId is not null && contract.ExpiryDate >= date)
                    .ToArray();
                if (live.Length == 0)
                {
                    skipped++;
                    continue;
                }

                var context = await calculator.LoadAsync(market, cancellationToken);
                var trades = await history.GetDailyTradesAsync(
                    live.Select(contract => contract.InstrumentId!.Value).ToArray(), date, cancellationToken);
                var rows = live
                    .Select(contract =>
                    {
                        var level1 = contract.Levels.FirstOrDefault(level => level.Level == OptionOrderBookLevel.MinLevel);
                        var current = context.BookIsCurrent;
                        return OptionDailySnapshotMapper.From(
                            OptionAnalyticsCalculator.Analyze(contract, context, 1),
                            contract.InstrumentId!.Value,
                            underlyingId,
                            current ? level1?.BidVolume : null,
                            current ? level1?.AskVolume : null,
                            contract.OpenInterest,
                            trades.GetValueOrDefault(contract.InstrumentId!.Value),
                            OptionSnapshotSource.EndOfDay);
                    })
                    .ToArray();
                written = written.Plus(await store.SaveEndOfDayAsync(rows, computedAt, cancellationToken));
                underlyings++;
                contracts += rows.Length;
                withoutImplied += rows.Count(row => row.ImpliedVolatility is null);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                failures.Add(new OptionSnapshotFailure(symbol, exception.GetType().Name + ": " + exception.Message));
            }
        }

        var expired = await store.DeleteOlderThanAsync(date.AddYears(-RetentionYears), RetentionBatch, cancellationToken);
        return new OptionSnapshotRunResult(
            date, OptionSnapshotSource.EndOfDay, underlyings, skipped, failures.Count, contracts,
            written.Inserted, written.Updated, written.Unchanged, withoutImplied, expired, watch.Elapsed)
        {
            Failures = failures.Take(MaxReportedFailures).ToArray()
        };
    }

    /// <summary>An earlier date has no order book left: its missing rows come from that day's closing prices.</summary>
    private async Task<OptionSnapshotRunResult> RunPastDateAsync(DateOnly date, Stopwatch watch, CancellationToken cancellationToken)
    {
        var result = await backfill.ExecuteAsync(
            new OptionSnapshotBackfillRequest(date, date, null, DryRun: false, MaximumDates: 1), cancellationToken);
        return new OptionSnapshotRunResult(
            date, OptionSnapshotSource.Backfill, result.Underlyings.Count(item => item.Rows > 0), 0, result.UnderlyingsFailed,
            result.RowsComputed, result.Inserted, 0, result.RowsComputed - result.Inserted, 0, 0, watch.Elapsed)
        {
            Failures = result.Failures
        };
    }
}

/// <summary>
/// Use case: the history backfill (Feature 172; OQ-211, OQ-220). For each past trading date, the stored contracts
/// that traded that day get a row from the day's closing prices: implied volatility at the option's close, historical
/// volatility as of that date (no look-ahead), the rate in force then or the earliest governed rate. A date before a
/// price adjustment of the underlying, or before a logged change of a contract's terms, is skipped: the stored strike
/// may not be the one of that day. Bounded per call and restartable; a dry run writes nothing.
/// </summary>
public sealed class OptionDailyAnalyticsBackfillUseCase(
    IOptionAnalyticsHistoryReader history,
    IOptionDailyAnalyticsStore store,
    OptionAnalyticsCalculator calculator,
    IAdjustedPriceService adjustedPrices,
    TimeProvider timeProvider) : IOptionDailyAnalyticsBackfillUseCase
{
    private static readonly TimeSpan MarketOffset = TimeSpan.FromHours(3.5);

    /// <summary>Trading days of the underlying's history searched for price adjustments.</summary>
    public const int AdjustmentLookbackTradingDays = 750;

    public async Task<OptionSnapshotBackfillResult> ExecuteAsync(OptionSnapshotBackfillRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentOutOfRangeException.ThrowIfLessThan(request.MaximumDates, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(request.MaximumDates, OptionSnapshotBackfillRequest.MaximumDatesLimit);
        if (request is { From: { } first, To: { } last } && first > last)
            throw new ArgumentOutOfRangeException(nameof(request), "The first date is after the last date.");

        var watch = Stopwatch.StartNew();
        var now = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(now.ToOffset(MarketOffset).DateTime);
        var to = request.To ?? (await store.GetEarliestEndOfDayDateAsync(cancellationToken) ?? today).AddDays(-1);
        var dates = await history.ListOptionTradingDatesAsync(request.From, to, cancellationToken);
        var handled = dates.Take(request.MaximumDates).ToArray();
        var earliestRate = await history.GetFirstRiskFreeRateAsync(cancellationToken);

        var cutoffs = new Dictionary<string, DateOnly?>(StringComparer.Ordinal);
        var stats = new Dictionary<string, Tally>(StringComparer.Ordinal);
        var failures = new List<OptionSnapshotFailure>();
        int computed = 0, missing = 0, inserted = 0;
        foreach (var date in handled)
        {
            foreach (var group in await history.GetTradedContractsAsync(date, request.UnderlyingSymbol, cancellationToken))
            {
                if (!stats.TryGetValue(group.UnderlyingSymbol, out var tally))
                    stats[group.UnderlyingSymbol] = tally = new Tally();
                try
                {
                    if (!cutoffs.TryGetValue(group.UnderlyingSymbol, out var cutoff))
                        cutoffs[group.UnderlyingSymbol] = cutoff = await LastAdjustmentAsync(group.UnderlyingSymbol, today, cancellationToken);
                    if (cutoff is { } exDate && date < exDate)
                    {
                        tally.SkippedForAdjustment++;
                        continue;
                    }

                    if (group.UnderlyingTrade is not { ClosingPrice: > 0 } underlyingTrade)
                    {
                        tally.WithoutUnderlyingPrice++;
                        continue;
                    }

                    var contracts = group.Contracts.Where(contract => IsUsable(contract, date)).ToArray();
                    if (contracts.Length == 0) continue;

                    var rows = await ComputeAsync(group, contracts, underlyingTrade.ClosingPrice, date, earliestRate, cancellationToken);
                    computed += rows.Length;
                    tally.Rows += rows.Length;
                    tally.DaysWithRows++;
                    if (HasSeriesValue(rows, OptionSide.Call)) tally.CallSeriesDays++;
                    if (HasSeriesValue(rows, OptionSide.Put)) tally.PutSeriesDays++;

                    if (request.DryRun)
                    {
                        missing += await store.CountMissingAsync(
                            rows.Select(row => (row.ContractInstrumentId, row.TradingDate)).ToArray(), cancellationToken);
                    }
                    else
                    {
                        var written = await store.InsertMissingAsync(rows, now, cancellationToken);
                        inserted += written.Inserted;
                        missing += written.Inserted;
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    failures.Add(new OptionSnapshotFailure(
                        group.UnderlyingSymbol, $"{date:yyyy-MM-dd} {exception.GetType().Name}: {exception.Message}"));
                }
            }
        }

        return new OptionSnapshotBackfillResult(
            request.DryRun,
            handled.Length == 0 ? request.From : handled[0],
            handled.Length == 0 ? to : handled[^1],
            handled.Length,
            dates.Count > handled.Length ? dates[handled.Length] : null,
            computed,
            missing,
            inserted,
            failures.Select(failure => failure.UnderlyingSymbol).Distinct(StringComparer.Ordinal).Count(),
            stats
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => new OptionSnapshotBackfillUnderlying(
                    pair.Key, pair.Value.DaysWithRows, pair.Value.CallSeriesDays, pair.Value.PutSeriesDays, pair.Value.Rows,
                    pair.Value.SkippedForAdjustment, pair.Value.WithoutUnderlyingPrice))
                .ToArray(),
            watch.Elapsed)
        {
            Failures = failures.Take(OptionDailyAnalyticsSnapshotUseCase.MaxReportedFailures).ToArray()
        };
    }

    /// <summary>
    /// Listed on the date, traded on it, and its terms were not changed after it: only then is the stored strike the
    /// one of that day.
    /// </summary>
    internal static bool IsUsable(OptionHistoricalContract contract, DateOnly date) =>
        contract.BeginDate <= date && date <= contract.ExpiryDate &&
        contract.Trade is { ClosingPrice: > 0, Volume: > 0 } &&
        (contract.LastTermChangeAt is not { } changedAt ||
         DateOnly.FromDateTime(changedAt.ToOffset(MarketOffset).DateTime) <= date);

    private async Task<OptionDailySnapshot[]> ComputeAsync(
        OptionHistoricalUnderlying group,
        OptionHistoricalContract[] contracts,
        decimal underlyingClose,
        DateOnly date,
        RiskFreeRate? earliestRate,
        CancellationToken cancellationToken)
    {
        var market = contracts
            .Select(contract => new OptionMarketContract(
                contract.Symbol, contract.Side, contract.StrikePrice, contract.ExpiryDate, contract.ContractSize,
                0, contract.Trade.ClosingPrice, [], date, contract.InstrumentId))
            .ToArray();
        // No order-book time: the book of a past date is gone, so the context reads it as not current.
        var snapshot = new OptionMarketSnapshot(
            group.UnderlyingSymbol,
            group.UnderlyingIsin,
            new OptionUnderlyingQuote(underlyingClose, date, new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), MarketOffset)),
            [],
            market,
            null,
            null,
            group.UnderlyingInstrumentId);
        var context = await calculator.LoadAsync(snapshot, cancellationToken, earliestRate);
        return contracts
            .Select((contract, index) => OptionDailySnapshotMapper.From(
                OptionAnalyticsCalculator.Analyze(market[index], context, 1, OptionPriceBasis.AtClose(contract.Trade.ClosingPrice)),
                contract.InstrumentId,
                group.UnderlyingInstrumentId,
                null,
                null,
                // No history of open interest is stored.
                null,
                contract.Trade,
                OptionSnapshotSource.Backfill))
            .ToArray();
    }

    /// <summary>The latest ex-date of a price-changing adjustment of the underlying (applied or provisional), or null.</summary>
    private async Task<DateOnly?> LastAdjustmentAsync(string underlyingSymbol, DateOnly today, CancellationToken cancellationToken)
    {
        var result = await adjustedPrices.GetDailySeriesAsync(
            new AdjustedPriceRequest(underlyingSymbol, null, today, AdjustmentLookbackTradingDays), cancellationToken);
        if (result.Series is not { } series) return null;
        var exDates = series.EventsApplied.Where(item => item.Factor != 1m).Select(item => item.ExDate)
            .Concat(series.ProvisionalAdjustments.Select(item => item.ExDate))
            .ToArray();
        return exDates.Length == 0 ? null : exDates.Max();
    }

    private static bool HasSeriesValue(IEnumerable<OptionDailySnapshot> rows, OptionSide side) =>
        ImpliedVolatilityHistory.DailySeries(rows
            .Where(row => row.Side == side && row.ImpliedVolatility is not null)
            .Select(row => new ImpliedVolatilityObservation(
                row.TradingDate, row.ExpiryDate, row.StrikePrice, row.UnderlyingPrice, row.ImpliedVolatility!.Value, string.Empty, true)))
            .Count > 0;

    private sealed class Tally
    {
        public int DaysWithRows;
        public int CallSeriesDays;
        public int PutSeriesDays;
        public int Rows;
        public int SkippedForAdjustment;
        public int WithoutUnderlyingPrice;
    }
}
