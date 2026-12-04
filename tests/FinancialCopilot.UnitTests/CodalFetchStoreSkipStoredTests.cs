using FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.Codal;
using FinancialCopilot.Infrastructure.Financial.Providers.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinancialCopilot.UnitTests;

/// <summary>Change «codal-fetch-skip-stored»: the store queries behind the skip rule and the stop point (SQLite).</summary>
public sealed class CodalFetchStoreSkipStoredTests : IAsyncLifetime
{
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private FinancialProviderDbContext db = null!;
    private static readonly DateOnly Aban30 = new(2026, 11, 21);
    private static readonly DateOnly Mehr30 = new(2026, 10, 22);

    public async Task InitializeAsync()
    {
        await connection.OpenAsync();
        db = new FinancialProviderDbContext(new DbContextOptionsBuilder<FinancialProviderDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        await db.DisposeAsync();
        await connection.DisposeAsync();
    }

    private EfCoreCodalFetchStore Store => new(db, NullLogger<EfCoreCodalFetchStore>.Instance);

    private async Task<Guid> FundAsync(string symbol)
    {
        var id = Guid.NewGuid();
        db.InvestmentFunds.Add(new InvestmentFundRow
        {
            Id = id, FundName = symbol, NormalizedFundName = symbol, FundSymbol = symbol, ProviderName = "MonthlyDisclosure", IsActive = true,
            CreatedAtUtc = DateTimeOffset.UtcNow, UpdatedAtUtc = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        return id;
    }

    private async Task ReportAsync(Guid fundId, DateOnly periodEnd, bool active, int revision = 1)
    {
        db.FundPortfolioReports.Add(new FundPortfolioReportRow
        {
            Id = Guid.NewGuid(), FundId = fundId, ProviderName = "MonthlyDisclosure", ReportType = default, PeriodEndDate = periodEnd,
            OriginalFileName = "f.xlsx", FileSha256 = Guid.NewGuid().ToString("N"), RawStorageKey = "k", RawMimeType = "x", ParserProfileVersion = "1",
            ParseStatus = active ? FundPortfolioParseStatus.Parsed : FundPortfolioParseStatus.Superseded, SourceRevision = revision,
            ImportedAtUtc = DateTimeOffset.UtcNow, IsActive = active
        });
        await db.SaveChangesAsync();
    }

    private static CodalFetchItem Item(Guid runId, long tracingNo, string attachmentId, Guid? fundId, CodalFetchOutcome outcome) =>
        new(Guid.NewGuid(), runId, tracingNo, attachmentId, "رویین", "d", "1405/08/30", false, fundId, null, outcome, null, null, null, null, null,
            DateTimeOffset.UtcNow);

    [Fact]
    public async Task History_HasActiveReportsOnly_SettledLetterFunds_AndLettersWaitingForAFund()
    {
        var food = await FundAsync("سورنافود");
        var royin = await FundAsync("رویین");
        await ReportAsync(food, Aban30, active: true);
        await ReportAsync(royin, Aban30, active: false);
        await ReportAsync(royin, Mehr30, active: true);
        var run = Guid.NewGuid();
        db.FundPortfolioCodalFetchRuns.Add(new FundPortfolioCodalFetchRunRow
        {
            Id = run, Status = CodalFetchRunStatus.Running, RequestedBy = "admin", MonthsBack = 1, CreatedAtUtc = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        await Store.AddItemAsync(Item(run, 10, "food", food, CodalFetchOutcome.Imported), CancellationToken.None);
        await Store.AddItemAsync(Item(run, 10, "omega", null, CodalFetchOutcome.FundNotRegistered), CancellationToken.None);
        await Store.AddItemAsync(Item(run, 11, "x", royin, CodalFetchOutcome.FundNotRegistered), CancellationToken.None);
        await Store.AddItemAsync(Item(run, 11, "x", royin, CodalFetchOutcome.Imported), CancellationToken.None);

        var history = await Store.GetLetterHistoryAsync([food, royin], [Aban30], [10, 11], CancellationToken.None);

        Assert.Equal([(food, Aban30)], history.ActivePeriods);
        Assert.Equal(new HashSet<(long, Guid)> { (10, food), (11, royin) }, history.SettledLetterFunds.ToHashSet());
        Assert.Equal([10L], history.LettersWithUnregisteredWorkbooks); // 11's workbook was settled later
    }
}
