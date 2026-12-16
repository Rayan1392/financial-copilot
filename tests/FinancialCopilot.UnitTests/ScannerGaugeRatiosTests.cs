using FinancialCopilot.Application.FinancialData.GreenValueBuyers;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.Metrics;
using FinancialCopilot.Domain.Financial.Periods;
using FinancialCopilot.Domain.Financial.ValueObjects;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Scanner;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Change scanner-pe-from-gauges (2026-12-16): «P/E زیر ۸ و حجم دو برابر میانگین ۲۰ روز» came back empty because the
/// general scanner read P/E from derived metrics, which hold no P/E rows in production. P/E and P/S now come from the
/// stored valuation gauges, matched to the company by ISIN.
/// </summary>
public sealed class ScannerGaugeRatiosTests
{
    private static readonly DateOnly AsOf = new(2026, 12, 16);

    [Fact]
    public async Task PeCondition_ReadsTheGauge_ByIsin_AndShowsItInTheCell()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = await DbAsync(connection);
        Company(db, "EXT-A", "فولاد", 11);
        Company(db, "EXT-B", "فملی", 12);
        Company(db, "EXT-C", "شستا", 13);
        Company(db, "EXT-D", "زیان", 14);
        await db.SaveChangesAsync();
        var gauges = new Gauges(Gauge("IRO111", pe: 5.4m), Gauge("IRO112", pe: 12m), Gauge("IRO114", pe: -3m));

        var result = await Service(db, gauges).ExecuteAsync(new ScannerExecutionRequest(Plan(Pe(8m)), AsOf), CancellationToken.None);

        var row = Assert.Single(result.Rows);
        Assert.Equal("فولاد", row.SymbolCode);
        Assert.Equal(5.4m, row.Cells["PE_TTM"].Value);
    }

    [Fact]
    public async Task GaugeReplacesAStoredDerivedPe_AndNoReader_KeepsTheOldBehaviour()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = await DbAsync(connection);
        Company(db, "EXT-A", "فولاد", 11);
        db.DerivedMetrics.Add(new DerivedMetricRow
        {
            Id = Guid.NewGuid(), ExternalCompanyId = "EXT-A", MetricCode = "PE_TTM", MetricVersion = "v1",
            CalculationPolicyVersion = "PE_TTM_v1", PeriodType = nameof(FiscalPeriodType.ThreeMonths),
            PeriodStart = new DateOnly(2026, 6, 22), PeriodEnd = new DateOnly(2026, 9, 21), Value = 20m, Unit = "Ratio",
            ObservedAt = DateTimeOffset.UtcNow, LastSynchronizedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        var plan = Plan(Pe(8m));

        var withGauge = await Service(db, new Gauges(Gauge("IRO111", pe: 6m))).ExecuteAsync(new ScannerExecutionRequest(plan, AsOf), CancellationToken.None);
        var withoutReader = await Service(db, null).ExecuteAsync(new ScannerExecutionRequest(plan, AsOf), CancellationToken.None);

        Assert.Equal(6m, Assert.Single(withGauge.Rows).Cells["PE_TTM"].Value);
        Assert.Empty(withoutReader.Rows);
    }

    [Fact]
    public async Task PlanWithoutARatio_DoesNotReadTheGauges()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = await DbAsync(connection);
        Company(db, "EXT-A", "فولاد", 11);
        await db.SaveChangesAsync();
        var gauges = new Gauges(Gauge("IRO111", pe: 5m));
        var plan = Plan(new ScannerCondition(
            new ScannerMetricReference("سود خالص", new MetricCode("NET_PROFIT"), new MetricVersion("v1"), new CalculationPolicyVersion("v1"),
                FiscalPeriodType.ThreeMonths, null),
            ConditionOperator.GreaterThan, 0m, FilterOrigin.Explicit));

        await Service(db, gauges).ExecuteAsync(new ScannerExecutionRequest(plan, AsOf), CancellationToken.None);

        Assert.Equal(0, gauges.Reads);
    }

    private static ScannerCondition Pe(decimal below) => new(
        new ScannerMetricReference("P/E", new MetricCode("PE_TTM"), new MetricVersion("v1"), new CalculationPolicyVersion("PE_TTM_v1"),
            FiscalPeriodType.ThreeMonths, null),
        ConditionOperator.LessThan, below, FilterOrigin.Explicit);

    private static ScannerQueryPlan Plan(ScannerCondition condition) =>
        new(Guid.NewGuid(), "P/E زیر ۸", "fa", [condition], [], false, null, [], [], DateTimeOffset.UtcNow, "v1");

    private static EfCoreScannerExecutionService Service(FinancialIngestionDbContext db, IGreenValuationSourceReader? gauges) =>
        new(db, new ScannerResultColumnPolicy(), new NoQuotes(), new ScannerResultRanker(), TimeProvider.System,
            new FinancialMetricRegistry(PhaseOneFinancialSemanticCatalog.Definitions, []), new NoFeedback(), valuationGauges: gauges);

    private static async Task<FinancialIngestionDbContext> DbAsync(SqliteConnection connection)
    {
        var db = new FinancialIngestionDbContext(new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        return db;
    }

    private static void Company(FinancialIngestionDbContext db, string external, string symbol, long insCode)
    {
        var id = Guid.NewGuid();
        db.Companies.Add(new NormalizedCompanyRow { Id = id, ProviderName = "test", ExternalCompanyId = external, Name = symbol, Ticker = symbol });
        db.TradingInstruments.Add(new TradingInstrumentRow
        {
            Id = Guid.NewGuid(), ProviderName = "test", ExternalInstrumentId = Guid.NewGuid(), InstrumentCode = insCode,
            InstrumentIsin = "IRO1" + insCode, Symbol = symbol, Name = symbol, MarketCode = "NO", InstrumentKind = "Share",
            NormalizedCompanyId = id, IsActive = true
        });
    }

    private static GreenValuationSourceRow Gauge(string isin, decimal pe) =>
        new("x", isin, null, 1, pe, pe, null, null, null, null, DateTimeOffset.UtcNow);

    private sealed class Gauges(params GreenValuationSourceRow[] rows) : IGreenValuationSourceReader
    {
        public int Reads { get; private set; }

        public Task<GreenValuationSourceSet> ReadAsync(CancellationToken cancellationToken)
        {
            Reads++;
            return Task.FromResult(new GreenValuationSourceSet(rows, 0));
        }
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
}
