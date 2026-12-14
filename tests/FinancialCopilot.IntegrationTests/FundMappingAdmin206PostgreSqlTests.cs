using FinancialCopilot.Application.FinancialData.FundPortfolio;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Providers.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 206 against PostgreSQL: an automatic match is listed, taken off, kept off by the import and the backfill, moved
/// to another symbol and given back to the rules; a stale version is refused; a fund is unlinked (AC-3..AC-10).
/// </summary>
[Collection(FundPortfolioImport179PostgreSqlCollection.Name)]
public sealed class FundMappingAdmin206PostgreSqlTests(FundPortfolioImport179PostgreSqlFixture fixture)
{
    private static readonly string Fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "FundPortfolio", "ahrom-1405-08.xlsx");

    [SkippableFact]
    public async Task AnAutomaticMatch_IsListed_TakenOff_Moved_AndGivenBackToTheRules()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var catalogDb = database.CreateContext();
        await using var db = database.CreateProviderContext();
        var fundInstrument = AddInstrument(catalogDb, "اهرم", "صندوق اهرمی مفید", "IRTKAHRM0001");
        await catalogDb.SaveChangesAsync();
        var store = new EfCoreFundPortfolioImportStore(db);
        var notifier = new MemoryCacheFundPortfolioChangeNotifier(new MemoryCache(new MemoryCacheOptions()));
        var reader = new MonthlyDisclosureWorkbookReader();
        var previewed = (await new PreviewFundPortfolioImportUseCase(reader, store, Catalog(catalogDb), TimeProvider.System)
            .ExecuteAsync(File.ReadAllBytes(Fixture), "ahrom.xlsx", "", "admin", CancellationToken.None)).Preview!;
        var target = previewed.Unresolved.Select(line => line.NormalizedName).First(IsPlainShareName);

        // The catalog knows the name by now, so the import matches it by the rules (no saved decision).
        var automatic = AddInstrument(catalogDb, "آزمونا", target, "IRO1AZMN0001");
        var other = AddInstrument(catalogDb, "دیگری", "نام دیگری در کاتالوگ", "IRO1DGRI0001");
        await catalogDb.SaveChangesAsync();
        await new ConfirmFundPortfolioImportUseCase(reader, store, Catalog(catalogDb), notifier, TimeProvider.System).ExecuteAsync(
            new FundImportConfirmRequest(previewed.PreviewId, null, new FundImportNewFund(fundInstrument, null, []), [], false, "admin", "corr"),
            CancellationToken.None);
        Assert.Equal(0, await RowsWithAsync(db, target, null));
        Assert.Empty(await db.FundPortfolioGovernedMappings.Where(row => row.RawValue == target).ToListAsync());

        var admin = Admin(db, catalogDb, store, notifier);
        var listed = (await admin.ListSecuritiesAsync(new FundSecuritiesQuery(FundSecuritySource.Automatic, false, target, 1, 50), CancellationToken.None))
            .Items.Single(row => row.NormalizedName == target);
        Assert.Equal(("آزمونا", 1, 0L), (listed.Symbol, listed.Funds, listed.Version));

        // Take it off: preview counts = rows written (AC-5); the rows lose the instrument (AC-6).
        var preview = (await admin.PreviewAsync(Request(target, FundSecurityDecisionKind.Unmapped, null, 0), CancellationToken.None)).Value!;
        Assert.True(preview.Counts.Lines > 0 && preview.Counts.Snapshots > 0);
        var unmapped = await admin.DecideAsync(Request(target, FundSecurityDecisionKind.Unmapped, null, 0), CancellationToken.None);
        Assert.Equal(FundMappingFailure.None, unmapped.Failure);
        Assert.Equal(preview.Counts, unmapped.Value!.Counts);
        db.ChangeTracker.Clear();
        Assert.Equal(0, await RowsWithAsync(db, target, automatic));
        Assert.True(await db.FundEquityPositionSnapshots.Where(row => row.NormalizedSecurityName == target)
            .AllAsync(row => row.TradingInstrumentId == null && row.ResolutionStatus == FundSecurityResolutionStatus.Unresolved));
        Assert.True((await store.GetMappingsAsync([target], CancellationToken.None))[target].Unmapped);

        // It stays off: the import's resolution, a new preview of the same workbook and the backfill leave it alone.
        var (mappings, instruments) = await FundLineResolution.ResolveAsync([target], store, Catalog(catalogDb), CancellationToken.None);
        Assert.False(FundLineResolution.IsResolved(target, mappings, instruments));
        var again = (await new PreviewFundPortfolioImportUseCase(reader, store, Catalog(catalogDb), TimeProvider.System)
            .ExecuteAsync(File.ReadAllBytes(Fixture), "ahrom.xlsx", "", "admin", CancellationToken.None)).Preview!;
        Assert.True(again.Unresolved.Single(line => line.NormalizedName == target).UnmappedByAdmin);
        var backfill = (await new BackfillFundSecuritySymbolsUseCase(new EfCoreFundSymbolBackfillStore(db), store, Catalog(catalogDb), notifier, TimeProvider.System)
            .ExecuteAsync(false, [], "admin", "corr-b", CancellationToken.None)).Report!;
        Assert.DoesNotContain(backfill.Matched, item => item.Name == target);

        var row = (await admin.GetSecurityAsync(target, CancellationToken.None))!.Row;
        Assert.Equal(FundSecuritySource.Unmapped, row.Source);
        Assert.NotEqual(0L, row.Version);

        // A stale version is refused and changes nothing (AC-9).
        var stale = await admin.DecideAsync(Request(target, FundSecurityDecisionKind.Instrument, other, 0), CancellationToken.None);
        Assert.Equal(FundMappingFailure.VersionConflict, stale.Failure);
        Assert.Equal(0, await RowsWithAsync(db, target, other));

        // Move it to another symbol (AC-7).
        var moved = await admin.DecideAsync(Request(target, FundSecurityDecisionKind.Instrument, other, row.Version), CancellationToken.None);
        Assert.Equal(FundMappingFailure.None, moved.Failure);
        db.ChangeTracker.Clear();
        Assert.Equal(0, await RowsWithAsync(db, target, null));
        Assert.True(await db.FundEquityPeriodActivities.Where(item => item.NormalizedSecurityName == target).AllAsync(item => item.TradingInstrumentId == other));
        row = (await admin.GetSecurityAsync(target, CancellationToken.None))!.Row;
        Assert.Equal((FundSecuritySource.Manual, "دیگری"), (row.Source, row.Symbol));

        // Back to the rules: the decision goes and the rows get the rules' instrument again (AC-8).
        var back = await admin.DecideAsync(Request(target, FundSecurityDecisionKind.Automatic, null, row.Version), CancellationToken.None);
        Assert.Equal(FundMappingFailure.None, back.Failure);
        db.ChangeTracker.Clear();
        Assert.True(await db.FundEquityPeriodActivities.Where(item => item.NormalizedSecurityName == target).AllAsync(item => item.TradingInstrumentId == automatic));
        Assert.Empty(await db.FundPortfolioGovernedMappings.Where(item => item.RawValue == target).ToListAsync());
        Assert.Equal(FundSecuritySource.Automatic, (await admin.GetSecurityAsync(target, CancellationToken.None))!.Row.Source);

        Assert.Equal(3, await db.FundPortfolioOperationAudits.CountAsync(item => item.EventType == "security-mapping-changed"));
    }

    [SkippableFact]
    public async Task UnlinkingAFund_MakesItUnlisted_AndKeepsTheOldSymbolAsItsCodalSymbol()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var catalogDb = database.CreateContext();
        await using var db = database.CreateProviderContext();
        var fundInstrument = AddInstrument(catalogDb, "اهرم", "صندوق اهرمی مفید", "IRTKAHRM0001");
        await catalogDb.SaveChangesAsync();
        var store = new EfCoreFundPortfolioImportStore(db);
        var notifier = new MemoryCacheFundPortfolioChangeNotifier(new MemoryCache(new MemoryCacheOptions()));
        var reader = new MonthlyDisclosureWorkbookReader();
        var previewed = (await new PreviewFundPortfolioImportUseCase(reader, store, Catalog(catalogDb), TimeProvider.System)
            .ExecuteAsync(File.ReadAllBytes(Fixture), "ahrom.xlsx", "", "admin", CancellationToken.None)).Preview!;
        await new ConfirmFundPortfolioImportUseCase(reader, store, Catalog(catalogDb), notifier, TimeProvider.System).ExecuteAsync(
            new FundImportConfirmRequest(previewed.PreviewId, null, new FundImportNewFund(fundInstrument, null, []), [], false, "admin", "corr"),
            CancellationToken.None);
        var admin = Admin(db, catalogDb, store, notifier);

        var page = await admin.ListFundsAsync(new FundMappingFundsQuery(null, "اهرم", 1, 50), CancellationToken.None);
        var fund = Assert.Single(page.Items);
        Assert.NotEqual(FundMappingStatus.Unlisted, fund.Status);
        Assert.Equal(("اهرم", "صندوق اهرمی مفید"), (fund.Symbol, fund.InstrumentName));

        var unlinked = await admin.UnlinkFundAsync(fund.FundId, "admin-9", "corr-u", CancellationToken.None);
        Assert.Equal(FundMappingFailure.None, unlinked.Failure);
        Assert.Equal((FundMappingStatus.Unlisted, null, "اهرم"), (unlinked.Value!.Status, unlinked.Value.Symbol, unlinked.Value.CodalSymbol));
        db.ChangeTracker.Clear();
        var identity = (await store.GetFundAsync(fund.FundId, CancellationToken.None))!;
        Assert.Equal((null, (Guid?)null, "اهرم"), (identity.Symbol, identity.TradingInstrumentId, identity.CodalSymbol));
        Assert.Equal(1, await db.FundPortfolioOperationAudits.CountAsync(item => item.EventType == "fund-unlinked"));
        Assert.Equal(1, (await admin.ListFundsAsync(new FundMappingFundsQuery(FundMappingStatus.Unlisted, "اهرم", 1, 50), CancellationToken.None)).Total);

        var twice = await admin.UnlinkFundAsync(fund.FundId, "admin-9", "corr-v", CancellationToken.None);
        Assert.Equal(FundMappingFailure.NotLinked, twice.Failure);
    }

    private static FundMappingAdmin Admin(
        FinancialProviderDbContext db, FinancialIngestionDbContext catalogDb, EfCoreFundPortfolioImportStore store, MemoryCacheFundPortfolioChangeNotifier notifier) =>
        new(new EfCoreFundMappingAdminStore(db), store, Catalog(catalogDb), notifier, TimeProvider.System);

    private static EfCoreFundSecurityCatalog Catalog(FinancialIngestionDbContext catalogDb) => new(catalogDb, new MemoryCache(new MemoryCacheOptions()));

    private static FundSecurityDecisionRequest Request(string name, FundSecurityDecisionKind kind, Guid? instrument, long version) =>
        new(name, kind, instrument, version, "admin-9", "corr-d");

    private static Task<int> RowsWithAsync(FinancialProviderDbContext db, string name, Guid? instrument) =>
        db.FundEquityPeriodActivities.CountAsync(row => row.NormalizedSecurityName == name && row.TradingInstrumentId == instrument);

    /// <summary>A share name the rules decide by name alone (no rights, bond, fund-unit or parentheses).</summary>
    private static bool IsPlainShareName(string name) =>
        FundSecurityNameRules.Clean(name) is { IsRights: false, IsRetiredSymbol: false } clean && clean.Name == name &&
        FundSecurityNameRules.BondKinds(name).Count == 0 && !FundSecurityNameRules.LooksLikeFundUnit(name) &&
        !name.Contains('(') && !name.StartsWith("شمش", StringComparison.Ordinal) && !name.StartsWith("گواهی", StringComparison.Ordinal);

    private static Guid AddInstrument(FinancialIngestionDbContext catalog, string symbol, string name, string isin)
    {
        var id = Guid.NewGuid();
        catalog.TradingInstruments.Add(new TradingInstrumentRow
        {
            Id = id, ProviderName = "test", ExternalInstrumentId = Guid.NewGuid(), InstrumentCode = Random.Shared.NextInt64(10, long.MaxValue),
            InstrumentIsin = isin, Symbol = symbol, Name = name, MarketCode = "1", InstrumentKind = isin.StartsWith("IRT") ? "Fund" : "Share", IsActive = true
        });
        return id;
    }
}
