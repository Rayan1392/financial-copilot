using FinancialCopilot.Application.FinancialData.FundPortfolio;
using FinancialCopilot.Application.FinancialData.FundPortfolio.Holders;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.Holders;
using FinancialCopilot.Infrastructure.Financial.GreenValueBuyers;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Providers.Persistence;
using Microsoft.Extensions.Caching.Memory;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 180 AC-05 against an isolated PostgreSQL database (FINANCIAL_COPILOT_TEST_POSTGRES_CONNECTION_STRING): two
/// funds over three report months, the IRO1 and IRO3 lines of one company, a line an admin mapped after import, a rights
/// line, a replaced (inactive) report and a month outside the window.
/// </summary>
[Collection(FundPortfolioImport179PostgreSqlCollection.Name)]
public sealed class FundHolders180PostgreSqlTests(FundPortfolioImport179PostgreSqlFixture fixture)
{
    private static readonly Guid CompanyId = Guid.NewGuid();
    private static readonly Guid Iro1 = Guid.NewGuid();
    private static readonly Guid Iro3 = Guid.NewGuid();
    private static readonly Guid Rights = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();
    private static readonly Guid Alpha = Guid.NewGuid();
    private static readonly Guid Beta = Guid.NewGuid();

    private static readonly (DateOnly Date, string Jalali) Mordad = (new DateOnly(2026, 8, 22), "1405/05/31");
    private static readonly (DateOnly Date, string Jalali) Shahrivar = (new DateOnly(2026, 9, 22), "1405/06/31");
    private static readonly (DateOnly Date, string Jalali) Mehr = (new DateOnly(2026, 10, 22), "1405/07/30");
    private static readonly (DateOnly Date, string Jalali) Aban = (new DateOnly(2026, 11, 21), "1405/08/30");

    private static readonly string MappedName = FundSecurityName.Normalize("فولاد مبارکه");
    private static readonly string UnknownName = FundSecurityName.Normalize("شرکت ناشناخته");

    [SkippableFact]
    public async Task TheCard_CountsTheShareOverTheWindow_FromTheActiveReports()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var catalog = database.CreateContext();
        await using var db = database.CreateProviderContext();
        await SeedAsync(catalog, db);
        var useCase = new GetFundHoldersCardUseCase(new EfCoreFundShareInstruments(catalog), new EfCoreFundHoldersQuery(db));

        var result = await useCase.ExecuteAsync(CompanyId, "فولاد", new FundHoldersRequest(FundHoldersMeasure.Overview, 3), CancellationToken.None);

        var card = Assert.IsType<FundHoldersCard>(result.Card);
        Assert.Equal(["1405/06/31", "1405/07/30", "1405/08/30"], card.Months.Select(month => month.PeriodEndJalali));
        Assert.Equal("فولاد مبارکه اصفهان", card.CompanyName);
        Assert.Equal((2, 2), (card.FundsOnFile, card.FundsInLatestMonth));
        // Alpha: IRO1 100 + IRO3 20 in Aban; the rights line and the replaced Aban report are not counted.
        var holder = Assert.Single(card.Holders);
        Assert.Equal((Alpha, 120m, 0.03m), (holder.FundId, holder.EndingQuantity, holder.EndingWeight));
        Assert.Equal([Alpha], card.Entries.Select(row => row.FundId));
        Assert.Equal(Mehr.Date, card.Entries[0].EventPeriodEnd);
        // Beta held the share under a name an admin mapped later, and sold it all in Mehr; Mordad is outside the window.
        Assert.Equal([Beta], card.Exits.Select(row => row.FundId));
        Assert.Equal(["Unchanged", "FullExit", "NotHeld"], card.Exits[0].History.Select(month => month.Change));
        Assert.Equal([Alpha], card.Buyers.Select(row => row.FundId));
        Assert.Equal(1_200m, card.Buyers[0].PurchaseAmount);
        Assert.Equal([Beta], card.Sellers.Select(row => row.FundId));
        Assert.Equal(new FundHoldersTiles(1, 1, 1, 1, -2_300m), card.Tiles);
        // The one unmapped share name in the window is reported, not counted.
        Assert.Equal(1, card.UnresolvedNotCounted);
    }

    [SkippableFact]
    public async Task TheInstruments_AreTheCompanysOrdinaryShares_OnEveryBoard()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var catalog = database.CreateContext();
        await using var db = database.CreateProviderContext();
        await SeedAsync(catalog, db);
        var instruments = new EfCoreFundShareInstruments(catalog);

        var byCompany = await instruments.FindAsync(CompanyId, "فولاد", CancellationToken.None);
        var bySymbol = await instruments.FindAsync(null, "فولاد", CancellationToken.None);
        var arabicLetters = await instruments.FindAsync(null, "فملی", CancellationToken.None);
        var unknown = await instruments.FindAsync(null, "اخزا", CancellationToken.None);

        Assert.Equal(new HashSet<Guid> { Iro1, Iro3 }, byCompany!.InstrumentIds.ToHashSet());
        Assert.Equal(new HashSet<Guid> { Iro1, Iro3 }, bySymbol!.InstrumentIds.ToHashSet());
        Assert.Equal([Other], arabicLetters!.InstrumentIds);
        Assert.Null(unknown);
    }

    [SkippableFact]
    public async Task AShareNoFundHeld_IsNoFundHolds_WithTheCoverage()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var catalog = database.CreateContext();
        await using var db = database.CreateProviderContext();
        await SeedAsync(catalog, db);
        catalog.TradingInstruments.Add(Instrument(Guid.NewGuid(), "IRO1KHZR0001", "خزر", null));
        await catalog.SaveChangesAsync();
        var useCase = new GetFundHoldersCardUseCase(new EfCoreFundShareInstruments(catalog), new EfCoreFundHoldersQuery(db));

        var result = await useCase.ExecuteAsync(null, "خزر", new FundHoldersRequest(FundHoldersMeasure.Holders, null), CancellationToken.None);

        Assert.Equal(FundHoldersFailure.NoFundHolds, result.Failure);
        Assert.Equal((2, 1), (result.FundsOnFile, result.MonthsRead));
    }

    [SkippableFact]
    public async Task BUG169_AThinNewestMonth_IsPartial_AndEachFundIsJudgedByItsNewestReport()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var catalog = database.CreateContext();
        await using var db = database.CreateProviderContext();
        await SeedAsync(catalog, db);

        // Two more funds file Aban (4 in Aban); only Delta files the newer Azar, an off-cycle report (1 of 4: partial).
        // Alpha holds فولاد in Aban and has not filed Azar.
        var azar = (new DateOnly(2026, 12, 12), "1405/09/21");
        var gamma = Guid.NewGuid();
        var delta = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        db.InvestmentFunds.AddRange(Fund(gamma, "گاما", now), Fund(delta, "دلتا", now));
        Lines(db, Report(db, gamma, Aban, active: true), gamma, Aban, 1, Other, null, 0, 5, 0.5m, 50m, purchase: 50m);
        Lines(db, Report(db, delta, Aban, active: true), delta, Aban, 1, Other, null, 0, 5, 0.5m, 50m, purchase: 50m);
        Lines(db, Report(db, delta, azar, active: true), delta, azar, 1, Other, null, 5, 5, 0.5m, 50m);
        await db.SaveChangesAsync();
        var useCase = new GetFundHoldersCardUseCase(new EfCoreFundShareInstruments(catalog), new EfCoreFundHoldersQuery(db));

        var holders = await useCase.ExecuteAsync(CompanyId, "فولاد", new FundHoldersRequest(FundHoldersMeasure.Holders, null), CancellationToken.None);
        var entries = await useCase.ExecuteAsync(CompanyId, "فولاد", new FundHoldersRequest(FundHoldersMeasure.Entries, null), CancellationToken.None);

        var card = Assert.IsType<FundHoldersCard>(holders.Card);
        Assert.Equal([("1405/08/30", false), ("1405/09/21", true)], card.Months.Select(month => (month.PeriodEndJalali, month.IsPartial)));
        Assert.Equal([Alpha], card.Holders.Select(row => row.FundId));
        Assert.Equal((4, 4, 1), (card.FundsOnFile, card.FundsInLatestMonth, holders.MonthsRead));
        var movement = Assert.IsType<FundHoldersCard>(entries.Card);
        Assert.Equal(card.Holders.Select(row => row.FundId), movement.Holders.Select(row => row.FundId));
        Assert.Equal(["1405/06/31", "1405/07/30", "1405/08/30", "1405/09/21"], movement.Months.Select(month => month.PeriodEndJalali));

        // Feature 184 reads the newest full month, not the partial Azar (AC-7).
        var green = await new EfCoreGreenValueFundBuyersQuery(new EfCoreFundShareInstruments(catalog), new EfCoreFundHoldersQuery(db))
            .ReadAsync(["IRO1FOLD0001"], CancellationToken.None);
        Assert.Equal(Aban.Date, green.Month!.PeriodEndDate);
    }

    [SkippableFact]
    public async Task BUG095_AShareRowWithoutIsin_ABaseNameMapping_AndANoSymbolMapping()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var catalog = database.CreateContext();
        await using var db = database.CreateProviderContext();
        await SeedAsync(catalog, db);

        // AC-08: a company whose share row has no ISIN, next to a TSETMC code row of the same company.
        var postBank = Guid.NewGuid();
        var postRow = Guid.NewGuid();
        catalog.Companies.Add(new NormalizedCompanyRow
        {
            Id = postBank, Name = "پست بانک ایران", ProviderName = "test", ExternalCompanyId = "PBAN", CompanySymbol = "وپست",
            TseSymbol = "وپست", LastSynchronizedAt = DateTimeOffset.UtcNow
        });
        await catalog.SaveChangesAsync();
        var inactivePostRow = Instrument(postRow, "", "وپست", postBank);
        inactivePostRow.IsActive = false;
        inactivePostRow.Name = "";
        catalog.TradingInstruments.AddRange(inactivePostRow, Instrument(Guid.NewGuid(), "", "17403065366457237", postBank));
        await catalog.SaveChangesAsync();

        // A third fund in Aban: the post bank line, a line whose base name an admin mapped («فولاد مبارکه»), and a line
        // marked «نماد بورسی ندارد».
        var gamma = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        db.InvestmentFunds.Add(Fund(gamma, "گاما", now));
        var gammaAban = Report(db, gamma, Aban, active: true);
        Lines(db, gammaAban, gamma, Aban, 1, postRow, null, 0, 70, 0.7m, 700m, purchase: 700m);
        Lines(db, gammaAban, gamma, Aban, 2, null, "فولاد مبارکه (فولاد)", 0, 40, 0.4m, 400m, purchase: 400m);
        Lines(db, gammaAban, gamma, Aban, 3, null, "سهم بی نماد", 0, 5, 0.05m, 50m, purchase: 50m);
        db.FundPortfolioGovernedMappings.Add(new FundPortfolioGovernedMappingRow
        {
            Id = Guid.NewGuid(), MappingType = FundPortfolioMappingReviewType.SecurityNameMapping, RawValue = FundSecurityName.Normalize("سهم بی نماد"),
            NormalizedValue = FundSecurityName.Normalize("سهم بی نماد"),
            ResolutionJson = "{\"tradingInstrumentId\":null,\"symbol\":null,\"linkedName\":null,\"noListedSymbol\":true}",
            IsApproved = true, ResolvedByActorId = "admin", ResolvedAtUtc = now
        });
        await db.SaveChangesAsync();

        var instruments = new EfCoreFundShareInstruments(catalog);
        var useCase = new GetFundHoldersCardUseCase(instruments, new EfCoreFundHoldersQuery(db));

        Assert.Equal([postRow], (await instruments.FindAsync(postBank, "وپست", CancellationToken.None))!.InstrumentIds);
        var post = Assert.IsType<FundHoldersCard>((await useCase.ExecuteAsync(postBank, "وپست", new FundHoldersRequest(FundHoldersMeasure.Holders, null), CancellationToken.None)).Card);
        Assert.Equal([gamma], post.Holders.Select(row => row.FundId));

        var folad = Assert.IsType<FundHoldersCard>((await useCase.ExecuteAsync(CompanyId, "فولاد", new FundHoldersRequest(FundHoldersMeasure.Overview, 3), CancellationToken.None)).Card);
        Assert.Equal(new HashSet<Guid> { Alpha, gamma }, folad.Holders.Select(row => row.FundId).ToHashSet());
        Assert.Equal(40m, folad.Holders.Single(row => row.FundId == gamma).EndingQuantity);
        // Only «شرکت ناشناخته» is still reported; the no-symbol line is not.
        Assert.Equal(1, folad.UnresolvedNotCounted);

        // AC-07: the import's symbol picker finds the row by the company name and shows that name; never the code row.
        var found = await new EfCoreFundSecurityCatalog(catalog, new MemoryCache(new MemoryCacheOptions()))
            .SearchAsync("پست بانک", FundInstrumentSearchKind.Security, 10, CancellationToken.None);
        var offered = Assert.Single(found);
        Assert.Equal(("وپست", "پست بانک ایران"), (offered.Symbol, offered.Name));
    }

    private static async Task SeedAsync(FinancialIngestionDbContext catalog, FinancialProviderDbContext db)
    {
        catalog.Companies.Add(new NormalizedCompanyRow
        {
            Id = CompanyId, Name = "فولاد مبارکه اصفهان", ProviderName = "test", ExternalCompanyId = "FOLD", CompanySymbol = "فولاد",
            TseSymbol = "فولاد", LastSynchronizedAt = DateTimeOffset.UtcNow
        });
        await catalog.SaveChangesAsync();
        catalog.TradingInstruments.AddRange(
            Instrument(Iro1, "IRO1FOLD0001", "فولاد", CompanyId),
            Instrument(Iro3, "IRO3FOLD0001", "فولاد", null),
            Instrument(Rights, "IRR1FOLD0101", "فولادح", CompanyId),
            // The catalog writes some symbols with the Arabic «ي» and «ك».
            Instrument(Other, "IRO1MSMI0001", "فملي", null));
        await catalog.SaveChangesAsync();

        var now = DateTimeOffset.UtcNow;
        db.InvestmentFunds.AddRange(Fund(Alpha, "آلفا", now), Fund(Beta, "بتا", now));

        // Alpha enters in Mehr (IRO1) and adds an IRO3 line in Aban; a rights line in Aban; a replaced Aban report.
        var alphaMehr = Report(db, Alpha, Mehr, active: true);
        Lines(db, alphaMehr, Alpha, Mehr, 1, Iro1, null, 0, 100, 2.0m, 1_000m, purchase: 1_000m);
        var alphaAban = Report(db, Alpha, Aban, active: true, revision: 2);
        Lines(db, alphaAban, Alpha, Aban, 1, Iro1, null, 100, 100, 2.5m, 1_100m);
        Lines(db, alphaAban, Alpha, Aban, 2, Iro3, null, 0, 20, 0.5m, 200m, purchase: 200m);
        Lines(db, alphaAban, Alpha, Aban, 3, Rights, null, 0, 50, 0.1m, 10m, purchase: 10m, type: FundEquitySecurityType.PreemptiveRight);
        var alphaOld = Report(db, Alpha, Aban, active: false, revision: 1);
        Lines(db, alphaOld, Alpha, Aban, 1, Iro1, null, 100, 999, 9m, 9_999m, purchase: 9_999m);

        // Beta holds under an unresolved name mapped later, sells it all in Mehr, and holds another share and an unknown name in Aban.
        var betaMordad = Report(db, Beta, Mordad, active: true);
        Lines(db, betaMordad, Beta, Mordad, 1, Iro1, null, 500, 300, 4m, 4_000m, sale: 2_000m);
        var betaShahrivar = Report(db, Beta, Shahrivar, active: true);
        Lines(db, betaShahrivar, Beta, Shahrivar, 1, null, "فولاد مبارکه", 300, 300, 3m, 3_000m);
        var betaMehr = Report(db, Beta, Mehr, active: true);
        Lines(db, betaMehr, Beta, Mehr, 1, null, "فولاد مبارکه", 300, 0, null, null, sale: 3_500m);
        var betaAban = Report(db, Beta, Aban, active: true);
        Lines(db, betaAban, Beta, Aban, 1, Other, null, 0, 10, 1m, 100m, purchase: 100m);
        Lines(db, betaAban, Beta, Aban, 2, null, "شرکت ناشناخته", 0, 10, 1m, 100m, purchase: 100m);

        db.FundPortfolioGovernedMappings.Add(new FundPortfolioGovernedMappingRow
        {
            Id = Guid.NewGuid(), MappingType = FundPortfolioMappingReviewType.SecurityNameMapping, RawValue = MappedName,
            NormalizedValue = "فولاد", ResolutionJson = $"{{\"tradingInstrumentId\":\"{Iro1:D}\",\"symbol\":\"فولاد\",\"linkedName\":null}}",
            IsApproved = true, ResolvedByActorId = "admin", ResolvedAtUtc = now
        });
        await db.SaveChangesAsync();
    }

    private static TradingInstrumentRow Instrument(Guid id, string isin, string symbol, Guid? company) => new()
    {
        Id = id, ProviderName = "test", ExternalInstrumentId = Guid.NewGuid(), InstrumentCode = Random.Shared.NextInt64(1, long.MaxValue),
        InstrumentIsin = isin, Symbol = symbol, Name = symbol, MarketCode = "1", InstrumentKind = "Share", NormalizedCompanyId = company,
        IsActive = true
    };

    private static InvestmentFundRow Fund(Guid id, string symbol, DateTimeOffset now) => new()
    {
        Id = id, FundName = $"صندوق {symbol}", NormalizedFundName = $"صندوق {symbol}", FundSymbol = symbol,
        ProviderName = FundMonthlyDisclosureProfile.ProviderName, IsActive = true, CreatedAtUtc = now, UpdatedAtUtc = now
    };

    private static Guid Report(FinancialProviderDbContext db, Guid fund, (DateOnly Date, string Jalali) month, bool active, int revision = 1)
    {
        var id = Guid.NewGuid();
        db.FundPortfolioReports.Add(new FundPortfolioReportRow
        {
            Id = id, FundId = fund, ProviderName = FundMonthlyDisclosureProfile.ProviderName, ReportType = FundPortfolioReportType.MonthlyPortfolio,
            PeriodEndDate = month.Date, PeriodEndJalali = month.Jalali, OriginalFileName = "report.xlsx", FileSha256 = id.ToString("N"),
            RawStorageKey = id.ToString("N"), RawMimeType = "application/vnd.ms-excel", ParserProfileVersion = FundMonthlyDisclosureProfile.Version,
            ParseStatus = FundPortfolioParseStatus.Parsed, SourceRevision = revision, ImportedAtUtc = DateTimeOffset.UtcNow, IsActive = active
        });
        return id;
    }

    private static void Lines(
        FinancialProviderDbContext db, Guid report, Guid fund, (DateOnly Date, string Jalali) month, int row, Guid? instrument, string? rawName,
        decimal beginning, decimal ending, decimal? weightPercent, decimal? value, decimal purchase = 0m, decimal sale = 0m,
        FundEquitySecurityType type = FundEquitySecurityType.OrdinaryEquity)
    {
        var sheet = Guid.NewGuid();
        var raw = rawName ?? instrument!.Value.ToString("N");
        var normalized = FundSecurityName.Normalize(raw);
        var resolution = instrument is null ? FundSecurityResolutionStatus.Unresolved : FundSecurityResolutionStatus.Resolved;
        db.FundEquityPeriodActivities.Add(new FundEquityPeriodActivityRow
        {
            Id = Guid.NewGuid(), ReportId = report, FundId = fund, PeriodContext = FundWorkbookPeriodContext.CurrentPeriod, PeriodEndDate = month.Date,
            SecurityType = type, TradingInstrumentId = instrument, RawSecurityName = raw, NormalizedSecurityName = normalized,
            PurchasedQuantity = purchase > 0 ? Math.Max(ending - beginning, 1m) : 0m, PurchaseCostAmount = purchase,
            SoldQuantity = sale > 0 ? beginning - ending : 0m, SaleProceedsAmount = sale, SourceLogicalRow = row, SourceSheetId = sheet,
            ImportedAtUtc = DateTimeOffset.UtcNow, ParserProfileVersion = FundMonthlyDisclosureProfile.Version
        });
        foreach (var (state, quantity, weight, amount) in new[] { (FundPositionState.Beginning, beginning, (decimal?)null, (decimal?)null), (FundPositionState.Ending, ending, weightPercent, value) })
            db.FundEquityPositionSnapshots.Add(new FundEquityPositionSnapshotRow
            {
                Id = Guid.NewGuid(), ReportId = report, FundId = fund, PeriodContext = FundWorkbookPeriodContext.CurrentPeriod, PeriodEndDate = month.Date,
                PositionState = state, SecurityType = type, TradingInstrumentId = instrument, RawSecurityName = raw, NormalizedSecurityName = normalized,
                Quantity = quantity, MarketOrNetSaleValue = amount, WeightOfTotalAssetsPercentage = weight, ResolutionStatus = resolution,
                SourceLogicalRow = row, SourceSheetId = sheet, ImportedAtUtc = DateTimeOffset.UtcNow, ParserProfileVersion = FundMonthlyDisclosureProfile.Version
            });
    }
}
