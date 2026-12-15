using FinancialCopilot.Application.FinancialData.Technical.Overview;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Application.FinancialData.Technical.Engine;
using FinancialCopilot.Application.FinancialData.Technical.Screen;
using FinancialCopilot.Application.Scanner;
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

/// <summary>Feature 199 slices F1 (TA_* metric registry) and F4 (technical metric source of the general scanner).</summary>
public sealed class TechnicalScannerMetrics199Tests
{
    private static readonly DateOnly D0 = new(2026, 12, 14);
    private static readonly DateOnly D1 = new(2026, 12, 13);

    // ---- F1: registry ----

    [Fact]
    public void Catalog_HasUniqueCodes_ADailyAndWeeklyEntryPerField_AndNoDependencies()
    {
        var codes = TechnicalMetricCatalog.Entries.Select(entry => entry.Code).ToList();
        Assert.Equal(codes.Count, codes.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(codes, code => Assert.StartsWith(TechnicalMetricCatalog.Prefix, code));
        foreach (var field in Enum.GetValues<TechnicalMetricCatalog.Field>())
        {
            Assert.Single(TechnicalMetricCatalog.Entries, entry => entry.Field == field && !entry.Weekly);
            Assert.Single(TechnicalMetricCatalog.Entries, entry => entry.Field == field && entry.Weekly);
        }

        var registry = new FinancialMetricRegistry(PhaseOneFinancialSemanticCatalog.Definitions, []);
        var definition = registry.ResolveDefinition(new MetricCode("TA_RSI14"), D0);
        Assert.Equal(MetricCategory.Technical, definition.Category);
        Assert.Empty(definition.Dependencies);
        Assert.Equal([FiscalPeriodType.LatestTradingDay], definition.SupportedPeriodTypes);
    }

    [Theory]
    [InlineData("آر اس آی", "fa-IR", "TA_RSI14")]
    [InlineData("rsi", "en-US", "TA_RSI14")]
    [InlineData("آر اس آی هفتگی", "fa-IR", "TA_RSI14_W")]
    [InlineData("فاصله از میانگین ۲۰۰", "fa-IR", "TA_SMA200_DISTANCE_PCT")]
    [InlineData("حجم نسبی", "fa-IR", "TA_RVOL")]
    public void Aliases_ResolveToTheTechnicalCode(string alias, string language, string code)
    {
        var resolver = new MetricAliasResolver(new FinancialMetricRegistry(PhaseOneFinancialSemanticCatalog.Definitions, []));
        var result = resolver.ResolveAlias(alias, language, new MetricResolutionContext(), D0);
        Assert.Equal(MetricResolutionStatus.Resolved, result.Status);
        Assert.Equal(code, Assert.Single(result.Candidates).Code.Value);
    }

    // ---- F4: source ----

    [Fact]
    public async Task Source_ReadsTheNewestDate_SkipsIneligibleAndNeedlelessGauges()
    {
        var reader = new Reader();
        reader.Add(1, D1, rsi: 10, summary: 0.9);
        reader.Add(1, D0, rsi: 25.5, summary: 0.6);
        reader.Add(2, D0, rsi: 20, summary: 0.6, eligible: false);
        reader.Add(3, D0, rsi: 40, summary: 0.6, needle: false);

        var reading = await new TechnicalMetricSource(reader).ReadAsync(["TA_RSI14", "TA_RATING_SUMMARY", "NET_PROFIT"], CancellationToken.None);

        Assert.Equal(D0, reading.AsOf[TechnicalTimeframe.Daily]);
        Assert.DoesNotContain(reading.Values, value => value.InsCode == 2);
        Assert.Contains(reading.Values, value => value is { InsCode: 1, Code: "TA_RSI14", Value: 25.5m, TradingDate: var date } && date == D0);
        Assert.Contains(reading.Values, value => value is { InsCode: 1, Code: "TA_RATING_SUMMARY", Value: 0.6m });
        Assert.Contains(reading.Values, value => value is { InsCode: 3, Code: "TA_RSI14" });
        Assert.DoesNotContain(reading.Values, value => value is { InsCode: 3, Code: "TA_RATING_SUMMARY" });
        Assert.DoesNotContain(reading.Values, value => value.Code == "NET_PROFIT");
    }

    // ---- F4: general scanner ----

    [Fact]
    public async Task Scanner_FiltersOnATechnicalMetric_FromSnapshots_JoinedThroughTheInstrument()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new FinancialIngestionDbContext(
            new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var low = Company(db, "EXT-LOW", "فولاد", insCode: 11);
        var high = Company(db, "EXT-HIGH", "فملی", insCode: 12);
        Company(db, "EXT-NONE", "شستا", insCode: 13);
        await db.SaveChangesAsync();
        var reader = new Reader();
        reader.Add(11, D0, rsi: 22);
        reader.Add(12, D0, rsi: 55);

        var registry = new FinancialMetricRegistry(PhaseOneFinancialSemanticCatalog.Definitions, []);
        var service = new EfCoreScannerExecutionService(
            db, new ScannerResultColumnPolicy(), new NoQuotes(), new ScannerResultRanker(), TimeProvider.System, registry,
            new NoFeedback(), technicalMetrics: new TechnicalMetricSource(reader));
        var plan = new ScannerQueryPlan(Guid.NewGuid(), "RSI زیر 30", "fa",
            [new ScannerCondition(
                new ScannerMetricReference("RSI", new MetricCode("TA_RSI14"), new MetricVersion("v1"), new CalculationPolicyVersion("v1"),
                    FiscalPeriodType.LatestTradingDay, null),
                ConditionOperator.LessThan, 30m, FilterOrigin.Explicit)],
            [], false, null, [], [], DateTimeOffset.UtcNow, "v1");

        var result = await service.ExecuteAsync(new ScannerExecutionRequest(plan, D0), CancellationToken.None);

        Assert.Null(result.Issue);
        var row = Assert.Single(result.Rows);
        Assert.Equal("فولاد", row.SymbolCode);
        Assert.NotEqual(low, high);
    }

    private static Guid Company(FinancialIngestionDbContext db, string external, string symbol, long insCode)
    {
        var id = Guid.NewGuid();
        db.Companies.Add(new NormalizedCompanyRow { Id = id, ProviderName = "test", ExternalCompanyId = external, Name = symbol, Ticker = symbol });
        db.TradingInstruments.Add(new TradingInstrumentRow
        {
            Id = Guid.NewGuid(), ProviderName = "test", ExternalInstrumentId = Guid.NewGuid(), InstrumentCode = insCode,
            InstrumentIsin = "IRO1" + insCode, Symbol = symbol, Name = symbol, MarketCode = "NO", InstrumentKind = "Share",
            NormalizedCompanyId = id, IsActive = true
        });
        return id;
    }

    private sealed class NoQuotes : IMarketQuoteResolver
    {
        public Task<BatchMarketQuoteResult> ResolveAsync(IReadOnlyCollection<SymbolCode> symbols, CancellationToken cancellationToken) =>
            Task.FromResult(new BatchMarketQuoteResult([], symbols));
    }

    private sealed class NoFeedback : IMissingAnswerFeedbackCollector
    {
        public Task CollectAsync(MissingAnswerFeedbackRequest request, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class Reader : ITechnicalScreenReader
    {
        private readonly List<TechnicalScreenSnapshot> _snapshots = [];

        public void Add(long code, DateOnly date, double? rsi = null, double? summary = null, bool eligible = true, bool needle = true)
        {
            var group = new GroupRating(summary, summary is null ? null : RatingLabel.Positive, 20, 26, 2, 4, 14, needle);
            List<VoteResult> votes = [];
            if (rsi is { } value)
                votes.Add(new VoteResult(RsiCondition.VoteName, RatingVoteGroup.Oscillator, VoteSignal.Neutral, value, VoteState.Ok));
            var rating = new TechnicalRating(date, TechnicalTimeframe.Daily, PriceBasis.Close, group, group, group, votes);
            _snapshots.Add(new TechnicalScreenSnapshot(code, date, TechnicalTimeframe.Daily, eligible, 0,
                new TechnicalSnapshotPayload(rating, null!, [], new Dictionary<string, double?>(), [])));
        }

        public Task<IReadOnlyList<DateOnly>> ListDatesAsync(TechnicalTimeframe timeframe, int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DateOnly>>(_snapshots.Where(s => s.Timeframe == timeframe).Select(s => s.TradingDate)
                .Distinct().OrderDescending().Take(take).ToList());

        public Task<IReadOnlyList<TechnicalScreenSnapshot>> ListSnapshotsAsync(
            TechnicalTimeframe timeframe, IReadOnlyCollection<DateOnly> dates, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TechnicalScreenSnapshot>>(
                _snapshots.Where(s => s.Timeframe == timeframe && dates.Contains(s.TradingDate)).ToList());

        public Task<IReadOnlyList<TechnicalSignal>> ListSignalsAsync(
            IReadOnlyCollection<string> signalTypes, DateOnly since, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TechnicalSignal>>([]);

        public Task<IReadOnlyDictionary<long, TechnicalInstrumentRef>> NamesAsync(
            IReadOnlyCollection<long> insCodes, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<long, TechnicalInstrumentRef>>(new Dictionary<long, TechnicalInstrumentRef>());
    }
}
