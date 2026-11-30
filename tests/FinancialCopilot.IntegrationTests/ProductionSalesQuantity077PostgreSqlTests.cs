using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData.ProductionSales;
using FinancialCopilot.Infrastructure.Financial.Ingestion;
using FinancialCopilot.Infrastructure.Financial.Ingestion.NadpcoApi;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;

namespace FinancialCopilot.IntegrationTests;

/// <summary>Change 077 «production-sales-quantity-chart», task 2.2: the stored rows the answer is computed from.</summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class ProductionSalesQuantity077PostgreSqlTests(PostgreSqlIntegrationFixture fixture)
{
    private const string Company = "077-company";
    private const string Provider = NadpcoApiCompanyNormalizer.NadpcoApiProviderName;

    [SkippableFact]
    public async Task ReadsOnlyTheAcceptedSingleMonthProductReportsOfTheCompanyAndTheWindow()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        Add(db, 1405, 7, "ProductSales", 0, production: 20m);
        Add(db, 1405, 6, "ProductSales", null, production: 10m);
        Add(db, 1404, 1, "ProductSales", 0, production: 5m);
        // None of these may be read.
        Add(db, 1405, 7, "ProductSales", 1, production: 900m);
        Add(db, 1405, 7, "ProductSales", 0, production: 901m, accepted: false);
        Add(db, 1405, 8, "ProductSales", 0, production: 902m, accepted: false);
        Add(db, 1405, 7, "ProductSales", 0, production: 903m, company: "077-other");
        Add(db, 1405, 7, "ProductSales", 0, production: 904m, provider: "CyclicalWavesApi");
        Add(db, 1405, 5, "ServiceSales", null, production: 905m);
        Add(db, 1403, 7, "ProductSales", 0, production: 906m);
        // The product report wins over the service report of the same month.
        Add(db, 1405, 6, "ServiceSales", null, production: 907m);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var source = await Reader(db).ReadAsync("بکابل", default);

        Assert.NotNull(source);
        Assert.Equal(("بکابل", Company), (source.CompanySymbol, source.ExternalCompanyId));
        Assert.Equal(new JalaliPeriod(1405, 7), source.LatestPeriod);
        Assert.Equal([5m, 10m, 20m], source.Rows.OrderBy(row => row.ProductionQuantity).Select(row => row.ProductionQuantity!.Value));
        Assert.Equal(new ProductionSalesRow(new(1405, 7), "P", "تن", 20m, 2m, 3m), source.Rows.Single(row => row.Period.Month == 7));
        Assert.Empty(db.ChangeTracker.Entries());
    }

    [SkippableFact]
    public async Task AServiceCompanyHasNoLatestPeriod_AndAnUnresolvedSymbolHasNoSource()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        Add(db, 1405, 7, "ServiceSales", null, production: null);
        await db.SaveChangesAsync();

        var service = await Reader(db).ReadAsync("بکابل", default);
        Assert.NotNull(service);
        Assert.Null(service.LatestPeriod);
        Assert.True(service.HasServiceReports);
        Assert.Null(await Reader(db, CompanyResolutionStatus.Ambiguous).ReadAsync("بکابل", default));
    }

    private static EfCoreProductionSalesQuantityReader Reader(
        FinancialIngestionDbContext db, CompanyResolutionStatus status = CompanyResolutionStatus.Resolved) =>
        new(new Resolver(status), db);

    private static void Add(
        FinancialIngestionDbContext db, int year, byte month, string type, int? output, decimal? production,
        bool accepted = true, string company = Company, string provider = Provider)
    {
        var (start, end) = JalaliDateResolver.ResolveMonth(year, month);
        var id = Guid.NewGuid();
        db.MonthlyReports.Add(new NormalizedMonthlyReportRow
        {
            Id = id, ProviderName = provider, ExternalCompanyId = company, ExternalReportId = id.ToString("N"),
            PeriodStart = start, PeriodEnd = end, SourcePayloadChecksum = id.ToString("N"), LastSynchronizedAt = DateTimeOffset.UtcNow,
            LogicalReportKey = id.ToString("N"), RevisionFingerprint = id.ToString("N"), IsAccepted = accepted,
            RevisionStatus = accepted ? "Accepted" : "RejectedOlder", ReportType = type, OutputType = output
        });
        db.MonthlyReportLineItems.Add(new NormalizedMonthlyReportLineItemRow
        {
            Id = Guid.NewGuid(), MonthlyReportId = id, SourceRowFingerprint = id.ToString("N"), ProductCode = "P", Title = "محصول",
            Unit = "تن", ProductionQuantity = production, SalesQuantity = 2m, SalesAmount = 3m
        });
    }

    private sealed class Resolver(CompanyResolutionStatus status) : ICanonicalMonthlyCompanyResolver
    {
        public Task<CompanyResolutionOutcome> ResolveAsync(string symbol, CancellationToken cancellationToken) =>
            Task.FromResult(new CompanyResolutionOutcome(status, status == CompanyResolutionStatus.Resolved
                ? new ResolvedCompany(Guid.NewGuid(), Company, "بکابل", null, null, null, null)
                : null));
    }
}
