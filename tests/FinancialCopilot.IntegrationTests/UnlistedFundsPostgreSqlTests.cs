using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;
using FinancialCopilot.Infrastructure.Financial.Providers.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Change 179 «unlisted-funds» against PostgreSQL: two funds with no exchange symbol coexist under
/// <c>UX_InvestmentFunds_FundSymbol</c> (AC-04), the Codal symbol is written at confirm (AC-01), chat names them (AC-08), and
/// the cleanup's dry run writes nothing while apply moves an old Codal symbol out of <c>FundSymbol</c> once (AC-07).
/// </summary>
[Collection(FundPortfolioImport179PostgreSqlCollection.Name)]
public sealed class UnlistedFundsPostgreSqlTests(FundPortfolioImport179PostgreSqlFixture fixture)
{
    private static readonly string Fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "FundPortfolio", "ahrom-1405-08.xlsx");

    [SkippableFact]
    public async Task TwoUnlistedFunds_Coexist_WithTheirCodalSymbols()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var catalogDb = database.CreateContext();
        await using var db = database.CreateProviderContext();
        var store = new EfCoreFundPortfolioImportStore(db);
        var catalog = new EfCoreFundSecurityCatalog(catalogDb, new MemoryCache(new MemoryCacheOptions()));
        var reader = new MonthlyDisclosureWorkbookReader();
        var notifier = new MemoryCacheFundPortfolioChangeNotifier(new MemoryCache(new MemoryCacheOptions()));

        async Task<FundImportConfirmResult> ImportAsync(byte[] content, string name, string codal)
        {
            var preview = (await new PreviewFundPortfolioImportUseCase(reader, store, catalog, TimeProvider.System)
                .ExecuteAsync(content, "fund.xlsx", "", "admin", CancellationToken.None)).Preview!;
            return await new ConfirmFundPortfolioImportUseCase(reader, store, catalog, notifier, TimeProvider.System).ExecuteAsync(
                new FundImportConfirmRequest(preview.PreviewId, null, null, [], false, "admin", "corr",
                    UnlistedFund: new FundImportUnlistedFund(name, codal, null, [])), CancellationToken.None);
        }

        var first = await ImportAsync(File.ReadAllBytes(Fixture), "پیشرو مفید", "پیشرو سهام");
        var second = await ImportAsync(File.ReadAllBytes(Fixture.Replace("ahrom", "ebtekar")), "پیشتاز مفید", "پیشتاز");

        Assert.True(first.Outcome == FundImportOutcome.Imported, first.Message);
        Assert.True(second.Outcome == FundImportOutcome.Imported, second.Message);
        var rows = await db.InvestmentFunds.AsNoTracking().OrderBy(row => row.FundName).ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => Assert.Null(row.FundSymbol));
        Assert.All(rows, row => Assert.Null(row.TradingInstrumentId));
        Assert.Equal(["پیشتاز", "پیشرو سهام"], rows.Select(row => row.CodalSymbol));

        var chat = await new EfCoreFundAliasCatalog(db, new MemoryCache(new MemoryCacheOptions())).GetAsync(CancellationToken.None);
        Assert.Contains(chat, entry => entry.FundId == first.FundId && entry.Aliases.Contains("پیشرو سهام") && entry.Aliases.Contains("پیشرو مفید"));
    }

    [SkippableFact]
    public async Task Cleanup_DryRun_Apply_ApplyAgain()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var catalogDb = database.CreateContext();
        await using var db = database.CreateProviderContext();
        var now = DateTimeOffset.UtcNow;
        InvestmentFundRow Row(string symbol, string? codal) => new()
        {
            Id = Guid.NewGuid(), FundName = symbol, NormalizedFundName = symbol, FundSymbol = symbol, CodalSymbol = codal,
            ProviderName = "MonthlyDisclosure", IsActive = true, CreatedAtUtc = now, UpdatedAtUtc = now
        };
        var own = Row("عقیق سهام", null);
        var sub = Row("سورنافود", "رویین");
        db.InvestmentFunds.AddRange(own, sub);
        await db.SaveChangesAsync();

        var useCase = new RunUnlistedFundCleanupUseCase(new EfCoreUnlistedFundCleanupStore(db),
            new EfCoreFundSecurityCatalog(catalogDb, new MemoryCache(new MemoryCacheOptions())),
            new MemoryCacheFundPortfolioChangeNotifier(new MemoryCache(new MemoryCacheOptions())), TimeProvider.System);

        var dry = await useCase.ExecuteAsync(false, CancellationToken.None);
        Assert.Equal(2, dry.Items.Count);
        Assert.Equal(2, await db.InvestmentFunds.CountAsync(row => row.FundSymbol != null));

        var applied = await useCase.ExecuteAsync(true, CancellationToken.None);
        Assert.Equal(2, applied.Changed);
        db.ChangeTracker.Clear();
        var rows = await db.InvestmentFunds.AsNoTracking().ToDictionaryAsync(row => row.Id);
        Assert.Equal((null, "عقیق سهام", "[]"), (rows[own.Id].FundSymbol, rows[own.Id].CodalSymbol, rows[own.Id].AliasesJson));
        Assert.Equal((null, "رویین"), (rows[sub.Id].FundSymbol, rows[sub.Id].CodalSymbol));
        Assert.Contains("سورنافود", System.Text.Json.JsonSerializer.Deserialize<string[]>(rows[sub.Id].AliasesJson)!);

        var again = await useCase.ExecuteAsync(true, CancellationToken.None);
        Assert.Empty(again.Items);
        Assert.Equal(0, again.Changed);
    }
}
