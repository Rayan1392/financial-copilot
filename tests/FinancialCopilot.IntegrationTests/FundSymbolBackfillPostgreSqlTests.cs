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
/// Change unresolved-backfill against PostgreSQL: a dry run writes nothing; apply fills null instruments in both line
/// tables and saves the mapping, and leaves «نماد بورسی ندارد» names and instruments already set alone; a second apply
/// changes nothing (AC-07, AC-08).
/// </summary>
[Collection(FundPortfolioImport179PostgreSqlCollection.Name)]
public sealed class FundSymbolBackfillPostgreSqlTests(FundPortfolioImport179PostgreSqlFixture fixture)
{
    private static readonly string Fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "FundPortfolio", "ahrom-1405-08.xlsx");

    [SkippableFact]
    public async Task DryRun_ThenApply_ThenApplyAgain()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var catalogDb = database.CreateContext();
        await using var db = database.CreateProviderContext();
        var fundInstrument = AddInstrument(catalogDb, "اهرم", "صندوق اهرمی مفید", "IRTKAHRM0001");
        AddInstrument(catalogDb, "فولاد", "فولاد مبارکه اصفهان", "IRO1FOLD0001");
        await catalogDb.SaveChangesAsync();

        // Import the workbook with the catalog as it was then.
        var store = new EfCoreFundPortfolioImportStore(db);
        var notifier = new MemoryCacheFundPortfolioChangeNotifier(new MemoryCache(new MemoryCacheOptions()));
        var reader = new MonthlyDisclosureWorkbookReader();
        var catalog = new EfCoreFundSecurityCatalog(catalogDb, new MemoryCache(new MemoryCacheOptions()));
        var previewed = (await new PreviewFundPortfolioImportUseCase(reader, store, catalog, TimeProvider.System)
            .ExecuteAsync(File.ReadAllBytes(Fixture), "ahrom.xlsx", "", "admin", CancellationToken.None)).Preview!;
        var names = previewed.Unresolved.Where(line => IsPlainShareName(line.NormalizedName)).Select(line => line.NormalizedName).Distinct().ToArray();
        Assert.True(names.Length >= 2);
        var (target, noSymbol) = (names[0], names[1]);
        var noSymbolRaw = previewed.Unresolved.First(line => line.NormalizedName == noSymbol).RawName;
        await new ConfirmFundPortfolioImportUseCase(reader, store, catalog, notifier, TimeProvider.System).ExecuteAsync(
            new FundImportConfirmRequest(previewed.PreviewId, null, new FundImportNewFund(fundInstrument, null, []),
                [new FundImportMappingChoice(noSymbolRaw, null, null, NoListedSymbol: true)], false, "admin", "corr"), CancellationToken.None);

        // The catalog later learns the target's symbol, and the no-symbol name's too (which the admin's choice must keep out).
        var targetInstrument = AddInstrument(catalogDb, "آزمونا", target, "IRO1AZMN0001");
        AddInstrument(catalogDb, "آزمونب", noSymbol, "IRO1AZMB0001");
        await catalogDb.SaveChangesAsync();
        var before = await StateAsync(db);
        Assert.True(await NullRowsAsync(db, target) > 0);

        // Dry run: reported, nothing written.
        var dryRun = await UseCase(db, catalogDb, store, notifier).ExecuteAsync(false, [], "admin", "corr-1", CancellationToken.None);
        var planned = Assert.Single(dryRun.Report!.Matched, item => item.Name == target);
        Assert.Equal(("exact-name", "آزمونا"), (planned.Rule, planned.Symbol));
        Assert.True(planned.Lines > 0);
        Assert.DoesNotContain(dryRun.Report.Matched, item => item.Name == noSymbol);
        Assert.Equal(before, await StateAsync(db));

        // Apply: both tables, every row of the name; the mapping is saved as the backfill's.
        var applied = (await UseCase(db, catalogDb, store, notifier).ExecuteAsync(true, [], "admin", "corr-2", CancellationToken.None)).Report!;
        var written = Assert.Single(applied.Matched, item => item.Name == target);
        Assert.Equal((planned.Lines, planned.SnapshotRows), (written.Lines, written.SnapshotRows));
        Assert.Equal(0, await NullRowsAsync(db, target));
        Assert.True(await db.FundEquityPositionSnapshots.Where(row => row.NormalizedSecurityName == target)
            .AllAsync(row => row.TradingInstrumentId == targetInstrument && row.ResolutionStatus == FundSecurityResolutionStatus.Resolved));
        Assert.True(await db.FundEquityPeriodActivities.Where(row => row.NormalizedSecurityName == target).AllAsync(row => row.TradingInstrumentId == targetInstrument));
        var mapping = await db.FundPortfolioGovernedMappings.SingleAsync(row => row.RawValue == target);
        Assert.Equal((true, "backfill"), (mapping.IsApproved, mapping.ResolvedByActorId));
        Assert.Equal(targetInstrument, (await store.GetMappingsAsync([target], CancellationToken.None))[target].TradingInstrumentId);
        Assert.True(await NullRowsAsync(db, noSymbol) > 0);
        Assert.True((await store.GetMappingsAsync([noSymbol], CancellationToken.None))[noSymbol].NoListedSymbol);
        // Instruments set at import are kept.
        var now = (await StateAsync(db)).ToDictionary(row => row.Id);
        Assert.All(before.Where(row => row.Instrument is not null), row => Assert.Equal(row.Instrument, now[row.Id].Instrument));
        Assert.Equal(1, await db.FundPortfolioOperationAudits.CountAsync(row => row.EventType == "SymbolBackfillApplied"));

        // Apply again: nothing changes.
        db.ChangeTracker.Clear();
        var afterFirst = await StateAsync(db);
        var mappingsAfterFirst = await MappingsAsync(db);
        var again = (await UseCase(db, catalogDb, store, notifier).ExecuteAsync(true, [], "admin", "corr-3", CancellationToken.None)).Report!;
        Assert.All(again.Matched, item => Assert.Equal((0, 0), (item.Lines, item.SnapshotRows)));
        Assert.Equal(afterFirst, await StateAsync(db));
        Assert.Equal(mappingsAfterFirst, await MappingsAsync(db));
    }

    [SkippableFact]
    public async Task ARightsLine_NeverTakesTheMappingOfItsBaseName()
    {
        // 2026-12-05: «آریا دانا (تقدم)» read the mapping saved for «آریا دانا» (ولانا) through the base-name fallback.
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateProviderContext();
        var store = new EfCoreFundPortfolioImportStore(db);
        var share = Guid.NewGuid();
        foreach (var (raw, instrument) in new[] { ("آریا دانا", share), ("ملی صنایع مس ایران", Guid.NewGuid()) })
            db.FundPortfolioGovernedMappings.Add(new FundPortfolioGovernedMappingRow
            {
                Id = Guid.NewGuid(), MappingType = FundPortfolioMappingReviewType.SecurityNameMapping, RawValue = raw, NormalizedValue = raw,
                ResolutionJson = System.Text.Json.JsonSerializer.Serialize(new { tradingInstrumentId = instrument, symbol = "x" }),
                IsApproved = true, ResolvedByActorId = "admin", ResolvedAtUtc = DateTimeOffset.UtcNow
            });
        await db.SaveChangesAsync();
        var rights = FundSecurityName.Normalize("آریا دانا (تقدم)");
        var retired = FundSecurityName.Normalize("آریا دانا (نماد قدیمی حذف شده)");
        var symbol = FundSecurityName.Normalize("ملی صنایع مس ایران (فملی)");

        var mappings = await store.GetMappingsAsync([rights, retired, symbol], CancellationToken.None);

        Assert.False(mappings.ContainsKey(rights));
        Assert.False(mappings.ContainsKey(retired));
        Assert.True(mappings.ContainsKey(symbol));
    }

    [SkippableFact]
    public async Task ManualChoices_WriteTheSymbol_SaveNoListedSymbol_AndKeepSavedNames()
    {
        // Change manual-choices: the admin picks a symbol for one stored name and «نماد بورسی ندارد» for another.
        await using var database = await fixture.CreateDatabaseAsync();
        await using var catalogDb = database.CreateContext();
        await using var db = database.CreateProviderContext();
        var fundInstrument = AddInstrument(catalogDb, "اهرم", "صندوق اهرمی مفید", "IRTKAHRM0001");
        await catalogDb.SaveChangesAsync();
        var store = new EfCoreFundPortfolioImportStore(db);
        var notifier = new MemoryCacheFundPortfolioChangeNotifier(new MemoryCache(new MemoryCacheOptions()));
        var reader = new MonthlyDisclosureWorkbookReader();
        var catalog = new EfCoreFundSecurityCatalog(catalogDb, new MemoryCache(new MemoryCacheOptions()));
        var previewed = (await new PreviewFundPortfolioImportUseCase(reader, store, catalog, TimeProvider.System)
            .ExecuteAsync(File.ReadAllBytes(Fixture), "ahrom.xlsx", "", "admin", CancellationToken.None)).Preview!;
        var names = previewed.Unresolved.Where(line => IsPlainShareName(line.NormalizedName)).Select(line => line.NormalizedName).Distinct().ToArray();
        var (picked, none) = (names[0], names[1]);
        await new ConfirmFundPortfolioImportUseCase(reader, store, catalog, notifier, TimeProvider.System).ExecuteAsync(
            new FundImportConfirmRequest(previewed.PreviewId, null, new FundImportNewFund(fundInstrument, null, []), [], false, "admin", "corr"), CancellationToken.None);
        var instrument = AddInstrument(catalogDb, "دستیا", "نام دیگری در کاتالوگ", "IRO1DSTA0001");
        await catalogDb.SaveChangesAsync();
        var useCase = new ApplyFundSymbolChoicesUseCase(new EfCoreFundSymbolBackfillStore(db), store,
            new EfCoreFundSecurityCatalog(catalogDb, new MemoryCache(new MemoryCacheOptions())), notifier, TimeProvider.System);

        var result = await useCase.ExecuteAsync([new(picked, instrument, false), new(none, null, true)], "admin-7", "corr-m", CancellationToken.None);

        var applied = Assert.Single(result.Applied);
        Assert.True(applied.Lines > 0);
        Assert.Equal([none], result.NoListedSymbol);
        Assert.Equal(0, await NullRowsAsync(db, picked));
        Assert.True(await NullRowsAsync(db, none) > 0);
        var mappings = await store.GetMappingsAsync([picked, none], CancellationToken.None);
        Assert.Equal(instrument, mappings[picked].TradingInstrumentId);
        Assert.True(mappings[none].NoListedSymbol);
        Assert.True(await db.FundPortfolioGovernedMappings.Where(row => row.RawValue == picked || row.RawValue == none)
            .AllAsync(row => row.IsApproved && row.ResolvedByActorId == "admin-7"));
        Assert.Equal(1, await db.FundPortfolioOperationAudits.CountAsync(row => row.EventType == "SymbolBackfillChoicesApplied"));

        // Asked again: both names are saved now, so nothing changes.
        db.ChangeTracker.Clear();
        var again = await useCase.ExecuteAsync([new(picked, instrument, false), new(none, null, true)], "admin-7", "corr-n", CancellationToken.None);
        Assert.Empty(again.Applied);
        Assert.All(again.Rejected, item => Assert.Equal(FundSymbolChoiceRejections.AlreadyMapped, item.Reason));
    }

    private static BackfillFundSecuritySymbolsUseCase UseCase(
        FinancialProviderDbContext db, FinancialIngestionDbContext catalogDb, EfCoreFundPortfolioImportStore store, MemoryCacheFundPortfolioChangeNotifier notifier) =>
        new(new EfCoreFundSymbolBackfillStore(db), store, new EfCoreFundSecurityCatalog(catalogDb, new MemoryCache(new MemoryCacheOptions())), notifier, TimeProvider.System);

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

    private static Task<int> NullRowsAsync(FinancialProviderDbContext db, string name) =>
        db.FundEquityPositionSnapshots.CountAsync(row => row.NormalizedSecurityName == name && row.TradingInstrumentId == null);

    private static async Task<List<(Guid Id, Guid? Instrument, FundSecurityResolutionStatus Status)>> StateAsync(FinancialProviderDbContext db)
    {
        var snapshots = await db.FundEquityPositionSnapshots.AsNoTracking().OrderBy(row => row.Id)
            .Select(row => new { row.Id, row.TradingInstrumentId, row.ResolutionStatus }).ToListAsync();
        var lines = await db.FundEquityPeriodActivities.AsNoTracking().OrderBy(row => row.Id)
            .Select(row => new { row.Id, row.TradingInstrumentId }).ToListAsync();
        return snapshots.Select(row => (row.Id, row.TradingInstrumentId, row.ResolutionStatus))
            .Concat(lines.Select(row => (row.Id, row.TradingInstrumentId, FundSecurityResolutionStatus.Resolved))).ToList();
    }

    private static async Task<List<string>> MappingsAsync(FinancialProviderDbContext db) =>
        (await db.FundPortfolioGovernedMappings.AsNoTracking().OrderBy(row => row.RawValue).ToListAsync())
        .Select(row => $"{row.RawValue}|{row.ResolutionJson}|{row.IsApproved}|{row.ResolvedByActorId}|{row.ResolvedAtUtc:O}").ToList();
}
