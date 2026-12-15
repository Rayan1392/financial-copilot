using System.Diagnostics;
using FinancialCopilot.Application.FinancialData.Ime;
using FinancialCopilot.Domain.Financial.Ime;
using FinancialCopilot.Infrastructure.Financial.Ime;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 208 Slice A on a migrated PostgreSQL database: the reader's queries translate, the product list and the
/// series come back for a symbol, and a 12-month read over a prod-size table stays under 2 s (AC-9).
/// </summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class Ime208ProductPricePostgreSqlTests(PostgreSqlIntegrationFixture fixture)
{
    private static readonly DateOnly Today = new(2026, 12, 13); // 1405/09/22
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [SkippableFact]
    public async Task Products_and_price_series_for_a_symbol_within_two_seconds_on_340k_rows()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var companyId = Guid.NewGuid();
        var otherCompanyId = Guid.NewGuid();
        db.Companies.AddRange(
            new NormalizedCompanyRow
            {
                Id = companyId, ProviderName = "NoavaranAmin", ExternalCompanyId = "2001", Name = "سنگ آهن گهر زمین",
                CompanySymbol = "کگهر", TseSymbol = "کگهر", LogicalVendor = "NoavaranAmin", SourceMode = "Api", LastSynchronizedAt = Now
            },
            new NormalizedCompanyRow
            {
                Id = otherCompanyId, ProviderName = "NoavaranAmin", ExternalCompanyId = "2002", Name = "دیگر",
                CompanySymbol = "دیگر", TseSymbol = "دیگر", LogicalVendor = "NoavaranAmin", SourceMode = "Api", LastSynchronizedAt = Now
            });
        var producer = new ImeProducerRow
        {
            Id = Guid.NewGuid(), ProducerCode = "GOHR", ProducerName = "سنگ آهن گهر زمین", NormalizedProducerName = "سنگ آهن گهر زمین",
            Status = "Mapped", FirstSeenAtUtc = Now, LastSeenAtUtc = Now, CreatedAtUtc = Now, UpdatedAtUtc = Now
        };
        db.ImeProducers.Add(producer);
        db.ImeProducerCompanyMappings.Add(new ImeProducerCompanyMappingRow
        {
            Id = Guid.NewGuid(), ImeProducerId = producer.Id, CompanyId = companyId, MappingStatus = "Active", MappingSource = "Manual",
            IsActive = true, MappedAtUtc = Now, MappedBy = "test"
        });
        var request = new ImeImportRequestRow
        {
            Id = Guid.NewGuid(), Market = "Physical", Kind = "Admin", TehranStartDate = Today, FromDate = Today, ToDate = Today,
            Status = "Succeeded", StartedAt = Now, RequestedBy = "test"
        };
        db.ImeImportRequests.Add(request);
        await db.SaveChangesAsync();

        // 340k rows of another company over 4 years (prod has 338k), and this company's گندله + کنسانتره for 12 months.
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO "ImeTrades" ("Id","ImportRequestId","Market","TradeDate","SourceFingerprint","GoodsName","Symbol","ContractType",
                "Price","ArzeBasePrice","Arze","Taghaza","Quantity","TotalPrice","ValueThousandRial","Unit","PriceTotalMismatch","ResolvedCompanyId","InsertedAt")
            SELECT gen_random_uuid(), {0}, 'Physical', DATE '2026-12-13' - (g % 1460), md5('x' || g), 'ورق گرم', 'X-' || g, 'نقدی',
                100000, 90000, 100, 120, 100, 10000000, 10000000, 'تن', false, {1}, now()
            FROM generate_series(1, 340000) AS g;
            INSERT INTO "ImeTrades" ("Id","ImportRequestId","Market","TradeDate","SourceFingerprint","GoodsName","Symbol","ContractType",
                "Price","ArzeBasePrice","Arze","Taghaza","Quantity","TotalPrice","ValueThousandRial","Unit","PriceTotalMismatch","ImeProducerId","ResolvedCompanyId","InsertedAt")
            SELECT gen_random_uuid(), {0}, 'Physical', DATE '2026-12-13' - (g * 3), md5('g' || g),
                CASE WHEN g % 2 = 0 THEN 'گندله' ELSE 'کنسانتره سنگ آهن' END, 'GOHR-' || g,
                CASE WHEN g % 5 = 0 THEN 'نسیه' ELSE 'نقدی' END,
                50000, 40000, 30000, 45000, 20000, 1000000000, 1000000000, 'تن', false, {2}, {3}, now()
            FROM generate_series(0, 120) AS g;
            """, request.Id, otherCompanyId, producer.Id, companyId);
        await db.Database.ExecuteSqlRawAsync("""ANALYZE "ImeTrades";""");

        var useCase = new GetImeProductPriceTrendUseCase(
            new EfCoreImeProductPriceReader(db), new EfCoreImeSalesPreviewReader(db), new FixedTime(Now));

        var list = await useCase.ExecuteAsync(new ImeProductPriceRequest(null, "کگهر", null), CancellationToken.None);
        Assert.Equal(ImeProductPriceStatus.Ok, list.Status);
        Assert.Equal(["گندله", "کنسانتره"], list.Products.Select(product => product.Key).OrderByDescending(key => key));

        var watch = Stopwatch.StartNew();
        var result = await useCase.ExecuteAsync(new ImeProductPriceRequest(null, "کگهر", "گندله"), CancellationToken.None);
        watch.Stop();
        Assert.Equal(ImeProductPriceStatus.Ok, result.Status);
        Assert.Equal(["گندله"], result.GoodsNames);
        var cash = result.Series.Single(series => series.Bucket == ImePriceBucket.Cash);
        // 1,000,000,000 thousand rial ÷ 20,000 t = 50,000 thousand rial per ton = 5,000,000 toman per ton.
        Assert.All(cash.Days, day => Assert.Equal(5_000_000m, day.Price));
        Assert.All(cash.Days, day => Assert.Equal(25m, day.CompetitionPercent));
        Assert.Contains(result.Series, series => series.Bucket == ImePriceBucket.Credit);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), $"12-month read took {watch.Elapsed.TotalMilliseconds:F0} ms.");

        var missing = await useCase.ExecuteAsync(new ImeProductPriceRequest(null, "کگهر", "کاتد"), CancellationToken.None);
        Assert.Equal(ImeProductPriceStatus.ProductNotFound, missing.Status);
        Assert.NotEmpty(missing.Products);
        Assert.Equal(ImeProductPriceStatus.CompanyNotFound,
            (await useCase.ExecuteAsync(new ImeProductPriceRequest(null, "نماد", "گندله"), CancellationToken.None)).Status);
    }
}
