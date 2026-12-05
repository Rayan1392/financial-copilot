using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Providers.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Change portfolio-accuracy (BUG-107): the official «پرتو ابتکار هدف» workbook (month ending 1405/08/30) through the real
/// path — reader, identity rules, PostgreSQL store, card, text — and the reprocess of stored reports.
/// </summary>
[Collection(FundPortfolioImport179PostgreSqlCollection.Name)]
public sealed class FundPortfolioAccuracy107PostgreSqlTests(FundPortfolioImport179PostgreSqlFixture fixture)
{
    private const decimal BillionToman = 10_000_000_000m;
    private static readonly string Golden = Path.Combine(AppContext.BaseDirectory, "Fixtures", "FundPortfolio", "ebtekar-1405-08.xlsx");

    private sealed record Harness(FinancialProviderDbContext Db, FinancialIngestionDbContext Catalog, Guid Fund, Guid Shgl, Guid Shglh, Guid Kariz) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            await Catalog.DisposeAsync();
        }
    }

    [SkippableFact]
    public async Task GoldenReport_ThroughTheRealPath_MatchesTheWorkbook()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var harness = await HarnessAsync(database);
        var reportId = await ImportAsync(harness);

        var card = (await CardAsync(harness)).Card!;

        // The rights line never takes the share; the share keeps only its own line.
        var share = card.Holdings.Single(item => item.Symbol == "شگل");
        Assert.Equal((9_121_483m, 9_121_483m, 0m), (share.BeginningQuantity, share.EndingQuantity, share.SaleAmount));
        var rights = card.Holdings.Single(item => item.Symbol == "شگلح");
        Assert.Equal((57_000_000m, 47_878_517m), (rights.BeginningQuantity, rights.EndingQuantity));
        Assert.Equal(10.96m, Math.Round(rights.SaleAmount / BillionToman, 2));
        // Capital increase, round trips, transfer, concentration, totals.
        var pouya = card.Holdings.Single(item => item.Name == "پويا");
        Assert.Equal((52_871m, nameof(FundPositionChangeCause.CorporateAction)), (pouya.CapitalIncreaseQuantity, pouya.Cause));
        Assert.Equal((5, 9.484m, 9.643m), (card.ClosedWithinPeriod!.Count, Math.Round(card.ClosedWithinPeriod.Purchases / BillionToman, 3),
            Math.Round(card.ClosedWithinPeriod.Sales / BillionToman, 3)));
        Assert.Equal(nameof(FundPositionChangeCause.Transfer), card.Holdings.Single(item => item.Symbol == "کاریز").Cause);
        Assert.Equal((34, 64.26m), (card.InstrumentConcentration!.Count, Math.Round(card.InstrumentConcentration.TopTenWeight * 100m, 2)));
        Assert.Equal((33, 66.10m), (card.IssuerConcentration!.Count, Math.Round(card.IssuerConcentration.TopTenWeight * 100m, 2)));
        Assert.Equal((193.34m, 79.86m, 124.04m), (Math.Round(card.TotalAssets!.Value / BillionToman, 2),
            Math.Round(card.Purchases / BillionToman, 2), Math.Round(card.Sales / BillionToman, 2)));
        Assert.Equal((89.61m, 1.11m, 9.28m), (Math.Round(card.Mix.Equity * 100m, 2), Math.Round(card.Mix.Deposits * 100m, 2), Math.Round(card.Mix.Other * 100m, 2)));
        Assert.Empty(card.DataQuality!);

        // Stored rows: capital increase kept, every row reconciles, raw names as in the workbook.
        var stored = await harness.Db.FundEquityPeriodActivities.AsNoTracking().Where(row => row.ReportId == reportId).ToListAsync();
        Assert.Equal(46, stored.Count);
        Assert.All(stored, row => Assert.Equal(0m, row.QuantityReconciliationDifference));
        Assert.Equal(52_871m, stored.Single(row => row.RawSecurityName == "پويا").KnownCorporateActionAdjustment);
        Assert.Equal(FundEquitySecurityType.PreemptiveRight, stored.Single(row => row.RawSecurityName == "گلتاش (تقدم)").SecurityType);
        Assert.Null(stored.Single(row => row.RawSecurityName.Contains("نمادقدیمی", StringComparison.Ordinal)).TradingInstrumentId);

        // The text says the same.
        var text = FundPortfolioTextComposer.Compose(card);
        Assert.Contains("۳۴ نماد در پایان ماه؛ وزن ده نماد اول ۶۴٫۳٪", text);
        Assert.Contains("رپویا — افزایش ۱۳۰۰ درصدی تعداد سهام ناشی از افزایش سرمایه؛ بدون خرید و فروش طی دوره", text);
    }

    [SkippableFact]
    public async Task Reprocess_CorrectsRowsStoredByTheOldRules_OnceAndAudited()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var harness = await HarnessAsync(database);
        var reportId = await ImportAsync(harness);
        await StoreAsTheOldRulesDidAsync(harness, reportId);
        var raw = await RawColumnsAsync(harness.Db, reportId);
        var mappings = await harness.Db.FundPortfolioGovernedMappings.CountAsync();

        var dryRun = await Reprocess(harness).ExecuteAsync(false, "admin", "corr", CancellationToken.None);

        Assert.Equal(ReprocessStoredFundReportsUseCase.DryRunMode, dryRun.Mode);
        Assert.Equal(3, dryRun.RowsChanged);
        Assert.Contains(dryRun.Changes, change => change.Name == "گلتاش (تقدم)" && change.Field == "instrument" && change.After == harness.Shglh.ToString("D"));
        Assert.Contains(dryRun.Changes, change => change.Name == "گلتاش (تقدم)" && change.Field == "kind");
        Assert.Contains(dryRun.Changes, change => change.Name == "پويا" && change.Field == "capitalIncrease" && change.After == "52871");
        Assert.Contains(dryRun.Changes, change => change.Name.Contains("نمادقدیمی", StringComparison.Ordinal) && change.Field == "instrument" && change.After is null);
        // Nothing written by the dry-run.
        Assert.Equal(harness.Shgl, await InstrumentOfAsync(harness.Db, reportId, "گلتاش (تقدم)"));
        Assert.Equal(0, await harness.Db.FundPortfolioOperationAudits.CountAsync(row => row.EventType == EfCoreFundPortfolioImportStore.ReprocessAuditEvent));

        var applied = await Reprocess(harness).ExecuteAsync(true, "admin", "corr", CancellationToken.None);
        harness.Db.ChangeTracker.Clear();

        Assert.Equal((1, 3), (applied.ReportsChanged, applied.RowsChanged));
        Assert.Equal(harness.Shglh, await InstrumentOfAsync(harness.Db, reportId, "گلتاش (تقدم)"));
        Assert.True(await harness.Db.FundEquityPositionSnapshots.Where(row => row.ReportId == reportId && row.RawSecurityName == "گلتاش (تقدم)")
            .AllAsync(row => row.TradingInstrumentId == harness.Shglh && row.SecurityType == FundEquitySecurityType.PreemptiveRight));
        Assert.Equal(1, await harness.Db.FundPortfolioOperationAudits.CountAsync(row => row.EventType == EfCoreFundPortfolioImportStore.ReprocessAuditEvent));
        Assert.Equal(raw, await RawColumnsAsync(harness.Db, reportId));
        Assert.Equal(mappings, await harness.Db.FundPortfolioGovernedMappings.CountAsync());
        var card = (await CardAsync(harness)).Card!;
        Assert.Equal((34, 33), (card.InstrumentConcentration!.Count, card.IssuerConcentration!.Count));
        Assert.Empty(card.DataQuality!);

        var again = await Reprocess(harness).ExecuteAsync(true, "admin", "corr", CancellationToken.None);
        Assert.Equal((0, 0), (again.ReportsChanged, again.RowsChanged));
        Assert.Equal(1, await harness.Db.FundPortfolioOperationAudits.CountAsync(row => row.EventType == EfCoreFundPortfolioImportStore.ReprocessAuditEvent));
    }

    [SkippableFact]
    public async Task ImportingTheSameFileAgain_DoesNotCountItTwice()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var harness = await HarnessAsync(database);
        await ImportAsync(harness);
        var (preview, confirm, _) = UseCases(harness);

        var previewed = await preview.ExecuteAsync(File.ReadAllBytes(Golden), "ebtekar.xlsx", "", "admin", CancellationToken.None);
        var again = await confirm.ExecuteAsync(new FundImportConfirmRequest(previewed.Preview!.PreviewId, null,
            new FundImportNewFund(harness.Fund, null, []), [], false, "admin", "corr"), CancellationToken.None);

        Assert.Equal(FundImportOutcome.AlreadyImported, again.Outcome);
        Assert.Equal(46, await harness.Db.FundEquityPeriodActivities.CountAsync());
        Assert.Equal(79.86m, Math.Round((await CardAsync(harness)).Card!.Purchases / BillionToman, 2));
    }

    // ---- helpers ----

    private static async Task<Harness> HarnessAsync(LocalPostgreSqlTestDatabase database)
    {
        var catalog = database.CreateContext();
        var code = 1L;
        Guid Add(string symbol, string name, string isin, string kind)
        {
            var id = Guid.NewGuid();
            catalog.TradingInstruments.Add(new TradingInstrumentRow
            {
                Id = id, ProviderName = "test", ExternalInstrumentId = Guid.NewGuid(), InstrumentCode = code++, InstrumentIsin = isin,
                Symbol = symbol, Name = name, MarketCode = "NO", InstrumentKind = kind, IsActive = true
            });
            return id;
        }

        var fund = Add("ابتکار", "صندوق پرتو ابتکار هدف", "IRTKEBTK0001", "Fund");
        var shgl = Add("شگل", "گلتاش", "IRO1GOLG0001", "Share");
        var shglh = Add("شگلح", "ح . گلتاش", "IRR1GOLG0101", "Right");
        var kariz = Add("کاریز", "بیمه زندگی کاریزما", "IRO1KRIZ0001", "Share");
        Add("رپویا", "پویا", "IRO3PUYZ0001", "Share");
        await catalog.SaveChangesAsync();
        return new Harness(database.CreateProviderContext(), catalog, fund, shgl, shglh, kariz);
    }

    private static (PreviewFundPortfolioImportUseCase Preview, ConfirmFundPortfolioImportUseCase Confirm, EfCoreFundPortfolioImportStore Store) UseCases(Harness harness)
    {
        var store = new EfCoreFundPortfolioImportStore(harness.Db);
        var catalog = new EfCoreFundSecurityCatalog(harness.Catalog, new MemoryCache(new MemoryCacheOptions()));
        var reader = new MonthlyDisclosureWorkbookReader();
        return (new(reader, store, catalog, TimeProvider.System),
            new(reader, store, catalog, new MemoryCacheFundPortfolioChangeNotifier(new MemoryCache(new MemoryCacheOptions())), TimeProvider.System),
            store);
    }

    /// <summary>
    /// Imports the golden file. The rights line's own row is chosen by the admin (until the shared resolver's rights rule
    /// lands, a rights line without a saved mapping stays unresolved — never on the share).
    /// </summary>
    private static async Task<Guid> ImportAsync(Harness harness)
    {
        var (preview, confirm, _) = UseCases(harness);
        var previewed = await preview.ExecuteAsync(File.ReadAllBytes(Golden), "ebtekar.xlsx", "", "admin", CancellationToken.None);
        var result = await confirm.ExecuteAsync(new FundImportConfirmRequest(previewed.Preview!.PreviewId, null,
            new FundImportNewFund(harness.Fund, null, ["ابتکار"]),
            [new FundImportMappingChoice("گلتاش (تقدم)", harness.Shglh, null)], false, "admin", "corr"), CancellationToken.None);
        Assert.Equal(FundImportOutcome.Imported, result.Outcome);
        harness.Db.ChangeTracker.Clear();
        return result.ReportId!.Value;
    }

    private static async Task<FundPortfolioCardResult> CardAsync(Harness harness)
    {
        var store = new EfCoreFundPortfolioImportStore(harness.Db);
        var funds = await store.GetFundsAsync(CancellationToken.None);
        return await new GetFundPortfolioCardUseCase(store, new EfCoreFundSecurityCatalog(harness.Catalog, new MemoryCache(new MemoryCacheOptions())))
            .ExecuteAsync(funds.Single().FundId, null, null, CancellationToken.None);
    }

    private static ReprocessStoredFundReportsUseCase Reprocess(Harness harness)
    {
        var store = new EfCoreFundPortfolioImportStore(harness.Db);
        return new(store, store, new EfCoreFundSecurityCatalog(harness.Catalog, new MemoryCache(new MemoryCacheOptions())),
            new MonthlyDisclosureWorkbookReader(), new MemoryCacheFundPortfolioChangeNotifier(new MemoryCache(new MemoryCacheOptions())),
            TimeProvider.System);
    }

    /// <summary>What the stored rows looked like before this change: rights on the share, no capital increase, old line matched.</summary>
    private static async Task StoreAsTheOldRulesDidAsync(Harness harness, Guid reportId)
    {
        var db = harness.Db;
        await db.FundEquityPeriodActivities.Where(row => row.ReportId == reportId && row.RawSecurityName == "گلتاش (تقدم)")
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.TradingInstrumentId, harness.Shgl).SetProperty(row => row.SecurityType, FundEquitySecurityType.OrdinaryEquity));
        await db.FundEquityPositionSnapshots.Where(row => row.ReportId == reportId && row.RawSecurityName == "گلتاش (تقدم)")
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.TradingInstrumentId, harness.Shgl).SetProperty(row => row.SecurityType, FundEquitySecurityType.OrdinaryEquity));
        await db.FundEquityPeriodActivities.Where(row => row.ReportId == reportId && row.RawSecurityName == "پويا")
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.KnownCorporateActionAdjustment, (decimal?)null)
                .SetProperty(row => row.QuantityReconciliationDifference, -52_871m)
                .SetProperty(row => row.ReconciliationStatus, FundEquityReconciliationStatus.Unreconciled));
        await db.FundEquityPeriodActivities.Where(row => row.ReportId == reportId && row.RawSecurityName.Contains("نمادقدیمی"))
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.TradingInstrumentId, harness.Kariz));
        await db.FundEquityPositionSnapshots.Where(row => row.ReportId == reportId && row.RawSecurityName.Contains("نمادقدیمی"))
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.TradingInstrumentId, harness.Kariz));
        db.ChangeTracker.Clear();
    }

    private static Task<Guid?> InstrumentOfAsync(FinancialProviderDbContext db, Guid reportId, string rawName) =>
        db.FundEquityPeriodActivities.AsNoTracking().Where(row => row.ReportId == reportId && row.RawSecurityName == rawName)
            .Select(row => row.TradingInstrumentId).SingleAsync();

    private static async Task<string> RawColumnsAsync(FinancialProviderDbContext db, Guid reportId)
    {
        var activities = await db.FundEquityPeriodActivities.AsNoTracking().Where(row => row.ReportId == reportId)
            .OrderBy(row => row.SourceLogicalRow)
            .Select(row => $"{row.RawSecurityName}|{row.NormalizedSecurityName}|{row.PurchasedQuantity}|{row.PurchaseCostAmount}|{row.SoldQuantity}|{row.SaleProceedsAmount}")
            .ToListAsync();
        var snapshots = await db.FundEquityPositionSnapshots.AsNoTracking().Where(row => row.ReportId == reportId)
            .OrderBy(row => row.SourceLogicalRow).ThenBy(row => row.PositionState)
            .Select(row => $"{row.RawSecurityName}|{row.Quantity}|{row.CostAmount}|{row.MarketOrNetSaleValue}|{row.WeightOfTotalAssetsPercentage}")
            .ToListAsync();
        return string.Join("\n", activities.Concat(snapshots));
    }
}
