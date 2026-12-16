using FinancialCopilot.Application.FinancialData.Technical.Bars;
using FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// BUG-158: adjustment factors from the exchange's base-price chain. Golden rows are TSETMC
/// <c>GetClosingPriceDailyList</c> values read on 2026-12-15 (date, priceYesterday, pClosing, zTotTran).
/// </summary>
public sealed class DerivedAdjustments199Tests
{
    private static readonly DateOnly AsOf = new(2026, 12, 15);

    private static RawDailyBar Row(int yyyymmdd, decimal yesterday, decimal close, long trades, long volume = 1_000) =>
        new(new DateOnly(yyyymmdd / 10000, yyyymmdd / 100 % 100, yyyymmdd % 100), close, close, close, close, close,
            yesterday, trades == 0 ? 0 : volume, trades);

    // تپسی: halted at 32,840, capital increase; base price 4,920 on 2026-11-09.
    private static readonly RawDailyBar[] Tapsi =
    [
        Row(20261103, 32840, 32840, 0), Row(20261104, 32840, 32840, 0), Row(20261107, 32840, 32840, 0),
        Row(20261108, 32840, 32840, 0), Row(20261109, 4920, 4920, 900), Row(20261110, 4920, 4970, 800),
        Row(20261111, 4970, 5020, 700), Row(20261114, 5020, 5080, 600), Row(20261115, 5080, 5080, 0),
        Row(20261116, 5080, 5140, 500)
    ];

    // طلا (fund): 10:1 unit split; base price 176,787 on 2026-11-02.
    private static readonly RawDailyBar[] Tala =
    [
        Row(20261027, 1855229, 1835604, 19139), Row(20261028, 1835604, 1832021, 10275), Row(20261031, 1832021, 1767873, 35462),
        Row(20261101, 1767873, 1767873, 0), Row(20261102, 176787, 178385, 20134), Row(20261103, 178385, 176200, 20454),
        Row(20261104, 176200, 178243, 16850)
    ];

    // سها (fund): 100:1 unit split; base price 15,766 on 2026-11-15.
    private static readonly RawDailyBar[] Saha =
    [
        Row(20261110, 1520615, 1556940, 7), Row(20261111, 1556940, 1576644, 34), Row(20261114, 1576644, 1576644, 0),
        Row(20261115, 15766, 15955, 32), Row(20261116, 15955, 16244, 33), Row(20261117, 16244, 16325, 19),
        Row(20261118, 16325, 15860, 27)
    ];

    // جوین: halted 2026-11-18 … 12-07; dividend (8,820) on 11-23 and capital increase (2,560) on 11-24, both on
    // zero-trade days. The AdjPrice feed has only the dividend, evaluated onto 2026-12-08.
    private static readonly RawDailyBar[] Jowin =
    [
        Row(20261116, 9030, 9300, 125), Row(20261117, 9300, 9570, 381), Row(20261118, 9570, 9570, 0),
        Row(20261121, 9570, 9570, 0), Row(20261122, 9570, 9570, 0), Row(20261123, 8820, 8820, 0),
        Row(20261124, 2560, 2560, 0), Row(20261125, 2560, 2560, 0), Row(20261207, 2560, 2560, 0),
        Row(20261208, 2562, 2638, 119), Row(20261209, 2638, 2717, 80), Row(20261212, 2717, 2762, 94),
        Row(20261213, 2762, 2793, 92), Row(20261214, 2793, 2830, 85), Row(20261215, 2830, 2876, 74)
    ];

    private static readonly RawDailyBar[] TapsiLonger = Tapsi.Concat(Enumerable.Range(0, 12).Select(i =>
        new RawDailyBar(new DateOnly(2026, 11, 17).AddDays(i), 5140, 5140, 5140, 5140, 5140, 5140, 500, 5))).ToArray();

    private static readonly AppliedPriceAdjustment JowinPublishedDividend =
        new(new DateOnly(2026, 11, 22), new DateOnly(2026, 12, 8), 0.921630094044m, PriceAdjustmentEventStatus.PartiallyVerified);

    private static TechnicalBarContext On() => TechnicalBarContext.Without() with { DerivedAdjustments = true };

    private static IReadOnlyList<AdjustedDailyBar> Build(IReadOnlyCollection<RawDailyBar> bars, params AppliedPriceAdjustment[] events) =>
        TechnicalBarBuilder.Build(bars, events, AsOf, On());

    private static AdjustedDailyBar On(IReadOnlyList<AdjustedDailyBar> bars, int yyyymmdd) =>
        bars.Single(bar => bar.TradingDate == new DateOnly(yyyymmdd / 10000, yyyymmdd / 100 % 100, yyyymmdd % 100));

    [Fact]
    public void Tapsi_CapitalIncrease_FactorFromTheBasePrice()
    {
        var bars = Build(Tapsi);

        Assert.Equal(0.149817295981m, On(bars, 20261108).Factor);
        Assert.Equal(1m, On(bars, 20261109).Factor);
        Assert.InRange(On(bars, 20261108).Close, 4920m - 1m, 4920m + 1m);
        Assert.True(On(bars, 20261109).Facts.HasFlag(BarFactFlags.DerivedAdjustment));
        Assert.DoesNotContain(bars, bar => bar.Defects.HasFlag(BarDefectFlags.ProvisionalAdjustment));
    }

    [Fact]
    public void Tapsi_SwitchOff_KeepsTheOldBehaviour_FactorOneOnceTheGapIsOlderThanTenDays()
    {
        var bars = TechnicalBarBuilder.Build(TapsiLonger, [], AsOf, TechnicalBarContext.Without());

        Assert.All(bars, bar => Assert.Equal(1m, bar.Factor));
    }

    [Fact]
    public void Tala_TenToOneFundSplit_AdjustsPriceAndVolume()
    {
        var bars = Build(Tala);

        var before = On(bars, 20261031);
        Assert.Equal(0.0999998303046m, before.Factor);
        Assert.InRange(before.Close, 176787m - 1m, 176787m + 1m);
        Assert.Equal(0.0999998303046m, before.VolumeFactor);
        Assert.Equal(10_000, before.Volume);
        Assert.False(before.Defects.HasFlag(BarDefectFlags.VolumeUnadjusted));
    }

    [Fact]
    public void Saha_HundredToOneFundSplit_IsBelowTheEventFactorFloorButTakenFromTheChain()
    {
        var bars = Build(Saha);

        Assert.Equal(0.00999972092622m, On(bars, 20261114).Factor);
        Assert.InRange(On(bars, 20261114).Close, 15766m - 1m, 15766m + 1m);
        Assert.Equal(1m, On(bars, 20261115).Factor);
    }

    [Fact]
    public void Jowin_ActionsDuringAHalt_BothApplied_PublishedEventOnTheWrongDayNotApplied()
    {
        var resolved = BaseGapAdjustment.Resolve(
            Jowin.Select(bar => new DailyPricePoint(bar.TradingDate, bar.Close, bar.Yesterday)).ToArray(),
            [JowinPublishedDividend], AsOf);

        Assert.Equal(
            [(new DateOnly(2026, 11, 23), 0.921630094044m), (new DateOnly(2026, 11, 24), 0.290249433107m)],
            resolved.Boundaries.Select(item => (item.ExDate, item.Factor)).ToArray());
        var unsupported = Assert.Single(resolved.Unsupported);
        Assert.Equal(new DateOnly(2026, 12, 8), unsupported.Event.ExDate);

        var bars = Build(Jowin, JowinPublishedDividend);
        Assert.Equal(0.921630094044m * 0.290249433107m, On(bars, 20261122).Factor);
        Assert.Equal(1m, On(bars, 20261124).Factor);
        // The dividend-size factor leaves volume as published and flags the next 20 bars; the capital increase adjusts it.
        Assert.Equal(0.290249433107m, On(bars, 20261117).VolumeFactor);
    }

    [Fact]
    public void PublishedEvent_ConfirmedByTheBasePrice_KeepsItsOwnFactor()
    {
        var published = new AppliedPriceAdjustment(new DateOnly(2026, 11, 5), new DateOnly(2026, 11, 9), 0.1498173m,
            PriceAdjustmentEventStatus.Verified);

        var resolved = BaseGapAdjustment.Resolve(
            Tapsi.Select(bar => new DailyPricePoint(bar.TradingDate, bar.Close, bar.Yesterday)).ToArray(), [published], AsOf);

        var boundary = Assert.Single(resolved.Boundaries);
        Assert.Equal(AdjustmentBoundarySource.Confirmed, boundary.Source);
        Assert.Equal(0.1498173m, boundary.Factor);
        Assert.Empty(resolved.Unsupported);
    }

    [Fact]
    public void PublishedEvent_WithNoStoredBasePrice_IsAppliedAsPublished()
    {
        var bars = Enumerable.Range(0, 10)
            .Select(i => new RawDailyBar(new DateOnly(2026, 10, 1).AddDays(i), 100, 100, 100, i < 5 ? 100 : 80, 100, null, 10, 1))
            .ToArray();
        var published = new AppliedPriceAdjustment(new DateOnly(2026, 10, 5), new DateOnly(2026, 10, 6), 0.8m,
            PriceAdjustmentEventStatus.Verified);

        var built = TechnicalBarBuilder.Build(bars, [published], AsOf, On());

        Assert.Equal(0.8m, built[4].Factor);
        Assert.Equal(1m, built[5].Factor);
        Assert.False(built[5].Facts.HasFlag(BarFactFlags.DerivedAdjustment));
    }

    [Fact]
    public void GapOnTheNewestDays_IsProvisional_AndARaisedBasePriceIsApplied()
    {
        var bars = new[]
        {
            Row(20261201, 1000, 1000, 5), Row(20261202, 1100, 1100, 5), Row(20261203, 1100, 1100, 5),
            Row(20261206, 1100, 1100, 5), Row(20261207, 550, 560, 5)
        };

        var built = Build(bars);

        // 1000 → base 1100 (raised, ×1.1) on 12-02, then 1100 → 550 (×0.5) on 12-07.
        Assert.Equal(0.55m, built[0].Factor);
        Assert.All(built.Skip(1).Take(3), bar => Assert.Equal(0.5m, bar.Factor));
        Assert.True(built[0].Defects.HasFlag(BarDefectFlags.ProvisionalAdjustment));
        Assert.False(built[4].Facts.HasFlag(BarFactFlags.DerivedAdjustment));
    }

    [Fact]
    public void SmallGap_BelowTheThreshold_IsNotAnEvent()
    {
        var bars = new[] { Row(20261201, 1000, 1000, 5), Row(20261202, 997, 1000, 5), Row(20261203, 1000, 1000, 5), Row(20261204, 1000, 1000, 5) };

        Assert.All(Build(bars), bar => Assert.Equal(1m, bar.Factor));
    }

    private static AdjustedBarInputs Input(IReadOnlyList<RawDailyBar> bars, params AppliedPriceAdjustment[] events) =>
        new(1, bars, events, new Dictionary<DateOnly, FinancialCopilot.Domain.Financial.MarketPrices.TradingStates.DailyPriceBand>(),
            bars.Select(bar => bar.TradingDate).ToArray(), new HashSet<DateOnly>());

    [Fact]
    public void Comparison_Jowin_ShowsTheChangedBarsAndTheUnsupportedEvent()
    {
        var comparison = AdjustmentComparison.Compare(Input(Jowin, JowinPublishedDividend), AsOf);

        Assert.Equal(15, comparison.Bars);
        // Today's rule: both gaps provisional (inside 10 days) and the published dividend again on 12-08.
        Assert.Equal(9, comparison.ChangedBars);
        Assert.Equal(2, comparison.BaseGapBoundaries.Count);
        Assert.Single(comparison.Unsupported);
        Assert.Contains(comparison.CurrentRule, item => item.ExDate == new DateOnly(2026, 12, 8) && !item.Provisional);
        Assert.Equal(8.50m, comparison.LargestChangePercent); // only the doubled dividend differs

        var builder = new AdjustmentComparisonBuilder();
        builder.Add("Share", "NO", "جوین", comparison);
        var report = builder.Build();
        Assert.Equal(1, report.InstrumentsChanged);
        Assert.Equal(2, Assert.Single(report.Groups).DerivedBoundaries);
    }

    [Fact]
    public void Refresher_SwitchOn_UsesTheChainAndANewDataVersion_SwitchOffUnchanged()
    {
        var input = Input(TapsiLonger);
        var off = AdjustedBarRefresher.Build(input, AsOf, AdjustedBarSettings.Default);
        var on = AdjustedBarRefresher.Build(input, AsOf, AdjustedBarSettings.Default with { DerivedAdjustments = true });

        Assert.Equal(1m, off[3].Factor);
        Assert.Equal(0.149817295981m, on[3].Factor);
        Assert.NotEqual(AdjustedBarRefresher.DataVersion(off), AdjustedBarRefresher.DataVersion(on, derivedAdjustments: true));
        Assert.NotEqual(AdjustedBarRefresher.DataVersion(off), AdjustedBarRefresher.DataVersion(off, derivedAdjustments: true));
    }

    [Fact]
    public void Refresher_IndexBars_AreNeverAdjustedEvenWithTheSwitchOn()
    {
        var input = Input(TapsiLonger) with { Source = AdjustedBarInputs.IndexValuesSource };

        var on = AdjustedBarRefresher.Build(input, AsOf, AdjustedBarSettings.Default with { DerivedAdjustments = true });
        var off = AdjustedBarRefresher.Build(input, AsOf, AdjustedBarSettings.Default);

        Assert.Equal(off.Select(bar => bar.Factor), on.Select(bar => bar.Factor));
    }

    [Fact]
    public void SmallPublishedDividend_BelowTheGapThreshold_IsKeptWhenTheBasePriceConfirmsIt()
    {
        // ومشان 2020-10-07: base 59,286 after a close of 59,436; AdjPrice factor 0.997476.
        var bars = new[] { Row(20201005, 59000, 59436, 5), Row(20201007, 59286, 59300, 5), Row(20201010, 59300, 59500, 5), Row(20201011, 59500, 59600, 5) };
        var dividend = new AppliedPriceAdjustment(new DateOnly(2020, 10, 6), new DateOnly(2020, 10, 7), 0.997476m,
            PriceAdjustmentEventStatus.Verified);

        var resolved = BaseGapAdjustment.Resolve(bars.Select(bar => new DailyPricePoint(bar.TradingDate, bar.Close, bar.Yesterday)).ToArray(), [dividend], AsOf);

        var boundary = Assert.Single(resolved.Boundaries);
        Assert.Equal(AdjustmentBoundarySource.Confirmed, boundary.Source);
        Assert.Equal(0.997476m, boundary.Factor);
        Assert.Empty(resolved.Unsupported);
    }

    [Fact]
    public void PlaceholderBasePrice_IsNotAGap_AndThePublishedEventAppliesAsPublished()
    {
        // ومشان 2019-04-08 on TSETMC: base price 1 rial (placeholder), close 561; AdjPrice factor 0.85.
        var bars = new[] { Row(20190406, 1000, 1000, 5), Row(20190408, 1, 561, 2), Row(20190409, 561, 561, 0), Row(20190410, 561, 570, 3) };
        var published = new AppliedPriceAdjustment(new DateOnly(2019, 4, 7), new DateOnly(2019, 4, 8), 0.85m, PriceAdjustmentEventStatus.Verified);

        var resolved = BaseGapAdjustment.Resolve(bars.Select(bar => new DailyPricePoint(bar.TradingDate, bar.Close, bar.Yesterday)).ToArray(), [published], AsOf);

        var boundary = Assert.Single(resolved.Boundaries);
        Assert.Equal(AdjustmentBoundarySource.Published, boundary.Source);
        Assert.Equal(0.85m, boundary.Factor);
    }

    [Fact]
    public void DuplicatePublishedRows_WithDifferentFactors_AreAppliedOnce()
    {
        // سفاسی 2019-04-13: two AdjPrice rows (0.043494 and 0.045477) for one ex-date; today's rule applied both.
        var bars = new[] { Row(20190410, 22000, 22187, 5), Row(20190413, 1009, 1010, 5), Row(20190414, 1010, 1020, 5), Row(20190415, 1020, 1030, 5) };
        var exDate = new DateOnly(2019, 4, 13);
        var events = new[]
        {
            new AppliedPriceAdjustment(new DateOnly(2019, 4, 11), exDate, 0.043494m, PriceAdjustmentEventStatus.Verified),
            new AppliedPriceAdjustment(new DateOnly(2019, 4, 11), exDate, 0.045477m, PriceAdjustmentEventStatus.Verified)
        };

        var resolved = BaseGapAdjustment.Resolve(bars.Select(bar => new DailyPricePoint(bar.TradingDate, bar.Close, bar.Yesterday)).ToArray(), events, AsOf);

        var boundary = Assert.Single(resolved.Boundaries);
        Assert.InRange(boundary.Factor, 0.0454m, 0.0455m);
    }

    [Fact]
    public void ExchangeCorrection_LowThenRaisedBasePrice_CombinesToTheRealFactor()
    {
        // غپینو on TSETMC: close 5,650; 2026-05-20 base 970 (close 999); 2026-05-21 base 3,066 (close 3,156).
        var bars = new[]
        {
            Row(20260517, 5600, 5650, 5), Row(20260520, 970, 999, 75), Row(20260521, 3066, 3156, 870),
            Row(20260524, 3156, 3200, 50), Row(20260525, 3200, 3210, 50)
        };

        var built = Build(bars);

        // (970 ÷ 5,650) × (3,066 ÷ 999): both base-price changes apply, so the old bars are not a third of their size.
        Assert.InRange(built[0].Factor, 0.5268m, 0.5270m);
        Assert.InRange(built[1].Factor, 3.0690m, 3.0692m);
    }

    [Fact]
    public void SparseInstrument_SmallGapsAfterMissingDays_AreNotEvents_ButACapitalIncreaseIs()
    {
        // نبورس: 41 stored days in nine years; the close before a gap is not the close the exchange based the day on.
        var bars = new[]
        {
            Row(20180327, 4090, 4090, 5), Row(20180410, 3900, 3950, 5), Row(20180411, 3850, 3900, 5),
            Row(20180601, 3800, 3850, 5), Row(20180618, 4100, 3900, 5), Row(20180701, 700, 720, 5),
            Row(20180702, 720, 730, 5), Row(20180703, 730, 735, 5)
        };
        var published = new AppliedPriceAdjustment(new DateOnly(2018, 4, 8), new DateOnly(2018, 4, 10), 0.97m, PriceAdjustmentEventStatus.Verified);
        var missedBefore = new HashSet<DateOnly> { new(2018, 4, 10), new(2018, 6, 1), new(2018, 6, 18), new(2018, 7, 1) };
        var context = On() with { MissedMarketTradingDays = date => missedBefore.Contains(date) ? 5 : 0 };

        var built = TechnicalBarBuilder.Build(bars, [published], AsOf, context);

        // 2018-04-11 follows its previous day, so its small gap counts; the missed-day small gaps and the raise do not;
        // the drop to 700 on 2018-07-01 (factor ≤ 0.8) does; the published event applies as published on 04-10.
        var resolved = BaseGapAdjustment.Resolve(
            bars.Select(bar => new DailyPricePoint(bar.TradingDate, bar.Close, bar.Yesterday)).ToArray(), [published], AsOf,
            context.MissedMarketTradingDays);
        Assert.Equal(
            [(new DateOnly(2018, 4, 10), AdjustmentBoundarySource.Published), (new DateOnly(2018, 4, 11), AdjustmentBoundarySource.Derived),
             (new DateOnly(2018, 7, 1), AdjustmentBoundarySource.Derived)],
            resolved.Boundaries.Select(item => (item.ExDate, item.Source)).ToArray());
        Assert.Equal(1m, built[^1].Factor);
    }
}
