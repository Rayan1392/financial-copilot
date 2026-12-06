using FinancialCopilot.Application.FinancialData.FundCatalog;
using FinancialCopilot.Domain.Financial.FundCatalog;
using FinancialCopilot.Infrastructure.Financial.FundCatalog;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Providers.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 187 against an isolated PostgreSQL database: the FundClassifications migration applies, the universe folds
/// board copies, a run stores categories with an audit line, an admin decision survives the next run, and the category
/// list reads prices.
/// </summary>
[Collection(FundPortfolioImport179PostgreSqlCollection.Name)]
public sealed class FundCategories187PostgreSqlTests(FundPortfolioImport179PostgreSqlFixture fixture)
{
    private static TradingInstrumentRow Fund(int code, string isin, string symbol, string name, decimal units) => new()
    {
        Id = Guid.NewGuid(), ProviderName = "test", ExternalInstrumentId = Guid.NewGuid(), InstrumentCode = code, InstrumentIsin = isin,
        Symbol = symbol, Name = name, MarketCode = "1", InstrumentKind = "Fund", IsActive = true, TotalShares = units
    };

    [SkippableFact]
    public async Task ARun_ClassifiesTheUniverse_AndTheListReadsPrices()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var catalog = database.CreateContext();
        await using var db = database.CreateProviderContext();
        var leveraged = Fund(1, "IRTKAHRM0001", "اهرم", "صندوق س سهامي كاريزما- اهرمي", 1_000m);
        var copy = Fund(2, "IRTKAHRM0002", "اهرم2", "صندوق س سهامي كاريزما- اهرمي", 1_000m);
        var fixedIncome = Fund(3, "IRTKKMND0001", "کمند", "ص.س.د.ثابت كمند", 5_000m);
        var gold = Fund(4, "IRTKTALA0001", "طلا", "صندوق س. كالاي پارسيان", 2_000m);
        var share = Fund(5, "IRO1FOLD0001", "فولاد", "فولاد مبارکه اصفهان", 1m);
        share.InstrumentKind = "Share";
        catalog.TradingInstruments.AddRange(leveraged, copy, fixedIncome, gold, share);
        catalog.LatestMarketQuotes.Add(new LatestMarketQuoteRow
        {
            Id = Guid.NewGuid(), ProviderName = "test", TradingInstrumentId = fixedIncome.Id, LatestPrice = 25_000m,
            PriceChangePercentage = 0.1m, SourceKind = "test", TradingDate = new DateOnly(2026, 12, 6), AsOf = DateTimeOffset.UtcNow
        });
        await catalog.SaveChangesAsync();

        var reader = new EfCoreFundCatalogReader(catalog, db, new MemoryCache(new MemoryCacheOptions()),
            Microsoft.Extensions.Options.Options.Create(new FundCategoriesOptions()), NullLogger<EfCoreFundCatalogReader>.Instance);
        var universe = await reader.ReadAsync(CancellationToken.None);
        Assert.Equal(["اهرم", "طلا", "کمند"], universe.Select(item => item.Symbol).Order());

        var useCases = new FundCategoryAdminUseCases(reader, new EfCoreFundClassificationStore(db), TimeProvider.System, reader);
        var dry = await useCases.RunAsync(false, "admin", "c1", CancellationToken.None);
        Assert.Equal(3, dry.Added);
        Assert.Equal(0, await db.FundClassifications.CountAsync());

        await useCases.RunAsync(true, "admin", "c2", CancellationToken.None);
        Assert.Equal(3, await db.FundClassifications.CountAsync());

        var goldKey = FundListingKey.ForInstrument(gold.Id).ToString();
        var overridden = await useCases.OverrideAsync(goldKey, "gold", "گواهی سکه دارد", "admin", "c3", CancellationToken.None);
        Assert.Equal(FundCategoryOverrideFailure.None, overridden.Failure);
        db.ChangeTracker.Clear();
        var again = await useCases.RunAsync(true, "system", "c4", CancellationToken.None);
        Assert.Equal(1, again.KeptAdminDecisions);

        var list = await new GetFundCategoryListCardUseCase(reader).ExecuteAsync(FundCategory.FixedIncome, CancellationToken.None);
        var row = Assert.Single(list.Card!.Rows);
        Assert.Equal("کمند", row.Symbol);
        Assert.Equal(125_000_000m, row.MarketValue);
        var leveragedList = await new GetFundCategoryListCardUseCase(reader).ExecuteAsync(FundCategory.Leveraged, CancellationToken.None);
        Assert.Single(leveragedList.Card!.Rows);
    }
}
