using FinancialCopilot.Application.FinancialData.Technical.Screen;
using FinancialCopilot.Application.DataTools;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Application.FinancialData.Technical.Engine;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.MarketFilters;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;
using FinancialCopilot.Domain.Financial.Metrics;
using FinancialCopilot.Domain.Financial.ValueObjects;
using FinancialCopilot.Infrastructure.DataTools;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Scanner;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 199 F1/F3 + Feature 204 phase 3 tasks 4–6: <c>ta.*</c> fields in Market Filter Expressions (lag only), their
/// snapshot reads, screen_market and the general scanner's expression conditions with explain-why.
/// </summary>
public sealed class TechnicalExpressionFields199Tests
{
    private static readonly DateOnly D0 = new(2026, 12, 14);
    private static readonly DateOnly D1 = new(2026, 12, 13);
    private static readonly DateOnly D2 = new(2026, 12, 10);
    private static readonly DateOnly[] Days = [D0, D1, D2];

    // ---- language ----

    [Fact]
    public void TechnicalField_Parses_WithLagOffsets()
    {
        var result = FilterExpression.Parse("ta.rsi14[1] < 30 and TA.RSI14 >= 30");

        Assert.True(result.Succeeded, result.Error?.Message);
        var expression = result.Expression!;
        Assert.Equal("ta.rsi14[1] < 30 and ta.rsi14 >= 30", expression.Normalized);
        Assert.Equal(2, expression.LookbackBars);
        Assert.Equal([0, 1], expression.TechnicalReads["TA_RSI14"].Order());
        Assert.Equal(["ta.rsi14[1]", "ta.rsi14"], expression.Operands.Select(FilterPrinter.Print));
    }

    [Fact]
    public void WeeklyField_MapsToTheWeeklyCode_AndDecimalsStillParse()
    {
        var weekly = FilterExpression.Parse("ta.rsi14_w > 50 and close > 1.5");

        Assert.True(weekly.Succeeded, weekly.Error?.Message);
        Assert.True(weekly.Expression!.TechnicalReads.ContainsKey("TA_RSI14_W"));
        Assert.Equal("ta.rsi14_w > 50 and close > 1.5", weekly.Expression.Normalized);
    }

    [Theory]
    [InlineData("avg(ta.rsi14, 5) > 50")]
    [InlineData("count(ta.rsi14 > 50, 3) == 3")]
    [InlineData("max(ta.rating_summary[1], 10) > 0")]
    public void TechnicalField_InsideAWindow_IsRefused(string text)
    {
        var result = FilterExpression.Parse(text);

        Assert.False(result.Succeeded);
        Assert.Equal("technical_window", result.Error!.Code);
    }

    [Fact]
    public void UnknownTechnicalField_IsRefused()
    {
        var result = FilterExpression.Parse("ta.macd > 0");

        Assert.False(result.Succeeded);
        Assert.Equal("unknown_field", result.Error!.Code);
    }

    [Fact]
    public void EveryRegistryCode_HasOneTechnicalFieldName()
    {
        Assert.Equal(TechnicalMetricCatalog.Entries.Count, FilterLanguage.TechnicalFields.Count);
        Assert.Equal("TA_SMA200_DISTANCE_PCT", FilterLanguage.TechnicalFields["ta.sma200_distance_pct"]);
        Assert.Equal("ta.rating_summary_w", FilterLanguage.NameOfTechnical("TA_RATING_SUMMARY_W"));
        var described = new DescribeFilterLanguageTool(new DataToolsOptions()).Execute();
        Assert.Contains("ta.rsi14", described.Fields.Keys);
        Assert.Contains("ta.rvol_w", described.Fields.Keys);
    }

    // ---- series ----

    [Fact]
    public void Series_DailyNeedsTheExactDay_WeeklyTakesTheNewestRecentOne()
    {
        var values = new Dictionary<string, SortedList<DateOnly, double>>
        {
            ["TA_RSI14"] = new() { [D0] = 35, [D2] = 25 },
            ["TA_RSI14_W"] = new() { [D2] = 61, [new DateOnly(2026, 11, 20)] = 70 }
        };
        var series = new TechnicalValueSeries(new AlignedBarSeries(Days, new Dictionary<DateOnly, DailyBar>()), Days, values);

        Assert.Equal(35, series.GetTechnical("TA_RSI14", 0));
        Assert.Null(series.GetTechnical("TA_RSI14", 1)); // no daily snapshot on D1
        Assert.Equal(25, series.GetTechnical("TA_RSI14", 2));
        Assert.Equal(61, series.GetTechnical("TA_RSI14_W", 0)); // newest weekly on or before D0
        Assert.Null(series.GetTechnical("TA_RSI14", 3));

        var stale = new TechnicalValueSeries(new AlignedBarSeries(Days, new Dictionary<DateOnly, DailyBar>()), Days,
            new Dictionary<string, SortedList<DateOnly, double>> { ["TA_RSI14_W"] = new() { [new DateOnly(2026, 11, 20)] = 70 } });
        Assert.Null(stale.GetTechnical("TA_RSI14_W", 0)); // 24 days old
    }

    [Fact]
    public void Evaluator_WithoutTechnicalValues_IsUnknownMissingData_NeverZero()
    {
        var expression = FilterExpression.Parse("ta.rsi14 < 30").Expression!;

        var outcome = FilterEvaluator.Evaluate(expression, new AlignedBarSeries(Days, new Dictionary<DateOnly, DailyBar>()));

        Assert.Equal(FilterMatch.Unknown, outcome.Match);
        Assert.Equal(FilterUnknownReasons.MissingData, outcome.UnknownReason);
    }

    // ---- screen_market ----

    [Fact]
    public async Task ScreenMarket_RsiCrossBack_MatchesWithExplain_AndReadsOnlyTheLagDays()
    {
        var (reader, a, _, _) = Market();

        var result = await new ScreenMarketTool(reader, Resolver(reader), new DataToolsOptions())
            .ExecuteAsync(new ScreenMarketRequest("ta.rsi14[1] < 30 and ta.rsi14 >= 30"), CancellationToken.None);

        Assert.Null(result.Error);
        var row = Assert.Single(result.Rows);
        Assert.Equal(a.Symbol, row.Symbol);
        Assert.Equal(25, row.Explain["ta.rsi14[1]"]);
        Assert.Equal(35, row.Explain["ta.rsi14"]);
        Assert.Equal(1, result.Excluded[FilterUnknownReasons.MissingData]); // ج has no snapshot
        Assert.Contains(ScreenMarketTool.TechnicalSource, result.DataSources);
        var request = Assert.Single(reader.TechnicalRequests);
        Assert.Equal([D1, D0], request.Days.Order());
        Assert.Equal(3, request.InsCodes!.Count);
    }

    [Fact]
    public async Task ScreenMarket_WithoutTechnicalFields_DoesNotReadSnapshots()
    {
        var (reader, _, _, _) = Market();

        var result = await new ScreenMarketTool(reader, Resolver(reader), new DataToolsOptions())
            .ExecuteAsync(new ScreenMarketRequest("close > 0"), CancellationToken.None);

        Assert.Null(result.Error);
        Assert.Empty(reader.TechnicalRequests);
        Assert.DoesNotContain(ScreenMarketTool.TechnicalSource, result.DataSources);
    }

    // ---- general scanner ----

    [Fact]
    public async Task Scanner_ExpressionCondition_MatchesThroughTheInstrument_WithExplainWhy_TwiceTheSame()
    {
        var (reader, a, b, c) = Market();
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new FinancialIngestionDbContext(
            new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        foreach (var instrument in new[] { a, b, c })
            Company(db, instrument);
        await db.SaveChangesAsync();

        var condition = ScannerExpressionConditions.Validate(new ScannerExpressionDraft("ta.rsi14[1] < 30 and ta.rsi14 >= 30")).Condition!;
        var plan = new ScannerQueryPlan(Guid.NewGuid(), "RSI از زیر ۳۰ برگشته", "fa", [], [], false, null, [], [],
            DateTimeOffset.UtcNow, "v1", ExpressionConditions: [condition]);
        var service = Scanner(db, new ScannerExpressionEvaluator(reader, Resolver(reader), new DataToolsOptions()));

        var first = await service.ExecuteAsync(new ScannerExecutionRequest(plan, D0), CancellationToken.None);
        var second = await service.ExecuteAsync(new ScannerExecutionRequest(plan, D0), CancellationToken.None);

        var row = Assert.Single(first.Rows);
        Assert.Equal(a.Symbol, row.SymbolCode);
        var explanation = Assert.Single(row.ExpressionExplanations!);
        Assert.Equal("ta.rsi14[1] < 30 and ta.rsi14 >= 30", explanation.Expression);
        Assert.Equal(D0, explanation.AsOf);
        Assert.Equal("adjusted", explanation.PriceBasis);
        Assert.Equal(35, explanation.Values["ta.rsi14"]);
        Assert.Equal(1, first.ExecutionFacts.ExcludedByReason![FilterUnknownReasons.MissingData]);
        Assert.Equal(first.Rows.Select(r => r.SymbolCode), second.Rows.Select(r => r.SymbolCode));
    }

    [Fact]
    public async Task Scanner_ExpressionCondition_WithoutAnEvaluator_MatchesNothing_AndSaysSo()
    {
        var (_, a, _, _) = Market();
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new FinancialIngestionDbContext(
            new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        Company(db, a);
        await db.SaveChangesAsync();
        var condition = ScannerExpressionConditions.Validate(new ScannerExpressionDraft("ta.rsi14 > 0")).Condition!;
        var plan = new ScannerQueryPlan(Guid.NewGuid(), "x", "fa", [], [], false, null, [], [], DateTimeOffset.UtcNow, "v1",
            ExpressionConditions: [condition]);

        var result = await Scanner(db, null).ExecuteAsync(new ScannerExecutionRequest(plan, D0), CancellationToken.None);

        Assert.Empty(result.Rows);
        Assert.Contains(result.MissingDataWarnings, warning => warning.Contains("not available", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Scanner_SymbolScope_KeepsOnlyTheWatchlist()
    {
        var (reader, a, b, c) = Market();
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new FinancialIngestionDbContext(
            new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        foreach (var instrument in new[] { a, b, c })
            Company(db, instrument);
        await db.SaveChangesAsync();
        var condition = ScannerExpressionConditions.Validate(new ScannerExpressionDraft("ta.rsi14 > 0")).Condition!;
        var plan = new ScannerQueryPlan(Guid.NewGuid(), "x", "fa", [], [], false, null, [], [], DateTimeOffset.UtcNow, "v1",
            ExpressionConditions: [condition]);
        var service = Scanner(db, new ScannerExpressionEvaluator(reader, Resolver(reader), new DataToolsOptions()));

        var all = await service.ExecuteAsync(new ScannerExecutionRequest(plan, D0), CancellationToken.None);
        var scoped = await service.ExecuteAsync(
            new ScannerExecutionRequest(plan, D0, Universe: new ScannerUniverseScope(Symbols: ["ب", " الف "])), CancellationToken.None);
        var scopedB = await service.ExecuteAsync(
            new ScannerExecutionRequest(plan, D0, Universe: new ScannerUniverseScope(Symbols: ["ب"])), CancellationToken.None);

        Assert.Equal(2, all.Rows.Count);
        Assert.Equal(2, scoped.Rows.Count);
        Assert.Equal(b.Symbol, Assert.Single(scopedB.Rows).SymbolCode);
        Assert.Equal(1, scopedB.ExecutionFacts.TotalSymbolsEvaluated);
    }

    // ---- F2: crossing conditions ----

    [Theory]
    [InlineData("SMA50_X_SMA999", 1)]
    [InlineData("SMA50_X_SMA200", 0)]
    [InlineData("SMA50_X_SMA200", 21)]
    public void SignalCondition_Invalid_AsksInPersian(string type, int within)
    {
        var validation = ScannerSignalConditions.Validate(new ScannerSignalDraft(type, CrossDirection.Up, WithinBars: within));

        Assert.False(validation.Succeeded);
        Assert.NotNull(validation.Clarification);
    }

    [Fact]
    public void SignalCondition_Valid_IsNormalized()
    {
        var validation = ScannerSignalConditions.Validate(new ScannerSignalDraft("sma50_x_sma200", CrossDirection.Up, WithinBars: 5));

        Assert.Equal("SMA50_X_SMA200", validation.Condition!.SignalType);
        Assert.Equal(5, validation.Condition.WithinBars);
    }

    [Fact]
    public async Task Scanner_SignalCondition_MatchesEligibleRecentCrossings_WithExplainWhy()
    {
        var (_, a, b, c) = Market();
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new FinancialIngestionDbContext(
            new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        foreach (var instrument in new[] { a, b, c })
            Company(db, instrument);
        await db.SaveChangesAsync();
        var screenReader = new ScreenReader();
        foreach (var day in Days)
        {
            screenReader.Snapshot(11, day, eligible: true);
            screenReader.Snapshot(12, day, eligible: true);
            screenReader.Snapshot(13, day, eligible: false);
        }

        screenReader.Signals.Add(Golden(11, D1, confirmed: true));
        screenReader.Signals.Add(Golden(12, D2, confirmed: true)); // 3 market dates back: outside a 2-bar window
        screenReader.Signals.Add(Golden(13, D0, confirmed: false)); // ineligible
        var condition = ScannerSignalConditions.Validate(new ScannerSignalDraft("SMA50_X_SMA200", CrossDirection.Up, WithinBars: 2)).Condition!;
        var plan = new ScannerQueryPlan(Guid.NewGuid(), "تقاطع طلایی", "fa", [], [], false, null, [], [], DateTimeOffset.UtcNow, "v1",
            SignalConditions: [condition]);
        var service = new EfCoreScannerExecutionService(db, new ScannerResultColumnPolicy(), new NoQuotes(), new ScannerResultRanker(),
            TimeProvider.System, new FinancialMetricRegistry(PhaseOneFinancialSemanticCatalog.Definitions, []), new NoFeedback(),
            signalEvaluator: new ScannerSignalEvaluator(new TechnicalScreenQuery(screenReader)));

        var result = await service.ExecuteAsync(new ScannerExecutionRequest(plan, D0), CancellationToken.None);

        var row = Assert.Single(result.Rows);
        Assert.Equal(a.Symbol, row.SymbolCode);
        var line = Assert.Single(row.SignalExplanations!);
        Assert.Contains("تقاطع طلایی", line, StringComparison.Ordinal);
        Assert.Contains("تأییدشده", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TechnicalScreen_StillOrdersAndCountsTheSame_AfterTheMatchSplit()
    {
        var screenReader = new ScreenReader();
        foreach (var day in Days)
        {
            screenReader.Snapshot(11, day, eligible: true);
            screenReader.Snapshot(12, day, eligible: true);
            screenReader.Snapshot(13, day, eligible: false);
        }

        screenReader.Signals.Add(Golden(11, D1, confirmed: true));
        screenReader.Signals.Add(Golden(12, D0, confirmed: false));
        screenReader.Signals.Add(Golden(13, D0, confirmed: false));

        var result = await new TechnicalScreenQuery(screenReader).ExecuteAsync(
            new TechnicalScreenRequest([new MaCrossCondition(TechnicalTimeframe.Daily, "SMA50_X_SMA200", CrossDirection.Up, 3)]),
            CancellationToken.None);

        Assert.Equal(TechnicalScreenStatus.Ready, result.Status);
        Assert.Equal(["ب", "الف"], result.Rows.Select(row => row.Symbol)); // youngest crossing first
        Assert.Equal(1, result.Ineligible);
    }

    private static TechnicalSignal Golden(long insCode, DateOnly on, bool confirmed) =>
        new(insCode, TechnicalTimeframe.Daily, PriceBasis.Close, "SMA50_X_SMA200", CrossDirection.Up, on, confirmed ? on : null, false, 1.2);

    // ---- EF reader ----

    [Fact]
    public async Task EfReader_ReadsCurrentEligibleSnapshots_DailyExact_WeeklyNewestOnOrBefore()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new FinancialIngestionDbContext(
            new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        Snapshot(db, 11, D0, "Daily", rsi: 22);
        Snapshot(db, 11, D0, "Daily", rsi: 99, superseded: true);
        Snapshot(db, 12, D0, "Daily", rsi: 10, eligible: false);
        Snapshot(db, 11, D1, "Weekly", rsi: 60);
        Snapshot(db, 11, new DateOnly(2026, 12, 6), "Weekly", rsi: 70);
        Snapshot(db, 11, D1, "Daily", rsi: 23); // not an asked day
        await db.SaveChangesAsync();
        var reader = new EfMarketDataReader(db, new MarketCalendarCache(TimeProvider.System), new DataToolsOptions(),
            new DataToolsReadSettings("test"), TimeProvider.System);

        var marks = await reader.GetTechnicalValuesAsync([D0], null, ["TA_RSI14", "TA_RSI14_W"], CancellationToken.None);

        Assert.Equal(
            [new TechnicalValueMark(11, "TA_RSI14", D0, 22), new TechnicalValueMark(11, "TA_RSI14_W", D1, 60)],
            marks.OrderBy(mark => mark.Code, StringComparer.Ordinal));
    }

    // ---- fixtures ----

    private static (FakeReader Reader, MarketInstrument A, MarketInstrument B, MarketInstrument C) Market()
    {
        var a = new MarketInstrument(Guid.NewGuid(), 11, "IRO1AAAA0001", "الف", "الف نام", "TSE", "A", true, false);
        var b = new MarketInstrument(Guid.NewGuid(), 12, "IRO1BBBB0001", "ب", "ب نام", "TSE", "A", true, false);
        var c = new MarketInstrument(Guid.NewGuid(), 13, "IRO1CCCC0001", "ج", "ج نام", "TSE", "A", true, false);
        var instruments = new[] { a, b, c };
        var reader = new FakeReader(Days)
        {
            Instruments = instruments,
            Bars = instruments.SelectMany(i => Days.Select(day => new DailyBar(i.Id, day, 100, 100, 100, 100, 101, 99, 1_000, 1e9m, 5))).ToList(),
            Factors = instruments.SelectMany(i => Days.Select(day => new AdjustmentFactorMark(i.InsCode, day, 1m))).ToList(),
            Technical =
            [
                new TechnicalValueMark(11, "TA_RSI14", D1, 25), new TechnicalValueMark(11, "TA_RSI14", D0, 35),
                new TechnicalValueMark(12, "TA_RSI14", D1, 40), new TechnicalValueMark(12, "TA_RSI14", D0, 45)
            ]
        };
        return (reader, a, b, c);
    }

    private static MarketAsOfResolver Resolver(IMarketDataReader reader) =>
        new(reader, new FixedTime(new DateTimeOffset(2026, 12, 15, 4, 30, 0, TimeSpan.Zero)));

    private static EfCoreScannerExecutionService Scanner(FinancialIngestionDbContext db, ScannerExpressionEvaluator? evaluator) =>
        new(db, new ScannerResultColumnPolicy(), new NoQuotes(), new ScannerResultRanker(), TimeProvider.System,
            new FinancialMetricRegistry(PhaseOneFinancialSemanticCatalog.Definitions, []), new NoFeedback(),
            expressionEvaluator: evaluator);

    private static void Company(FinancialIngestionDbContext db, MarketInstrument instrument)
    {
        var id = Guid.NewGuid();
        db.Companies.Add(new NormalizedCompanyRow
        {
            Id = id, ProviderName = "test", ExternalCompanyId = "EXT-" + instrument.InsCode, Name = instrument.Name, Ticker = instrument.Symbol
        });
        db.TradingInstruments.Add(new TradingInstrumentRow
        {
            Id = instrument.Id, ProviderName = "test", ExternalInstrumentId = Guid.NewGuid(), InstrumentCode = instrument.InsCode,
            InstrumentIsin = instrument.Isin, Symbol = instrument.Symbol, Name = instrument.Name, MarketCode = "NO",
            InstrumentKind = "Share", NormalizedCompanyId = id, IsActive = true
        });
    }

    private static void Snapshot(FinancialIngestionDbContext db, long insCode, DateOnly date, string timeframe, double rsi,
        bool eligible = true, bool superseded = false)
    {
        var group = new GroupRating(0.2, RatingLabel.Positive, 20, 26, 2, 4, 14, true);
        var rating = new TechnicalRating(date, Enum.Parse<TechnicalTimeframe>(timeframe), PriceBasis.Close, group, group, group,
            [new VoteResult(RsiCondition.VoteName, RatingVoteGroup.Oscillator, VoteSignal.Neutral, rsi, VoteState.Ok)]);
        db.TechnicalDailySnapshots.Add(new TechnicalDailySnapshotRow
        {
            Id = Guid.NewGuid(), InsCode = insCode, TradingDate = date, Timeframe = timeframe, Basis = "Close",
            AlgorithmVersion = "199.1.0", DataVersion = "v2", Generation = superseded ? 1 : 2, Bars = 300, Eligible = eligible,
            PayloadJson = new TechnicalSnapshotPayload(rating, null!, [], new Dictionary<string, double?>(), []).ToJson(),
            CreatedAt = DateTimeOffset.UtcNow, SupersededAt = superseded ? DateTimeOffset.UtcNow : null
        });
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class NoQuotes : IMarketQuoteResolver
    {
        public Task<BatchMarketQuoteResult> ResolveAsync(IReadOnlyCollection<SymbolCode> symbols, CancellationToken cancellationToken) =>
            Task.FromResult(new BatchMarketQuoteResult([], symbols));
    }

    private sealed class NoFeedback : IMissingAnswerFeedbackCollector
    {
        public Task CollectAsync(MissingAnswerFeedbackRequest request, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class ScreenReader : ITechnicalScreenReader
    {
        private readonly List<TechnicalScreenSnapshot> snapshots = [];

        public List<TechnicalSignal> Signals { get; } = [];

        public void Snapshot(long insCode, DateOnly date, bool eligible)
        {
            var group = new GroupRating(0.2, RatingLabel.Positive, 20, 26, 2, 4, 14, true);
            var rating = new TechnicalRating(date, TechnicalTimeframe.Daily, PriceBasis.Close, group, group, group, []);
            snapshots.Add(new TechnicalScreenSnapshot(insCode, date, TechnicalTimeframe.Daily, eligible, 0,
                new TechnicalSnapshotPayload(rating, null!, [], new Dictionary<string, double?>(), [])));
        }

        public Task<IReadOnlyList<DateOnly>> ListDatesAsync(TechnicalTimeframe timeframe, int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DateOnly>>(snapshots.Where(s => s.Timeframe == timeframe).Select(s => s.TradingDate)
                .Distinct().OrderDescending().Take(take).ToList());

        public Task<IReadOnlyList<TechnicalScreenSnapshot>> ListSnapshotsAsync(
            TechnicalTimeframe timeframe, IReadOnlyCollection<DateOnly> dates, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TechnicalScreenSnapshot>>(snapshots.Where(s => s.Timeframe == timeframe && dates.Contains(s.TradingDate)).ToList());

        public Task<IReadOnlyList<TechnicalSignal>> ListSignalsAsync(
            IReadOnlyCollection<string> signalTypes, DateOnly since, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TechnicalSignal>>(Signals.Where(s => signalTypes.Contains(s.SignalType) && s.OccurredOn >= since).ToList());

        public Task<IReadOnlyDictionary<long, FinancialCopilot.Application.FinancialData.Technical.Overview.TechnicalInstrumentRef>> NamesAsync(
            IReadOnlyCollection<long> insCodes, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<long, FinancialCopilot.Application.FinancialData.Technical.Overview.TechnicalInstrumentRef>>(
                new Dictionary<long, FinancialCopilot.Application.FinancialData.Technical.Overview.TechnicalInstrumentRef>
                {
                    [11] = new(11, "الف", "الف نام"), [12] = new(12, "ب", "ب نام"), [13] = new(13, "ج", "ج نام")
                });
    }

    private sealed class FakeReader(IReadOnlyList<DateOnly> days) : IMarketDataReader
    {
        private readonly DateOnly[] calendar = days.Order().ToArray();

        public IReadOnlyList<MarketInstrument> Instruments { get; init; } = [];
        public IReadOnlyList<DailyBar> Bars { get; init; } = [];
        public IReadOnlyList<AdjustmentFactorMark> Factors { get; init; } = [];
        public IReadOnlyList<TechnicalValueMark> Technical { get; init; } = [];
        public List<(IReadOnlyCollection<DateOnly> Days, IReadOnlyCollection<long>? InsCodes)> TechnicalRequests { get; } = [];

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
            Task.FromResult<IReadOnlyList<PriceAdjustmentMark>>([]);

        public Task<IReadOnlyDictionary<Guid, DateOnly>> GetLastBarDatesAsync(IReadOnlyCollection<Guid> instrumentIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, DateOnly>>(new Dictionary<Guid, DateOnly>());

        public Task<IReadOnlyList<TechnicalValueMark>> GetTechnicalValuesAsync(IReadOnlyCollection<DateOnly> days, IReadOnlyCollection<long>? insCodes,
            IReadOnlyCollection<string> codes, CancellationToken cancellationToken)
        {
            TechnicalRequests.Add((days, insCodes));
            return Task.FromResult<IReadOnlyList<TechnicalValueMark>>(Technical.Where(mark => days.Contains(mark.Date) && codes.Contains(mark.Code) &&
                (insCodes is null || insCodes.Contains(mark.InsCode))).ToList());
        }
    }
}
