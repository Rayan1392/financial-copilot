using FinancialCopilot.Application.FinancialData.MarketPrices;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Pricing;
using FinancialCopilot.Domain.Financial.Options.RiskFreeRates;
using FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;
using FinancialCopilot.Domain.Financial.Services;

namespace FinancialCopilot.Application.FinancialData.Options.Analytics;

/// <summary>
/// What the figures of one underlying's contracts are computed from: the underlying's price and trading date, the rate
/// in force on that date, the HV windows of the adjusted series with their quality, the stored trading states, the
/// order-book freshness (Feature 168 rule) and the fees. Loaded once per answer; a fixed number of reads.
/// </summary>
internal sealed record OptionAnalyticsContext(
    string UnderlyingSymbol,
    decimal UnderlyingPrice,
    DateOnly TradingDate,
    DateTimeOffset ObservedAt,
    decimal? RiskFreeAnnualRate,
    DateOnly? RiskFreeEffectiveFrom,
    IReadOnlyList<VolatilityEstimate> HistoricalVolatility,
    IReadOnlyList<VolatilityWindowQuality> WindowQuality,
    InstrumentStateOnDate UnderlyingState,
    IReadOnlyDictionary<Guid, InstrumentStateOnDate> ContractStates,
    bool BookIsCurrent,
    DateTimeOffset? OrderBookObservedAt,
    OptionFeeRates Fees,
    OptionUnderlyingClass UnderlyingClass);

/// <summary>Loads the <see cref="OptionAnalyticsContext"/> of a snapshot and builds the payload of each contract.</summary>
public sealed class OptionAnalyticsCalculator(
    IAdjustedPriceService adjustedPrices,
    IInstrumentTradingStateReader tradingStates,
    OptionAnswersOptions answersOptions,
    IRiskFreeRateProvider? riskFreeRates = null)
{
    private static readonly InstrumentStateOnDate UnknownState = new(null, null);

    /// <param name="earliestRate">
    /// Feature 172 backfill (OQ-211): the first governed rate, used for a trading date before any rate was in force.
    /// </param>
    internal async Task<OptionAnalyticsContext> LoadAsync(
        OptionMarketSnapshot snapshot, CancellationToken cancellationToken, RiskFreeRate? earliestRate = null)
    {
        var underlying = snapshot.Underlying ?? throw new InvalidOperationException("Analytics need an underlying quote.");
        var tradingDate = underlying.TradingDate;

        decimal? rate = answersOptions.RiskFreeAnnualRate;
        DateOnly? rateFrom = null;
        if (riskFreeRates is not null &&
            await riskFreeRates.GetEffectiveRateAsync(tradingDate, cancellationToken) is { } governed)
        {
            rate = governed.AnnualEffectiveRate;
            rateFrom = governed.EffectiveFrom;
        }
        else if (earliestRate is not null)
        {
            rate = earliestRate.AnnualEffectiveRate;
            rateFrom = earliestRate.EffectiveFrom;
        }

        // The longest window (90 returns) needs 91 closes; bounded well under the 120-day limit of the spec.
        var windowDays = HistoricalVolatility.StandardWindows.Max() + 1;
        var adjusted = await adjustedPrices.GetDailySeriesAsync(
            new AdjustedPriceRequest(snapshot.UnderlyingSymbol, null, tradingDate, windowDays), cancellationToken);
        var series = adjusted.Series;
        var estimates = HistoricalVolatility.ForStandardWindows(series?.AdjustedCloses ?? [], answersOptions.TradingDaysPerYear);

        var instrumentIds = snapshot.Contracts
            .Select(contract => contract.InstrumentId)
            .OfType<Guid>()
            .Concat(snapshot.UnderlyingInstrumentId is { } id ? [id] : [])
            .Distinct()
            .ToArray();
        var states = await tradingStates.GetOnDateAsync(instrumentIds, tradingDate, cancellationToken);

        IReadOnlyList<VolatilityWindowQuality> quality = [];
        if (series is { Points.Count: > 0 })
        {
            var bands = snapshot.UnderlyingInstrumentId is { } underlyingId
                ? await tradingStates.GetBandsAsync(
                    underlyingId, series.Points[0].TradingDate, series.Points[^1].TradingDate, cancellationToken)
                : new Dictionary<DateOnly, DailyPriceBand>();
            var days = series.Points
                .Select(point => new VolatilityWindowDay(point.TradingDate, point.RawClose, bands.GetValueOrDefault(point.TradingDate)))
                .ToArray();
            var exDates = series.EventsApplied.Select(item => item.ExDate).ToArray();
            var provisional = series.ProvisionalAdjustments.Select(item => item.ExDate).ToArray();
            quality = HistoricalVolatility.StandardWindows
                .Select(window => VolatilityWindowQuality.Of(days, window, exDates, provisional))
                .ToArray();
        }

        return new OptionAnalyticsContext(
            snapshot.UnderlyingSymbol,
            underlying.LastPrice,
            tradingDate,
            underlying.ObservedAt,
            rate,
            rateFrom,
            estimates,
            quality,
            snapshot.UnderlyingInstrumentId is { } underlyingInstrument
                ? states.GetValueOrDefault(underlyingInstrument) ?? UnknownState
                : UnknownState,
            states,
            OptionComparisonPolicy.IsOrderBookCurrent(snapshot.OrderBookObservedAt, tradingDate),
            snapshot.OrderBookObservedAt,
            answersOptions.Fees,
            OptionUnderlyingClassifier.FromIsin(snapshot.UnderlyingIsin));
    }

    internal static OptionPriceBasis Basis(OptionMarketContract contract, OptionAnalyticsContext context)
    {
        var level1 = contract.Levels.FirstOrDefault(level => level.Level == OptionOrderBookLevel.MinLevel);
        return PriceBasisPolicy.Choose(
            level1?.BidPrice, level1?.AskPrice, context.BookIsCurrent, contract.LastPrice, contract.LastTradeDate, context.TradingDate);
    }

    internal static ContractAnalytics Calculate(
        OptionMarketContract contract, OptionPriceBasis basis, OptionAnalyticsContext context, int quantity) =>
        ContractAnalyticsCalculator.Calculate(new ContractAnalyticsInputs(
            new ListedOptionTerms(Right(contract.Side), contract.StrikePrice, contract.ContractSize, contract.ExpiryDate),
            context.UnderlyingPrice,
            context.TradingDate,
            context.RiskFreeAnnualRate,
            context.HistoricalVolatility,
            basis,
            new OptionTradingCosts(context.Fees.Trade, context.Fees.Exercise, context.Fees.TransferTaxFor(context.UnderlyingClass)),
            quantity));

    /// <param name="basisOverride">Feature 172 backfill: the closing-price basis of a past date, which has no book.</param>
    internal static OptionContractAnalysis Analyze(
        OptionMarketContract contract, OptionAnalyticsContext context, int quantity, OptionPriceBasis? basisOverride = null)
    {
        var basis = basisOverride ?? Basis(contract, context);
        var result = Calculate(contract, basis, context, quantity);
        var contractState = contract.InstrumentId is { } id
            ? context.ContractStates.GetValueOrDefault(id) ?? UnknownState
            : UnknownState;
        var flags = OptionDataQuality.Flags(basis, context.UnderlyingPrice, context.UnderlyingState, contractState, context.HistoricalVolatility);
        return OptionAnalyticsPayloadMapper.Contract(contract, context, basis, result, flags);
    }

    internal static OptionRight Right(OptionSide side) => side == OptionSide.Call ? OptionRight.Call : OptionRight.Put;

    internal static string Normalize(string symbol) => PersianSymbolNormalizer.Normalize(symbol);

    /// <summary>Persian and Arabic-Indic digits as ASCII: stored contract symbols use ASCII digits («ضمخا9021»).</summary>
    internal static string AsciiDigits(string text) => string.Concat(text.Select(character => character switch
    {
        >= '۰' and <= '۹' => (char)('0' + character - '۰'),
        >= '٠' and <= '٩' => (char)('0' + character - '٠'),
        _ => character
    }));
}

/// <summary>Use case: the figures of one contract named by its own symbol (for example «ضمخا9021»).</summary>
public sealed class OptionContractAnalyticsUseCase(
    IOptionMarketSnapshotReader reader,
    OptionAnalyticsCalculator calculator) : IOptionContractAnalyticsUseCase
{
    public async Task<OptionContractAnalysisOutcome> ExecuteAsync(
        OptionContractAnalysisQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentOutOfRangeException.ThrowIfLessThan(query.Quantity, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(query.Quantity, ContractAnalyticsCalculator.MaxQuantity);

        if (await reader.FindContractAsync(OptionAnalyticsCalculator.AsciiDigits(query.ContractSymbol), cancellationToken) is not { } reference)
            return new OptionContractAnalysisOutcome(null, OptionAnalyticsFailure.UnknownContract);

        var snapshot = await reader.GetAsync(reference.UnderlyingSymbol, reference.ExpiryDate, 1, cancellationToken);
        var wanted = OptionAnalyticsCalculator.Normalize(reference.ContractSymbol);
        var contract = snapshot?.Contracts.FirstOrDefault(item => OptionAnalyticsCalculator.Normalize(item.Symbol) == wanted);
        if (snapshot is null || contract is null)
            return new OptionContractAnalysisOutcome(null, OptionAnalyticsFailure.UnknownContract);
        if (snapshot.Underlying is not { LastPrice: > 0 } underlying)
            return new OptionContractAnalysisOutcome(null, OptionAnalyticsFailure.NoUnderlyingPrice);
        if (contract.ExpiryDate < underlying.TradingDate)
            return new OptionContractAnalysisOutcome(null, OptionAnalyticsFailure.ContractExpired);

        var context = await calculator.LoadAsync(snapshot, cancellationToken);
        return new OptionContractAnalysisOutcome(
            OptionAnalyticsCalculator.Analyze(contract, context, query.Quantity), OptionAnalyticsFailure.None);
    }
}

/// <summary>Use case: the figures of every contract of one expiry and side of an underlying (API).</summary>
public sealed class OptionChainAnalyticsUseCase(
    IOptionMarketSnapshotReader reader,
    OptionAnalyticsCalculator calculator) : IOptionChainAnalyticsUseCase
{
    public async Task<OptionChainAnalysisOutcome> ExecuteAsync(OptionChainAnalysisQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var snapshot = await reader.GetAsync(query.UnderlyingSymbol, query.ExpiryDate, 1, cancellationToken);
        if (snapshot is null)
            return new OptionChainAnalysisOutcome(null, OptionAnalyticsFailure.NoOptionContracts, []);
        if (snapshot.Contracts.Count == 0)
            return new OptionChainAnalysisOutcome(null, OptionAnalyticsFailure.ExpiryNotListed, snapshot.AvailableExpiryDates);
        if (snapshot.Underlying is not { LastPrice: > 0 } underlying)
            return new OptionChainAnalysisOutcome(null, OptionAnalyticsFailure.NoUnderlyingPrice, snapshot.AvailableExpiryDates);

        var context = await calculator.LoadAsync(snapshot, cancellationToken);
        var expiry = snapshot.Contracts.Min(contract => contract.ExpiryDate);
        var rows = snapshot.Contracts
            .Where(contract => contract.Side == query.Side && contract.ExpiryDate >= underlying.TradingDate)
            .OrderBy(contract => contract.StrikePrice)
            .ThenBy(contract => contract.Symbol, StringComparer.Ordinal)
            .Select(contract => OptionAnalyticsCalculator.Analyze(contract, context, 1))
            .ToArray();
        return new OptionChainAnalysisOutcome(
            new OptionChainAnalysis(OptionChainAnalysis.CurrentVersion, snapshot.UnderlyingSymbol, expiry, query.Side, snapshot.AvailableExpiryDates, rows),
            OptionAnalyticsFailure.None,
            snapshot.AvailableExpiryDates);
    }
}

/// <summary>
/// Use case: HV 30/60/90 of an underlying with their quality, and the ATM implied volatility of every listed expiry,
/// calls and puts separately, from the contract whose strike is nearest the price (no interpolation).
/// </summary>
public sealed class UnderlyingVolatilityUseCase(
    IOptionMarketSnapshotReader reader,
    OptionAnalyticsCalculator calculator,
    IOptionDailyAnalyticsStore? snapshots = null) : IUnderlyingVolatilityUseCase
{
    /// <summary>Every listed expiry is read; the exchange lists far fewer than this.</summary>
    public const int MaxExpiries = 12;

    public async Task<OptionVolatilityOutcome> ExecuteAsync(string underlyingSymbol, CancellationToken cancellationToken)
    {
        var snapshot = await reader.GetAsync(underlyingSymbol, null, MaxExpiries, cancellationToken);
        if (snapshot is null || snapshot.Contracts.Count == 0)
            return new OptionVolatilityOutcome(null, OptionAnalyticsFailure.NoOptionContracts);
        if (snapshot.Underlying is not { LastPrice: > 0 } underlying)
            return new OptionVolatilityOutcome(null, OptionAnalyticsFailure.NoUnderlyingPrice);

        var context = await calculator.LoadAsync(snapshot, cancellationToken);
        var rows = snapshot.Contracts
            .Where(contract => contract.ExpiryDate >= underlying.TradingDate)
            .GroupBy(contract => (contract.ExpiryDate, contract.Side))
            .OrderBy(group => group.Key.ExpiryDate)
            .ThenBy(group => group.Key.Side)
            .Select(group => AtTheMoney(NearestStrike(group, underlying.LastPrice), context))
            .ToArray();
        var flags = OptionDataQuality.UnderlyingFlags(underlying.LastPrice, context.UnderlyingState, context.HistoricalVolatility);
        return new OptionVolatilityOutcome(
            new OptionVolatilityAnalysis(
                snapshot.UnderlyingSymbol,
                underlying.LastPrice,
                underlying.TradingDate,
                underlying.ObservedAt,
                OptionAnalyticsPayloadMapper.HistoricalVolatility(context),
                rows,
                flags.Select(OptionAnalyticsCodes.Of).ToArray(),
                OptionAnalyticsPayloadMapper.Inputs(context, null),
                await ImpliedVolatilityHistoryAsync(snapshot.UnderlyingSymbol, cancellationToken)),
            OptionAnalyticsFailure.None);
    }

    /// <summary>
    /// Feature 172: the implied volatility of calls and of puts against the underlying own snapshot history. Null
    /// while the underlying has no daily snapshot, so the answer stays as it was before the snapshot job ran.
    /// </summary>
    private async Task<IReadOnlyList<OptionImpliedVolatilityHistoryView>?> ImpliedVolatilityHistoryAsync(
        string underlyingSymbol, CancellationToken cancellationToken)
    {
        if (snapshots is null) return null;
        var window = await snapshots.ReadImpliedVolatilityWindowAsync(
            underlyingSymbol, ImpliedVolatilityHistory.WindowTradingDays, cancellationToken);
        if (window.WindowFrom is null) return null;
        return new[] { OptionSide.Call, OptionSide.Put }
            .Select(side => OptionAnalyticsPayloadMapper.VolatilityHistory(
                side,
                ImpliedVolatilityHistory.Summarize(
                    ImpliedVolatilityHistory.DailySeries(window.Observations.Where(item => item.Side == side).Select(item => item.Observation)),
                    window.WindowFrom,
                    window.WindowTo)))
            .ToArray();
    }

    /// <summary>The strike nearest the price; on a tie the lower strike, then the symbol, so the choice is stable.</summary>
    internal static OptionMarketContract NearestStrike(IEnumerable<OptionMarketContract> contracts, decimal price) =>
        contracts
            .OrderBy(contract => Math.Abs(contract.StrikePrice - price))
            .ThenBy(contract => contract.StrikePrice)
            .ThenBy(contract => contract.Symbol, StringComparer.Ordinal)
            .First();

    private static OptionAtTheMoneyVolatility AtTheMoney(OptionMarketContract contract, OptionAnalyticsContext context)
    {
        var basis = OptionAnalyticsCalculator.Basis(contract, context);
        var result = OptionAnalyticsCalculator.Calculate(contract, basis, context, 1);
        var state = contract.InstrumentId is { } id ? context.ContractStates.GetValueOrDefault(id) : null;
        var flags = OptionDataQuality.ContractFlags(basis, state ?? new InstrumentStateOnDate(null, null));
        return new OptionAtTheMoneyVolatility(
            contract.ExpiryDate,
            result.DaysToExpiry,
            contract.Side,
            contract.Symbol,
            contract.StrikePrice,
            OptionAnalyticsCodes.Of(basis.Kind),
            OptionAnalyticsPayloadMapper.Implied(result.ImpliedAtBasis),
            flags.Select(OptionAnalyticsCodes.Of).ToArray());
    }
}
