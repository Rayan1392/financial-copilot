using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.CyclicalWavesV2;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.Holders;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;
using FinancialCopilot.Infrastructure.Financial.GreenValueBuyers;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Providers.Persistence;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 184 AC-03 and AC-04 against an isolated PostgreSQL database (FINANCIAL_COPILOT_TEST_POSTGRES_CONNECTION_STRING):
/// the gauge source read from the Feature 148 latest-state tables, and the latest month's fund lines of the all-green
/// shares (IRO1 + IRO3 of one issuer, a rights line, a bonus line, an unknown name, and a fund that has not filed yet).
/// </summary>
[Collection(FundPortfolioImport179PostgreSqlCollection.Name)]
public sealed class GreenValueBuyers184PostgreSqlTests(FundPortfolioImport179PostgreSqlFixture fixture)
{
    private static readonly (DateOnly Date, string Jalali) Mehr = (new DateOnly(2026, 10, 22), "1405/07/30");
    private static readonly (DateOnly Date, string Jalali) Aban = (new DateOnly(2026, 11, 21), "1405/08/30");

    [SkippableFact]
    public async Task TheSourceReader_ReadsTheGaugesOfEveryUniqueActiveTicker_AndCountsTheRest()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var catalog = database.CreateContext();
        var now = DateTimeOffset.UtcNow;

        var akhaberCompany = Company(catalog, "مخابرات ایران", "اخابر");
        var foladCompany = Company(catalog, "فولاد مبارکه اصفهان", "فولاد");
        await catalog.SaveChangesAsync();
        catalog.TradingInstruments.AddRange(
            Instrument(Guid.NewGuid(), "IRO1MKBT0001", "اخابر", akhaberCompany),
            Instrument(Guid.NewGuid(), "IRO1FOLD0001", "فولاد", foladCompany));

        var akhaber = Ticker(catalog, "اخابر", "IRO1MKBT0001", now);
        var folad = Ticker(catalog, "فولاد", " iro1fold0001 ", now);
        Ticker(catalog, "دوگانه۱", "IRO1DUPL0001", now);
        Ticker(catalog, "دوگانه۲", "iro1dupl0001", now);
        Ticker(catalog, "بی‌شناسه", null, now);
        Ticker(catalog, "غیرفعال", "IRO1INAC0001", now, active: false);
        await catalog.SaveChangesAsync();

        catalog.CyclicalWavesV2GaugeAvailability.AddRange(
            new CyclicalWavesV2GaugeAvailabilityRow { TickerId = akhaber, HasPe = true, HasPs = true, LastFetchedAtUtc = now },
            new CyclicalWavesV2GaugeAvailabilityRow { TickerId = folad, HasPe = true, HasPs = false, LastFetchedAtUtc = now });
        catalog.CyclicalWavesV2GaugeDetails.AddRange(
            Detail(akhaber, "PE", 2, "5.6", "8.2", now),
            Detail(akhaber, "PS", 1, "1.1", "1.9", now.AddMinutes(-5)),
            Detail(folad, "PE", 3, "9.4", "8.0", now),
            // Availability says folad has no P/S, so a stale row is not read.
            Detail(folad, "PS", 1, "0.5", "2.0", now));
        catalog.CyclicalWavesV2EquilibriumRanges.AddRange(
            new CyclicalWavesV2EquilibriumRangeRow
            {
                TickerId = akhaber, HasRange = true, DetailsFetchedAtUtc = now, Min = ExactDecimal.Parse("1500"),
                Avg = ExactDecimal.Parse("2100"), Max = ExactDecimal.Parse("2800"), FetchedAtUtc = now
            },
            new CyclicalWavesV2EquilibriumRangeRow { TickerId = folad, HasRange = false, FetchedAtUtc = now });
        await catalog.SaveChangesAsync();

        var set = await new EfCoreGreenValuationSourceReader(catalog).ReadAsync(CancellationToken.None);

        // Two tickers share an ISIN once trimmed and upper-cased, and one has none: three tickers stand for no single share.
        Assert.Equal(3, set.Unmatched);
        Assert.Equal(["IRO1FOLD0001", "IRO1MKBT0001"], set.Rows.Select(row => row.Isin).Order(StringComparer.Ordinal));
        var a = set.Rows.Single(row => row.Isin == "IRO1MKBT0001");
        Assert.Equal(("اخابر", "مخابرات ایران"), (a.Ticker, a.CompanyName));
        Assert.Equal((2, 5.6m, 8.2m), (a.PeStatus, a.PeToday, a.PeMean));
        Assert.Equal((1, 1.1m, 1.9m), (a.PsStatus, a.PsToday, a.PsMean));
        Assert.Equal(2100m, a.EquilibriumMedian);
        Assert.NotNull(a.GaugesFetchedAtUtc);
        var f = set.Rows.Single(row => row.Isin == "IRO1FOLD0001");
        Assert.Equal("فولاد مبارکه اصفهان", f.CompanyName);
        Assert.Equal(3, f.PeStatus);
        Assert.Null(f.PsStatus);
        Assert.Null(f.EquilibriumMedian);
    }

    [SkippableFact]
    public async Task TheFundQuery_ReadsTheLatestMonth_OfTheFundsThatFiledIt_WithoutRightsOrBonusLines()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var catalog = database.CreateContext();
        await using var db = database.CreateProviderContext();
        var now = DateTimeOffset.UtcNow;

        var akhaberCompany = Company(catalog, "مخابرات ایران", "اخابر");
        var foladCompany = Company(catalog, "فولاد مبارکه اصفهان", "فولاد");
        await catalog.SaveChangesAsync();
        var iro1 = Guid.NewGuid();
        var iro3 = Guid.NewGuid();
        var rights = Guid.NewGuid();
        var foladId = Guid.NewGuid();
        catalog.TradingInstruments.AddRange(
            Instrument(iro1, "IRO1MKBT0001", "اخابر", akhaberCompany),
            // The IRO3 board has no company link; it is the same issuer by ISIN characters 5–8.
            Instrument(iro3, "IRO3MKBT0001", "اخابر", null),
            Instrument(rights, "IRR1MKBT0101", "اخابرح", akhaberCompany),
            Instrument(foladId, "IRO1FOLD0001", "فولاد", foladCompany));
        await catalog.SaveChangesAsync();

        var alpha = Guid.NewGuid();
        var beta = Guid.NewGuid();
        var late = Guid.NewGuid();
        db.InvestmentFunds.AddRange(Fund(alpha, "آلفا", now), Fund(beta, "بتا", now), Fund(late, "دیرکرد", now));
        var alphaAban = Report(db, alpha, Aban);
        Line(db, alphaAban, alpha, Aban, 1, iro1, null, purchasedQuantity: 100, purchase: 1_000m, sale: 200m, weightPercent: 2m);
        Line(db, alphaAban, alpha, Aban, 2, iro3, null, purchasedQuantity: 30, purchase: 300m, weightPercent: 0.5m);
        Line(db, alphaAban, alpha, Aban, 3, rights, null, purchasedQuantity: 50, purchase: 50m, type: FundEquitySecurityType.PreemptiveRight);
        // A bonus line: shares in, no cost; not a purchase.
        Line(db, alphaAban, alpha, Aban, 4, foladId, null, purchasedQuantity: 10, purchase: 0m, weightPercent: 1m);
        var betaAban = Report(db, beta, Aban);
        Line(db, betaAban, beta, Aban, 1, foladId, null, purchasedQuantity: 40, purchase: 500m, sale: 100m, weightPercent: 3m);
        Line(db, betaAban, beta, Aban, 2, null, "شرکت ناشناخته", purchasedQuantity: 5, purchase: 50m);
        // The late fund filed Mehr only: it is not in Aban's list.
        var lateMehr = Report(db, late, Mehr);
        Line(db, lateMehr, late, Mehr, 1, iro1, null, purchasedQuantity: 99, purchase: 999m);
        await db.SaveChangesAsync();

        var query = new EfCoreGreenValueFundBuyersQuery(new EfCoreFundShareInstruments(catalog), new EfCoreFundHoldersQuery(db));
        var source = await query.ReadAsync(["IRO1MKBT0001", "IRO1FOLD0001"], CancellationToken.None);

        Assert.Equal(Aban.Date, source.Month!.PeriodEndDate);
        Assert.Equal(new HashSet<Guid> { alpha, beta }, source.FundsFiled.Select(fund => fund.FundId).ToHashSet());
        Assert.DoesNotContain(source.Lines, line => line.FundId == late);
        var sums = source.Lines
            .GroupBy(line => (line.FundId, line.Isin))
            .ToDictionary(group => group.Key, group => (group.Sum(line => line.PurchaseAmount), group.Sum(line => line.SaleAmount)));
        // IRO1 + IRO3 of اخابر count as one share; the rights line is left out.
        Assert.Equal((1_300m, 200m), sums[(alpha, "IRO1MKBT0001")]);
        Assert.Equal((0m, 0m), sums[(alpha, "IRO1FOLD0001")]);
        Assert.Equal((500m, 100m), sums[(beta, "IRO1FOLD0001")]);
        Assert.Equal(3, sums.Count);
        Assert.Equal(1, source.UnresolvedNotCounted);
    }

    [SkippableFact]
    public async Task TheFundQuery_WithNoReports_ReturnsNoMonth()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var catalog = database.CreateContext();
        await using var db = database.CreateProviderContext();
        catalog.TradingInstruments.Add(Instrument(Guid.NewGuid(), "IRO1MKBT0001", "اخابر", null));
        await catalog.SaveChangesAsync();

        var source = await new EfCoreGreenValueFundBuyersQuery(new EfCoreFundShareInstruments(catalog), new EfCoreFundHoldersQuery(db))
            .ReadAsync(["IRO1MKBT0001"], CancellationToken.None);

        Assert.Null(source.Month);
        Assert.Empty(source.Lines);
    }

    private static Guid Company(FinancialIngestionDbContext catalog, string name, string symbol)
    {
        var id = Guid.NewGuid();
        catalog.Companies.Add(new NormalizedCompanyRow
        {
            Id = id, Name = name, ProviderName = "test", ExternalCompanyId = id.ToString("N")[..8], CompanySymbol = symbol, TseSymbol = symbol,
            LastSynchronizedAt = DateTimeOffset.UtcNow
        });
        return id;
    }

    private static TradingInstrumentRow Instrument(Guid id, string isin, string symbol, Guid? company) => new()
    {
        Id = id, ProviderName = "test", ExternalInstrumentId = Guid.NewGuid(), InstrumentCode = Random.Shared.NextInt64(1, long.MaxValue),
        InstrumentIsin = isin, Symbol = symbol, Name = symbol, MarketCode = "1", InstrumentKind = "Share", NormalizedCompanyId = company,
        IsActive = true
    };

    private static Guid Ticker(FinancialIngestionDbContext catalog, string ticker, string? isin, DateTimeOffset now, bool active = true)
    {
        var id = Guid.NewGuid();
        catalog.CyclicalWavesV2Tickers.Add(new CyclicalWavesV2TickerRow
        {
            Id = id, Ticker = ticker, NormalizedTicker = ticker, Enticker = isin, IsActive = active, CreatedAt = now, UpdatedAt = now,
            LastSeenInCatalogAt = now
        });
        return id;
    }

    private static CyclicalWavesV2GaugeDetailRow Detail(Guid ticker, string type, int status, string close, string avg, DateTimeOffset fetched) => new()
    {
        TickerId = ticker, GaugeType = type, Status = status, Close = ExactDecimal.Parse(close), Start = ExactDecimal.Parse("1"),
        End = ExactDecimal.Parse("1"), Min = ExactDecimal.Parse("0.1"), Avg = ExactDecimal.Parse(avg), Max = ExactDecimal.Parse("50"),
        FetchedAtUtc = fetched
    };

    private static InvestmentFundRow Fund(Guid id, string symbol, DateTimeOffset now) => new()
    {
        Id = id, FundName = $"صندوق {symbol}", NormalizedFundName = $"صندوق {symbol}", FundSymbol = symbol,
        ProviderName = FundMonthlyDisclosureProfile.ProviderName, IsActive = true, CreatedAtUtc = now, UpdatedAtUtc = now
    };

    private static Guid Report(FinancialProviderDbContext db, Guid fund, (DateOnly Date, string Jalali) month)
    {
        var id = Guid.NewGuid();
        db.FundPortfolioReports.Add(new FundPortfolioReportRow
        {
            Id = id, FundId = fund, ProviderName = FundMonthlyDisclosureProfile.ProviderName, ReportType = FundPortfolioReportType.MonthlyPortfolio,
            PeriodEndDate = month.Date, PeriodEndJalali = month.Jalali, OriginalFileName = "report.xlsx", FileSha256 = id.ToString("N"),
            RawStorageKey = id.ToString("N"), RawMimeType = "application/vnd.ms-excel", ParserProfileVersion = FundMonthlyDisclosureProfile.Version,
            ParseStatus = FundPortfolioParseStatus.Parsed, SourceRevision = 1, ImportedAtUtc = DateTimeOffset.UtcNow, IsActive = true
        });
        return id;
    }

    private static void Line(
        FinancialProviderDbContext db, Guid report, Guid fund, (DateOnly Date, string Jalali) month, int row, Guid? instrument, string? rawName,
        decimal purchasedQuantity, decimal purchase, decimal sale = 0m, decimal? weightPercent = null,
        FundEquitySecurityType type = FundEquitySecurityType.OrdinaryEquity)
    {
        var sheet = Guid.NewGuid();
        var raw = rawName ?? instrument!.Value.ToString("N");
        var normalized = FundSecurityName.Normalize(raw);
        var resolution = instrument is null ? FundSecurityResolutionStatus.Unresolved : FundSecurityResolutionStatus.Resolved;
        var soldQuantity = sale > 0 ? 1m : 0m;
        db.FundEquityPeriodActivities.Add(new FundEquityPeriodActivityRow
        {
            Id = Guid.NewGuid(), ReportId = report, FundId = fund, PeriodContext = FundWorkbookPeriodContext.CurrentPeriod, PeriodEndDate = month.Date,
            SecurityType = type, TradingInstrumentId = instrument, RawSecurityName = raw, NormalizedSecurityName = normalized,
            PurchasedQuantity = purchasedQuantity, PurchaseCostAmount = purchase, SoldQuantity = soldQuantity, SaleProceedsAmount = sale,
            SourceLogicalRow = row, SourceSheetId = sheet, ImportedAtUtc = DateTimeOffset.UtcNow, ParserProfileVersion = FundMonthlyDisclosureProfile.Version
        });
        var ending = purchasedQuantity - soldQuantity;
        foreach (var (state, quantity, weight) in new[] { (FundPositionState.Beginning, 0m, (decimal?)null), (FundPositionState.Ending, ending, weightPercent) })
            db.FundEquityPositionSnapshots.Add(new FundEquityPositionSnapshotRow
            {
                Id = Guid.NewGuid(), ReportId = report, FundId = fund, PeriodContext = FundWorkbookPeriodContext.CurrentPeriod, PeriodEndDate = month.Date,
                PositionState = state, SecurityType = type, TradingInstrumentId = instrument, RawSecurityName = raw, NormalizedSecurityName = normalized,
                Quantity = quantity, MarketOrNetSaleValue = state == FundPositionState.Ending ? purchase : null, WeightOfTotalAssetsPercentage = weight,
                ResolutionStatus = resolution, SourceLogicalRow = row, SourceSheetId = sheet, ImportedAtUtc = DateTimeOffset.UtcNow,
                ParserProfileVersion = FundMonthlyDisclosureProfile.Version
            });
    }
}
