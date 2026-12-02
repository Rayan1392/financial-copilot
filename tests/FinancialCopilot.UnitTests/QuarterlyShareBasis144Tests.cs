using System.Globalization;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Infrastructure;
using FinancialCopilot.Infrastructure.Financial.Ingestion;
using FinancialCopilot.Infrastructure.Financial.Ingestion.NadpcoApi;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 144 change «market-share-count-eps-basis».</summary>
public sealed class QuarterlyShareBasis144Tests
{
    private const decimal StatementThousand = 47_616_343m;
    private const string ExternalCompanyId = "issuer-1";
    private const string SharesTitle = "تعداد سهام شرکت - به هزار سهم";
    private const string NotePrefix = "مبنای EPS مقایسه‌ای: تعداد سهام بازار";
    private static readonly Guid GroupId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly DateOnly Fy1404 = Jalali(1404, 1, 1);
    private static readonly DateOnly Fy1405 = Jalali(1405, 1, 1);
    private static readonly DateTimeOffset ObservedAt = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    // ----- rule -----

    [Fact]
    public void LargerMarketCountBecomesTheBasisOfEveryQuarterAndLeavesMoneyRowsAlone()
    {
        var baseline = Normalize(null);
        var result = Normalize(Market(60_000_000_000m));

        Assert.All(Row(result, 153).Cells.Values, cell => Assert.Equal(60_000_000m, cell.Value));
        Assert.Equal(99m, Cell(baseline, 160, "1404 Q4").Value);
        var eps = Cell(result, 160, "1404 Q4");
        Assert.Equal(79m, eps.Value);
        Assert.Equal(Cell(baseline, 143, "1404 Q4").Value, Cell(result, 143, "1404 Q4").Value);
        Assert.Equal(
            baseline.Rows.Where(row => row.SourceItemId is not (153 or 160)).SelectMany(row => row.Cells.Values.Select(cell => cell.Value)),
            result.Rows.Where(row => row.SourceItemId is not (153 or 160)).SelectMany(row => row.Cells.Values.Select(cell => cell.Value)));

        var evidence = eps.ComparableEvidence!;
        Assert.Equal("market_share_count", evidence.Method);
        Assert.Equal("market_issued_shares", evidence.ShareBasisType);
        Assert.Equal("market_share_count_applied", evidence.Reconciliation);
        Assert.Equal(60_000_000m, evidence.ShareBasisThousand);
        Assert.Equal(60_000_000_000m, evidence.MarketTotalShares);
        Assert.Equal(ObservedAt, evidence.MarketShareCountObservedAt);
        Assert.Equal(60_000_000m, evidence.RegisteredCapitalMillionRials);
        Assert.Equal(StatementThousand, evidence.RawReferenceShareCountThousand);
        Assert.Equal("ComparableStandaloneAttributableProfitPerMarketShareCount", eps.NormalizationPolicy);
        Assert.Equal("MarketShareCountBasis", Cell(result, 153, "1404 Q4").NormalizationPolicy);
        Assert.Equal(
            "مبنای EPS مقایسه‌ای: تعداد سهام بازار (TSETMC) ۶۰٬۰۰۰٬۰۰۰ هزار سهم، معادل سرمایهٔ ۶۰٬۰۰۰٬۰۰۰ میلیون ریال با ارزش اسمی ۱٬۰۰۰ ریال برای هر سهم. گزارش آخر: ۴۷٬۶۱۶٬۳۴۳ هزار سهم.",
            result.ShareBasisNoteFa);
        Assert.Null(baseline.ShareBasisNoteFa);
    }

    [Theory]
    [InlineData(47_616_343_000)] // equal
    [InlineData(47_616_343_999)] // equal after rounding down to whole thousands
    [InlineData(8_400_000_000)] // smaller: the market is taken as lagging
    [InlineData(999)] // below one thousand shares
    public void MarketCountThatIsNotLargerKeepsTodaysTable(long totalShares) =>
        AssertSameTable(Normalize(null), Normalize(Market(totalShares)));

    [Fact]
    public void RequestForAPastPeriodKeepsTheStatementBasis()
    {
        var endingPeriod = Jalali(1404, 12, 29);

        AssertSameTable(Normalize(null, endingPeriod: endingPeriod),
            Normalize(Market(90_000_000_000m), endingPeriod: endingPeriod));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    public void NewestReportWithoutAUsableCountUsesTheMarketCountEvenWhenSmaller(int? newestStatementShares)
    {
        var reports = Reports().Select(report => report.PeriodStart == Fy1405 && report.PeriodMonths == 6
            ? WithShares(report, newestStatementShares)
            : report).ToArray();
        Assert.Null(Cell(Normalize(null, reports), 160, "1404 Q4").Value);

        var result = Normalize(Market(8_400_000_000m), reports);

        Assert.All(Row(result, 153).Cells.Values, cell => Assert.Equal(8_400_000m, cell.Value));
        Assert.Equal(QuarterlyCellState.Available, Cell(result, 160, "1404 Q4").State);
        Assert.EndsWith("گزارش آخر تعداد سهام معتبر ندارد.", result.ShareBasisNoteFa);
    }

    [Fact]
    public void NumeratorValidationStillEmptiesOnlyItsOwnColumn()
    {
        var reports = Reports().Select(report => report.PeriodStart == Fy1404 && report.PeriodMonths == 6
            ? report with
            {
                Items = report.Items.Select(line => line.SourceItemId == 317
                    ? line with { CatalogId = Guid.Empty }
                    : line).ToArray()
            }
            : report).ToArray();

        var result = Normalize(Market(60_000_000_000m), reports);

        Assert.Null(Cell(result, 160, "1404 Q2").Value);
        Assert.Equal(79m, Cell(result, 160, "1404 Q4").Value);
        Assert.Equal(60_000_000m, Cell(result, 153, "1404 Q2").Value);
    }

    [Fact]
    public void NominalValueChangesTheStatedCapitalOnly()
    {
        var atThousand = Normalize(Market(60_000_000_000m));
        var atFiveHundred = Normalize(Market(60_000_000_000m, 500m));

        Assert.Equal(30_000_000m, Cell(atFiveHundred, 160, "1404 Q4").ComparableEvidence!.RegisteredCapitalMillionRials);
        Assert.Contains("معادل سرمایهٔ ۳۰٬۰۰۰٬۰۰۰ میلیون ریال با ارزش اسمی ۵۰۰ ریال", atFiveHundred.ShareBasisNoteFa);
        Assert.Equal(
            atThousand.Rows.SelectMany(row => row.Cells.Values.Select(cell => cell.Value)),
            atFiveHundred.Rows.SelectMany(row => row.Cells.Values.Select(cell => cell.Value)));
    }

    [Fact]
    public void BankingTemplateUsesTheSameRule()
    {
        var result = Normalize(Market(60_000_000_000m), isBanking: true);

        Assert.Equal("BankingIncomeStatement", result.TemplateId);
        Assert.All(Row(result, 153).Cells.Values, cell => Assert.Equal(60_000_000m, cell.Value));
        Assert.StartsWith(NotePrefix, result.ShareBasisNoteFa);
    }

    // ----- use case -----

    [Fact]
    public async Task UseCaseAppliesTheCountOfTheResolvedCompanyAndReportsIt()
    {
        await using var db = CreateDbContext();
        var company = Company("نماد");
        db.Companies.Add(company);
        await db.SaveChangesAsync();
        var reader = new FakeShareCountReader(new IssuedShareCount(60_000_000_000m, ObservedAt));
        var observer = new RecordingObserver();

        var result = await UseCase(db, reader, enabled: true, observer)
            .ExecuteAsync(new QuarterlyFinancialReportTableQuery(string.Empty, "نماد"));

        Assert.Equal(company.Id, reader.RequestedCompanyId);
        Assert.Equal(60_000_000m, Cell(result, 153, "1404 Q4").Value);
        Assert.Equal((StatementThousand, 60_000_000m, (DateTimeOffset?)ObservedAt), Assert.Single(observer.Calls));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task UseCaseMakesNoReadWhenSwitchedOffOrAskedForAPastPeriod(bool enabled, bool pastPeriod)
    {
        await using var db = CreateDbContext();
        db.Companies.Add(Company("نماد"));
        await db.SaveChangesAsync();
        var reader = new FakeShareCountReader(new IssuedShareCount(60_000_000_000m, ObservedAt));
        var observer = new RecordingObserver();

        var result = await UseCase(db, reader, enabled, observer).ExecuteAsync(new QuarterlyFinancialReportTableQuery(
            string.Empty, "نماد", EndingPeriod: pastPeriod ? Jalali(1404, 12, 29) : null));

        Assert.Null(reader.RequestedCompanyId);
        Assert.Null(result.ShareBasisNoteFa);
        Assert.Empty(observer.Calls);
    }

    [Fact]
    public async Task UseCaseKeepsTheStatementBasisWhenNoCountIsFound()
    {
        await using var db = CreateDbContext();
        db.Companies.Add(Company("نماد"));
        await db.SaveChangesAsync();
        var observer = new RecordingObserver();

        var result = await UseCase(db, new FakeShareCountReader(null), enabled: true, observer)
            .ExecuteAsync(new QuarterlyFinancialReportTableQuery(string.Empty, "نماد"));

        Assert.Equal(StatementThousand, Cell(result, 153, "1404 Q4").Value);
        Assert.Null(result.ShareBasisNoteFa);
        Assert.Empty(observer.Calls);
    }

    // ----- reader -----

    [Fact]
    public async Task ReaderTakesTheMainInstrumentAndIgnoresARightsInstrument()
    {
        await using var db = CreateDbContext();
        var company = Company("نماد", instrumentCode: "100", isin: "IRO1TEST0001");
        db.Companies.Add(company);
        db.TradingInstruments.AddRange(
            Instrument(100, "IRO1TEST0001", 60_000_000_000m, companyId: company.Id),
            Instrument(200, "IRR1TEST0101", 5_000_000_000m, companyId: company.Id));
        await db.SaveChangesAsync();

        var count = await Reader(db).FindAsync(company.Id);

        Assert.Equal(new IssuedShareCount(60_000_000_000m, ObservedAt), count);
    }

    [Theory]
    [InlineData(null)] // the company has no instrument code
    [InlineData("999")] // no instrument with that code
    [InlineData("300")] // instrument with another ISIN
    [InlineData("400")] // no share count yet
    [InlineData("500")] // two rows that disagree
    public async Task ReaderGivesNoResultWhenTheCountCannotBeAttributed(string? instrumentCode)
    {
        await using var db = CreateDbContext();
        var company = Company("نماد", instrumentCode, "IRO1TEST0001");
        db.Companies.Add(company);
        db.TradingInstruments.AddRange(
            Instrument(300, "IRO1OTHER001", 1_000m),
            Instrument(400, "IRO1TEST0001", null),
            Instrument(500, "IRO1TEST0001", 1_000m),
            Instrument(500, "IRO1TEST0001", 2_000m));
        await db.SaveChangesAsync();

        Assert.Null(await Reader(db).FindAsync(company.Id));
    }

    [Fact]
    public async Task ReaderGivesNoResultOnAReadErrorOrTimeoutButPassesOnCallerCancellation()
    {
        var disposed = CreateDbContext();
        await disposed.DisposeAsync();
        Assert.Null(await Reader(disposed).FindAsync(Guid.NewGuid()));

        await using var db = CreateDbContext();
        var company = Company("نماد", "100", "IRO1TEST0001");
        db.Companies.Add(company);
        db.TradingInstruments.Add(Instrument(100, "IRO1TEST0001", 1_000m));
        await db.SaveChangesAsync();
        Assert.Null(await Reader(db, TimeSpan.Zero).FindAsync(company.Id));

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Reader(db).FindAsync(company.Id, cancelled.Token));
    }

    // ----- text answer -----

    [Fact]
    public void TextAnswerShowsTheNoteOnceAndNamesTheMarketCountInTheBasisLines()
    {
        var result = Normalize(Market(60_000_000_000m));

        var text = FinancialStatementTableQueryUseCase.RenderQuarterly(result);

        var lines = text.Split('\n').Select(line => line.Trim()).ToArray();
        Assert.Single(lines, line => line == result.ShareBasisNoteFa);
        var basisLines = lines.Where(line => line.StartsWith("مبنای EPS مقایسه‌ای:", StringComparison.Ordinal) &&
                                             !line.StartsWith(NotePrefix, StringComparison.Ordinal)).ToArray();
        Assert.Equal(5, basisLines.Length);
        Assert.All(basisLines, line =>
        {
            Assert.Contains("مبنای سهام: تعداد سهام بازار (TSETMC)", line);
            Assert.DoesNotContain("سهام گزارش‌شده پایان دوره است", line);
        });
    }

    [Fact]
    public void TextAnswerWithoutTheMarketBasisIsUnchanged()
    {
        var text = FinancialStatementTableQueryUseCase.RenderQuarterly(Normalize(null));

        Assert.DoesNotContain("تعداد سهام بازار", text);
        Assert.Contains("سهام گزارش‌شده پایان دوره است و میانگین وزنی محسوب نمی‌شود", text);
    }

    // ----- composition -----

    [Theory]
    [InlineData("0")]
    [InlineData("-1000")]
    public void NominalValueMustBePositive(string value) =>
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddQuarterlyMarketShareBasis(
            Configuration((MarketShareBasisConfiguration.ShareNominalValueKey, value))));

    [Fact]
    public void ReaderIsRegisteredOnlyWhenSwitchedOn()
    {
        var off = new ServiceCollection().AddQuarterlyMarketShareBasis(Configuration());
        var on = new ServiceCollection().AddQuarterlyMarketShareBasis(
            Configuration((MarketShareBasisConfiguration.EnabledKey, "true")));

        Assert.DoesNotContain(off, service => service.ServiceType == typeof(IIssuedShareCountReader));
        Assert.Equal(new MarketShareBasisConfiguration(false, 1000m),
            Assert.Single(off, service => service.ServiceType == typeof(MarketShareBasisConfiguration)).ImplementationInstance);
        Assert.Contains(on, service => service.ServiceType == typeof(IIssuedShareCountReader));
        Assert.Contains(on, service => service.ServiceType == typeof(IMarketShareBasisObserver));
    }

    // ----- helpers -----

    private static IConfiguration Configuration(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.ToDictionary(item => item.Key, item => (string?)item.Value))
            .Build();

    private static MarketShareBasisInput Market(decimal totalShares, decimal nominalValue = 1000m) =>
        new(new IssuedShareCount(totalShares, ObservedAt), nominalValue);

    private static QuarterlyFinancialReportTableResult Normalize(
        MarketShareBasisInput? market,
        IReadOnlyList<QuarterlyReportObservation>? reports = null,
        DateOnly? endingPeriod = null,
        bool isBanking = false) =>
        QuarterlyFinancialReportsNormalizer.Normalize("نماد", null, ExternalCompanyId, reports ?? Reports(), 5,
            endingPeriod, DateTimeOffset.UnixEpoch, isBanking, null, market);

    private static void AssertSameTable(QuarterlyFinancialReportTableResult expected,
        QuarterlyFinancialReportTableResult actual)
    {
        Assert.Null(actual.ShareBasisNoteFa);
        var expectedCells = expected.Rows.SelectMany(row => row.Cells.Values).ToArray();
        var actualCells = actual.Rows.SelectMany(row => row.Cells.Values).ToArray();
        Assert.Equal(expectedCells.Select(cell => (cell.Value, cell.State, cell.NormalizationPolicy)),
            actualCells.Select(cell => (cell.Value, cell.State, cell.NormalizationPolicy)));
        Assert.All(actualCells, cell => Assert.Null(cell.ComparableEvidence?.MarketTotalShares));
    }

    private static QuarterlyFinancialRow Row(QuarterlyFinancialReportTableResult result, int sourceItemId) =>
        result.Rows.Single(row => row.SourceItemId == sourceItemId);

    private static QuarterlyFinancialCell Cell(QuarterlyFinancialReportTableResult result, int sourceItemId, string period) =>
        Row(result, sourceItemId).Cells[period];

    private static DateOnly Jalali(int year, int month, int day) =>
        DateOnly.FromDateTime(new PersianCalendar().ToDateTime(year, month, day, 0, 0, 0, 0));

    private static QuarterlyReportObservation[] Reports() =>
    [
        Report(Fy1404, 3, 1_019_350m, 8_400_000m),
        Report(Fy1404, 6, 3_116_624m, 8_400_000m),
        Report(Fy1404, 9, 6_668_740m, 8_400_000m),
        Report(Fy1404, 12, 11_405_105m, 41_345_696m),
        Report(Fy1405, 3, 6_048_613m, 41_345_696m),
        Report(Fy1405, 6, 15_094_332m, StatementThousand)
    ];

    private static QuarterlyReportObservation WithShares(QuarterlyReportObservation report, decimal? shares) =>
        report with
        {
            Items = report.Items.Select(line => line.SourceItemId == 153 ? line with { Value = shares } : line).ToArray()
        };

    private static QuarterlyReportObservation Report(DateOnly start, int months, decimal profit, decimal shares)
    {
        var id = Guid.NewGuid();
        var end = DateOnly.FromDateTime(
            new PersianCalendar().AddMonths(start.ToDateTime(TimeOnly.MinValue), months).AddDays(-1));
        QuarterlySourceObservation Line(int sourceItemId, decimal value, string unit, string? title = null)
        {
            var mapping = QuarterlyFinancialReportsNormalizer.RequiredMappings
                .FirstOrDefault(item => item.SourceItemId == sourceItemId);
            return new QuarterlySourceObservation(Guid.NewGuid(),
                string.IsNullOrWhiteSpace(mapping.CatalogId) ? Guid.NewGuid() : Guid.Parse(mapping.CatalogId),
                sourceItemId, title, unit, value);
        }

        return new QuarterlyReportObservation(id, $"report-{id}", "NoavaranCurrentApi", ExternalCompanyId,
            "IncomeStatement", months, start, end, false, false, false, $"checksum-{id}", DateTimeOffset.UnixEpoch,
            null, null,
            [
                Line(143, profit, "million_rial"),
                Line(153, shares, "thousand_shares", SharesTitle),
                Line(160, 100m, "rial_per_share"),
                Line(317, 100m, "rial_per_share")
            ],
            "MillionRials", "N/A", "IRR", "Accrual", "fixture-lineage");
    }

    private static FinancialIngestionDbContext CreateDbContext() => new(
        new DbContextOptionsBuilder<FinancialIngestionDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static NormalizedCompanyRow Company(string symbol, string? instrumentCode = null, string? isin = null) => new()
    {
        Id = Guid.NewGuid(),
        ProviderName = "NoavaranCurrentApi",
        ExternalCompanyId = ExternalCompanyId,
        Ticker = symbol,
        CompanySymbol = symbol,
        TseSymbol = symbol,
        Name = $"شرکت {symbol}",
        InstrumentCode = instrumentCode,
        SymbolIsin = isin,
        LastSynchronizedAt = DateTimeOffset.UnixEpoch
    };

    private static TradingInstrumentRow Instrument(long code, string isin, decimal? totalShares, Guid? companyId = null) => new()
    {
        Id = Guid.NewGuid(),
        ProviderName = "TsetmcWebService",
        ExternalInstrumentId = Guid.NewGuid(),
        InstrumentCode = code,
        InstrumentIsin = isin,
        Symbol = "نماد",
        NormalizedCompanyId = companyId,
        IsActive = true,
        TotalShares = totalShares,
        TotalSharesObservedAt = totalShares is null ? null : ObservedAt
    };

    private static EfCoreIssuedShareCountReader Reader(FinancialIngestionDbContext db, TimeSpan? timeout = null) =>
        new(db, NullLogger<EfCoreIssuedShareCountReader>.Instance, timeout);

    private static QuarterlyFinancialReportsQueryUseCase UseCase(FinancialIngestionDbContext db,
        IIssuedShareCountReader reader, bool enabled, IMarketShareBasisObserver observer) =>
        new(new Repository(), new CompanyResolverService(db, NullLogger<CompanyResolverService>.Instance),
            TimeProvider.System, new BankingFinancialReportsConfiguration(Guid.NewGuid()), reader,
            new MarketShareBasisConfiguration(enabled, 1000m), observer);

    private sealed class Repository : IQuarterlyFinancialReportsRepository
    {
        public Task<IReadOnlyList<Guid?>> GetEligibleCompanyGroupsAsync(Guid canonicalCompanyId, string providerName,
            string externalCompanyId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Guid?>>([GroupId]);

        public Task<IReadOnlyList<QuarterlyReportObservation>> GetIncomeStatementReportsAsync(
            QuarterlyFinancialReportSelection selection, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<QuarterlyReportObservation>>(Reports());
    }

    private sealed class FakeShareCountReader(IssuedShareCount? count) : IIssuedShareCountReader
    {
        public Guid? RequestedCompanyId { get; private set; }

        public Task<IssuedShareCount?> FindAsync(Guid companyId, CancellationToken cancellationToken = default)
        {
            RequestedCompanyId = companyId;
            return Task.FromResult(count);
        }
    }

    private sealed class RecordingObserver : IMarketShareBasisObserver
    {
        public List<(decimal? Statement, decimal Market, DateTimeOffset? ObservedAt)> Calls { get; } = [];

        public void Applied(string companySymbol, decimal? statementShareCountThousand, decimal marketShareCountThousand,
            DateTimeOffset? observedAt) =>
            Calls.Add((statementShareCountThousand, marketShareCountThousand, observedAt));
    }
}
