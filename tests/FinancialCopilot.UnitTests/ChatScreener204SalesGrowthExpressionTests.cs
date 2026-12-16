using System.Text.Json;
using FinancialCopilot.Application.AI.ModelProviders;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.DataTools;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.MarketFilters;
using FinancialCopilot.Domain.Financial.Metrics;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Scanner;
using Microsoft.EntityFrameworkCore;
using Phase3 = FinancialCopilot.UnitTests.DataTools204Phase3AcceptanceTests;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 204 change sales-growth-with-expression: monthly sales growth ANDed with a market expression.</summary>
public sealed class ChatScreener204SalesGrowthExpressionTests
{
    private static readonly DateOnly AsOf = new(2026, 12, 9);
    private static readonly Guid TenantId = Guid.Parse("9a1b2c3d-4e5f-6789-abcd-ef0123456789");
    private const string Question = "سهم‌هایی با رشد فروش ماهانه بالای ۵۰ درصد که امروز مثبت بسته‌اند";
    private const string SalesOnly = "سهم‌هایی با رشد فروش ماهانه بالای ۵۰ درصد";

    [Fact]
    public async Task AC1_SwitchOff_SalesGrowthPlanIsUnchanged_AndNoModelCall()
    {
        var model = new ScriptedModel(Json("close_pct > 0"));
        var result = await Parse(Parser(model, enabled: false), Question);

        Assert.True(result.Succeeded, result.FailureReason);
        Assert.NotNull(result.Plan.SalesGrowth);
        Assert.Null(result.Plan.ExpressionConditions);
        Assert.Empty(model.Requests);
    }

    [Fact]
    public async Task AC2_SwitchOn_PlanCarriesSalesGrowthAndTheExpression()
    {
        var model = new ScriptedModel(Json("close_pct > 0"));
        var result = await Parse(Parser(model, enabled: true), Question);

        Assert.True(result.Succeeded, result.FailureReason);
        Assert.NotNull(result.Plan.SalesGrowth);
        var condition = Assert.Single(result.Plan.ExpressionConditions!);
        Assert.Equal(FilterExpression.Parse("close_pct > 0", FilterLanguageLimits.Default).Expression!.Normalized, condition.Expression);
        Assert.Single(model.Requests);
        Assert.True(MarketScreenTextComposer.Applies(result.Plan));
    }

    [Fact]
    public async Task AC3_SwitchOn_SalesGrowthWithoutAMarketWord_MakesNoModelCall()
    {
        var model = new ScriptedModel(Json("close_pct > 0"));
        var result = await Parse(Parser(model, enabled: true), SalesOnly);

        Assert.NotNull(result.Plan.SalesGrowth);
        Assert.Null(result.Plan.ExpressionConditions);
        Assert.Empty(model.Requests);
    }

    [Fact]
    public async Task AC4_InvalidExpression_IsRepairedOnce_ThenAPersianClarification()
    {
        var model = new ScriptedModel(Json("price > 0"));
        var result = await Parse(Parser(model, enabled: true), Question);

        Assert.Equal(2, model.Requests.Count);
        Assert.True(result.Plan.ClarificationRequired);
        Assert.Single(result.Plan.ClarificationItems);
        Assert.Null(result.Plan.ExpressionConditions);
    }

    [Fact]
    public async Task ModelProposingNoExpression_LeavesTheSalesGrowthPlan()
    {
        var model = new ScriptedModel(Json(null));
        var result = await Parse(Parser(model, enabled: true), Question);

        Assert.True(result.Succeeded);
        Assert.False(result.Plan.ClarificationRequired);
        Assert.Null(result.Plan.ExpressionConditions);
    }

    [Fact]
    public async Task AC2_Executor_ListsOnlySharesMeetingBothConditions_WithTheExpressionValues()
    {
        var days = Phase3.TradingDays(5);
        var both = Phase3.Share(41, "هردو");
        var salesOnly = Phase3.Share(42, "فروش");
        var marketOnly = Phase3.Share(43, "بازار");
        var instruments = new[] { both, salesOnly, marketOnly };
        var bars = days.SelectMany(day => new[]
        {
            new DailyBar(both.Id, day, 103, 103, 100, 100, 104, 99, 1_000, 1e9m, 10),
            new DailyBar(salesOnly.Id, day, 98, 98, 100, 100, 101, 97, 1_000, 1e9m, 10),
            new DailyBar(marketOnly.Id, day, 103, 103, 100, 100, 104, 99, 1_000, 1e9m, 10)
        }).ToList();
        var reader = new Phase3.FakeReader(days) { Instruments = instruments, Bars = bars };

        await using var db = new FinancialIngestionDbContext(new DbContextOptionsBuilder<FinancialIngestionDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        Company(db, both, currentSales: 200m);
        Company(db, salesOnly, currentSales: 200m);
        Company(db, marketOnly, currentSales: 110m);
        await db.SaveChangesAsync();

        var parsed = await Parse(Parser(new ScriptedModel(Json("close_pct > 0")), enabled: true), Question);
        var expression = parsed.Plan.ExpressionConditions!.Single() with { AsOf = AsOf, PriceBasis = PriceAdjustmentBasis.Raw };
        var plan = parsed.Plan with { ExpressionConditions = [expression] };
        var service = new EfCoreScannerExecutionService(
            db, new ScannerResultColumnPolicy(), new Phase3.NoQuotes(), new ScannerResultRanker(), TimeProvider.System,
            new FinancialMetricRegistry(PhaseOneFinancialSemanticCatalog.Definitions, []), new Phase3.NoFeedback(),
            expressionEvaluator: Phase3.Evaluator(reader));

        var result = await service.ExecuteAsync(new ScannerExecutionRequest(plan, AsOf), CancellationToken.None);

        var row = Assert.Single(result.Rows);
        Assert.Equal("هردو", row.SymbolCode);
        Assert.NotNull(row.SalesGrowthMetadata);
        var explanation = Assert.Single(row.ExpressionExplanations!);
        Assert.Equal(3.0, explanation.Values["close_pct"]!.Value, 6);
        Assert.Equal(1, result.ExecutionFacts.MatchingSymbolCount);
    }

    [Fact]
    public async Task AC5_CombinedAnswer_IsChargedThreeCredits_AndAnEmptyListNothing()
    {
        var parsed = await Parse(Parser(new ScriptedModel(Json("close_pct > 0")), enabled: true), Question);
        ScannerTableRow[] one = [new("هردو", null, new Dictionary<string, ScannerTableCell>(), 1, [])];
        ScannerTableResult Table(ScannerTableRow[] rows) =>
            new(parsed.Plan.PlanId, [], rows, new ScannerExecutionFacts(DateTimeOffset.UtcNow, TimeSpan.Zero, 3, rows.Length, false), []);

        var status = MarketScreenBillingPolicy.StatusFor(new SemanticScannerPayload(parsed.Plan, Table(one)));

        Assert.Equal(MarketScreenBillingPolicy.CombinedAnsweredStatus, status);
        Assert.Equal(3m, MarketScreenBillingPolicy.FixedCredits(status));
        Assert.Null(MarketScreenBillingPolicy.StatusFor(new SemanticScannerPayload(parsed.Plan, Table([]))));
    }

    // ---- fixtures ----

    private static void Company(FinancialIngestionDbContext db, MarketInstrument instrument, decimal currentSales)
    {
        var id = Guid.NewGuid();
        var external = "EXT-" + instrument.InsCode;
        db.Companies.Add(new NormalizedCompanyRow
        {
            Id = id, ProviderName = "test", ExternalCompanyId = external, Name = instrument.Name, Ticker = instrument.Symbol,
            CompanySymbol = instrument.Symbol, LastSynchronizedAt = DateTimeOffset.UtcNow
        });
        db.NoavaranEligibleCompanies.Add(new NoavaranEligibleCompanyRow
        {
            Id = id, ExternalCompanyId = external, CompanySymbol = instrument.Symbol, Name = instrument.Name, ProviderName = "test"
        });
        db.TradingInstruments.Add(new TradingInstrumentRow
        {
            Id = instrument.Id, ProviderName = "test", ExternalInstrumentId = Guid.NewGuid(), InstrumentCode = instrument.InsCode,
            InstrumentIsin = instrument.Isin, Symbol = instrument.Symbol, Name = instrument.Name, MarketCode = "NO",
            InstrumentKind = "Share", NormalizedCompanyId = id, IsActive = true
        });
        foreach (var (year, sales) in new[] { (2026, currentSales), (2025, 100m) })
        {
            db.CompanyMonthlyActivityTrendSnapshots.Add(new CompanyMonthlyActivityTrendSnapshotRow
            {
                Id = Guid.NewGuid(), ExternalCompanyId = external, CompanySymbol = instrument.Symbol, CompanyName = instrument.Name,
                ReportYear = year, ReportMonth = 9, CalendarYear = year, CalendarMonth = 9, MonthlySalesAmount = sales,
                SourceProviderName = "test", SourceReportId = $"{external}-{year}09", CalculatedAtUtc = DateTimeOffset.UtcNow,
                IsComparablePreviousYearAvailable = true, IsAverage12MonthComplete = true, DataCompletenessScore = 1m
            });
        }
    }

    private static LlmScannerQueryParser Parser(ScriptedModel model, bool enabled) =>
        new(model,
            new MetricAliasResolver(new FinancialMetricRegistry(PhaseOneFinancialSemanticCatalog.Definitions, [])),
            new ScannerQueryPlanValidator(),
            TimeProvider.System,
            screenerOptions: new ChatScreenerOptions { ExpressionsEnabled = enabled },
            dataToolsOptions: new DataToolsOptions());

    private static Task<ScannerParseResult> Parse(LlmScannerQueryParser parser, string query) =>
        parser.ParseAsync(new ScannerParseRequest(query, "fa", "corr", TenantId, AsOf), CancellationToken.None);

    private static string Json(string? expression) =>
        JsonSerializer.Serialize(new
        {
            detectedLanguage = "fa",
            conditions = Array.Empty<object>(),
            requestedColumns = Array.Empty<string>(),
            clarificationRequired = false,
            clarificationMessage = (string?)null,
            marketExpression = expression is null ? null : new { expression, universe = (string?)null, asOf = (string?)null, priceBasis = (string?)null }
        });

    private sealed class ScriptedModel(params string[] outputs) : IAiModelExecutionService
    {
        public List<AiModelRequest> Requests { get; } = [];

        public Task<AiModelResult> ExecuteAsync(AiModelSelectionRequest selection, AiModelRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            var json = outputs[Math.Min(Requests.Count - 1, outputs.Length - 1)];
            return Task.FromResult(new AiModelResult(null, json, [],
                new AiExecutionUsageFacts(request.CorrelationId, "Stub", "stub", AiExecutionStatus.Completed, TimeSpan.Zero, AttemptNumber: 0)));
        }
    }
}
