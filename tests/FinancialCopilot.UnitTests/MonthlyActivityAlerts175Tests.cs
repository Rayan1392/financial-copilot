using FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts;
using FinancialCopilot.Domain.Financial.MonthlyActivityAlerts;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 175: the rules of monthly production and sales alerts, without any store or clock.</summary>
public sealed class MonthlyActivityAlerts175Tests
{
    private static readonly MonthlyActivitySignalThresholds Thresholds = MonthlyActivitySignalThresholds.Default;
    private static readonly ReportMonth Current = new(1405, 7);
    private static readonly ProductLineKey Pellet = new("گندله", "تن");
    private static readonly ProductLineKey Concentrate = new("کنسانتره", "تن");

    // ── Lines that are not products (design D3) ──────────────────────────────

    [Theory]
    [InlineData("سود سرمایه گذاریها درآمد ارائه خدمات")]
    [InlineData("قرص درآمد ارائه خدمات")]
    [InlineData("سایر درآمد ارائه خدمات")]
    [InlineData("درآمد ارائه خدمات  درآمد ارائه خدمات")]
    [InlineData("فروش حاصل از ارائه خدمات")]
    [InlineData("خدمات آزمایشگاهی درامد ارايه خدمات")]
    [InlineData("کپسول برگشت از فروش")]
    [InlineData("برگشت از فروش برگشت از فروش")]
    [InlineData("سود سرمایه گذاری ها")]
    [InlineData("سایر-درآمد حاصل از مشارکت")]
    [InlineData("سایر درآمدها(فروش متفرقه)")]
    public void NonProductLines_AreRecognised(string title) =>
        Assert.True(NonProductLineClassifier.IsNonProductLine(title));

    [Theory]
    [InlineData("گندله")]
    [InlineData("کنسانتره سنگ آهن فروش صادراتی")]
    [InlineData("سود سوز آور و مشتقات آن")]
    [InlineData("سود سوزآور ومشتقات آن فروش صادراتی")]
    [InlineData("روغن نباتی کارمزدی")]
    [InlineData("خدمات کارمزدی")]
    [InlineData("سایر محصولات")]
    [InlineData("سایر")]
    [InlineData("")]
    public void ProductLines_AreKept(string title) =>
        Assert.False(NonProductLineClassifier.IsNonProductLine(title));

    [Fact]
    public void MonthFigures_LeaveOutNonProductLines_LinesWithoutUnit_AndLinesWithoutQuantity_AndSumSameKey()
    {
        var month = MonthProductFigures.FromLines(Current,
        [
            new ReportedProductLine(Pellet, "گندله", "تن", 100m, 60m, 600m),
            new ReportedProductLine(Pellet, "گندله", "تن", null, 40m, 400m),
            new ReportedProductLine(new ProductLineKey("سود سرمایه گذاریها درآمد ارائه خدمات", "تن"),
                "سود سرمایه گذاریها درآمد ارائه خدمات", "تن", 0m, 1m, 5000m),
            new ReportedProductLine(new ProductLineKey("جمع", ""), "جمع", null, 100m, 100m, 1000m),
            new ReportedProductLine(Concentrate, "کنسانتره", "تن", 0m, 0m, 900m)
        ]);

        var product = Assert.Single(month.Products);
        Assert.Equal(Pellet, product.Key);
        Assert.Equal(100m, product.ProductionQuantity);
        Assert.Equal(100m, product.SalesQuantity);
        Assert.Equal(1000m, month.SalesAmount);
    }

    // ── Company figures ──────────────────────────────────────────────────────

    [Fact]
    public void Measure_NeedsSixEarlierMonths()
    {
        var current = Month(Current, (Pellet, 100m, 100m, 1000m));

        var five = MonthlyActivitySignalPolicy.Measure(current, Flat(5, 100m, 100m, 1000m), Thresholds);
        var six = MonthlyActivitySignalPolicy.Measure(current, Flat(6, 100m, 100m, 1000m), Thresholds);

        Assert.Equal(MonthlyActivityEvaluationStatus.InsufficientHistory, five.Status);
        Assert.Null(five.RatioToAverage);
        Assert.Equal(MonthlyActivityEvaluationStatus.Evaluated, six.Status);
        Assert.Equal(1m, six.RatioToAverage);
        Assert.Equal(6, six.EarlierMonths);
    }

    [Fact]
    public void Measure_IgnoresMonthsOutsideTheWindow_AndMonthsWithoutProducts()
    {
        var history = Flat(12, 100m, 100m, 1000m)
            .Append(Month(Current.AddMonths(-13), (Pellet, 1m, 1m, 999_999m)))
            .Append(Month(Current.AddMonths(1), (Pellet, 1m, 1m, 999_999m)))
            .ToArray();

        var measure = MonthlyActivitySignalPolicy.Measure(Month(Current, (Pellet, 100m, 100m, 3000m)), history, Thresholds);

        Assert.Equal(12, measure.EarlierMonths);
        Assert.Equal(1000m, measure.Average12MonthSalesAmount);
        Assert.Equal(3m, measure.RatioToAverage);
    }

    [Fact]
    public void Measure_ReportWithoutProductLines_IsNotEvaluated()
    {
        var measure = MonthlyActivitySignalPolicy.Measure(
            MonthProductFigures.FromLines(Current, []), Flat(12, 100m, 100m, 1000m), Thresholds);

        Assert.Equal(MonthlyActivityEvaluationStatus.NoProductLines, measure.Status);
    }

    // ── Company sales amount ─────────────────────────────────────────────────

    [Theory]
    [InlineData(1490, 1.0, null)] // below 1.5x
    [InlineData(1500, 1.0, "Important")]
    [InlineData(2000, 1.0, "Big")]
    [InlineData(3000, 2.0, "Important")] // 3x its own average, but the market is at 2x: 1.5x
    [InlineData(2900, 2.0, null)]
    [InlineData(660, 1.0, "Important")] // a fall to 1/1.5
    [InlineData(500, 1.0, "Big")] // a fall to 1/2
    [InlineData(700, 1.0, null)]
    public void CompanySalesAmount_IsMeasuredAgainstTheMarketMedian(double amount, double median, string? expectedLevel)
    {
        var evaluation = MonthlyActivitySignalPolicy.Evaluate(
            Month(Current, (Pellet, 100m, 100m, (decimal)amount)), Flat(12, 100m, 100m, 1000m), (decimal)median, Thresholds);

        var signal = evaluation.Signals.SingleOrDefault(s => s.Kind == MonthlyActivitySignalKind.CompanySalesAmount);
        Assert.Equal(expectedLevel, signal?.Level.ToString());
        if (signal is not null)
        {
            Assert.Equal(amount > 1000 ? MonthlyActivitySignalDirection.Rise : MonthlyActivitySignalDirection.Fall, signal.Direction);
        }
    }

    [Fact]
    public void CompanySalesAmount_NeedsThePreviousMonthToAgree()
    {
        // Twice the average, but the previous month was already at that level: nothing new this month.
        var history = Flat(12, 100m, 100m, 1000m)
            .Where(month => month.Month != Current.AddMonths(-1))
            .Append(Month(Current.AddMonths(-1), (Pellet, 100m, 100m, 2600m)))
            .ToArray();

        var evaluation = MonthlyActivitySignalPolicy.Evaluate(
            Month(Current, (Pellet, 100m, 100m, 2600m)), history, 1m, Thresholds);

        Assert.DoesNotContain(evaluation.Signals, s => s.Kind == MonthlyActivitySignalKind.CompanySalesAmount);
    }

    [Fact]
    public void CompanySalesAmount_WithoutMarketMedian_OrWithoutPreviousMonth_RaisesNothing()
    {
        var current = Month(Current, (Pellet, 100m, 100m, 5000m));
        var withoutPrevious = Flat(12, 100m, 100m, 1000m).Where(month => month.Month != Current.AddMonths(-1)).ToArray();

        Assert.DoesNotContain(
            MonthlyActivitySignalPolicy.Evaluate(current, Flat(12, 100m, 100m, 1000m), null, Thresholds).Signals,
            s => s.Kind == MonthlyActivitySignalKind.CompanySalesAmount);
        Assert.DoesNotContain(
            MonthlyActivitySignalPolicy.Evaluate(current, withoutPrevious, 1m, Thresholds).Signals,
            s => s.Kind == MonthlyActivitySignalKind.CompanySalesAmount);
    }

    // ── Quantities of major products ─────────────────────────────────────────

    [Theory]
    [InlineData(149, null)]
    [InlineData(150, "Important")]
    [InlineData(299, "Important")]
    [InlineData(300, "Big")]
    [InlineData(66, "Important")]
    [InlineData(34, "Important")]
    [InlineData(33, "Big")]
    [InlineData(0, "Big")]
    [InlineData(80, null)]
    public void ProductionQuantity_ReachesTheBigLevelAtThreeTimes(double production, string? expectedLevel)
    {
        var evaluation = MonthlyActivitySignalPolicy.Evaluate(
            Month(Current, (Pellet, (decimal)production, 100m, 1000m)), Flat(12, 100m, 100m, 1000m), 1m, Thresholds);

        var signal = evaluation.Signals.SingleOrDefault(s => s.Kind == MonthlyActivitySignalKind.ProductionQuantity);
        Assert.Equal(expectedLevel, signal?.Level.ToString());
    }

    [Fact]
    public void SalesQuantity_NeverReachesTheBigLevel()
    {
        var evaluation = MonthlyActivitySignalPolicy.Evaluate(
            Month(Current, (Pellet, 100m, 900m, 1000m)), Flat(12, 100m, 100m, 1000m), 1m, Thresholds);

        var signal = Assert.Single(evaluation.Signals, s => s.Kind == MonthlyActivitySignalKind.SalesQuantity);
        Assert.Equal(MonthlyActivitySignalLevel.Important, signal.Level);
        Assert.Equal(MonthlyActivitySignalDirection.Rise, signal.Direction);
        Assert.Equal(9m, signal.Ratio);
    }

    [Fact]
    public void Quantity_NeedsLastYearAndThePreviousMonthToAgree()
    {
        var current = Month(Current, (Pellet, 400m, 100m, 1000m));
        var seasonal = Replace(Flat(12, 100m, 100m, 1000m), Month(Current.AddMonths(-12), (Pellet, 380m, 100m, 1000m)));
        var alreadyHigh = Replace(Flat(12, 100m, 100m, 1000m), Month(Current.AddMonths(-1), (Pellet, 380m, 100m, 1000m)));
        var noLastYear = Flat(11, 100m, 100m, 1000m);

        Assert.DoesNotContain(MonthlyActivitySignalPolicy.Evaluate(current, seasonal, 1m, Thresholds).Signals,
            s => s.Kind == MonthlyActivitySignalKind.ProductionQuantity);
        Assert.DoesNotContain(MonthlyActivitySignalPolicy.Evaluate(current, alreadyHigh, 1m, Thresholds).Signals,
            s => s.Kind == MonthlyActivitySignalKind.ProductionQuantity);
        Assert.DoesNotContain(MonthlyActivitySignalPolicy.Evaluate(current, noLastYear, 1m, Thresholds).Signals,
            s => s.Kind == MonthlyActivitySignalKind.ProductionQuantity);
    }

    [Fact]
    public void Quantity_OfAMinorProduct_RaisesNothing()
    {
        // The concentrate is 5% of sales: its production may multiply without a signal.
        var history = Enumerable.Range(1, 12)
            .Select(back => Month(Current.AddMonths(-back), (Pellet, 100m, 100m, 950m), (Concentrate, 10m, 10m, 50m)))
            .ToArray();

        var evaluation = MonthlyActivitySignalPolicy.Evaluate(
            Month(Current, (Pellet, 100m, 100m, 950m), (Concentrate, 90m, 10m, 50m)), history, 1m, Thresholds);

        Assert.Empty(evaluation.Signals);
    }

    [Fact]
    public void Quantity_MissingMonthsCountAsZeroInTheAverage()
    {
        // The product was reported in 6 of 12 months at 100: its average is 50, so 100 is 2x. The previous
        // month and last year are among the six months, so no confirmation holds and nothing is raised;
        // the ratio itself is checked through a rise to 300 (6x the average, 3x the comparison months).
        var history = Enumerable.Range(1, 12)
            .Select(back => back % 2 == 1 || back == 12
                ? Month(Current.AddMonths(-back), (Pellet, 100m, 100m, 1000m), (Concentrate, 100m, 100m, 1000m))
                : Month(Current.AddMonths(-back), (Pellet, 100m, 100m, 1000m)))
            .ToArray();

        var evaluation = MonthlyActivitySignalPolicy.Evaluate(
            Month(Current, (Pellet, 100m, 100m, 1000m), (Concentrate, 300m, 100m, 1000m)), history, 1m, Thresholds);

        var signal = Assert.Single(evaluation.Signals, s => s.Kind == MonthlyActivitySignalKind.ProductionQuantity);
        Assert.Equal(Concentrate, signal.Product);
        Assert.Equal(300m / (700m / 12m), signal.Ratio);
        Assert.Equal(3m, signal.PreviousMonthRatio);
        Assert.Equal(3m, signal.LastYearRatio);
    }

    // ── New product ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData(19, null)] // 1.9% of the month's sales
    [InlineData(21, "Important")]
    [InlineData(112, "Big")] // 10.07%
    public void NewProduct_IsRaisedByItsShareOfTheMonth(double amount, string? expectedLevel)
    {
        var evaluation = MonthlyActivitySignalPolicy.Evaluate(
            Month(Current, (Pellet, 100m, 100m, 1000m), (new ProductLineKey("بریکت", "عدد"), 5m, 5m, (decimal)amount)),
            Flat(12, 100m, 100m, 1000m), 1m, Thresholds);

        var signal = evaluation.Signals.SingleOrDefault(s => s.Kind == MonthlyActivitySignalKind.NewProduct);
        Assert.Equal(expectedLevel, signal?.Level.ToString());
    }

    [Fact]
    public void NewProduct_ThatIsProbablyARename_RaisesNothing()
    {
        // «کنسانتره» was reported last month and is gone; a new title with the same unit takes its place.
        var history = Enumerable.Range(1, 12)
            .Select(back => Month(Current.AddMonths(-back), (Pellet, 100m, 100m, 700m), (Concentrate, 50m, 50m, 300m)))
            .ToArray();

        var evaluation = MonthlyActivitySignalPolicy.Evaluate(
            Month(Current, (Pellet, 100m, 100m, 700m), (new ProductLineKey("کنسانتره سنگ آهن", "تن"), 50m, 50m, 300m)),
            history, 1m, Thresholds);

        Assert.DoesNotContain(evaluation.Signals, s => s.Kind == MonthlyActivitySignalKind.NewProduct);
    }

    [Fact]
    public void NewProduct_OfAnotherUnit_IsNotTakenForARename()
    {
        var history = Enumerable.Range(1, 12)
            .Select(back => Month(Current.AddMonths(-back), (Pellet, 100m, 100m, 700m), (Concentrate, 50m, 50m, 300m)))
            .ToArray();

        var evaluation = MonthlyActivitySignalPolicy.Evaluate(
            Month(Current, (Pellet, 100m, 100m, 700m), (new ProductLineKey("بریکت", "عدد"), 50m, 50m, 300m)),
            history, 1m, Thresholds);

        Assert.Contains(evaluation.Signals, s => s.Kind == MonthlyActivitySignalKind.NewProduct
                                                 && s.Level == MonthlyActivitySignalLevel.Big);
    }

    // ── Market median (OQ-256) ───────────────────────────────────────────────

    [Fact]
    public void MarketMedian_UsesTheSameMonthFromThirtyReports_OtherwiseThePreviousMonth_OtherwiseNone()
    {
        var thirty = Enumerable.Repeat(2m, 30).ToArray();
        var twentyNine = Enumerable.Repeat(2m, 29).ToArray();
        var previous = Enumerable.Repeat(1.5m, 30).ToArray();

        Assert.Equal(new MarketMedian(2m, MarketMedianSource.SameMonth), MarketMedianPolicy.Decide(thirty, previous, 30));
        Assert.Equal(new MarketMedian(1.5m, MarketMedianSource.PreviousMonth), MarketMedianPolicy.Decide(twentyNine, previous, 30));
        Assert.Equal(new MarketMedian(null, MarketMedianSource.None), MarketMedianPolicy.Decide(twentyNine, twentyNine, 30));
    }

    [Fact]
    public void Median_OfAnEvenCount_IsTheMeanOfTheTwoMiddleValues()
    {
        Assert.Equal(2m, MarketMedianPolicy.Median([3m, 1m, 2m]));
        Assert.Equal(2.5m, MarketMedianPolicy.Median([4m, 1m, 2m, 3m]));
    }

    // ── Price, modes, corrections, subscription ──────────────────────────────

    [Theory]
    [InlineData(MonthlyActivityAlertScope.FollowedSymbols, 0, 1)]
    [InlineData(MonthlyActivityAlertScope.FollowedSymbols, 9, 1)]
    [InlineData(MonthlyActivityAlertScope.FollowedSymbols, 10, 2)]
    [InlineData(MonthlyActivityAlertScope.FollowedSymbols, 20, 2)]
    [InlineData(MonthlyActivityAlertScope.FollowedSymbols, 21, 5)]
    [InlineData(MonthlyActivityAlertScope.AllCompanies, 3, 5)]
    public void Price_FollowsTheOwnersTiers(MonthlyActivityAlertScope scope, int followed, int expected) =>
        Assert.Equal(expected, AlertPriceTierPolicy.CreditsPerMessage(scope, followed));

    [Theory]
    [InlineData(MonthlyActivityAlertMode.BigMoves, MonthlyActivitySignalLevel.Big, true)]
    [InlineData(MonthlyActivityAlertMode.BigMoves, MonthlyActivitySignalLevel.Important, false)]
    [InlineData(MonthlyActivityAlertMode.AllImportantChanges, MonthlyActivitySignalLevel.Important, true)]
    [InlineData(MonthlyActivityAlertMode.AllImportantChanges, MonthlyActivitySignalLevel.None, false)]
    public void Mode_DecidesWhichReportsAreSent(MonthlyActivityAlertMode mode, MonthlyActivitySignalLevel level, bool expected) =>
        Assert.Equal(expected, mode.Covers(level));

    [Fact]
    public void Correction_IsAnnouncedOnlyWhenTheLevelRisesOrADirectionFlips()
    {
        var rise = Signal(MonthlyActivitySignalLevel.Important, MonthlyActivitySignalDirection.Rise);
        var bigRise = Signal(MonthlyActivitySignalLevel.Big, MonthlyActivitySignalDirection.Rise);
        var fall = Signal(MonthlyActivitySignalLevel.Important, MonthlyActivitySignalDirection.Fall);

        Assert.True(CorrectionPolicy.ShouldNotifyAgain([rise], [bigRise]));
        Assert.True(CorrectionPolicy.ShouldNotifyAgain([rise], [fall]));
        Assert.False(CorrectionPolicy.ShouldNotifyAgain([bigRise], [rise]));
        Assert.False(CorrectionPolicy.ShouldNotifyAgain([rise], [rise]));
        Assert.False(CorrectionPolicy.ShouldNotifyAgain([rise], []));
        Assert.True(CorrectionPolicy.ShouldNotifyAgain([], [rise]));
    }

    [Fact]
    public void Subscription_CapAndNotices()
    {
        var subscription = MonthlyActivityAlertSubscription.NotSet(Guid.NewGuid(), Guid.NewGuid(), "User");
        Assert.False(subscription.Enabled);
        Assert.Equal(30, subscription.MonthlyCreditCap);

        subscription.Change(true, MonthlyActivityAlertScope.AllCompanies, MonthlyActivityAlertMode.BigMoves, null);
        Assert.Equal(150, subscription.MonthlyCreditCap);
        Assert.Equal(AlertSpendingDecision.Allowed, subscription.DecideSpending(145, 5));
        Assert.Equal(AlertSpendingDecision.CapReached, subscription.DecideSpending(146, 5));

        Assert.True(subscription.TryMarkCapNotice(Current));
        Assert.False(subscription.TryMarkCapNotice(Current));
        Assert.True(subscription.TryMarkCapNotice(Current.AddMonths(1)));

        subscription.Change(true, MonthlyActivityAlertScope.AllCompanies, MonthlyActivityAlertMode.BigMoves, 300);
        Assert.True(subscription.TryMarkCapNotice(Current.AddMonths(1)));

        Assert.True(subscription.TryMarkNoCreditNotice());
        Assert.False(subscription.TryMarkNoCreditNotice());
        subscription.RecordCharge();
        Assert.True(subscription.TryMarkNoCreditNotice());

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            subscription.Change(true, MonthlyActivityAlertScope.AllCompanies, MonthlyActivityAlertMode.BigMoves, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            subscription.Change(true, MonthlyActivityAlertScope.AllCompanies, MonthlyActivityAlertMode.BigMoves, 5001));
    }

    [Fact]
    public void ReportMonth_CrossesTheYear()
    {
        Assert.Equal(new ReportMonth(1404, 12), new ReportMonth(1405, 1).AddMonths(-1));
        Assert.Equal(new ReportMonth(1404, 7), Current.AddMonths(-12));
        Assert.Equal(new ReportMonth(1406, 1), new ReportMonth(1405, 12).AddMonths(1));
    }

    // ── Message text ─────────────────────────────────────────────────────────

    [Fact]
    public void Message_NamesTheComparison_ListsAtMostTheGivenProducts_AndCarriesNoAdvice()
    {
        var signals = new List<MonthlyActivitySignal>
        {
            new(MonthlyActivitySignalKind.CompanySalesAmount, MonthlyActivitySignalLevel.Big, MonthlyActivitySignalDirection.Rise,
                null, null, null, 2.1m, 1.8m, null),
            new(MonthlyActivitySignalKind.ProductionQuantity, MonthlyActivitySignalLevel.Big, MonthlyActivitySignalDirection.Fall,
                Pellet, "گندله", "تن", 0.3m, 0.4m, 0.35m),
            new(MonthlyActivitySignalKind.SalesQuantity, MonthlyActivitySignalLevel.Important, MonthlyActivitySignalDirection.Rise,
                Concentrate, "کنسانتره", "تن", 1.6m, 1.5m, 1.4m),
            new(MonthlyActivitySignalKind.NewProduct, MonthlyActivitySignalLevel.Important, MonthlyActivitySignalDirection.None,
                new ProductLineKey("بریکت", "تن"), "بریکت", "تن", 0.034m, null, null)
        };
        var evaluation = new StoredMonthlyActivityEvaluation(
            Guid.NewGuid(), "NoavaranCurrentApi", "4", "کگل", "گل گهر", new DateOnly(2026, 10, 22), Current, "f",
            MonthlyActivityEvaluationOrigin.Live,
            new CompanyMonthMeasure(MonthlyActivityEvaluationStatus.Evaluated, 100m, 30m, 12, 3.36m),
            new MarketMedian(1.6m, MarketMedianSource.SameMonth), signals, DateTimeOffset.UnixEpoch);

        var text = MonthlyActivityAlertMessageComposer.ComposeAlert(evaluation, isCorrection: false, maxProducts: 2, "https://app.example/x");
        var correction = MonthlyActivityAlertMessageComposer.ComposeAlert(evaluation, isCorrection: true, maxProducts: 5, null);

        Assert.Equal(
            """
            📊 کگل — گزارش تولید و فروش مهر ۱۴۰۵
            • مبلغ فروش شرکت: ۳٫۳۶ برابر میانگین ۱۲ ماهه (میانه‌ی بازار در این ماه: ۱٫۶ برابر)
            • تولید «گندله»: ۰٫۳ برابر میانگین ۱۲ ماهه (ماه قبل: ۰٫۴ برابر، ماه مشابه پارسال: ۰٫۳۵ برابر)
            • مقدار فروش «کنسانتره»: ۱٫۶ برابر میانگین ۱۲ ماهه (ماه قبل: ۱٫۵ برابر، ماه مشابه پارسال: ۱٫۴ برابر)
            و ۱ مورد دیگر
            https://app.example/x
            این پیام فقط اطلاع‌رسانی بر پایه‌ی گزارش ماهانه‌ی شرکت است و توصیه‌ی خرید یا فروش نیست.
            """.ReplaceLineEndings(), text.ReplaceLineEndings());
        Assert.Contains("اصلاحیه", correction);
        Assert.Contains("محصول جدید: بریکت با سهم ۳٫۴٪ از فروش این ماه", correction);
        Assert.DoesNotContain("https://", correction);
        foreach (var word in new[] { "بخرید", "بفروشید", "پیشنهاد می", "فرصت خرید" })
        {
            Assert.DoesNotContain(word, text);
        }
    }

    [Fact]
    public void Message_MergesProductionAndSalesOfTheSameProduct_WhenTheirFiguresMatch()
    {
        // BUG-121: a power plant reports the same production and sales quantity; two identical lines read as a bug.
        var contracts = new ProductLineKey("فروش قراردادهای دوجانبه", "مگاوات ساعت");
        var signals = new List<MonthlyActivitySignal>
        {
            new(MonthlyActivitySignalKind.ProductionQuantity, MonthlyActivitySignalLevel.Big, MonthlyActivitySignalDirection.Fall,
                contracts, "فروش قراردادهای دوجانبه", "مگاوات ساعت", 0.31m, 0.72m, 0.41m),
            new(MonthlyActivitySignalKind.SalesQuantity, MonthlyActivitySignalLevel.Important, MonthlyActivitySignalDirection.Fall,
                contracts, "فروش قراردادهای دوجانبه", "مگاوات ساعت", 0.31m, 0.72m, 0.41m),
            new(MonthlyActivitySignalKind.ProductionQuantity, MonthlyActivitySignalLevel.Big, MonthlyActivitySignalDirection.Fall,
                Pellet, "گندله", "تن", 0.3m, 0.4m, 0.35m),
            new(MonthlyActivitySignalKind.SalesQuantity, MonthlyActivitySignalLevel.Important, MonthlyActivitySignalDirection.Fall,
                Pellet, "گندله", "تن", 0.5m, 0.4m, 0.35m)
        };
        var evaluation = new StoredMonthlyActivityEvaluation(
            Guid.NewGuid(), "NoavaranCurrentApi", "4", "بپیوند", null, new DateOnly(2026, 11, 21), Current, "f",
            MonthlyActivityEvaluationOrigin.Live,
            new CompanyMonthMeasure(MonthlyActivityEvaluationStatus.Evaluated, 100m, 30m, 12, 3.36m),
            new MarketMedian(null, MarketMedianSource.None), signals, DateTimeOffset.UnixEpoch);

        var text = MonthlyActivityAlertMessageComposer.ComposeAlert(evaluation, isCorrection: false, maxProducts: 5, null);

        Assert.Contains("• تولید و فروش «فروش قراردادهای دوجانبه»: ۰٫۳۱ برابر میانگین ۱۲ ماهه (ماه قبل: ۰٫۷۲ برابر، ماه مشابه پارسال: ۰٫۴۱ برابر)", text);
        Assert.DoesNotContain("مقدار فروش «فروش قراردادهای دوجانبه»", text);
        Assert.Contains("• تولید «گندله»: ۰٫۳ برابر", text);
        Assert.Contains("• مقدار فروش «گندله»: ۰٫۵ برابر", text);
        Assert.Equal(3, text.Split('\n').Count(line => line.StartsWith("• ", StringComparison.Ordinal)));
    }

    [Fact]
    public void Notices_SayTheyAreFree()
    {
        Assert.Contains("۳۰ اعتبار", MonthlyActivityAlertMessageComposer.ComposeCapReached(30));
        Assert.Contains("رایگان", MonthlyActivityAlertMessageComposer.ComposeCapReached(30));
        Assert.Contains("رایگان", MonthlyActivityAlertMessageComposer.ComposeNoCredits());
    }

    [Theory]
    [InlineData("2026-10-22", 1405, 7)]
    [InlineData("2026-03-20", 1404, 12)]
    [InlineData("2026-03-21", 1405, 1)]
    public void ReportMonthCalendar_GivesTheJalaliMonth(string date, int year, int month) =>
        Assert.Equal(new ReportMonth(year, month), ReportMonthCalendar.Of(DateOnly.Parse(date)));

    [Fact]
    public void Options_DefaultsAreValid_AndABrokenThresholdIsNot()
    {
        Assert.True(new MonthlyActivityAlertOptions().IsValid());
        Assert.False(new MonthlyActivityAlertOptions { ImportantRatio = 1m }.IsValid());
        Assert.False(new MonthlyActivityAlertOptions { BigAmountRatio = 1.2m }.IsValid());
        Assert.False(new MonthlyActivityAlertOptions { AppUrl = "not a url" }.IsValid());
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static MonthProductFigures Month(
        ReportMonth month,
        params (ProductLineKey Key, decimal Production, decimal SalesQuantity, decimal Amount)[] products) =>
        MonthProductFigures.FromLines(month, products.Select(product => new ReportedProductLine(
            product.Key, product.Key.NormalizedTitle, product.Key.NormalizedUnit,
            product.Production, product.SalesQuantity, product.Amount)));

    /// <summary>The given number of months before <see cref="Current"/>, each with the same pellet figures.</summary>
    private static MonthProductFigures[] Flat(int months, decimal production, decimal salesQuantity, decimal amount) =>
        Enumerable.Range(1, months)
            .Select(back => Month(Current.AddMonths(-back), (Pellet, production, salesQuantity, amount)))
            .ToArray();

    private static MonthProductFigures[] Replace(MonthProductFigures[] history, MonthProductFigures replacement) =>
        history.Where(month => month.Month != replacement.Month).Append(replacement).ToArray();

    private static MonthlyActivitySignal Signal(MonthlyActivitySignalLevel level, MonthlyActivitySignalDirection direction) =>
        new(MonthlyActivitySignalKind.ProductionQuantity, level, direction, Pellet, "گندله", "تن", 2m, 2m, 2m);
}
