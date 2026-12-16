using FinancialCopilot.Application.DataTools;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Application.FinancialData.Technical.Engine;
using FinancialCopilot.Application.FinancialData.Technical.Overview;
using FinancialCopilot.Application.FinancialData.Technical.Screen;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.MarketFilters;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;
using FinancialCopilot.Domain.Financial.Metrics;
using FinancialCopilot.Domain.Financial.Periods;
using FinancialCopilot.Domain.Financial.ValueObjects;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Scanner;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 204 phase 3 task 7: acceptance criteria of Market Filter Expressions in the scanner. AC-2 parity with
/// <c>screen_market</c>, AC-3 a capital increase inside the window, AC-4 no change of a past adjusted answer after a later
/// event, AC-5 expression conditions ANDed with explain-why per condition, AC-6/AC-7 clarification instead of errors.
/// AC-1 (unchanged 007/008/094 results) is the existing scanner suite.
/// </summary>
public sealed class DataTools204Phase3AcceptanceTests
{
    private static readonly DateOnly AsOf = new(2026, 12, 9);
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 4, 30, 0, TimeSpan.Zero);

    // The owner's question on 2026-12-09 (golden of AC-9 in phase 1).
    private const string Golden = "volume > 2*avg(volume,20) and close_pct[1] > 1 and close_pct > 0 and value > 5e9";

    [Fact]
    public async Task AC2_ExpressionCondition_ReturnsTheSameSetAsScreenMarket_OnRawPrices()
    {
        var days = TradingDays(25);
        var hit = Share(1, "الف");
        var quiet = Share(2, "ب");
        var adjusted = Share(3, "ج");
        var falling = Share(4, "د");
        var fund = new MarketInstrument(Guid.NewGuid(), 5, "IRT1FUND0001", "صندوق", "صندوق نام", "TSE", "F", true, false);
        var bars = new List<DailyBar>();
        bars.AddRange(GoldenBars(hit, days, todayClose: 103, yesterdayClose: 102));
        bars.AddRange(GoldenBars(quiet, days, todayClose: 103, yesterdayClose: 102, todayVolume: 1_500));
        bars.AddRange(GoldenBars(adjusted, days, todayClose: 103, yesterdayClose: 102));
        bars.AddRange(GoldenBars(falling, days, todayClose: 101, yesterdayClose: 102));
        bars.AddRange(GoldenBars(fund, days, todayClose: 103, yesterdayClose: 102));
        var reader = new FakeReader(days)
        {
            Instruments = [hit, quiet, adjusted, falling, fund],
            Bars = bars,
            Adjustments = [new PriceAdjustmentMark(adjusted.Id, days[1], 0.9m)]
        };

        // The golden compares no prices across days (close_pct is the day's own change), so ج is evaluated and matches;
        // the second expression compares closes across days, so raw prices leave ج out on both paths.
        foreach (var (expression, symbols) in new[] { (Golden, new[] { "الف", "ج" }), ("close > max(close, 5)", new[] { "الف", "ب" }) })
        {
            var screen = await Screen(reader).ExecuteAsync(new ScreenMarketRequest(expression, AsOf: "2026-12-09"), CancellationToken.None);
            var condition = ScannerExpressionConditions.Validate(
                new ScannerExpressionDraft(expression, AsOf: "2026-12-09", PriceBasis: "raw")).Condition!;
            var scanner = await Evaluator(reader).EvaluateAsync([condition], reader.Instruments.Select(i => i.Id).ToArray(), CancellationToken.None);

            Assert.Null(screen.Error);
            Assert.Equal(symbols, screen.Rows.Select(row => row.Symbol).Order(StringComparer.Ordinal));
            Assert.Equal(
                screen.Rows.Select(row => row.InsCode).Order(),
                reader.Instruments.Where(i => scanner.Matched.ContainsKey(i.Id)).Select(i => i.InsCode).Order());
            Assert.Equal(screen.Excluded, scanner.Excluded);
            foreach (var row in screen.Rows)
                Assert.Equal(row.Explain, scanner.Matched[reader.Instruments.Single(i => i.InsCode == row.InsCode).Id].Single().Values);
        }

        var crossDay = await Screen(reader).ExecuteAsync(new ScreenMarketRequest("close > max(close, 5)", AsOf: "2026-12-09"), CancellationToken.None);
        Assert.Equal(1, crossDay.Excluded[FilterUnknownReasons.PriceAdjustmentInWindow]);
    }

    [Fact]
    public async Task AC3_AdjustedBasis_EvaluatesACapitalIncreaseInsideTheWindow_WithRescaledAvgAndMax()
    {
        // A 100% capital increase effective on days[3]: the published price halves from 200 to 100.
        var days = TradingDays(10);
        var share = Share(7, "افزایش");
        var bars = days.Select((day, i) => i < 3
                ? new DailyBar(share.Id, day, 100, 100, 100, 100, 102, 98, 1_000, 1e9m, 10)
                : new DailyBar(share.Id, day, 200, 200, 200, 200, 204, 196, 500, 1e9m, 10))
            .ToList();
        var factors = days.Select((day, i) => new AdjustmentFactorMark(share.InsCode, day, i < 3 ? 1m : 0.5m)).ToList();
        var reader = new FakeReader(days)
        {
            Instruments = [share], Bars = bars, Factors = factors,
            Adjustments = [new PriceAdjustmentMark(share.Id, days[2], 0.5m)]
        };
        const string expression = "close >= avg(close, 5) and max(high, 5) < 105";

        var raw = await Screen(reader).ExecuteAsync(new ScreenMarketRequest(expression, AsOf: "2026-12-09"), CancellationToken.None);
        var adjusted = await Screen(reader).ExecuteAsync(
            new ScreenMarketRequest(expression, AsOf: "2026-12-09", PriceBasis: "adjusted"), CancellationToken.None);

        Assert.Empty(raw.Rows);
        Assert.Equal(1, raw.Excluded[FilterUnknownReasons.PriceAdjustmentInWindow]);
        var row = Assert.Single(adjusted.Rows);
        Assert.Equal(100, row.Explain["avg(close, 5)"]);
        Assert.Equal(102, row.Explain["max(high, 5)"]);
        // The row still shows the published close of the as-of day.
        Assert.Equal(100m, row.Close);
    }

    [Fact]
    public async Task AC4_PastAsOfWithAdjustedBasis_DoesNotChangeAfterALaterAdjustmentEvent()
    {
        var days = TradingDays(8);
        var share = Share(8, "ثابت");
        var bars = days.Select((day, i) => new DailyBar(share.Id, day, 100 + (7 - i), 100 + (7 - i), 100, 100, 110, 95, 1_000, 1e9m, 10)).ToList();
        // Generation 1: an event inside the window (factor 0.9 before days[4]).
        var before = days.Select((day, i) => new AdjustmentFactorMark(share.InsCode, day, i < 4 ? 1m : 0.9m)).ToList();
        // Generation 2 after a later dividend (after the as-of day): every stored factor up to the as-of day is × 0.8.
        var after = before.Select(mark => mark with { Factor = mark.Factor * 0.8m }).ToList();
        const string expression = "close > avg(close, 5) and close[3] < max(high, 5)";
        var condition = ScannerExpressionConditions.Validate(new ScannerExpressionDraft(expression, AsOf: "2026-12-09")).Condition!;

        var first = await RunBoth(new FakeReader(days) { Instruments = [share], Bars = bars, Factors = before });
        var second = await RunBoth(new FakeReader(days) { Instruments = [share], Bars = bars, Factors = after });

        Assert.Single(first.Screen.Rows);
        Assert.Equal(first.Screen.Rows.Single().Explain, second.Screen.Rows.Single().Explain);
        Assert.Equal(first.Scanner.Matched[share.Id].Single().Values, second.Scanner.Matched[share.Id].Single().Values);
        Assert.Equal("adjusted", second.Scanner.Matched[share.Id].Single().PriceBasis);

        async Task<(ScreenMarketResponse Screen, ScannerExpressionEvaluation Scanner)> RunBoth(FakeReader reader) => (
            await Screen(reader).ExecuteAsync(new ScreenMarketRequest(expression, AsOf: "2026-12-09", PriceBasis: "adjusted"), CancellationToken.None),
            await Evaluator(reader).EvaluateAsync([condition], [share.Id], CancellationToken.None));
    }

    [Fact]
    public async Task AC5_TwoExpressionConditions_AreAnded_AndEachMatchExplainsEveryCondition()
    {
        var days = TradingDays(5);
        var both = Share(21, "هردو");
        var onlyPrice = Share(22, "قیمت");
        var bars = days.SelectMany(day => new[]
        {
            new DailyBar(both.Id, day, 120, 120, 100, 100, 121, 99, 5_000, 1e10m, 10),
            new DailyBar(onlyPrice.Id, day, 120, 120, 100, 100, 121, 99, 500, 1e8m, 10)
        }).ToList();
        var factors = new[] { both, onlyPrice }.SelectMany(i => days.Select(day => new AdjustmentFactorMark(i.InsCode, day, 1m))).ToList();
        var reader = new FakeReader(days) { Instruments = [both, onlyPrice], Bars = bars, Factors = factors };
        var price = ScannerExpressionConditions.Validate(new ScannerExpressionDraft("close > 110", AsOf: "2026-12-09")).Condition!;
        var value = ScannerExpressionConditions.Validate(new ScannerExpressionDraft("value > 5e9", AsOf: "2026-12-09", PriceBasis: "raw")).Condition!;

        var result = await Evaluator(reader).EvaluateAsync([price, value], [both.Id, onlyPrice.Id], CancellationToken.None);

        var explanations = Assert.Single(result.Matched).Value;
        Assert.True(result.Matched.ContainsKey(both.Id));
        Assert.Equal(["close > 110", "value > 5000000000"], explanations.Select(item => item.Expression));
        Assert.Equal(["adjusted", "raw"], explanations.Select(item => item.PriceBasis));
        Assert.Equal(120, explanations[0].Values["close"]);
        Assert.Equal(1e10, explanations[1].Values["value"]);
    }

    [Fact]
    public async Task AC5_ExecutorPlan_WithPeTaAndExpression_ReturnsTheIntersection_AndExplainsEachCondition()
    {
        var days = TradingDays(5);
        var both = Share(31, "همه");
        var flat = Share(32, "صاف");
        var hot = Share(33, "داغ");
        var pricey = Share(34, "گران");
        var instruments = new[] { both, flat, hot, pricey };
        var bars = days.SelectMany(day => new[]
        {
            new DailyBar(both.Id, day, 120, 120, 100, 100, 121, 99, 1_000, 1e9m, 10),
            new DailyBar(flat.Id, day, 100, 100, 100, 100, 101, 99, 1_000, 1e9m, 10),
            new DailyBar(hot.Id, day, 120, 120, 100, 100, 121, 99, 1_000, 1e9m, 10),
            new DailyBar(pricey.Id, day, 120, 120, 100, 100, 121, 99, 1_000, 1e9m, 10)
        }).ToList();
        var reader = new FakeReader(days)
        {
            Instruments = instruments, Bars = bars,
            Factors = instruments.SelectMany(i => days.Select(day => new AdjustmentFactorMark(i.InsCode, day, 1m))).ToList()
        };
        var technical = new SnapshotReader();
        technical.Add(both.InsCode, AsOf, rsi: 22);
        technical.Add(flat.InsCode, AsOf, rsi: 25);
        technical.Add(hot.InsCode, AsOf, rsi: 55);
        technical.Add(pricey.InsCode, AsOf, rsi: 20);

        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new FinancialIngestionDbContext(
            new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        foreach (var instrument in instruments)
            Company(db, instrument, pe: instrument == pricey ? 9m : 4m);
        await db.SaveChangesAsync();

        var expression = ScannerExpressionConditions.Validate(new ScannerExpressionDraft("close > 110", AsOf: "2026-12-09")).Condition!;
        var plan = new ScannerQueryPlan(Guid.NewGuid(), "RSI زیر ۳۰ و P/E زیر ۵ و قیمت بالای ۱۱۰", "fa",
            [
                Metric("RSI", "TA_RSI14", FiscalPeriodType.LatestTradingDay, ConditionOperator.LessThan, 30m),
                Metric("P/E", "PE_TTM", FiscalPeriodType.ThreeMonths, ConditionOperator.LessThan, 5m)
            ],
            [], false, null, [], [], DateTimeOffset.UtcNow, "v1", ExpressionConditions: [expression]);
        var service = new EfCoreScannerExecutionService(
            db, new ScannerResultColumnPolicy(), new NoQuotes(), new ScannerResultRanker(), TimeProvider.System,
            new FinancialMetricRegistry(PhaseOneFinancialSemanticCatalog.Definitions, []), new NoFeedback(),
            technicalMetrics: new TechnicalMetricSource(technical), expressionEvaluator: Evaluator(reader));

        var result = await service.ExecuteAsync(new ScannerExecutionRequest(plan, AsOf), CancellationToken.None);

        Assert.Null(result.Issue);
        var row = Assert.Single(result.Rows);
        Assert.Equal(both.Symbol, row.SymbolCode);
        Assert.Contains("TA_RSI14", row.MatchedConditionMetrics);
        Assert.Contains("PE_TTM", row.MatchedConditionMetrics);
        var explanation = Assert.Single(row.ExpressionExplanations!);
        Assert.Equal("close > 110", explanation.Expression);
        Assert.Equal(120, explanation.Values["close"]);
    }

    [Fact]
    public async Task AdjustedBasis_NewestDayBeforeTheNightlyBuild_UsesTheNewestBuiltFactor_UnlessAnEventFollowedIt()
    {
        // Adjusted bars were built up to days[2] (an earlier 0.5 event on days[4]); days[1] and days[0] are newer.
        var days = TradingDays(8);
        var quiet = Share(41, "آرام");
        var split = Share(42, "رویداد");
        var bars = new[] { quiet, split }.SelectMany(i => days.Select((day, n) => n < 4
                ? new DailyBar(i.Id, day, 100, 100, 100, 100, 101, 99, 1_000, 1e9m, 10)
                : new DailyBar(i.Id, day, 200, 200, 200, 200, 202, 198, 1_000, 1e9m, 10)))
            .ToList();
        var factors = new[] { quiet, split }.SelectMany(i => days.Select((day, n) => (day, n))
                .Where(item => item.n >= 2)
                .Select(item => new AdjustmentFactorMark(i.InsCode, item.day, item.n < 4 ? 1m : 0.5m)))
            .ToList();
        var reader = new FakeReader(days)
        {
            Instruments = [quiet, split], Bars = bars, Factors = factors,
            Adjustments =
            [
                new PriceAdjustmentMark(quiet.Id, days[3], 0.5m), new PriceAdjustmentMark(split.Id, days[3], 0.5m),
                // A new event after the newest built bar: its factors are not known until the next build.
                new PriceAdjustmentMark(split.Id, days[0], 0.9m)
            ]
        };

        var window = await Screen(reader).ExecuteAsync(
            new ScreenMarketRequest("close >= max(close, 6)", AsOf: "2026-12-09", PriceBasis: "adjusted"), CancellationToken.None);
        var today = await Screen(reader).ExecuteAsync(
            new ScreenMarketRequest("close > 50", AsOf: "2026-12-09", PriceBasis: "adjusted"), CancellationToken.None);

        var row = Assert.Single(window.Rows);
        Assert.Equal("آرام", row.Symbol);
        Assert.Equal(100, row.Explain["max(close, 6)"]);
        Assert.Equal(1, window.Excluded[FilterUnknownReasons.NoAdjustedBars]);
        Assert.Equal(["آرام"], today.Rows.Select(r => r.Symbol));
        Assert.Equal(1, today.Excluded[FilterUnknownReasons.NoAdjustedBars]);
    }

    [Fact]
    public void FactorsOf_FillsOnlyDaysAfterTheNewestBuiltBar_AndOnlyWithoutALaterEvent()
    {
        var days = TradingDays(4);
        var built = new Dictionary<DateOnly, decimal> { [days[2]] = 1m, [days[3]] = 0.8m };

        Assert.Equal([1m, 1m, 1m, 0.8m], MarketExpressionRunner.FactorsOf(days, built, null));
        Assert.Equal([null, null, 1m, 0.8m], MarketExpressionRunner.FactorsOf(days, built, [days[1]]));
        // An event on or before the newest built bar is already in its factors.
        Assert.Equal([1m, 1m, 1m, 0.8m], MarketExpressionRunner.FactorsOf(days, built, [days[2]]));
        Assert.Equal([null, null, null, null], MarketExpressionRunner.FactorsOf(days, new Dictionary<DateOnly, decimal>(), null));
    }

    [Theory]
    [InlineData("ta.macd > 0", "unknown_field")]
    [InlineData("avg(ta.rsi14, 5) > 50", "technical_window")]
    public void AC7_TechnicalNamesResolveOnlyThroughTheRegistry_OtherwiseAClarification(string expression, string code)
    {
        var result = ScannerExpressionConditions.Validate(new ScannerExpressionDraft(expression));

        Assert.False(result.Succeeded);
        Assert.Equal([code], result.Clarification!.Candidates);
        Assert.StartsWith("عبارت فیلتر خوانده نشد", result.Clarification.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void AC7_RegistryNamesAreStoredInCanonicalForm()
    {
        var result = ScannerExpressionConditions.Validate(new ScannerExpressionDraft("TA.RSI14[1] < 30 AND ta.rsi14 >= 30"));

        Assert.True(result.Succeeded);
        Assert.Equal("ta.rsi14[1] < 30 and ta.rsi14 >= 30", result.Condition!.Expression);
    }

    // ---- fixtures ----

    private static ScreenMarketTool Screen(FakeReader reader) =>
        new(reader, Resolver(reader), new DataToolsOptions());

    internal static ScannerExpressionEvaluator Evaluator(FakeReader reader) =>
        new(reader, Resolver(reader), new DataToolsOptions());

    private static MarketAsOfResolver Resolver(IMarketDataReader reader) => new(reader, new FixedTime(Now));

    internal static List<DateOnly> TradingDays(int count)
    {
        var days = new List<DateOnly>();
        for (var day = AsOf; days.Count < count; day = day.AddDays(-1))
            if (day.DayOfWeek is not (DayOfWeek.Thursday or DayOfWeek.Friday))
                days.Add(day);
        return days;
    }

    internal static MarketInstrument Share(long code, string symbol) =>
        new(Guid.NewGuid(), code, $"IRO1{code:D4}0001", symbol, symbol + " نام", "TSE", "A", true, false);

    /// <summary>Bars for the golden: 20 quiet days, yesterday up 2%, today with the given close and volume.</summary>
    private static IEnumerable<DailyBar> GoldenBars(MarketInstrument instrument, IReadOnlyList<DateOnly> days, decimal todayClose,
        decimal yesterdayClose, decimal todayVolume = 5_000)
    {
        for (var i = 0; i < days.Count; i++)
        {
            var (close, yesterday, volume, value) = i switch
            {
                0 => (todayClose, yesterdayClose, todayVolume, 9e9m),
                1 => (yesterdayClose, 100m, 1_000m, 1e9m),
                _ => (100m, 100m, 1_000m, 1e9m)
            };
            yield return new DailyBar(instrument.Id, days[i], close, close, yesterday, close, close + 1, close - 1, volume, value, 10);
        }
    }

    private static ScannerCondition Metric(string term, string code, FiscalPeriodType period, ConditionOperator op, decimal value) =>
        new(new ScannerMetricReference(term, new MetricCode(code), new MetricVersion("v1"), new CalculationPolicyVersion("v1"), period, null),
            op, value, FilterOrigin.Explicit);

    private static void Company(FinancialIngestionDbContext db, MarketInstrument instrument, decimal pe)
    {
        var id = Guid.NewGuid();
        var external = "EXT-" + instrument.InsCode;
        db.Companies.Add(new NormalizedCompanyRow
        {
            Id = id, ProviderName = "test", ExternalCompanyId = external, Name = instrument.Name, Ticker = instrument.Symbol
        });
        db.TradingInstruments.Add(new TradingInstrumentRow
        {
            Id = instrument.Id, ProviderName = "test", ExternalInstrumentId = Guid.NewGuid(), InstrumentCode = instrument.InsCode,
            InstrumentIsin = instrument.Isin, Symbol = instrument.Symbol, Name = instrument.Name, MarketCode = "NO",
            InstrumentKind = "Share", NormalizedCompanyId = id, IsActive = true
        });
        db.DerivedMetrics.Add(new DerivedMetricRow
        {
            Id = Guid.NewGuid(), ExternalCompanyId = external, MetricCode = "PE_TTM", MetricVersion = "v1", CalculationPolicyVersion = "v1",
            PeriodType = nameof(FiscalPeriodType.ThreeMonths), PeriodStart = new DateOnly(2026, 6, 22), PeriodEnd = new DateOnly(2026, 9, 22),
            Value = pe, Unit = "Ratio", ObservedAt = Now, LastSynchronizedAt = Now
        });
    }

    internal sealed class NoQuotes : IMarketQuoteResolver
    {
        public Task<BatchMarketQuoteResult> ResolveAsync(IReadOnlyCollection<SymbolCode> symbols, CancellationToken cancellationToken) =>
            Task.FromResult(new BatchMarketQuoteResult([], symbols));
    }

    internal sealed class NoFeedback : IMissingAnswerFeedbackCollector
    {
        public Task CollectAsync(MissingAnswerFeedbackRequest request, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class SnapshotReader : ITechnicalScreenReader
    {
        private readonly List<TechnicalScreenSnapshot> snapshots = [];

        public void Add(long code, DateOnly date, double rsi)
        {
            var group = new GroupRating(0.1, RatingLabel.Positive, 20, 26, 2, 4, 14, true);
            var rating = new TechnicalRating(date, TechnicalTimeframe.Daily, PriceBasis.Close, group, group, group,
                [new VoteResult(RsiCondition.VoteName, RatingVoteGroup.Oscillator, VoteSignal.Neutral, rsi, VoteState.Ok)]);
            snapshots.Add(new TechnicalScreenSnapshot(code, date, TechnicalTimeframe.Daily, true, 0,
                new TechnicalSnapshotPayload(rating, null!, [], new Dictionary<string, double?>(), [])));
        }

        public Task<IReadOnlyList<DateOnly>> ListDatesAsync(TechnicalTimeframe timeframe, int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DateOnly>>(snapshots.Where(s => s.Timeframe == timeframe).Select(s => s.TradingDate)
                .Distinct().OrderDescending().Take(take).ToList());

        public Task<IReadOnlyList<TechnicalScreenSnapshot>> ListSnapshotsAsync(
            TechnicalTimeframe timeframe, IReadOnlyCollection<DateOnly> dates, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TechnicalScreenSnapshot>>(
                snapshots.Where(s => s.Timeframe == timeframe && dates.Contains(s.TradingDate)).ToList());

        public Task<IReadOnlyList<TechnicalSignal>> ListSignalsAsync(
            IReadOnlyCollection<string> signalTypes, DateOnly since, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TechnicalSignal>>([]);

        public Task<IReadOnlyDictionary<long, TechnicalInstrumentRef>> NamesAsync(
            IReadOnlyCollection<long> insCodes, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<long, TechnicalInstrumentRef>>(new Dictionary<long, TechnicalInstrumentRef>());
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    internal sealed class FakeReader(IReadOnlyList<DateOnly> days) : IMarketDataReader
    {
        private readonly DateOnly[] calendar = days.Order().ToArray();

        public IReadOnlyList<MarketInstrument> Instruments { get; init; } = [];
        public IReadOnlyList<DailyBar> Bars { get; init; } = [];
        public IReadOnlyList<PriceAdjustmentMark> Adjustments { get; init; } = [];
        public IReadOnlyList<AdjustmentFactorMark> Factors { get; init; } = [];

        public Task<IReadOnlyList<DateOnly>> GetTradingDaysAsync(DateOnly onOrBefore, int count, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DateOnly>>(calendar.Where(day => day <= onOrBefore).OrderDescending().Take(count).ToList());

        public Task<IReadOnlyList<DateOnly>> GetTradingDaysBetweenAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DateOnly>>(calendar.Where(day => day >= from && day <= to).ToList());

        public Task<IReadOnlyList<MarketInstrument>> GetInstrumentsAsync(CancellationToken cancellationToken) => Task.FromResult(Instruments);

        public Task<IReadOnlyList<DailyBar>> GetBarsAsync(DateOnly from, DateOnly to, IReadOnlyCollection<Guid>? instrumentIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DailyBar>>(Bars.Where(bar => bar.Date >= from && bar.Date <= to &&
                (instrumentIds is null || instrumentIds.Contains(bar.InstrumentId))).ToList());

        public Task<IReadOnlyList<DailyBar>> GetLatestBarsAsync(Guid instrumentId, DateOnly onOrBefore, int count, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DailyBar>>(Bars.Where(bar => bar.InstrumentId == instrumentId && bar.Date <= onOrBefore)
                .OrderByDescending(bar => bar.Date).Take(count).ToList());

        public Task<IReadOnlyList<AdjustmentFactorMark>> GetAdjustmentFactorsAsync(DateOnly from, DateOnly to, IReadOnlyCollection<long>? insCodes, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AdjustmentFactorMark>>(Factors.Where(mark => mark.Date >= from && mark.Date <= to &&
                (insCodes is null || insCodes.Contains(mark.InsCode))).ToList());

        public Task<IReadOnlyList<PriceAdjustmentMark>> GetAdjustmentsAsync(DateOnly from, DateOnly to, IReadOnlyCollection<Guid>? instrumentIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PriceAdjustmentMark>>(Adjustments.Where(mark => mark.EffectiveDate >= from && mark.EffectiveDate <= to &&
                (instrumentIds is null || instrumentIds.Contains(mark.InstrumentId))).ToList());

        public Task<IReadOnlyDictionary<Guid, DateOnly>> GetLastBarDatesAsync(IReadOnlyCollection<Guid> instrumentIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, DateOnly>>(Bars.Where(bar => instrumentIds.Contains(bar.InstrumentId))
                .GroupBy(bar => bar.InstrumentId).ToDictionary(group => group.Key, group => group.Max(bar => bar.Date)));

        public Task<IReadOnlyList<TechnicalValueMark>> GetTechnicalValuesAsync(IReadOnlyCollection<DateOnly> days, IReadOnlyCollection<long>? insCodes,
            IReadOnlyCollection<string> codes, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TechnicalValueMark>>([]);
    }
}
