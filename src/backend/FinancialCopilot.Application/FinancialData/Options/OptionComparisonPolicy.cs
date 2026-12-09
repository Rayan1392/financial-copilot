using FinancialCopilot.Application.FinancialData.MarketPrices;
using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.Application.FinancialData.Options;

/// <summary>Result of walking the order book for a quantity.</summary>
public readonly record struct OptionFill(OptionRowState State, decimal? Price, long AvailableVolume);

/// <summary>
/// Pure rules of the option comparison (Feature 168): order-book fill, the measures of each view
/// with fees, the annualization floor, the highlights and the freshness rule. No I/O; the web
/// card, the Telegram text, the API and the discount alert all go through here.
/// </summary>
public static class OptionComparisonPolicy
{
    // Iran Standard Time, fixed offset (no daylight saving).
    private static readonly TimeSpan MarketOffset = TimeSpan.FromHours(3.5);
    private const decimal DaysPerYear = 365m;

    /// <summary>
    /// BUG-137: the highest order price that can still make sense. A put pays at most its strike and a call is never
    /// worth more than the share, so an order at or above this bound is a mistyped or placeholder order.
    /// </summary>
    /// <remarks>Null (no bound) for a call when the share price is unknown.</remarks>
    public static decimal? MaxPlausiblePrice(OptionSide side, decimal strikePrice, decimal? underlyingPrice) =>
        side == OptionSide.Put ? strikePrice : underlyingPrice;

    /// <summary>An order price strictly below the bound is plausible; one at the bound is not.</summary>
    public static bool IsPlausible(decimal price, decimal? maxPlausiblePrice) =>
        maxPlausiblePrice is not { } bound || price < bound;

    /// <summary>
    /// Volume-weighted price for <paramref name="quantity"/> contracts over the levels, best
    /// first: the ask side for a buyer, the bid side for a writer. Levels at or above
    /// <paramref name="maxPlausiblePrice"/> are skipped (BUG-137); when only such levels exist the
    /// state is <see cref="OptionRowState.ImplausibleOrder"/> with the best of them as the price.
    /// </summary>
    public static OptionFill Fill(
        IReadOnlyList<OptionOrderBookLevel> levels, int quantity, bool askSide, decimal? maxPlausiblePrice = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(quantity, 1);

        long available = 0;
        long remaining = quantity;
        decimal value = 0;
        (decimal Price, long Volume)? implausible = null;
        foreach (var level in levels.OrderBy(level => level.Level))
        {
            var price = askSide ? level.AskPrice : level.BidPrice;
            var volume = askSide ? level.AskVolume : level.BidVolume;
            if (price is not { } levelPrice || volume is not { } levelVolume || levelVolume <= 0) continue;
            if (!IsPlausible(levelPrice, maxPlausiblePrice))
            {
                implausible ??= (levelPrice, levelVolume);
                continue;
            }

            available += levelVolume;
            var taken = Math.Min(levelVolume, remaining);
            value += taken * levelPrice;
            remaining -= taken;
        }

        if (available == 0)
            return implausible is { } order
                ? new OptionFill(OptionRowState.ImplausibleOrder, order.Price, order.Volume)
                : new OptionFill(OptionRowState.NoOrder, null, 0);
        return remaining > 0
            ? new OptionFill(OptionRowState.NotFillable, null, available)
            : new OptionFill(OptionRowState.Fillable, value / quantity, available);
    }

    /// <summary>
    /// Order volume at the price where <see cref="Fill"/> starts: the first level with a plausible order on the side.
    /// Null without one.
    /// </summary>
    public static long? TopVolume(IReadOnlyList<OptionOrderBookLevel> levels, bool askSide, decimal? maxPlausiblePrice = null) =>
        levels
            .OrderBy(level => level.Level)
            .Select(level => askSide ? (Price: level.AskPrice, Volume: level.AskVolume) : (Price: level.BidPrice, Volume: level.BidVolume))
            .FirstOrDefault(order => order.Price is { } price && order.Volume > 0 && IsPlausible(price, maxPlausiblePrice))
            .Volume;

    /// <summary>
    /// The order book is current when its last successful sync is not older than the trading
    /// session of the underlying's latest quote. On a closed day the last session's book counts.
    /// </summary>
    public static bool IsOrderBookCurrent(DateTimeOffset? orderBookObservedAt, DateOnly underlyingTradingDate) =>
        orderBookObservedAt is { } observedAt &&
        DateOnly.FromDateTime(observedAt.ToOffset(MarketOffset).DateTime) >= underlyingTradingDate;

    public static OptionComparison Build(
        OptionMarketSnapshot snapshot,
        OptionComparisonQuery query,
        OptionAnswersOptions options,
        OptionTheoreticalInputs? theoreticalInputs)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.Underlying is not { LastPrice: > 0 } underlying)
            throw new InvalidOperationException("A comparison needs a positive underlying price.");

        var fees = options.Fees;
        var underlyingClass = OptionUnderlyingClassifier.FromIsin(snapshot.UnderlyingIsin);
        var bookIsCurrent = IsOrderBookCurrent(snapshot.OrderBookObservedAt, underlying.TradingDate);
        var context = new RowContext(
            underlying.LastPrice, query.QuantityInContracts, fees, fees.TransferTaxFor(underlyingClass),
            options.AnnualizationFloorDays, bookIsCurrent, query.ContractSymbol, theoreticalInputs);

        var views = new[] { OptionComparisonView.Call, OptionComparisonView.Put, OptionComparisonView.CoveredCall }
            .Select(view => new OptionComparisonViewResult(view, BuildExpiries(snapshot, view, underlying.TradingDate, context)))
            .ToArray();

        return new OptionComparison(
            OptionComparison.CurrentVersion,
            snapshot.UnderlyingSymbol,
            underlyingClass,
            underlying.LastPrice,
            underlying.TradingDate,
            underlying.ObservedAt,
            query.QuantityInContracts,
            query.View,
            views,
            snapshot.AvailableExpiryDates,
            fees,
            bookIsCurrent,
            snapshot.OrderBookObservedAt,
            snapshot.OpenInterestObservedAt,
            theoreticalInputs,
            query.ExpiryDate);
    }

    private static OptionComparisonExpiry[] BuildExpiries(
        OptionMarketSnapshot snapshot, OptionComparisonView view, DateOnly tradingDate, RowContext context)
    {
        var side = view == OptionComparisonView.Put ? OptionSide.Put : OptionSide.Call;
        return snapshot.Contracts
            .Where(contract => contract.Side == side)
            .GroupBy(contract => contract.ExpiryDate)
            .OrderBy(group => group.Key)
            .Select(group =>
            {
                var days = Math.Max(0, group.Key.DayNumber - tradingDate.DayNumber);
                var nearest = group.MinBy(contract => Math.Abs(contract.StrikePrice - context.UnderlyingPrice))?.Symbol;
                var rows = group
                    .OrderBy(contract => contract.StrikePrice)
                    .Select(contract => BuildRow(contract, view, days, contract.Symbol == nearest, context))
                    .ToArray();
                return new OptionComparisonExpiry(group.Key, days, ApplyHighlights(rows, view));
            })
            .ToArray();
    }

    private static OptionComparisonRow BuildRow(
        OptionMarketContract contract, OptionComparisonView view, int days, bool nearestToMoney, RowContext context)
    {
        var askSide = view != OptionComparisonView.CoveredCall;
        var bound = MaxPlausiblePrice(contract.Side, contract.StrikePrice, context.UnderlyingPrice);
        var fill = context.BookIsCurrent
            ? Fill(contract.Levels, context.Quantity, askSide, bound)
            : new OptionFill(OptionRowState.NoOrder, null, 0);
        var row = new OptionComparisonRow(
            contract.Symbol, contract.StrikePrice, contract.ContractSize, contract.OpenInterest,
            fill.State, fill.Price, fill.AvailableVolume, contract.LastPrice, nearestToMoney,
            context.RequestedContract is { } requested && string.Equals(requested, contract.Symbol, StringComparison.Ordinal),
            [],
            TopVolume: context.BookIsCurrent
                ? fill.State == OptionRowState.ImplausibleOrder ? fill.AvailableVolume : TopVolume(contract.Levels, askSide, bound)
                : null,
            TradedVolume: contract.TradedVolume);
        // An implausible order keeps its quoted price for display but gets no measures (BUG-137). The model price
        // does not depend on the order, so it stays; no volatility can explain the order, so none is shown.
        if (fill.State == OptionRowState.ImplausibleOrder && fill.Price is { } quoted)
            return row with
            {
                TheoreticalPrice = Theoretical(contract.Side, context.UnderlyingPrice, contract.StrikePrice, days, quoted,
                    context.TheoreticalInputs).Price
            };
        if (fill.State != OptionRowState.Fillable || fill.Price is not { } price || price <= 0)
            return row;

        var spot = context.UnderlyingPrice;
        var strike = contract.StrikePrice;
        var annualize = days >= Math.Max(1, context.AnnualizationFloorDays) ? DaysPerYear / days : (decimal?)null;
        var theoretical = Theoretical(contract.Side, spot, strike, days, price, context.TheoreticalInputs);

        switch (view)
        {
            case OptionComparisonView.Call:
            {
                var cost = strike * (1 + context.Fees.Exercise) + price * (1 + context.Fees.Trade);
                var intrinsic = Math.Max(spot - strike, 0);
                var timeValue = price - intrinsic;
                var perContract = contract.ContractSize * context.Quantity;
                return row with
                {
                    EffectivePurchaseCost = cost,
                    BreakEvenDistance = (cost - spot) / spot,
                    IntrinsicValue = intrinsic,
                    TimeValue = timeValue,
                    // The price of deferring the strike payment; meaningful only when the call is in the money.
                    ImpliedAnnualRate = annualize is { } factor && spot > strike ? timeValue / strike * factor : null,
                    Leverage = spot / price,
                    CashNow = price * (1 + context.Fees.Trade) * perContract,
                    CashAtExpiry = strike * (1 + context.Fees.Exercise) * perContract,
                    TheoreticalPrice = theoretical.Price,
                    ImpliedVolatility = theoretical.ImpliedVolatility
                };
            }

            case OptionComparisonView.Put:
            {
                // The put holder delivers the underlying at exercise and pays the transfer tax on a share.
                var costs = new FinancialCopilot.Domain.Financial.Options.Analytics.OptionTradingCosts(
                    context.Fees.Trade, context.Fees.Exercise, context.TransferTax);
                var paid = costs.PremiumPaid(price);
                var sale = costs.PutEffectiveSalePrice(strike, price);
                return row with
                {
                    EffectiveSalePrice = sale,
                    DistanceFromMarket = (sale - spot) / spot,
                    ProtectionCost = paid / spot,
                    ProtectionCostAnnualized = annualize is { } factor ? paid / spot * factor : null,
                    TheoreticalPrice = theoretical.Price,
                    ImpliedVolatility = theoretical.ImpliedVolatility
                };
            }

            default:
            {
                // The call writer delivers the underlying if exercised.
                var premium = price * (1 - context.Fees.Trade);
                var ifExercised = (strike * (1 - context.Fees.Exercise - context.TransferTax) + premium - spot) / spot;
                var ifNotExercised = premium / spot;
                return row with
                {
                    PremiumIncome = premium,
                    YieldIfExercised = ifExercised,
                    YieldIfExercisedAnnualized = annualize is { } factor ? ifExercised * factor : null,
                    YieldIfNotExercised = ifNotExercised,
                    YieldIfNotExercisedAnnualized = annualize is { } rate ? ifNotExercised * rate : null,
                    DownsideCushion = premium / spot,
                    TheoreticalPrice = theoretical.Price,
                    ImpliedVolatility = theoretical.ImpliedVolatility
                };
            }
        }
    }

    private static OptionComparisonRow[] ApplyHighlights(OptionComparisonRow[] rows, OptionComparisonView view)
    {
        var labels = rows.ToDictionary(row => row.Symbol, _ => new List<string>(), StringComparer.Ordinal);

        void Mark(string label, Func<OptionComparisonRow, decimal?> measure, bool lowest)
        {
            var candidates = rows.Where(row => row.State == OptionRowState.Fillable && measure(row) is not null).ToArray();
            // A highlight compares; with a single fillable row there is nothing to compare.
            if (candidates.Length < 2) return;
            var ordered = lowest
                ? candidates.OrderBy(row => measure(row))
                : candidates.OrderByDescending(row => measure(row));
            var winner = ordered
                .ThenByDescending(row => row.AvailableVolume)
                .ThenBy(row => row.Symbol, StringComparer.Ordinal)
                .First();
            labels[winner.Symbol].Add(label);
        }

        switch (view)
        {
            case OptionComparisonView.Call:
                Mark(OptionHighlights.LowestEffectivePurchaseCost, row => row.EffectivePurchaseCost, lowest: true);
                Mark(OptionHighlights.LowestImpliedAnnualRate, row => row.ImpliedAnnualRate, lowest: true);
                break;
            case OptionComparisonView.Put:
                Mark(OptionHighlights.HighestEffectiveSalePrice, row => row.EffectiveSalePrice, lowest: false);
                break;
            default:
                Mark(OptionHighlights.HighestAnnualizedYieldIfExercised, row => row.YieldIfExercisedAnnualized, lowest: false);
                break;
        }

        return rows.Select(row => labels[row.Symbol].Count == 0 ? row : row with { Highlights = labels[row.Symbol] }).ToArray();
    }

    private static (decimal? Price, decimal? ImpliedVolatility) Theoretical(
        OptionSide side, decimal spot, decimal strike, int days, decimal marketPrice, OptionTheoreticalInputs? inputs)
    {
        if (inputs is null || days < 1) return (null, null);

        // Feature 168 prices without a dividend yield (q = 0); the kernel owns the model and its conventions.
        var right = side == OptionSide.Call ? OptionRight.Call : OptionRight.Put;
        var years = PricingConventions.YearsFromCalendarDays(days);
        var rate = PricingConventions.ContinuousRateFromAnnualEffective((double)inputs.RiskFreeAnnualRate);
        var price = PricingInputs.TryCreate(
                (double)spot, (double)strike, years, (double)inputs.HistoricalVolatility, rate, 0, out var pricing) == PricingInputsRejection.None
            ? BlackScholesMerton.Price(right, pricing!)
            : double.NaN;
        var implied = ImpliedVolatilitySolver.Solve(right, (double)marketPrice, (double)spot, (double)strike, years, rate);
        return (
            double.IsFinite(price) ? Math.Round((decimal)price, 2) : null,
            implied.Volatility is { } value ? Math.Round((decimal)value, 4) : null);
    }

    private sealed record RowContext(
        decimal UnderlyingPrice,
        int Quantity,
        OptionFeeRates Fees,
        decimal TransferTax,
        int AnnualizationFloorDays,
        bool BookIsCurrent,
        string? RequestedContract,
        OptionTheoreticalInputs? TheoreticalInputs);
}

/// <summary>Use case: the option comparison of one underlying from the stored market state.</summary>
/// <remarks>
/// Feature 169: the risk-free rate is the one in force on the underlying's trading date in the governed
/// history; the configured rate is used only when the history has no such row (or no provider is wired).
/// Historical volatility uses the shared adjusted closes as of that date (OQ-199), so a capital increase
/// or dividend inside the window does not inflate it; without the service the raw closes are used.
/// </remarks>
public sealed class OptionComparisonUseCase(
    IOptionMarketSnapshotReader reader,
    OptionAnswersOptions options,
    IRiskFreeRateProvider? riskFreeRates = null,
    IAdjustedPriceService? adjustedPrices = null) : IOptionComparisonUseCase
{
    public const int MaxQuantity = 100_000;

    /// <summary>Fewest daily returns that give a historical volatility (Feature 168).</summary>
    public const int MinimumVolatilityReturns = 20;

    public async Task<OptionComparisonOutcome> ExecuteAsync(OptionComparisonQuery query, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(query.QuantityInContracts, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(query.QuantityInContracts, MaxQuantity);

        var snapshot = await reader.GetAsync(query.UnderlyingSymbol, query.ExpiryDate, options.MaxExpiries, cancellationToken);
        if (snapshot is null)
            return new OptionComparisonOutcome(null, OptionComparisonFailure.NoOptionContracts, []);
        if (snapshot.Contracts.Count == 0)
            return new OptionComparisonOutcome(null, OptionComparisonFailure.ExpiryNotListed, snapshot.AvailableExpiryDates);
        if (snapshot.Underlying is not { LastPrice: > 0 })
            return new OptionComparisonOutcome(null, OptionComparisonFailure.NoUnderlyingPrice, snapshot.AvailableExpiryDates);

        var theoretical = await TheoreticalInputsAsync(
            snapshot.UnderlyingSymbol, snapshot.Underlying.TradingDate, cancellationToken);
        var comparison = OptionComparisonPolicy.Build(snapshot, query, options, theoretical);
        return new OptionComparisonOutcome(comparison, OptionComparisonFailure.None, snapshot.AvailableExpiryDates);
    }

    private async Task<decimal?> RiskFreeAnnualRateAsync(DateOnly valuationDate, CancellationToken cancellationToken)
    {
        if (riskFreeRates is not null &&
            await riskFreeRates.GetEffectiveRateAsync(valuationDate, cancellationToken) is { } governed)
            return governed.AnnualEffectiveRate;
        return options.RiskFreeAnnualRate;
    }

    private async Task<OptionTheoreticalInputs?> TheoreticalInputsAsync(
        string underlyingSymbol,
        DateOnly valuationDate,
        CancellationToken cancellationToken)
    {
        if (await RiskFreeAnnualRateAsync(valuationDate, cancellationToken) is not { } rate) return null;

        // Feature 168's HV rule: every supplied close (up to the window + 1), a figure from 20 returns on,
        // and a zero volatility gives no theoretical price.
        var closes = await DailyClosesAsync(underlyingSymbol, valuationDate, options.VolatilityWindowDays + 1, cancellationToken);
        var estimate = HistoricalVolatility.OfSeries(closes, MinimumVolatilityReturns, options.TradingDaysPerYear);
        return estimate.AnnualizedVolatility is { } volatility && volatility > 0
            ? new OptionTheoreticalInputs(rate, Math.Round((decimal)volatility, 4), estimate.ReturnsUsed)
            : null;
    }

    private async Task<IReadOnlyList<decimal>> DailyClosesAsync(
        string underlyingSymbol,
        DateOnly valuationDate,
        int days,
        CancellationToken cancellationToken)
    {
        if (adjustedPrices is null)
            return await reader.GetUnderlyingDailyClosesAsync(underlyingSymbol, days, cancellationToken);

        var adjusted = await adjustedPrices.GetDailySeriesAsync(
            new AdjustedPriceRequest(underlyingSymbol, null, valuationDate, Math.Min(days, AdjustedPriceService.MaxTradingDays)),
            cancellationToken);
        return adjusted.Series?.AdjustedCloses ?? [];
    }
}
