using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Providers.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Change multi-sheet-import (BUG-110): the Tekpad workbook (three equity pages «سهام», «سهام1», «سهام2») through the real
/// path, and the rebuild of a report stored by the old reader, which kept the first page only. Expected values come from
/// the workbook itself (today's reader on the golden file), never from constants in application code.
/// </summary>
[Collection(FundPortfolioImport179PostgreSqlCollection.Name)]
public sealed class FundPortfolioMultiSheet110PostgreSqlTests(FundPortfolioImport179PostgreSqlFixture fixture)
{
    private const string FirstPage = "سهام";
    private static readonly string Golden = Path.Combine(AppContext.BaseDirectory, "Fixtures", "FundPortfolio", "tekpad-1405-08.xlsx");

    private sealed record Harness(FinancialProviderDbContext Db, FinancialIngestionDbContext Catalog, Guid Fund) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            await Catalog.DisposeAsync();
        }
    }

    [SkippableFact]
    public async Task Import_StoresEveryPage_AndAgainIsAlreadyImported()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var harness = await HarnessAsync(database);
        var workbook = Workbook();
        var reportId = await ImportAsync(harness);

        Assert.Equal(workbook.Lines.Count, await harness.Db.FundEquityPeriodActivities.CountAsync(row => row.ReportId == reportId));
        Assert.Equal(EndingValue(workbook), await StoredEndingValueAsync(harness.Db, reportId));
        var card = (await CardAsync(harness)).Card!;
        Assert.False(card.IsIncomplete);
        Assert.Equal(workbook.Lines.Count(line => line.Section == FundDisclosureSection.CommodityCertificates), card.CommodityCertificates!.Count);

        var (preview, confirm) = UseCases(harness);
        var previewed = await preview.ExecuteAsync(File.ReadAllBytes(Golden), "tekpad.xlsx", "", "admin", CancellationToken.None);
        var again = await confirm.ExecuteAsync(new FundImportConfirmRequest(previewed.Preview!.PreviewId, null,
            new FundImportNewFund(harness.Fund, null, []), [], false, "admin", "corr"), CancellationToken.None);
        Assert.Equal(FundImportOutcome.AlreadyImported, again.Outcome);
        Assert.Equal(workbook.Lines.Count, await harness.Db.FundEquityPeriodActivities.CountAsync());
    }

    [SkippableFact]
    public async Task Rebuild_OfAFirstPageOnlyReport_AddsTheOtherPagesAsANewRevision_Once()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var harness = await HarnessAsync(database);
        var workbook = Workbook();
        var oldId = await ImportAsync(harness);
        await StoreAsTheOldReaderDidAsync(harness.Db, oldId);
        var firstPageLines = workbook.Lines.Count(line => line.SheetName == FirstPage);
        var oldCard = (await CardAsync(harness)).Card!;

        var dryRun = await Rebuild(harness).ExecuteAsync(false, "admin", "corr", CancellationToken.None);

        var item = Assert.Single(dryRun.Items);
        Assert.Equal(RebuildStoredFundReportsUseCase.DryRunMode, dryRun.Mode);
        Assert.Equal((oldId, firstPageLines, workbook.Lines.Count), (item.ReportId, item.LinesBefore, item.LinesAfter));
        Assert.Equal(EndingValue(workbook), item.ValueAfter);
        Assert.Contains("سهام1", item.SheetsAdded);
        Assert.Contains("سهام2", item.SheetsAdded);
        Assert.Null(item.NewReportId);
        Assert.Equal(1, await harness.Db.FundPortfolioReports.CountAsync());

        var applied = await Rebuild(harness).ExecuteAsync(true, "admin", "corr", CancellationToken.None);
        harness.Db.ChangeTracker.Clear();

        var newId = Assert.Single(applied.Items).NewReportId!.Value;
        var reports = await harness.Db.FundPortfolioReports.AsNoTracking().OrderBy(row => row.SourceRevision).ToListAsync();
        Assert.Equal(2, reports.Count);
        Assert.Equal((oldId, false), (reports[0].Id, reports[0].IsActive));
        Assert.Equal((newId, true), (reports[1].Id, reports[1].IsActive));
        Assert.Equal(reports[0].FileSha256, reports[1].FileSha256);
        Assert.Equal(workbook.Lines.Count, await harness.Db.FundEquityPeriodActivities.CountAsync(row => row.ReportId == newId));
        Assert.Equal(EndingValue(workbook), await StoredEndingValueAsync(harness.Db, newId));

        var card = (await CardAsync(harness)).Card!;
        Assert.Equal(newId, card.ReportId);
        Assert.True(card.Purchases > oldCard.Purchases);
        Assert.Equal(workbook.Lines.Where(line => line.Section != FundDisclosureSection.CommodityCertificates).Sum(line => line.PurchaseCost ?? 0m),
            card.Purchases);
        Assert.True(card.Mix.CommodityCertificates > 0m);

        var again = await Rebuild(harness).ExecuteAsync(true, "admin", "corr", CancellationToken.None);
        Assert.Equal(0, again.ReportsChanged);
        Assert.Equal(2, await harness.Db.FundPortfolioReports.CountAsync());

        // The file stays imported: a new upload of it is not a second report.
        var (preview, confirm) = UseCases(harness);
        var previewed = await preview.ExecuteAsync(File.ReadAllBytes(Golden), "tekpad.xlsx", "", "admin", CancellationToken.None);
        var reimport = await confirm.ExecuteAsync(new FundImportConfirmRequest(previewed.Preview!.PreviewId, null,
            new FundImportNewFund(harness.Fund, null, []), [], false, "admin", "corr"), CancellationToken.None);
        Assert.Equal(FundImportOutcome.AlreadyImported, reimport.Outcome);
    }

    // ---- helpers ----

    private static FundMonthlyDisclosure Workbook() => new MonthlyDisclosureWorkbookReader().Read(File.ReadAllBytes(Golden), "tekpad.xlsx");

    private static decimal EndingValue(FundMonthlyDisclosure workbook) => workbook.Lines.Sum(line => line.EndingValue ?? 0m);

    private static Task<decimal> StoredEndingValueAsync(FinancialProviderDbContext db, Guid reportId) =>
        db.FundEquityPositionSnapshots.AsNoTracking().Where(row => row.ReportId == reportId && row.PositionState == FundPositionState.Ending)
            .SumAsync(row => row.MarketOrNetSaleValue ?? 0m);

    private static async Task<Harness> HarnessAsync(LocalPostgreSqlTestDatabase database)
    {
        var catalog = database.CreateContext();
        var fund = Guid.NewGuid();
        catalog.TradingInstruments.Add(new TradingInstrumentRow
        {
            Id = fund, ProviderName = "test", ExternalInstrumentId = Guid.NewGuid(), InstrumentCode = 1, InstrumentIsin = "IRTKTKPD0001",
            Symbol = "تکپاد", Name = "صندوق ارزش پرداز آریان", MarketCode = "NO", InstrumentKind = "Fund", IsActive = true
        });
        await catalog.SaveChangesAsync();
        return new Harness(database.CreateProviderContext(), catalog, fund);
    }

    private static (PreviewFundPortfolioImportUseCase Preview, ConfirmFundPortfolioImportUseCase Confirm) UseCases(Harness harness)
    {
        var store = new EfCoreFundPortfolioImportStore(harness.Db);
        var catalog = new EfCoreFundSecurityCatalog(harness.Catalog, new MemoryCache(new MemoryCacheOptions()));
        var reader = new MonthlyDisclosureWorkbookReader();
        return (new(reader, store, catalog, TimeProvider.System),
            new(reader, store, catalog, new MemoryCacheFundPortfolioChangeNotifier(new MemoryCache(new MemoryCacheOptions())), TimeProvider.System));
    }

    private static async Task<Guid> ImportAsync(Harness harness)
    {
        var (preview, confirm) = UseCases(harness);
        var previewed = await preview.ExecuteAsync(File.ReadAllBytes(Golden), "tekpad.xlsx", "", "admin", CancellationToken.None);
        var result = await confirm.ExecuteAsync(new FundImportConfirmRequest(previewed.Preview!.PreviewId, null,
            new FundImportNewFund(harness.Fund, null, ["تکپاد"]), [], false, "admin", "corr"), CancellationToken.None);
        Assert.Equal(FundImportOutcome.Imported, result.Outcome);
        harness.Db.ChangeTracker.Clear();
        return result.ReportId!.Value;
    }

    private static async Task<FundPortfolioCardResult> CardAsync(Harness harness)
    {
        harness.Db.ChangeTracker.Clear();
        var store = new EfCoreFundPortfolioImportStore(harness.Db);
        var funds = await store.GetFundsAsync(CancellationToken.None);
        return await new GetFundPortfolioCardUseCase(store, new EfCoreFundSecurityCatalog(harness.Catalog, new MemoryCache(new MemoryCacheOptions())))
            .ExecuteAsync(funds.Single().FundId, null, null, CancellationToken.None);
    }

    private static RebuildStoredFundReportsUseCase Rebuild(Harness harness)
    {
        harness.Db.ChangeTracker.Clear();
        var store = new EfCoreFundPortfolioImportStore(harness.Db);
        return new(store, store, store, new EfCoreFundSecurityCatalog(harness.Catalog, new MemoryCache(new MemoryCacheOptions())),
            new MonthlyDisclosureWorkbookReader(), new MemoryCacheFundPortfolioChangeNotifier(new MemoryCache(new MemoryCacheOptions())),
            TimeProvider.System);
    }

    /// <summary>What production holds today: only the lines of the first equity page («سهام») were stored.</summary>
    private static async Task StoreAsTheOldReaderDidAsync(FinancialProviderDbContext db, Guid reportId)
    {
        var otherSheets = await db.FundPortfolioReportSheets.Where(row => row.ReportId == reportId && row.OriginalSheetName != FirstPage)
            .Select(row => row.Id).ToListAsync();
        await db.FundEquityPositionSnapshots.Where(row => row.ReportId == reportId && otherSheets.Contains(row.SourceSheetId)).ExecuteDeleteAsync();
        await db.FundEquityPeriodActivities.Where(row => row.ReportId == reportId && otherSheets.Contains(row.SourceSheetId)).ExecuteDeleteAsync();
        db.ChangeTracker.Clear();
    }
}
