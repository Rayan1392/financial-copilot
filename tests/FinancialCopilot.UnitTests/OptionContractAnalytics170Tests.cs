using FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 170 task 1 — price basis, data-quality flags, moneyness and the per-contract calculator. Fixture values
/// marked "hand-computed" come from an independent Python 3.11 script (math.erfc, bisection IV) with the same inputs:
/// S = 10,000, K = 10,500, 73 days (T = 0.2), annual rate 41.5% (r = ln 1.415), HV90 = 40%, q = 0.
/// </summary>
public sealed class OptionContractAnalytics170Tests
{
    private static readonly DateOnly TradingDate = new(2026, 11, 29);
    private static readonly DateOnly Expiry = TradingDate.AddDays(73);
    private static readonly OptionTradingCosts ShareCosts = new(0.001m, 0.0005m, 0.005m);

    private static readonly IReadOnlyList<VolatilityEstimate> FullHistory =
    [
        new(30, 30, 0.35, HistoricalVolatilityFlag.None),
        new(60, 60, 0.38, HistoricalVolatilityFlag.None),
        new(90, 90, 0.40, HistoricalVolatilityFlag.None)
    ];

    // ── Price basis ──────────────────────────────────────────────────────────

    [Fact]
    public void PriceBasis_CurrentTwoSidedBookWithinTheLimit_UsesTheMid()
    {
        var basis = PriceBasisPolicy.Choose(300m, 320m, bookIsCurrent: true, 305m, TradingDate.AddDays(-1), TradingDate);

        Assert.Equal(OptionPriceBasisKind.Mid, basis.Kind);
        Assert.Equal(310m, basis.Price);
        Assert.Equal(OptionBookCondition.TwoSided, basis.Book);
        Assert.Equal(20m / 310m, basis.RelativeSpread);
        Assert.False(basis.SpreadAboveLimit);
        Assert.False(basis.TradedOnTradingDate);
    }

    [Fact]
    public void PriceBasis_SpreadExactlyAtTheLimit_StillUsesTheMid()
    {
        var basis = PriceBasisPolicy.Choose(190m, 210m, true, null, null, TradingDate);

        Assert.Equal(OptionPriceBasisKind.Mid, basis.Kind);
        Assert.Equal(0.10m, basis.RelativeSpread);
    }

    [Fact]
    public void PriceBasis_SpreadAboveTheLimit_UsesTodaysTrade()
    {
        var basis = PriceBasisPolicy.Choose(100m, 130m, true, 118m, TradingDate, TradingDate);

        Assert.Equal(OptionPriceBasisKind.LastTrade, basis.Kind);
        Assert.Equal(118m, basis.Price);
        Assert.True(basis.SpreadAboveLimit);
        Assert.Equal(100m, basis.Bid);
        Assert.Equal(130m, basis.Ask);
    }

    [Fact]
    public void PriceBasis_OneSidedBook_UsesTodaysTradeAndNeverInventsAMid()
    {
        var traded = PriceBasisPolicy.Choose(null, 320m, true, 315m, TradingDate, TradingDate);
        var notTraded = PriceBasisPolicy.Choose(300m, null, true, 315m, TradingDate.AddDays(-2), TradingDate);

        Assert.Equal(OptionPriceBasisKind.LastTrade, traded.Kind);
        Assert.Equal(OptionBookCondition.OneSided, traded.Book);
        Assert.Equal(OptionPriceBasisKind.None, notTraded.Kind);
        Assert.Null(notTraded.Price);
        Assert.Equal(OptionBookCondition.OneSided, notTraded.Book);
    }

    [Fact]
    public void PriceBasis_StaleBook_IgnoresItsPrices()
    {
        var basis = PriceBasisPolicy.Choose(300m, 320m, bookIsCurrent: false, null, null, TradingDate);

        Assert.Equal(OptionPriceBasisKind.None, basis.Kind);
        Assert.Equal(OptionBookCondition.NotCurrent, basis.Book);
        Assert.Null(basis.Bid);
        Assert.Null(basis.Ask);
        Assert.Null(basis.RelativeSpread);
    }

    [Fact]
    public void PriceBasis_CrossedOrEmptyBook_HasNoMid()
    {
        var crossed = PriceBasisPolicy.Choose(320m, 300m, true, null, null, TradingDate);
        var empty = PriceBasisPolicy.Choose(null, 0m, true, 0m, TradingDate, TradingDate);

        Assert.Equal(OptionPriceBasisKind.None, crossed.Kind);
        Assert.Equal(OptionBookCondition.Empty, empty.Book);
        Assert.Equal(OptionPriceBasisKind.None, empty.Kind);
    }

    // ── Data-quality flags ───────────────────────────────────────────────────

    [Fact]
    public void Flags_CleanContract_HasNone()
    {
        var basis = PriceBasisPolicy.Choose(300m, 320m, true, 310m, TradingDate, TradingDate);
        var state = new InstrumentStateOnDate(InstrumentTradingStatus.Allowed, new DailyPriceBand(9_500m, 10_500m));

        Assert.Empty(OptionDataQuality.Flags(basis, 10_000m, state, new InstrumentStateOnDate(InstrumentTradingStatus.Allowed, null)));
    }

    [Fact]
    public void Flags_ListEveryConditionInAFixedOrder()
    {
        var basis = PriceBasisPolicy.Choose(100m, 130m, true, 118m, TradingDate.AddDays(-1), TradingDate);
        var underlying = new InstrumentStateOnDate(InstrumentTradingStatus.AllowedSuspended, new DailyPriceBand(9_500m, 10_500m));

        var flags = OptionDataQuality.Flags(basis, 10_500m, underlying, new InstrumentStateOnDate(null, null));

        Assert.Equal(
            [
                OptionDataQualityFlag.UnderlyingHalted,
                OptionDataQualityFlag.ContractStatusUnknown,
                OptionDataQualityFlag.UnderlyingAtUpperLimit,
                OptionDataQualityFlag.WideSpread,
                OptionDataQualityFlag.NotTradedToday
            ],
            flags);
    }

    [Theory]
    [InlineData(9_500, OptionDataQualityFlag.UnderlyingAtLowerLimit)]
    [InlineData(9_400, OptionDataQualityFlag.UnderlyingAtLowerLimit)]
    [InlineData(10_600, OptionDataQualityFlag.UnderlyingAtUpperLimit)]
    public void Flags_BandLimits(int price, OptionDataQualityFlag expected)
    {
        var basis = PriceBasisPolicy.Choose(300m, 320m, true, 310m, TradingDate, TradingDate);
        var underlying = new InstrumentStateOnDate(InstrumentTradingStatus.Allowed, new DailyPriceBand(9_500m, 10_500m));

        Assert.Equal([expected], OptionDataQuality.Flags(basis, price, underlying, underlying));
    }

    [Fact]
    public void Flags_BookConditionsAndUnknownStatus()
    {
        var allowed = new InstrumentStateOnDate(InstrumentTradingStatus.Allowed, null);
        var unknown = new InstrumentStateOnDate(InstrumentTradingStatus.Unknown, null);

        Assert.Equal(
            [OptionDataQualityFlag.UnderlyingStatusUnknown, OptionDataQualityFlag.ContractHalted, OptionDataQualityFlag.OrderBookNotCurrent, OptionDataQualityFlag.NotTradedToday],
            OptionDataQuality.Flags(PriceBasisPolicy.Choose(1m, 2m, false, null, null, TradingDate), 10m, unknown,
                new InstrumentStateOnDate(InstrumentTradingStatus.ProhibitedReserved, null)));
        Assert.Equal(
            [OptionDataQualityFlag.OneSidedBook],
            OptionDataQuality.Flags(PriceBasisPolicy.Choose(1m, null, true, 1m, TradingDate, TradingDate), 10m, allowed, allowed));
        Assert.Equal(
            [OptionDataQualityFlag.NoOrders, OptionDataQualityFlag.NotTradedToday],
            OptionDataQuality.Flags(PriceBasisPolicy.Choose(null, null, true, null, null, TradingDate), 10m, allowed, allowed));
    }

    // ── Moneyness ────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(true, 10_000, 10_500, OptionMoneyness.OutOfTheMoney)]
    [InlineData(false, 10_000, 10_500, OptionMoneyness.InTheMoney)]
    [InlineData(true, 11_000, 10_000, OptionMoneyness.InTheMoney)]
    [InlineData(false, 11_000, 10_000, OptionMoneyness.OutOfTheMoney)]
    [InlineData(true, 10_200, 10_000, OptionMoneyness.AtTheMoney)]
    [InlineData(false, 9_800, 10_000, OptionMoneyness.AtTheMoney)]
    [InlineData(true, 10_201, 10_000, OptionMoneyness.InTheMoney)]
    public void Moneyness_UsesTheTwoPercentBand(bool isCall, int spot, int strike, OptionMoneyness expected) =>
        Assert.Equal(expected, OptionMoneynessRule.Of(isCall, spot, strike));

    // ── Calculator: hand-computed fixture ────────────────────────────────────

    [Fact]
    public void Calculator_Call_MatchesTheHandComputedFixture()
    {
        var result = ContractAnalyticsCalculator.Calculate(Inputs(OptionRight.Call, 300m, 320m, quantity: 5));

        Assert.Equal(73, result.DaysToExpiry);
        Assert.Equal(0.2, result.YearsToExpiry, 1e-15);
        Assert.Equal(Math.Log(1.415), result.ContinuousRate!.Value, 1e-15);
        Assert.Equal(new ModelVolatility(90, 0.40), result.ModelVolatility);

        // Hand-computed: theoretical 812.2182129296152, difference (812.218 − 310) ÷ 310.
        Assert.Equal(812.2182129296152, result.TheoreticalValue.Value!.Value, 1e-4);
        Assert.Equal(1.6200587513858555, result.DifferenceFromMarket.Value!.Value, 1e-6);

        // Hand-computed IV at mid, bid and ask.
        Assert.Equal(0.10802374307359486, result.ImpliedAtBasis.Value!.Value, 1e-6);
        Assert.Equal(0.10178318581515433, result.ImpliedAtBid.Value!.Value, 1e-6);
        Assert.Equal(0.11419916826507362, result.ImpliedAtAsk.Value!.Value, 1e-6);

        // Greeks at the IV of the mid (hand-computed), per share; units of design 169 §5.2.
        Assert.Equal(GreeksVolatilitySource.ImpliedAtBasis, result.Greeks.Source);
        var greeks = result.Greeks.PerShare!;
        Assert.Equal(0.6741170077208021, greeks.Delta, 1e-3);
        Assert.Equal(0.0007458424517724822, greeks.Gamma, 1e-6);
        Assert.Equal(-2667.6156449872437, greeks.ThetaPerYear, 1e-3);
        Assert.Equal(1611.3738676730136, greeks.VegaPerUnitVolatility, 1e-3);
        Assert.Equal(1286.234015441604, greeks.RhoPerUnitRate, 1e-3);

        var perContract = result.GreeksPerContract(1_000)!;
        Assert.Equal(greeks.Delta * 1_000, perContract.Delta, 1e-9);
        Assert.Equal(greeks.ThetaPerCalendarDay * 1_000, perContract.ThetaPerCalendarDay, 1e-9);
        Assert.Equal(greeks.Delta * 5_000, result.GreeksOfPosition(1_000)!.Delta, 1e-9);

        Assert.Equal(0, result.IntrinsicValue);
        Assert.Equal(310, result.TimeValueAtMarket.Value);
        Assert.Equal(812.2182129296152, result.TimeValueAtTheoretical.Value!.Value, 1e-4);

        Assert.Equal(AnalyticsPriceSource.MarketBasis, result.PriceSource);
        Assert.Equal(10_815.56, result.BreakEven.Value!.Value, 1e-9);
        Assert.Equal(0.081556, result.BreakEvenDistance.Value!.Value, 1e-12);
        Assert.Equal(32.25806451612903, result.SimpleLeverage.Value!.Value, 1e-12);
        Assert.Equal(21.745709926477485, result.EffectiveLeverage.Value!.Value, 1e-3);

        Assert.Equal(10_000.0 / 10_500.0, result.MoneynessRatio, 1e-15);
        Assert.Equal(OptionMoneyness.OutOfTheMoney, result.Moneyness);
        Assert.Equal(310.0 * 1_000 * 5, result.PositionValue.Value);
    }

    [Fact]
    public void Calculator_Put_MatchesTheHandComputedFixture()
    {
        var result = ContractAnalyticsCalculator.Calculate(Inputs(OptionRight.Put, 850m, 880m));

        Assert.Equal(607.975391266018, result.TheoreticalValue.Value!.Value, 1e-4);
        Assert.Equal(-0.2971382759930427, result.DifferenceFromMarket.Value!.Value, 1e-6);
        Assert.Equal(0.5470949145484458, result.ImpliedAtBasis.Value!.Value, 1e-6);
        Assert.Equal(0.538506450405861, result.ImpliedAtBid.Value!.Value, 1e-6);
        Assert.Equal(0.5556844372440957, result.ImpliedAtAsk.Value!.Value, 1e-6);

        var greeks = result.Greeks.PerShare!;
        Assert.Equal(-0.41813150782867514, greeks.Delta, 1e-3);
        Assert.Equal(0.00015960884892118735, greeks.Gamma, 1e-6);
        Assert.Equal(-636.9239501923723, greeks.ThetaPerYear, 1e-3);
        Assert.Equal(1746.423791234256, greeks.VegaPerUnitVolatility, 1e-3);
        Assert.Equal(-1009.2630156573507, greeks.RhoPerUnitRate, 1e-3);

        Assert.Equal(500, result.IntrinsicValue);
        Assert.Equal(365, result.TimeValueAtMarket.Value);
        Assert.Equal(107.97539126601805, result.TimeValueAtTheoretical.Value!.Value, 1e-4);
        // Put holder: strike less exercise fee and transfer tax, less the premium with the trade fee.
        Assert.Equal(9_576.385, result.BreakEven.Value!.Value, 1e-9);
        Assert.Equal(-0.0423615, result.BreakEvenDistance.Value!.Value, 1e-12);
        Assert.Equal(11.560693641618498, result.SimpleLeverage.Value!.Value, 1e-12);
        Assert.Equal(-4.83389026391532, result.EffectiveLeverage.Value!.Value, 1e-3);
        Assert.Equal(OptionMoneyness.InTheMoney, result.Moneyness);
    }

    [Fact]
    public void Calculator_SameInputs_GiveTheSameOutput()
    {
        var inputs = Inputs(OptionRight.Call, 300m, 320m, quantity: 3);

        var first = ContractAnalyticsCalculator.Calculate(inputs);
        for (var run = 0; run < 20; run++)
            Assert.Equal(first, ContractAnalyticsCalculator.Calculate(inputs));
    }

    // ── Calculator: missing figures and their reasons ────────────────────────

    [Fact]
    public void Calculator_NoMarketPrice_KeepsTheTheoreticalValueAndUsesItForLeverage()
    {
        var basis = PriceBasisPolicy.Choose(null, null, true, null, null, TradingDate);

        var result = ContractAnalyticsCalculator.Calculate(Inputs(OptionRight.Call, basis));

        Assert.Equal(812.2182129296152, result.TheoreticalValue.Value!.Value, 1e-4);
        Assert.Equal(ContractFigureGap.NoMarketPrice, result.DifferenceFromMarket.Gap);
        Assert.Equal(ContractFigureGap.NoMarketPrice, result.ImpliedAtBasis.Gap);
        Assert.Equal(ContractFigureGap.NoTwoSidedBook, result.ImpliedAtBid.Gap);
        Assert.Equal(ContractFigureGap.NoMarketPrice, result.TimeValueAtMarket.Gap);
        Assert.Equal(GreeksVolatilitySource.Historical, result.Greeks.Source);
        Assert.Equal(0.40, result.Greeks.Volatility);
        Assert.Equal(AnalyticsPriceSource.Theoretical, result.PriceSource);
        Assert.Equal(10_000 / 812.2182129296152, result.SimpleLeverage.Value!.Value, 1e-6);
    }

    /// <summary>
    /// BUG-070, OQ-240: a theoretical value below 1 rial does not stand in for a missing market price. At expiry the
    /// theoretical value is the payoff, so the boundary is exact.
    /// </summary>
    [Theory]
    [InlineData(9_999.01, false)]
    [InlineData(9_999, true)]
    public void Calculator_NoMarketPrice_UsesTheTheoreticalValueAsThePriceOnlyFromOneRial(double strike, bool usable)
    {
        var inputs = Inputs(OptionRight.Call, PriceBasisPolicy.Choose(null, null, true, null, null, TradingDate));

        var result = ContractAnalyticsCalculator.Calculate(
            inputs with { Contract = inputs.Contract with { Strike = (decimal)strike, ExpiryDate = TradingDate } });

        Assert.NotNull(result.TheoreticalValue.Value);
        Assert.Equal(usable ? AnalyticsPriceSource.Theoretical : null, result.PriceSource);
        foreach (var figure in new[] { result.BreakEven, result.BreakEvenDistance, result.SimpleLeverage, result.PositionValue })
            Assert.Equal(usable ? ContractFigureGap.None : ContractFigureGap.NoPrice, figure.Gap);
    }

    /// <summary>BUG-070: no leverage may outgrow the payload's decimal, whatever the strike and expiry.</summary>
    [Fact]
    public void Calculator_NoMarketPrice_NeverGivesALeverageAboveTheSharePrice()
    {
        var basis = PriceBasisPolicy.Choose(null, null, true, null, null, TradingDate);
        foreach (var right in new[] { OptionRight.Call, OptionRight.Put })
        foreach (var strike in new[] { 1_000m, 8_000m, 11_000m, 13_000m, 20_000m, 40_000m })
        foreach (var days in new[] { 1, 3, 10, 30 })
        {
            var inputs = Inputs(right, basis);
            var result = ContractAnalyticsCalculator.Calculate(
                inputs with { Contract = inputs.Contract with { Strike = strike, ExpiryDate = TradingDate.AddDays(days) } });

            Assert.NotNull(result.TheoreticalValue.Value);
            Assert.True((result.SimpleLeverage.Value ?? 0) <= 10_000, $"{right} {strike} {days}");
        }
    }

    [Fact]
    public void Calculator_NoRate_LeavesOutTheModelFiguresWithTheReason()
    {
        var result = ContractAnalyticsCalculator.Calculate(Inputs(OptionRight.Call, 300m, 320m) with { AnnualEffectiveRate = null });

        Assert.Null(result.ContinuousRate);
        Assert.Equal(ContractFigureGap.NoRiskFreeRate, result.TheoreticalValue.Gap);
        Assert.Null(result.TheoreticalValue.Value);
        Assert.Equal(ContractFigureGap.NoRiskFreeRate, result.DifferenceFromMarket.Gap);
        Assert.Equal(ContractFigureGap.NoRiskFreeRate, result.ImpliedAtBasis.Gap);
        Assert.Equal(ContractFigureGap.NoRiskFreeRate, result.Greeks.Gap);
        Assert.Equal(ContractFigureGap.NoRiskFreeRate, result.EffectiveLeverage.Gap);
        Assert.Equal(ContractFigureGap.NoRiskFreeRate, result.TimeValueAtTheoretical.Gap);
        // Market-only figures stay.
        Assert.Equal(32.25806451612903, result.SimpleLeverage.Value!.Value, 1e-12);
        Assert.Equal(10_815.56, result.BreakEven.Value!.Value, 1e-9);
    }

    [Fact]
    public void Calculator_NoHistoricalVolatility_ComputesGreeksAtTheImpliedVolatility()
    {
        IReadOnlyList<VolatilityEstimate> shortHistory = [VolatilityEstimate.Unavailable(30, HistoricalVolatilityFlag.InsufficientHistory)];

        var result = ContractAnalyticsCalculator.Calculate(Inputs(OptionRight.Call, 300m, 320m) with { HistoricalVolatility = shortHistory });

        Assert.Null(result.ModelVolatility);
        Assert.Equal(ContractFigureGap.NoHistoricalVolatility, result.TheoreticalValue.Gap);
        Assert.Equal(GreeksVolatilitySource.ImpliedAtBasis, result.Greeks.Source);
        Assert.Equal(0.6741170077208021, result.Greeks.PerShare!.Delta, 1e-3);
    }

    [Fact]
    public void Calculator_NoVolatilityAtAll_HasNoGreeks()
    {
        var basis = PriceBasisPolicy.Choose(null, null, true, null, null, TradingDate);

        var result = ContractAnalyticsCalculator.Calculate(Inputs(OptionRight.Call, basis) with { HistoricalVolatility = [] });

        Assert.Equal(ContractFigureGap.NoHistoricalVolatility, result.Greeks.Gap);
        Assert.Null(result.PriceSource);
        Assert.Equal(ContractFigureGap.NoPrice, result.BreakEven.Gap);
        Assert.Equal(ContractFigureGap.NoPrice, result.BreakEvenDistance.Gap);
        Assert.Equal(ContractFigureGap.NoPrice, result.EffectiveLeverage.Gap);
        Assert.Equal(ContractFigureGap.NoPrice, result.PositionValue.Gap);
    }

    [Fact]
    public void Calculator_PriceBelowIntrinsic_StatesTheSolverReasonAndKeepsTheTheoreticalValue()
    {
        // At r = ln 1.415 the call's floor is S − K e^(−rT) ≈ 205; a 150–160 quote is below it.
        var result = ContractAnalyticsCalculator.Calculate(Inputs(OptionRight.Call, 150m, 160m));

        Assert.Equal(ContractFigureGap.ImpliedVolatilityNotSolved, result.ImpliedAtBasis.Gap);
        Assert.Equal(ImpliedVolatilityFailure.BelowIntrinsic, result.ImpliedAtBasis.SolverFailure);
        Assert.Equal(ImpliedVolatilityFailure.BelowIntrinsic, result.ImpliedAtAsk.SolverFailure);
        Assert.Equal(812.2182129296152, result.TheoreticalValue.Value!.Value, 1e-4);
        Assert.Equal(GreeksVolatilitySource.Historical, result.Greeks.Source);
        Assert.Equal(0.40, result.Greeks.Volatility);
        Assert.Equal(155, result.TimeValueAtMarket.Value!.Value, 1e-9);
    }

    [Fact]
    public void Calculator_ModelVolatility_PrefersHv90ThenTheLongestCompleteWindow()
    {
        IReadOnlyList<VolatilityEstimate> without90 =
        [
            new(30, 30, 0.35, HistoricalVolatilityFlag.None),
            new(60, 60, 0.38, HistoricalVolatilityFlag.None),
            VolatilityEstimate.Unavailable(90, HistoricalVolatilityFlag.InsufficientHistory)
        ];

        Assert.Equal(new ModelVolatility(90, 0.40), ContractAnalyticsCalculator.ChooseModelVolatility(FullHistory));
        Assert.Equal(new ModelVolatility(60, 0.38), ContractAnalyticsCalculator.ChooseModelVolatility(without90));
        Assert.Null(ContractAnalyticsCalculator.ChooseModelVolatility([new VolatilityEstimate(30, 30, 0, HistoricalVolatilityFlag.None)]));
    }

    [Fact]
    public void Calculator_OnExpiryDay_ValuesThePayoffWithoutGreeksOrIv()
    {
        var inputs = Inputs(OptionRight.Put, 850m, 880m) with { ValuationDate = Expiry };

        var result = ContractAnalyticsCalculator.Calculate(inputs);

        Assert.Equal(0, result.DaysToExpiry);
        Assert.Equal(500, result.TheoreticalValue.Value);
        Assert.Equal(ContractFigureGap.AtExpiry, result.ImpliedAtBasis.Gap);
        Assert.Equal(ContractFigureGap.AtExpiry, result.ImpliedAtBid.Gap);
        Assert.Equal(ContractFigureGap.AtExpiry, result.Greeks.Gap);
    }

    [Fact]
    public void Calculator_RefusesExpiredContractsAndBadQuantities()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ContractAnalyticsCalculator.Calculate(Inputs(OptionRight.Call, 300m, 320m) with { ValuationDate = Expiry.AddDays(1) }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ContractAnalyticsCalculator.Calculate(Inputs(OptionRight.Call, 300m, 320m) with { Quantity = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ContractAnalyticsCalculator.Calculate(Inputs(OptionRight.Call, 300m, 320m) with { Quantity = 100_001 }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ContractAnalyticsCalculator.Calculate(Inputs(OptionRight.Call, 300m, 320m) with { UnderlyingPrice = 0 }));
    }

    private static ContractAnalyticsInputs Inputs(OptionRight right, decimal bid, decimal ask, int quantity = 1) =>
        Inputs(right, PriceBasisPolicy.Choose(bid, ask, true, null, null, TradingDate), quantity);

    private static ContractAnalyticsInputs Inputs(OptionRight right, OptionPriceBasis basis, int quantity = 1) =>
        new(
            new ListedOptionTerms(right, 10_500m, 1_000, Expiry),
            10_000m,
            TradingDate,
            0.415m,
            FullHistory,
            basis,
            ShareCosts,
            quantity);
}
