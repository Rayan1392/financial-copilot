using FinancialCopilot.Application.FinancialData.Ime;
using FinancialCopilot.Domain.Financial.Ime;
using FinancialCopilot.Infrastructure.Financial.Ime;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 205 Slice A against a migrated PostgreSQL database: every store and admin query the «بورس کالا» page uses.
/// v1.106.0 returned 500 on the producer list and the coverage tab because two queries could not be translated by
/// EF Core for PostgreSQL (SQLite unit tests never ran them).
/// </summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class Ime205AdminQueriesPostgreSqlTests(PostgreSqlIntegrationFixture fixture)
{
    private static readonly DateOnly Day = new(2026, 12, 13); // 1405/09/22
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    /// <summary>
    /// The real day for 1405/09/22 (physical), and real export rows moved to that day (export); an empty day for any
    /// other range.
    /// </summary>
    private sealed class FixtureSource : IImeTradeSource
    {
        public Task<ImeFetchResult> FetchAsync(ImeMarket market, ImeDateRange range, CancellationToken cancellationToken)
        {
            if (market == ImeMarket.Export)
            {
                var exportRaw = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Ime", "export-1405-08-04-sample.json"));
                var (exportRows, exportError) = ImeTradeHttpSource.ParseExport(exportRaw);
                var moved = range.Contains(Day) ? exportRows!.Select(row => row with { Date = ImeShamsiDate.Format(Day) }).ToList() : [];
                return Task.FromResult(new ImeFetchResult(true, 1, 200, TimeSpan.Zero, exportRaw, moved, exportError));
            }

            var raw = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Ime", "day-1405-09-22-sample.json"));
            var (rows, error) = ImeTradeHttpSource.Parse(raw);
            return Task.FromResult(new ImeFetchResult(true, 1, 200, TimeSpan.Zero, raw, range.Contains(Day) ? rows : [], error));
        }
    }

    [SkippableFact]
    public async Task Import_list_detail_mapping_coverage_and_backfill_run_on_postgresql()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var time = new FixedTime(Now);
        var companyId = Guid.NewGuid();
        db.Companies.Add(new NormalizedCompanyRow
        {
            Id = companyId, ProviderName = "NoavaranAmin", ExternalCompanyId = "1001", Name = "پتروشیمی شازند",
            CompanySymbol = "شاراک", TseSymbol = "شاراک", LogicalVendor = "NoavaranAmin", SourceMode = "Api", LastSynchronizedAt = Now
        });
        await db.SaveChangesAsync();

        var store = new EfCoreImeTradeStore(db);
        var producers = new EfCoreImeProducerRepository(db);
        var directory = new EfCoreImeCompanyDirectory(db);
        var backfillStore = new EfCoreImeBackfillStore(db);
        var projector = new EfCoreImeMonthlySalesProjector(db, time);
        var importer = new ImportImeTradesUseCase(new FixtureSource(), store, producers, projector, time);
        var queries = new EfCoreImeAdminQueries(db, directory, backfillStore, time);
        var administration = new ImeProducerAdministration(producers, store, directory, projector, time);

        var import = await importer.ExecuteAsync(new ImeDateRange(Day, Day), ImeImportKind.Admin, "admin", CancellationToken.None);
        Assert.Equal(ImeImportStatus.Succeeded, import.Status);
        Assert.Equal(13, import.Counts.RowsInserted);

        var list = await queries.ListProducersAsync(new ImeProducerFilter(null, null, 1, 50), CancellationToken.None);
        Assert.Equal(8, list.Total);
        Assert.Equal("EHS", list.Items[0].Code); // largest sold value of the day
        Assert.All(list.Items.Where(item => item.Code is "AGHP"), item => Assert.Equal(0, item.TradesLast90Days));
        var filtered = await queries.ListProducersAsync(new ImeProducerFilter(ImeProducerStatus.Unmapped, "shpc", 1, 50), CancellationToken.None);
        var shazand = Assert.Single(filtered.Items);

        // Bulk confirmation: the one producer whose name matches exactly one company row is offered and mapped.
        var suggestions = await queries.BulkSuggestionsAsync(200, CancellationToken.None);
        var offered = Assert.Single(suggestions);
        Assert.Equal(shazand.Id, offered.Producer.Id);
        Assert.Equal(companyId, offered.Company.CompanyId);
        var bulk = await administration.MapManyAsync([(shazand.Id, companyId), (Guid.NewGuid(), companyId)], "admin", CancellationToken.None);
        Assert.Equal(ImeAdminOutcome.Done, bulk[0].Result.Outcome);
        Assert.Equal(3, bulk[0].Result.ReResolvedTrades);
        Assert.Equal(ImeAdminOutcome.NotFound, bulk[1].Result.Outcome);
        Assert.Empty(await queries.BulkSuggestionsAsync(200, CancellationToken.None));
        var detail = await queries.GetProducerAsync(shazand.Id, CancellationToken.None);
        Assert.NotNull(detail);
        Assert.Equal(ImeProducerStatus.Mapped, detail.Producer.Status);
        Assert.Equal(3, detail.Products.Count);
        Assert.NotEmpty(await directory.SearchAsync("شاراک", 30, CancellationToken.None));

        var coverage = await queries.CoverageAsync(140001, CancellationToken.None);
        Assert.Equal(13, coverage.TotalTrades);
        Assert.Equal(1, coverage.MappedProducers);
        var day = Assert.Single(coverage.LastDays);
        Assert.True(day.MappedValueThousandRial > 0 && day.MappedValueThousandRial < day.SoldValueThousandRial);
        Assert.NotNull(await queries.GetRequestAsync(import.RequestId, CancellationToken.None));

        // Export rows: stored beside the physical ones, valued in thousand rial, kept out of the physical day table.
        var export = await importer.ExecuteAsync(ImeMarket.Export, new ImeDateRange(Day, Day), ImeImportKind.Admin, "admin", CancellationToken.None);
        Assert.Equal(4, export.Counts.RowsInserted);
        var withExport = await queries.ListProducersAsync(new ImeProducerFilter(null, null, 1, 50), CancellationToken.None);
        Assert.Equal(12, withExport.Total);
        Assert.Equal(774410000m, withExport.Items.Single(item => item.Code == "CJOV").SoldValueLast90DaysThousandRial);
        var coverageWithExport = await queries.CoverageAsync(140001, CancellationToken.None);
        Assert.Equal(17, coverageWithExport.TotalTrades);
        Assert.Equal(day.SoldValueThousandRial, Assert.Single(coverageWithExport.LastDays).SoldValueThousandRial);
        Assert.Contains(coverageWithExport.RecentRequests, request => request.Market == ImeMarket.Export);
        Assert.NotEmpty(await store.RequestsOfDayAsync(ImeMarket.Export, ImeImportKind.Admin, Day.AddDays(1), CancellationToken.None));

        // Slice B on PostgreSQL: aggregate written by the mapping, rebuild, preview list and detail translate.
        Assert.True(await db.ImeCompanyMonthlySales.AnyAsync(row => row.CompanyId == companyId));
        var projectorMonths = await projector.RebuildAllAsync(CancellationToken.None);
        Assert.Equal(1, projectorMonths);
        var previewQuery = new ImeSalesPreviewQuery(new EfCoreImeSalesPreviewReader(db), new ImeSalesPreviewThresholds(), time);
        var month = ImeShamsiDate.YearMonthOf(Day);
        var page = await previewQuery.ListAsync(month, CancellationToken.None);
        var previewRow = Assert.Single(page.Rows);
        Assert.Equal(companyId, previewRow.Company.CompanyId);
        Assert.True(previewRow.SpotValue + previewRow.ForwardValue > 0);
        Assert.Equal(ImeEstimateBlock.TooFewElapsedTradingDays, previewRow.Preview.Block);
        var previewDetail = await previewQuery.GetAsync(companyId, month, CancellationToken.None);
        Assert.NotNull(previewDetail);
        Assert.NotEmpty(previewDetail.History);

        Assert.Equal(ImeAdminOutcome.Done, (await administration.DisableMappingAsync(shazand.Id, "admin", CancellationToken.None)).Outcome);
        var backfill = new ImeBackfillService(backfillStore, importer, new ImeBackfillSettings(140508, 3, TimeSpan.Zero, []), time);
        Assert.Equal(ImeBackfillStartOutcome.Started, (await backfill.StartAsync(null, "admin", CancellationToken.None)).Outcome);
        Assert.Equal(ImeBackfillStep.Progressed, await backfill.StepAsync(CancellationToken.None));
        Assert.NotEmpty(await backfillStore.ListRunsAsync(10, CancellationToken.None));
        while (await backfill.StepAsync(CancellationToken.None) != ImeBackfillStep.Finished) { }
        Assert.Equal(ImeBackfillStartOutcome.Started, (await backfill.StartAsync(ImeMarket.Export, null, "admin", CancellationToken.None)).Outcome);
        Assert.Equal(ImeBackfillStep.Progressed, await backfill.StepAsync(CancellationToken.None));
        Assert.Single(await backfillStore.MonthsAsync(ImeMarket.Export, 140508, 140508, CancellationToken.None));
        Assert.Single(await backfillStore.MonthsAsync(ImeMarket.Physical, 140508, 140508, CancellationToken.None));
        Assert.NotEmpty(await store.RequestsOfDayAsync(ImeMarket.Physical, ImeImportKind.Admin, Day.AddDays(1), CancellationToken.None));
        await store.PurgeRawBodiesAsync(Now.AddDays(1), 500, Now, CancellationToken.None);
    }
}
