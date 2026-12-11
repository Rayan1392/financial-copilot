using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Domain.Financial.RelativeValuation;
using FinancialCopilot.Infrastructure.Financial.Ingestion;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// BUG-145 FR-6 against PostgreSQL: the industry-comparable symbols are the members of each group's latest Published
/// calculation that carry P/E, P/S and equilibrium percentages; an older calculation and a member missing a percentage
/// are left out.
/// </summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class Bug145IndustryComparableSymbolsPostgreSqlTests(PostgreSqlIntegrationFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 7, 0, 0, TimeSpan.Zero);

    [SkippableFact]
    public async Task OnlyMembersOfTheLatestPublishedCalculationWithAllThreePercentages_AreComparable()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        var group = Guid.NewGuid();
        db.Industries.Add(new NormalizedIndustryRow { Id = group, ProviderName = "NADPCO", ExternalId = $"i-{group:N}", Name = "I", LastSynchronizedAt = Now });
        db.IndustryGroups.Add(new NormalizedIndustryGroupRow { Id = group, ProviderName = "NADPCO", ExternalId = $"g-{group:N}", Name = "G", LastSynchronizedAt = Now });
        var full = Company(db, group, "شگل");
        var partial = Company(db, group, "منجیل");
        var onlyOld = Company(db, group, "قدیمی");
        await db.SaveChangesAsync();

        var old = Calculation(db, group, new DateOnly(2026, 12, 9), "Published");
        var latest = Calculation(db, group, new DateOnly(2026, 12, 10), "Published");
        Member(db, old, onlyOld, 10m, 10m, 10m);
        Member(db, latest, full, 10m, -5m, 3m);
        Member(db, latest, partial, 10m, null, 3m);
        await db.SaveChangesAsync();

        var reader = new EfCoreIndustryComparableSymbolsReader(
            db, new MemoryCache(new MemoryCacheOptions()), Options.Create(new IndustryRelativeValuationOptions()));

        Assert.Equal(["شگل"], await reader.ReadAsync(CancellationToken.None));
    }

    private static Guid Company(FinancialIngestionDbContext db, Guid group, string symbol)
    {
        var id = Guid.NewGuid();
        db.Companies.Add(new NormalizedCompanyRow
        {
            Id = id, ProviderName = "NADPCO", ExternalCompanyId = $"c-{id:N}", Name = symbol, Ticker = symbol, TseSymbol = symbol,
            IndustryId = group, GroupId = group, SymbolIsin = $"IR{id:N}"[..12], LastSynchronizedAt = Now
        });
        return id;
    }

    private static Guid Calculation(FinancialIngestionDbContext db, Guid group, DateOnly date, string status)
    {
        var id = Guid.NewGuid();
        db.IndustryRelativeValuationCalculations.Add(new IndustryRelativeValuationCalculationRow
        {
            Id = id, GroupId = group, GroupExternalId = $"g-{group:N}", GroupTitleSnapshot = "G", IndustryId = group,
            IndustryExternalId = $"i-{group:N}", IndustryTitleSnapshot = "I", CalculationDate = date, CalculationVersion = 1,
            Status = status, IsSelectedCurrent = true, IsLatestEvaluation = true,
            AlgorithmVersion = IndustryRelativeValuationEngine.AlgorithmVersion, MembershipHash = $"m-{id:N}",
            SourceBarrierHash = $"s-{id:N}", SourceBarrierEvidenceJson = "[]", CalculatedAtUtc = Now, PublishedAtUtc = Now
        });
        return id;
    }

    private static void Member(FinancialIngestionDbContext db, Guid calculation, Guid company, decimal? pe, decimal? ps, decimal? equilibrium) =>
        db.CompanyIndustryRelativeValuations.Add(new CompanyIndustryRelativeValuationRow
        {
            Id = Guid.NewGuid(), CalculationId = calculation, CompanyId = company,
            PEPercent = pe, PSPercent = ps, EquilibriumPercent = equilibrium
        });
}
