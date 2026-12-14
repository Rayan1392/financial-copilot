using FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Domain.Financial.MarketPrices.TradingStates;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 199 phase 0, B3–B4: raw bar value object, flag rules and the adjusted OHLCV builder.</summary>
public sealed class TechnicalBars199Tests
{
    private static readonly DateOnly Day1 = new(2026, 10, 3);

    private static RawDailyBar Bar(
        DateOnly date, decimal close, decimal? open = 100, decimal? high = 110, decimal? low = 95, decimal? last = null,
        decimal? yesterday = null, long volume = 1_000, long? trades = 10) =>
        new(date, open, high, low, close, last ?? close, yesterday, volume, trades);

    private static IReadOnlyList<RawDailyBar> Days(int count, decimal close = 100) =>
        Enumerable.Range(0, count).Select(i => Bar(Day1.AddDays(i), close, yesterday: close)).ToArray();

    [Fact]
    public void RawDailyBar_TreatsZeroAsMissingAndRejectsNonPositiveClose()
    {
        var bar = new RawDailyBar(Day1, 0, 0, 0, 100, 0, 0, 0);

        Assert.Null(bar.Open);
        Assert.Null(bar.Last);
        Assert.False(bar.HasOhlc);
        Assert.Throws<ArgumentOutOfRangeException>(() => new RawDailyBar(Day1, 1, 1, 1, 0, 1, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RawDailyBar(Day1, 1, 1, 1, 1, 1, 1, -1));
    }

    [Fact]
    public void Evaluate_FlagsMissingOhlcAndLastWithoutTouchingTheBar()
    {
        var bar = new RawDailyBar(Day1, null, null, null, 100, null, 100, 500);

        var (facts, defects) = BarFlagRules.Evaluate(bar, BandOnDay.Unknown, 0, BarFlagSettings.Default);

        Assert.Equal(BarFactFlags.None, facts);
        Assert.Equal(BarDefectFlags.MissingOhlc | BarDefectFlags.MissingLast | BarDefectFlags.LimitUnknown, defects);
        Assert.Equal(100, bar.Close);
    }

    [Fact]
    public void Evaluate_CloseOutsideTheDayRange_IsAFactNotADefectNorAClamp()
    {
        // TSE's closing-price rule (owner 2026-12-14): a single-price day can close away from that price.
        var bar = Bar(Day1, 120);
        var (facts, defects) = BarFlagRules.Evaluate(bar, new BandOnDay(new DailyPriceBand(90, 130), null), 0, BarFlagSettings.Default);

        Assert.True(facts.HasFlag(BarFactFlags.CloseOutsideDayRange));
        Assert.False(defects.HasFlag(BarDefectFlags.CloseOutsideRange));
        Assert.Equal(120, bar.Close);
        Assert.Equal(DataValidity.Ok, IndicatorDataRequirements.Evaluate(IndicatorFamily.HighLowClose, [defects, BarDefectFlags.CloseOutsideRange], DefectTolerance.Default).Validity);
    }

    [Fact]
    public void Evaluate_StoredBand_LastAtUpperLimitIsLimitClose_EvenWhenTheWeightedCloseIsBelow()
    {
        // Ceiling 4950: the last trade is on it, the weighted closing price is not.
        var bar = Bar(Day1, close: 4930, open: 4800, high: 4950, low: 4800, last: 4950, yesterday: 4715);

        var (facts, defects) = BarFlagRules.Evaluate(bar, new BandOnDay(new DailyPriceBand(4670, 4950), null), 0, BarFlagSettings.Default);

        Assert.True(facts.HasFlag(BarFactFlags.LimitClose));
        Assert.False(facts.HasFlag(BarFactFlags.QueueEvidence));
        Assert.False(defects.HasFlag(BarDefectFlags.LimitUnknown));
    }

    [Theory]
    [InlineData(105, 105, 105, true)]   // +5% at the day's high with a 5% band
    [InlineData(104.9, 104.9, 104.9, true)] // inside the tick tolerance
    [InlineData(105, 106, 105, false)]  // something traded above: not the limit
    [InlineData(103, 103, 103, false)]  // +3%
    [InlineData(95, 100, 95, true)]     // −5% at the day's low
    public void Evaluate_ConfiguredPercent_UsesChangeAndTheDaysExtreme(double last, double high, double low, bool expected)
    {
        var bar = Bar(Day1, close: (decimal)last, open: 100, high: (decimal)high, low: (decimal)Math.Min(low, last), last: (decimal)last, yesterday: 100);

        var (facts, _) = BarFlagRules.Evaluate(bar, new BandOnDay(null, 5), 0, BarFlagSettings.Default);

        Assert.Equal(expected, facts.HasFlag(BarFactFlags.LimitClose));
    }

    [Fact]
    public void Evaluate_ZeroTradeAndPostHalt_AreFactsAndSkipTheLimitRule()
    {
        var bar = Bar(Day1, 100, volume: 0, trades: 0);

        var (facts, defects) = BarFlagRules.Evaluate(bar, BandOnDay.Unknown, missedMarketTradingDays: 7, BarFlagSettings.Default);

        Assert.Equal(BarFactFlags.ZeroTradeDay | BarFactFlags.PostHalt, facts);
        Assert.False(defects.HasFlag(BarDefectFlags.LimitUnknown));
    }

    [Fact]
    public void BandOnDay_PrefersTheStoredBandOverConfiguredPeriods()
    {
        IReadOnlyList<PriceBandPeriod> periods = [new(new DateOnly(2016, 1, 1), new DateOnly(2020, 1, 1), 5), new(new DateOnly(2020, 1, 2), null, 3)];

        Assert.Equal(5, BandOnDay.From(new DateOnly(2018, 5, 5), null, periods).Percent);
        Assert.Equal(3, BandOnDay.From(new DateOnly(2025, 5, 5), null, periods).Percent);
        Assert.Null(BandOnDay.From(new DateOnly(2025, 5, 5), new DailyPriceBand(1, 2), periods).Percent);
        Assert.Throws<ArgumentException>(() => new PriceBandPeriod(new DateOnly(2020, 1, 2), new DateOnly(2020, 1, 1), 5));
    }

    [Fact]
    public void Build_AdjustedCloseEqualsFeature169ForEveryDay_AndOhlcUsesTheSameFactor()
    {
        var bars = Days(6).ToList();
        var exDate = Day1.AddDays(3);
        bars[3] = Bar(exDate, 50, open: 50, high: 55, low: 48, yesterday: 50);
        bars[4] = Bar(exDate.AddDays(1), 52, open: 50, high: 55, low: 48, yesterday: 50);
        bars[5] = Bar(exDate.AddDays(2), 51, open: 50, high: 55, low: 48, yesterday: 52);
        IReadOnlyList<AppliedPriceAdjustment> events = [new(exDate, exDate, 0.5m, PriceAdjustmentEventStatus.Verified)];
        var asOf = Day1.AddDays(10);

        var built = TechnicalBarBuilder.Build(bars, events, asOf, TechnicalBarContext.Without());
        var reference = BackwardAdjustment.Adjust(bars.Select(bar => new DailyPricePoint(bar.TradingDate, bar.Close, bar.Yesterday)).ToArray(), events, asOf);

        Assert.Equal(reference.Points.Select(point => point.AdjustedClose), built.Select(bar => bar.Close));
        Assert.Equal(55m, built[0].High);   // 110 × 0.5
        Assert.Equal(47.5m, built[0].Low);  // 95 × 0.5
        Assert.Equal(110m, built[0].Raw.High);
        Assert.Equal(55m, built[3].High);   // on the ex-date: raw
    }

    [Fact]
    public void Build_VolumeAdjustedOnlyForShareCountChange_OtherwiseFlaggedForTwentyBars()
    {
        var bars = Days(40).ToList();
        var exDate = bars[10].TradingDate;
        IReadOnlyList<AppliedPriceAdjustment> events = [new(exDate, exDate, 0.5m, PriceAdjustmentEventStatus.Verified)];
        var asOf = bars[^1].TradingDate;

        var dividend = TechnicalBarBuilder.Build(bars, events, asOf, TechnicalBarContext.Without());
        var capitalIncrease = TechnicalBarBuilder.Build(
            bars, events, asOf, TechnicalBarContext.Without() with { ShareCountChangedExDates = new HashSet<DateOnly> { exDate } });

        Assert.Equal(1_000, dividend[0].Volume);
        Assert.Equal(20, dividend.Count(bar => bar.Defects.HasFlag(BarDefectFlags.VolumeUnadjusted)));
        Assert.True(dividend[10].Defects.HasFlag(BarDefectFlags.VolumeUnadjusted));
        Assert.False(dividend[9].Defects.HasFlag(BarDefectFlags.VolumeUnadjusted));
        Assert.False(dividend[30].Defects.HasFlag(BarDefectFlags.VolumeUnadjusted));

        Assert.Equal(2_000, capitalIncrease[0].Volume);   // 1,000 ÷ 0.5
        Assert.Equal(1_000, capitalIncrease[10].Volume);
        Assert.DoesNotContain(capitalIncrease, bar => bar.Defects.HasFlag(BarDefectFlags.VolumeUnadjusted));
    }

    [Fact]
    public void Build_ProvisionalFactor_FlagsTheDaysItAdjusts()
    {
        var bars = Days(5).ToList();
        // Day 4's base price is 80 against a 100 close and no event explains it: provisional factor 0.8.
        bars[4] = Bar(bars[4].TradingDate, 82, yesterday: 80);

        var built = TechnicalBarBuilder.Build(bars, [], bars[^1].TradingDate, TechnicalBarContext.Without());

        Assert.All(built.Take(4), bar => Assert.True(bar.Defects.HasFlag(BarDefectFlags.ProvisionalAdjustment)));
        Assert.False(built[4].Defects.HasFlag(BarDefectFlags.ProvisionalAdjustment));
        Assert.Equal(80m, built[0].Close);
        Assert.True(built[4].Defects.HasFlag(BarDefectFlags.VolumeUnadjusted));
    }

    [Fact]
    public void Build_RejectsTwoBarsOnOneDate_AndIgnoresBarsAfterAsOf()
    {
        Assert.Throws<ArgumentException>(() => TechnicalBarBuilder.Build([Bar(Day1, 1), Bar(Day1, 2)], [], Day1, TechnicalBarContext.Without()));

        var built = TechnicalBarBuilder.Build(Days(3), [], Day1.AddDays(1), TechnicalBarContext.Without());

        Assert.Equal(2, built.Count);
    }
}

/// <summary>Feature 199 phase 0, B7: indicator data-requirement matrix.</summary>
public sealed class IndicatorDataRequirements199Tests
{
    private static IReadOnlyList<BarDefectFlags> Window(int size, params (int Index, BarDefectFlags Flags)[] defects)
    {
        var window = Enumerable.Repeat(BarDefectFlags.None, size).ToArray();
        foreach (var (index, flags) in defects)
            window[index] = flags;
        return window;
    }

    [Fact]
    public void MissingOhlc_InvalidatesHighLowConsumers_NotCloseOnlyOnes()
    {
        var window = Window(14, (3, BarDefectFlags.MissingOhlc), (7, BarDefectFlags.MissingOhlc));

        Assert.Equal(DataValidity.Ok, IndicatorDataRequirements.Evaluate(IndicatorFamily.CloseBased, window, DefectTolerance.Default).Validity);
        var stochastic = IndicatorDataRequirements.Evaluate(IndicatorFamily.HighLowClose, window, DefectTolerance.Default);
        Assert.Equal(DataValidity.Unreliable, stochastic.Validity);
        Assert.Equal(BarDefectFlags.MissingOhlc, stochastic.Reasons);
        Assert.Equal(2, stochastic.DefectiveBars);
    }

    [Fact]
    public void LimitClose_IsAFactAndInvalidatesNothing()
    {
        // A run of limit closes built through the real builder: the facts are set, the defect window stays clean.
        // Each day opens at yesterday's close and ends 5% up at its high (yesterday = previous close, so no provisional factor).
        var bars = new List<RawDailyBar>();
        var yesterday = 100m;
        for (var i = 0; i < 20; i++)
        {
            var close = yesterday * 1.05m;
            bars.Add(new RawDailyBar(new DateOnly(2026, 10, 3).AddDays(i), yesterday, close, yesterday, close, close, yesterday, 1000, 5));
            yesterday = close;
        }

        var built = TechnicalBarBuilder.Build(bars, [], bars[^1].TradingDate,
            TechnicalBarContext.Without() with { Band = _ => new BandOnDay(null, 5) });

        Assert.All(built, bar => Assert.True(bar.Facts.HasFlag(BarFactFlags.LimitClose)));
        foreach (var family in Enum.GetValues<IndicatorFamily>().Where(family => family is not (IndicatorFamily.Volume or IndicatorFamily.MoneyFlow)))
            Assert.Equal(DataValidity.Ok, IndicatorDataRequirements.Evaluate(family, built.Select(bar => bar.Defects).ToArray(), DefectTolerance.Default).Validity);
    }

    [Fact]
    public void Tolerance_OneDefectIsDegraded_AShareOfALongWindowStaysDegraded()
    {
        var rsi = Window(14, (5, BarDefectFlags.VolumeUnadjusted | BarDefectFlags.MissingOhlc));
        Assert.Equal(DataValidity.Degraded, IndicatorDataRequirements.Evaluate(IndicatorFamily.HighLowClose, rsi, DefectTolerance.Default).Validity);

        var ma200 = Window(200, (1, BarDefectFlags.MissingOhlc), (50, BarDefectFlags.MissingOhlc), (90, BarDefectFlags.MissingOhlc), (150, BarDefectFlags.MissingOhlc));
        Assert.Equal(DataValidity.Degraded, IndicatorDataRequirements.Evaluate(IndicatorFamily.Structure, ma200, DefectTolerance.Default).Validity);
    }

    [Fact]
    public void ProvisionalFactor_OnlyMattersWhenItSplitsTheWindow()
    {
        var whole = Enumerable.Repeat(BarDefectFlags.ProvisionalAdjustment, 10).ToArray();
        var split = Window(10, (0, BarDefectFlags.ProvisionalAdjustment), (1, BarDefectFlags.ProvisionalAdjustment));

        Assert.Equal(DataValidity.Ok, IndicatorDataRequirements.Evaluate(IndicatorFamily.CloseBased, whole, DefectTolerance.Default).Validity);
        Assert.Equal(DataValidity.Unreliable, IndicatorDataRequirements.Evaluate(IndicatorFamily.CloseBased, split, DefectTolerance.Default).Validity);
    }

    [Fact]
    public void VolumeUnadjusted_AffectsVolumeAndMoneyFlowOnly()
    {
        var window = Window(20, (0, BarDefectFlags.VolumeUnadjusted), (1, BarDefectFlags.VolumeUnadjusted));

        Assert.Equal(DataValidity.Unreliable, IndicatorDataRequirements.Evaluate(IndicatorFamily.Volume, window, DefectTolerance.Default).Validity);
        Assert.Equal(DataValidity.Unreliable, IndicatorDataRequirements.Evaluate(IndicatorFamily.MoneyFlow, window, DefectTolerance.Default).Validity);
        Assert.Equal(DataValidity.Ok, IndicatorDataRequirements.Evaluate(IndicatorFamily.HighLowClose, window, DefectTolerance.Default).Validity);
    }
}
