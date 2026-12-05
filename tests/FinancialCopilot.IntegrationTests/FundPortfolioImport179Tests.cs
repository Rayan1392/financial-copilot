using System.Net;
using System.Net.Http.Headers;
using FinancialCopilot.Application.FinancialData.FundPortfolio;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Providers.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Npgsql;

namespace FinancialCopilot.IntegrationTests;

/// <summary>Feature 179 T5: every admin route of the monthly fund import refuses callers who are not data admins.</summary>
public sealed class FundPortfolioImport179EndpointTests(AdminDataOperationsApiFactory factory) : IClassFixture<AdminDataOperationsApiFactory>
{
    public static TheoryData<string, string> Routes => new()
    {
        { "POST", "/api/v1/admin/fund-portfolio-imports/preview" },
        { "POST", $"/api/v1/admin/fund-portfolio-imports/{Guid.NewGuid()}/confirm" },
        { "POST", "/api/v1/admin/fund-portfolio-imports/symbol-backfill" },
        { "POST", "/api/v1/admin/fund-portfolio-imports/symbol-backfill/choices" },
        { "POST", "/api/v1/admin/fund-portfolio-imports/unlisted-fund-cleanup" },
        { "GET", "/api/v1/admin/funds" },
        { "GET", $"/api/v1/admin/funds/{Guid.NewGuid()}" },
        { "PUT", $"/api/v1/admin/funds/{Guid.NewGuid()}" },
        { "GET", "/api/v1/admin/fund-portfolio-instruments?query=x&kind=fund" },
        { "DELETE", $"/api/v1/admin/funds/{Guid.NewGuid()}/reports/{Guid.NewGuid()}" }
    };

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task WithoutCredentials_IsUnauthorized(string method, string path)
    {
        using var client = factory.CreateClient();
        using var response = await client.SendAsync(Request(method, path));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task WithNormalUser_IsForbidden(string method, string path)
    {
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateWebAppToken(includeTenant: true));
        using var response = await client.SendAsync(Request(method, path));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private static HttpRequestMessage Request(string method, string path) => new(new HttpMethod(method), path)
    {
        Content = method == "GET" ? null : new StringContent("{}", System.Text.Encoding.UTF8, "application/json")
    };

    // Feature 179 slice 2: the month switch of the chat card needs a signed-in user and is closed while the switch is off.

    [Fact]
    public async Task CardMonth_WithoutCredentials_IsUnauthorized()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync($"/api/ai/v1/funds/{Guid.NewGuid()}/portfolio?periodEnd=2026-11-21");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task CardMonth_WhileSwitchedOff_IsServiceUnavailable()
    {
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateWebAppToken(includeTenant: true));
        using var response = await client.GetAsync($"/api/ai/v1/funds/{Guid.NewGuid()}/portfolio?periodEnd=2026-11-21");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }
}

/// <summary>
/// Feature 179 T5 against an isolated PostgreSQL database (FINANCIAL_COPILOT_TEST_POSTGRES_CONNECTION_STRING): the
/// migrations apply, a confirm is one transaction, and only one report per fund and month is active.
/// </summary>
[Collection(FundPortfolioImport179PostgreSqlCollection.Name)]
public sealed class FundPortfolioImport179PostgreSqlTests(FundPortfolioImport179PostgreSqlFixture fixture)
{
    private static readonly string Fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "FundPortfolio", "ahrom-1405-08.xlsx");

    private sealed record Harness(FinancialProviderDbContext Db, FinancialIngestionDbContext Catalog, Guid FundInstrument) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            await Catalog.DisposeAsync();
        }
    }

    private static async Task<Harness> HarnessAsync(LocalPostgreSqlTestDatabase database)
    {
        var catalog = database.CreateContext();
        var fundInstrument = Guid.NewGuid();
        catalog.TradingInstruments.Add(new TradingInstrumentRow
        {
            Id = fundInstrument, ProviderName = "test", ExternalInstrumentId = Guid.NewGuid(), InstrumentCode = 1, InstrumentIsin = "IRTKAHRM0001",
            Symbol = "اهرم", Name = "صندوق اهرمی مفید", MarketCode = "1", InstrumentKind = "Fund", IsActive = true
        });
        catalog.TradingInstruments.Add(new TradingInstrumentRow
        {
            Id = Guid.NewGuid(), ProviderName = "test", ExternalInstrumentId = Guid.NewGuid(), InstrumentCode = 2, InstrumentIsin = "IRO1FOLD0001",
            Symbol = "فولاد", Name = "فولاد مبارکه اصفهان", MarketCode = "1", InstrumentKind = "Share", IsActive = true
        });
        await catalog.SaveChangesAsync();
        return new Harness(database.CreateProviderContext(), catalog, fundInstrument);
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

    [SkippableFact]
    public async Task Confirm_StoresTheWholeReportInOneTransaction()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var harness = await HarnessAsync(database);
        var (preview, confirm, store) = UseCases(harness);

        var previewed = await preview.ExecuteAsync(File.ReadAllBytes(Fixture), "ahrom.xlsx", "", "admin", CancellationToken.None);
        var result = await confirm.ExecuteAsync(new FundImportConfirmRequest(previewed.Preview!.PreviewId, null,
            new FundImportNewFund(harness.FundInstrument, null, ["اهرم"]), [], false, "admin", "corr"), CancellationToken.None);

        Assert.Equal(FundImportOutcome.Imported, result.Outcome);
        Assert.Equal(1, await harness.Db.FundPortfolioReports.CountAsync(row => row.IsActive));
        // 112 equity rows and the one fixed-income row
        Assert.Equal(113, await harness.Db.FundEquityPeriodActivities.CountAsync(row => row.ReportId == result.ReportId));
        Assert.Equal(226, await harness.Db.FundEquityPositionSnapshots.CountAsync(row => row.ReportId == result.ReportId));
        Assert.True(await harness.Db.FundEquityPeriodActivities.AnyAsync(row => row.ReportId == result.ReportId && row.TradingInstrumentId != null));
        Assert.Equal(1, await harness.Db.FundPortfolioReportStatusHistory.CountAsync(row => row.ReportId == result.ReportId));
        var summary = Assert.Single(await store.ListFundSummariesAsync(CancellationToken.None));
        Assert.Equal(1, summary.MonthsOnFile);
        Assert.Equal("1405/08/30", summary.LastPeriodEndJalali);
    }

    [SkippableFact]
    public async Task Replace_LeavesOneActiveReportForTheMonth_AndTheIndexRefusesASecond()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var harness = await HarnessAsync(database);
        var (preview, confirm, _) = UseCases(harness);
        var bytes = File.ReadAllBytes(Fixture);
        var first = await preview.ExecuteAsync(bytes, "ahrom.xlsx", "", "admin", CancellationToken.None);
        var imported = await confirm.ExecuteAsync(new FundImportConfirmRequest(first.Preview!.PreviewId, null,
            new FundImportNewFund(harness.FundInstrument, null, []), [], false, "admin", "corr"), CancellationToken.None);

        // Same month, other bytes: a re-saved workbook (an extra zip comment changes the hash, not the content).
        var resaved = WithZipComment(bytes);
        var second = await preview.ExecuteAsync(resaved, "ahrom-v2.xlsx", "", "admin", CancellationToken.None);
        var refused = await confirm.ExecuteAsync(new FundImportConfirmRequest(second.Preview!.PreviewId, imported.FundId, null, [], false, "admin", "corr"), CancellationToken.None);
        var replaced = await confirm.ExecuteAsync(new FundImportConfirmRequest(second.Preview.PreviewId, imported.FundId, null, [], true, "admin", "corr"), CancellationToken.None);

        Assert.Equal(FundImportFailure.MonthExists, refused.Failure);
        Assert.Equal(FundImportOutcome.Replaced, replaced.Outcome);
        Assert.Equal(1, await harness.Db.FundPortfolioReports.CountAsync(row => row.IsActive));
        Assert.Equal(2, await harness.Db.FundPortfolioReports.CountAsync());

        var old = await harness.Db.FundPortfolioReports.SingleAsync(row => !row.IsActive);
        old.IsActive = true;
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => harness.Db.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(exception.InnerException).SqlState);
    }

    [SkippableFact]
    public async Task FailedCommit_LeavesNothingBehind()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var harness = await HarnessAsync(database);
        var (preview, confirm, _) = UseCases(harness);
        var previewed = await preview.ExecuteAsync(File.ReadAllBytes(Fixture), "ahrom.xlsx", "", "admin", CancellationToken.None);
        // A fund row with the same symbol, created behind the use case's back, makes the commit hit the unique index.
        harness.Db.InvestmentFunds.Add(new InvestmentFundRow
        {
            Id = Guid.NewGuid(), FundName = "x", NormalizedFundName = "x", FundSymbol = "اهرم", ProviderName = FundMonthlyDisclosureProfile.ProviderName,
            IsActive = false, CreatedAtUtc = DateTimeOffset.UtcNow, UpdatedAtUtc = DateTimeOffset.UtcNow
        });
        await harness.Db.SaveChangesAsync();
        harness.Db.ChangeTracker.Clear();

        var result = await confirm.ExecuteAsync(new FundImportConfirmRequest(previewed.Preview!.PreviewId, null,
            new FundImportNewFund(harness.FundInstrument, null, []), [], false, "admin", "corr"), CancellationToken.None);

        Assert.Equal(FundImportFailure.MonthExists, result.Failure);
        Assert.Equal(0, await harness.Db.FundPortfolioReports.CountAsync());
        Assert.Equal(0, await harness.Db.FundEquityPeriodActivities.CountAsync());
        Assert.Equal(0, await harness.Db.FundPortfolioReportSheets.CountAsync());
    }

    [SkippableFact]
    public async Task Card_ReadsTheStoredReport_WithTheFiguresOfTheWorkbook()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var harness = await HarnessAsync(database);
        var (preview, confirm, store) = UseCases(harness);
        var previewed = await preview.ExecuteAsync(File.ReadAllBytes(Fixture), "ahrom.xlsx", "", "admin", CancellationToken.None);
        var imported = await confirm.ExecuteAsync(new FundImportConfirmRequest(previewed.Preview!.PreviewId, null,
            new FundImportNewFund(harness.FundInstrument, null, ["اهرم مفید"]), [], false, "admin", "corr"), CancellationToken.None);
        var useCase = new GetFundPortfolioCardUseCase(store, new EfCoreFundSecurityCatalog(harness.Catalog, new MemoryCache(new MemoryCacheOptions())));

        var latest = await useCase.ExecuteAsync(imported.FundId!.Value, null, null, CancellationToken.None);
        var aban = await useCase.ExecuteAsync(imported.FundId.Value, null, new FundPortfolioMonthQuery(8, 1405), CancellationToken.None);
        var mehr = await useCase.ExecuteAsync(imported.FundId.Value, null, new FundPortfolioMonthQuery(7, 1405), CancellationToken.None);
        var unknown = await useCase.ExecuteAsync(Guid.NewGuid(), null, null, CancellationToken.None);
        var aliases = await new EfCoreFundAliasCatalog(harness.Db, new MemoryCache(new MemoryCacheOptions())).GetAsync(CancellationToken.None);

        // AC-11 through the database: the same figures as the workbook.
        var card = Assert.IsType<FundPortfolioCard>(latest.Card);
        Assert.Equal("۴۸٬۰۹۹", FundPortfolioTextComposer.BillionToman(card.TotalAssets!.Value));
        Assert.Equal("۴٬۶۴۱", FundPortfolioTextComposer.BillionToman(card.Purchases));
        Assert.Equal("۴٬۲۸۲", FundPortfolioTextComposer.BillionToman(card.Sales));
        Assert.Equal("۴۴٫۷٪", FundPortfolioTextComposer.Percent(card.TopTenWeight));
        Assert.Equal(104, card.HoldingsCount);
        Assert.Equal((6, 8, 41, 47), (card.Counts.NewEntries, card.Counts.FullExits, card.Counts.Increases, card.Counts.Decreases));
        Assert.Equal("none", card.PreviousMonth.Status);
        Assert.Equal("1405/08/30", Assert.Single(card.Months).PeriodEndJalali);
        Assert.Contains(card.Holdings, holding => holding.Symbol == "فولاد");
        Assert.Equal(card.ReportId, aban.Card?.ReportId);
        Assert.Equal(FundPortfolioCardFailure.MonthNotOnFile, mehr.Failure);
        Assert.Equal(FundPortfolioCardFailure.FundNotFound, unknown.Failure);
        var alias = Assert.Single(aliases);
        Assert.Equal(imported.FundId, alias.FundId);
        Assert.Contains(FundSecurityName.Normalize("اهرم مفید"), alias.Aliases);
    }

    [SkippableFact]
    public async Task BUG095_ANoSymbolChoice_IsSavedAndNotCounted_AndASavedMappingServesTheNameWithItsSymbolInParentheses()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var harness = await HarnessAsync(database);
        var (preview, confirm, store) = UseCases(harness);
        var previewed = (await preview.ExecuteAsync(File.ReadAllBytes(Fixture), "ahrom.xlsx", "", "admin", CancellationToken.None)).Preview!;
        var names = previewed.Unresolved.Select(line => line.NormalizedName).Distinct().ToArray();
        Assert.True(names.Length >= 2);
        var noSymbol = previewed.Unresolved.First(line => line.NormalizedName == names[0]);

        // AC-05: «نماد بورسی ندارد» is saved, and the stored report does not count the name in «بی‌نماد».
        var result = await confirm.ExecuteAsync(new FundImportConfirmRequest(previewed.PreviewId, null,
            new FundImportNewFund(harness.FundInstrument, null, []), [new FundImportMappingChoice(noSymbol.RawName, null, null, NoListedSymbol: true)],
            false, "admin", "corr"), CancellationToken.None);

        var saved = (await store.GetMappingsAsync([names[0]], CancellationToken.None))[names[0]];
        Assert.True(saved.NoListedSymbol);
        Assert.Null(saved.TradingInstrumentId);
        var report = Assert.Single(await store.ListReportsAsync(result.FundId!.Value, CancellationToken.None));
        Assert.Equal(names.Length - 1, result.UnresolvedCount);
        Assert.Equal(result.UnresolvedCount, report.UnresolvedCount);

        // AC-02: a mapping saved for the name without parentheses serves the name with them; the name's own mapping wins.
        var mes = Guid.NewGuid();
        var foladOwn = Guid.NewGuid();
        AddMapping(harness.Db, "صنایع آزمون نمونه", mes, "آزمون");
        AddMapping(harness.Db, "فلز آزمون نمونه", Guid.NewGuid(), "فلزآ");
        AddMapping(harness.Db, "فلز آزمون نمونه (فلزآ)", foladOwn, "فلزآ");
        await harness.Db.SaveChangesAsync();
        var withParentheses = FundSecurityName.Normalize("صنایع آزمون نمونه (آزمون)");
        var folad = FundSecurityName.Normalize("فلز آزمون نمونه (فلزآ)");

        var mappings = await store.GetMappingsAsync([withParentheses, folad, FundSecurityName.Normalize("نام بی‌نگاشت (x)")], CancellationToken.None);

        Assert.Equal(2, mappings.Count);
        Assert.Equal((withParentheses, mes), (mappings[withParentheses].NormalizedName, mappings[withParentheses].TradingInstrumentId));
        Assert.Equal(foladOwn, mappings[folad].TradingInstrumentId);
    }

    // ---- Change delete-report ----

    private static FundAdminUseCases Admin(Harness harness, EfCoreFundPortfolioImportStore store) =>
        new(store, new EfCoreFundSecurityCatalog(harness.Catalog, new MemoryCache(new MemoryCacheOptions())),
            new MemoryCacheFundPortfolioChangeNotifier(new MemoryCache(new MemoryCacheOptions())), TimeProvider.System);

    private static async Task<int> OwnedRowsAsync(FinancialProviderDbContext db, Guid reportId)
    {
        var total = 0;
        foreach (var table in EfCoreFundPortfolioImportStore.ReportOwnedTables(db))
            total += await db.Database.SqlQueryRaw<int>(string.Concat("SELECT COUNT(*)::int AS \"Value\" FROM ", table, " WHERE \"ReportId\" = {0}"), reportId).SingleAsync();
        return total;
    }

    [SkippableFact]
    public async Task DeleteReport_RemovesEveryRowOfIt_KeepsTheFundAndMappings_AndTheFileCanBeImportedAgain()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var harness = await HarnessAsync(database);
        var (preview, confirm, store) = UseCases(harness);
        var bytes = File.ReadAllBytes(Fixture);
        var first = (await preview.ExecuteAsync(bytes, "ahrom.xlsx", "", "admin", CancellationToken.None)).Preview!;
        var mapped = first.Unresolved[0];
        var imported = await confirm.ExecuteAsync(new FundImportConfirmRequest(first.PreviewId, null,
            new FundImportNewFund(harness.FundInstrument, null, []), [new FundImportMappingChoice(mapped.RawName, null, null, NoListedSymbol: true)],
            false, "admin", "corr"), CancellationToken.None);
        var reportId = imported.ReportId!.Value;
        Assert.True(await OwnedRowsAsync(harness.Db, reportId) > 200);
        var admin = Admin(harness, store);

        // AC-04: another fund's id finds nothing and deletes nothing.
        Assert.Null(await admin.DeleteReportAsync(Guid.NewGuid(), reportId, "admin-2", "corr-x", CancellationToken.None));
        var deleted = await admin.DeleteReportAsync(imported.FundId!.Value, reportId, "admin-2", "corr-delete", CancellationToken.None);
        var again = await admin.DeleteReportAsync(imported.FundId.Value, reportId, "admin-2", "corr-again", CancellationToken.None);

        // AC-01
        Assert.Equal((true, 113), (deleted!.WasActive, deleted.LineCount));
        Assert.Null(again);
        Assert.Equal(0, await harness.Db.FundPortfolioReports.CountAsync());
        Assert.Equal(0, await OwnedRowsAsync(harness.Db, reportId));
        Assert.Equal(0, await harness.Db.FundPortfolioImportPreviews.CountAsync(row => row.ConfirmedReportId == reportId));
        var fund = Assert.Single(await store.ListFundSummariesAsync(CancellationToken.None));
        Assert.Equal((imported.FundId, 0), (fund.Fund.FundId, fund.MonthsOnFile));
        Assert.True((await store.GetMappingsAsync([mapped.NormalizedName], CancellationToken.None))[mapped.NormalizedName].NoListedSymbol);
        // AC-05: nothing uses the bytes any more.
        Assert.Equal(0, await harness.Db.FundPortfolioWorkbookFiles.CountAsync());
        // AC-07
        var audit = await harness.Db.FundPortfolioOperationAudits.SingleAsync(row => row.EventType == "MonthlyReportDeleted");
        Assert.Equal((reportId, "admin-2", "corr-delete"), (audit.ReportId, audit.ActorId, audit.CorrelationId));
        Assert.Contains("1405/08/30", audit.Summary);

        // AC-02: the same file is a new import again.
        var second = (await preview.ExecuteAsync(bytes, "ahrom.xlsx", "", "admin", CancellationToken.None)).Preview!;
        Assert.Null(second.AlreadyImported);
        Assert.Null(second.ExistingMonth);
        var reimported = await confirm.ExecuteAsync(new FundImportConfirmRequest(second.PreviewId, imported.FundId, null, [], false, "admin", "corr"), CancellationToken.None);
        Assert.Equal(FundImportOutcome.Imported, reimported.Outcome);
    }

    [SkippableFact]
    public async Task DeleteReport_OfTheActiveRevision_LeavesTheReplacedOneInactive_AndKeepsItsFile()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var harness = await HarnessAsync(database);
        var (preview, confirm, store) = UseCases(harness);
        var bytes = File.ReadAllBytes(Fixture);
        var first = await preview.ExecuteAsync(bytes, "ahrom.xlsx", "", "admin", CancellationToken.None);
        var original = await confirm.ExecuteAsync(new FundImportConfirmRequest(first.Preview!.PreviewId, null,
            new FundImportNewFund(harness.FundInstrument, null, []), [], false, "admin", "corr"), CancellationToken.None);
        var second = await preview.ExecuteAsync(WithZipComment(bytes), "ahrom-v2.xlsx", "", "admin", CancellationToken.None);
        var replaced = await confirm.ExecuteAsync(new FundImportConfirmRequest(second.Preview!.PreviewId, original.FundId, null, [], true, "admin", "corr"), CancellationToken.None);

        var deleted = await Admin(harness, store).DeleteReportAsync(original.FundId!.Value, replaced.ReportId!.Value, "admin", "corr", CancellationToken.None);

        // AC-03 and OQ-326: the replaced revision is not made active again.
        Assert.NotNull(deleted);
        var left = await harness.Db.FundPortfolioReports.SingleAsync();
        Assert.Equal((original.ReportId, false), (left.Id, left.IsActive));
        Assert.True(await OwnedRowsAsync(harness.Db, original.ReportId!.Value) > 200);
        // AC-05: the first file is still used by the replaced revision; the second file is gone.
        Assert.Equal([left.FileSha256], await harness.Db.FundPortfolioWorkbookFiles.Select(row => row.FileSha256).ToListAsync());
    }

    private static void AddMapping(FinancialProviderDbContext db, string name, Guid instrument, string symbol) =>
        db.FundPortfolioGovernedMappings.Add(new FundPortfolioGovernedMappingRow
        {
            Id = Guid.NewGuid(), MappingType = FundPortfolioMappingReviewType.SecurityNameMapping, RawValue = FundSecurityName.Normalize(name),
            NormalizedValue = symbol, ResolutionJson = $"{{\"tradingInstrumentId\":\"{instrument:D}\",\"symbol\":\"{symbol}\",\"linkedName\":null}}",
            IsApproved = true, ResolvedByActorId = "admin", ResolvedAtUtc = DateTimeOffset.UtcNow
        });

    private static byte[] WithZipComment(byte[] zip)
    {
        // The end-of-central-directory record ends with a two-byte comment length; append a one-byte comment.
        var copy = zip.ToList();
        var length = copy.Count;
        copy[length - 2] = 1;
        copy[length - 1] = 0;
        copy.Add((byte)'x');
        return copy.ToArray();
    }
}

[CollectionDefinition(Name)]
public sealed class FundPortfolioImport179PostgreSqlCollection : ICollectionFixture<FundPortfolioImport179PostgreSqlFixture>
{
    public const string Name = "Feature 179 local PostgreSQL";
}

public sealed class FundPortfolioImport179PostgreSqlFixture : IAsyncLifetime
{
    private const string ConnectionStringVariable = "FINANCIAL_COPILOT_TEST_POSTGRES_CONNECTION_STRING";
    private NpgsqlConnectionStringBuilder? admin;

    public string? UnavailableReason { get; private set; }

    public async Task InitializeAsync()
    {
        var configured = Environment.GetEnvironmentVariable(ConnectionStringVariable);
        if (string.IsNullOrWhiteSpace(configured))
        {
            UnavailableReason = $"Set {ConnectionStringVariable} to an isolated local PostgreSQL admin connection string.";
            return;
        }

        try
        {
            admin = new NpgsqlConnectionStringBuilder(configured);
            if (string.IsNullOrWhiteSpace(admin.Database) || admin.Database.StartsWith("financial_copilot", StringComparison.OrdinalIgnoreCase))
            {
                UnavailableReason = "Feature 179 requires an isolated PostgreSQL administrative database, not the application database.";
                admin = null;
                return;
            }

            await using var connection = new NpgsqlConnection(admin.ConnectionString);
            await connection.OpenAsync();
        }
        catch (Exception exception)
        {
            UnavailableReason = $"Local PostgreSQL is unavailable: {exception.GetType().Name}: {exception.Message}";
            admin = null;
        }
    }

    public Task DisposeAsync() => Task.CompletedTask;

    public async Task<LocalPostgreSqlTestDatabase> CreateDatabaseAsync()
    {
        Skip.If(UnavailableReason is not null, UnavailableReason);
        var databaseName = $"feature179_{Guid.NewGuid():N}";
        await using (var connection = new NpgsqlConnection(admin!.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = $"CREATE DATABASE \"{databaseName}\"";
            await command.ExecuteNonQueryAsync();
        }

        var target = new NpgsqlConnectionStringBuilder(admin.ConnectionString) { Database = databaseName, Pooling = false };
        var database = new LocalPostgreSqlTestDatabase(admin.ConnectionString, databaseName, target.ConnectionString);
        await using (var context = database.CreateProviderContext()) await context.Database.MigrateAsync();
        await using (var context = database.CreateContext()) await context.Database.MigrateAsync();
        return database;
    }
}
