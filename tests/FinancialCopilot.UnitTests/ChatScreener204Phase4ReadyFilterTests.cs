using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.FinancialData.ProfessionalScanners;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.ProfessionalScanners;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.ProfessionalScanners;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 204 phase 4 task 10 (OQ-553): five ready filters written as Market Filter Expressions.</summary>
public sealed class ChatScreener204Phase4ReadyFilterTests
{
    [Fact]
    public void Every_ready_filter_expression_validates()
    {
        Assert.Equal(5, MarketExpressionReadyFilters.Definitions.Count);
        foreach (var definition in MarketExpressionReadyFilters.Definitions)
        {
            var condition = MarketExpressionReadyFilters.Condition(definition.Code);
            Assert.False(string.IsNullOrWhiteSpace(condition.Expression));
            Assert.Equal(ProfessionalFilterExecutionKind.MarketExpression, definition.ExecutionKind);
        }
    }

    [Fact]
    public void Ready_filters_are_listed_only_when_the_switch_is_on()
    {
        var off = new GovernedProfessionalFilterCatalog();
        var on = new GovernedProfessionalFilterCatalog(marketExpressionFiltersEnabled: true);

        Assert.DoesNotContain(off.List(new(PageSize: 100)).Items, item => item.Code.StartsWith("MX_", StringComparison.Ordinal));
        Assert.Equal(5, on.List(new(PageSize: 100)).Items.Count(item => item.ExecutionKind == ProfessionalFilterExecutionKind.MarketExpression));
        Assert.Equal("MX_SUSPICIOUS_VOLUME", on.ResolveAlias("حجم دو برابر میانگین").Definition?.Code);
        Assert.Equal("MX_20D_HIGH_BREAKOUT", on.ResolveAlias("شکست سقف ۲۰ روزه").Definition?.Code);
    }

    [Fact]
    public void Ready_filters_live_beside_the_technical_filters_without_clashes()
    {
        var both = new GovernedProfessionalFilterCatalog(technicalFiltersEnabled: true, marketExpressionFiltersEnabled: true);
        var items = both.List(new(PageSize: 100)).Items;

        Assert.Equal(items.Count, items.Select(item => item.Code).Distinct().Count());
        // «حجم مشکوک» keeps resolving to the 094 insight filter, not to the expression rule.
        Assert.Equal("VOLUME_ANOMALY", both.ResolveAlias("حجم مشکوک").Definition?.Code);
        var aliases = items.SelectMany(item => item.PersianAliases.Append(item.TitleFa)).ToArray();
        Assert.Equal(aliases.Length, aliases.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public async Task Execution_runs_the_expression_on_the_end_date_and_keeps_the_values()
    {
        var now = DateTimeOffset.Parse("2026-12-16T10:00:00Z");
        await using var db = new FinancialIngestionDbContext(new DbContextOptionsBuilder<FinancialIngestionDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var scanner = new ExpressionScanner();
        var service = new ProfessionalScannerUseCases(new GovernedProfessionalFilterCatalog(marketExpressionFiltersEnabled: true),
            new NoSavedFilters(), new Unlimited(), scanner, new NoBilling(), db, new FixedTime(now),
            NullLogger<ProfessionalScannerUseCases>.Instance);
        var actor = new CurrentActor(ActorType.User, Guid.NewGuid(), Guid.NewGuid(), AuthenticationMode.WebAppUser);
        var day = new DateOnly(2026, 12, 15);

        var result = await service.ExecuteAsync(new ProfessionalExecuteCommand(actor, "MX_SUSPICIOUS_VOLUME", null, null,
            day, day, new ProfessionalScannerScope(), 1, 20, "mx"), CancellationToken.None);

        var condition = Assert.Single(scanner.Seen!.Plan.ExpressionConditions!);
        Assert.Equal(MarketExpressionReadyFilters.Condition("MX_SUSPICIOUS_VOLUME").Expression, condition.Expression);
        Assert.Equal(day, condition.AsOf);
        Assert.Equal(ProfessionalExecutionStatus.Complete, result.Status);
        var row = Assert.Single(result.Rows);
        Assert.Equal("فولاد", row.Symbol);
        Assert.Contains(row.MatchedValues, value => value.Code == "volume" && value.Value == 3_000_000m);
        Assert.DoesNotContain(row.MatchedValues, value => value.Code == "missing");
        Assert.Contains(result.DatasetMessages, message => message.Contains("no_adjusted_bars 4"));
    }

    private sealed class ExpressionScanner : IScannerExecutionService
    {
        public ScannerExecutionRequest? Seen { get; private set; }

        public Task<ScannerTableResult> ExecuteAsync(ScannerExecutionRequest request, CancellationToken cancellationToken)
        {
            Seen = request;
            var asOf = request.Plan.ExpressionConditions!.Single().AsOf!.Value;
            var explanation = new ScannerExpressionExplanation(request.Plan.ExpressionConditions!.Single().Expression, asOf,
                "adjusted", new Dictionary<string, double?> { ["volume"] = 3_000_000, ["value"] = 6e9, ["missing"] = null });
            ScannerTableRow[] rows = [new("فولاد", "فولاد مبارکه", new Dictionary<string, ScannerTableCell>(), 1, [],
                ExternalCompanyId: "46348559193224090", ExpressionExplanations: [explanation])];
            return Task.FromResult(new ScannerTableResult(request.Plan.PlanId, [], rows,
                new ScannerExecutionFacts(DateTimeOffset.UtcNow, TimeSpan.Zero, 700, 1, false, 1, 20, 1,
                    ExcludedByReason: new Dictionary<string, int> { ["no_adjusted_bars"] = 4, ["missing_data"] = 0 }), []));
        }
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    { public override DateTimeOffset GetUtcNow() => now; }

    private sealed class Unlimited : IProfessionalScannerEntitlementPolicy
    {
        public Task<ProfessionalAccessMode> ValidateExecuteAsync(CurrentActor actor, CancellationToken cancellationToken) =>
            Task.FromResult(ProfessionalAccessMode.Unlimited);
        public Task ValidateSaveAsync(CurrentActor actor, int currentSavedCount, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class NoBilling : IBillingFacadeHook
    {
        public Task<BillingReservationHandle?> TryReserveAsync(BillingReservationRequest request, CancellationToken cancellationToken) => Task.FromResult<BillingReservationHandle?>(null);
        public Task<UsageAccountingResult?> FinalizeAsync(BillingReservationHandle handle, BillingFinalizationRequest request, CancellationToken cancellationToken) => Task.FromResult<UsageAccountingResult?>(null);
        public Task ReleaseAsync(BillingReservationHandle handle, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class NoSavedFilters : ISavedFilterRepository
    {
        public Task<IReadOnlyCollection<SavedFilter>> ListAsync(SavedFilterActor actor, int page, int pageSize, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyCollection<SavedFilter>>([]);
        public Task<int> CountAsync(SavedFilterActor actor, CancellationToken cancellationToken) => Task.FromResult(0);
        public Task<SavedFilter?> FindAsync(SavedFilterActor actor, Guid id, bool includeRemoved, CancellationToken cancellationToken) => Task.FromResult<SavedFilter?>(null);
        public Task SaveAsync(SavedFilter value, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
